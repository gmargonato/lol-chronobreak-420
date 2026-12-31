// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba.
// Numbers come from the 4.20 spell data. EffectNAmount is 1-based (index 0 is Level0).
// This client's spell names are EvelynnQ/W/E/R. Hate Spike is ExtraSpell4 (slot 3).
using System;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerLib.Services;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    static class EvelynnKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
        public const SpellDataFlags EnemyChampions = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;
        public static readonly Dictionary<uint, uint> LastVictim = new();
        public static readonly Dictionary<uint, HashSet<uint>> SpikeHits = new();
        public static readonly Dictionary<uint, EffectEmitter[]> SpikeFx = new();

        static EvelynnKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                LastVictim.Remove(c.NetId);
                SpikeHits.Remove(c.NetId);
                if (SpikeFx.Remove(c.NetId, out var fxs) && fxs is not null)
                {
                    foreach (var fx in fxs) fx?.SetToRemove();
                }
            };
        }

        public static float StealthDelay(AttackableUnit unit) => 6f;

        public static void GrantDarkFrenzyStack(ObjAIBase owner, AttackableUnit target)
        {
            if (target is not Champion)
            {
                return;
            }
            int wRank = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (wRank <= 0)
            {
                return;
            }
            var wData = owner.Spells.W.Data;
            int rank = Math.Clamp(wRank, 1, 5);
            int maxStacks = (int)Math.Max(1f, wData.Effect5Amount[rank]);
            AddBuff(owner, owner, new Buffs.EvelynnWPassive(wData.Effect1Amount[rank]), maxStacks, 1, wData.Effect2Amount[rank],
                BuffAddType.STACKS_AND_RENEWS, BuffType.HASTE, 0, true, false, false);
        }

        public static AttackableUnit Pick(ObjAIBase owner, float range)
        {
            AttackableUnit last = null;
            AttackableUnit lowest = null;
            AttackableUnit nearest = null;
            float lowestHealth = float.MaxValue;
            float nearestDistance = float.MaxValue;
            EvelynnKit.LastVictim.TryGetValue(owner.NetId, out uint lastId);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, range, Enemies, default, true))
            {
                if (unit.Stats.IsDead || !unit.IsVisibleByTeam(owner.Team))
                {
                    continue;
                }
                if (unit.NetId == lastId)
                {
                    last = unit;
                }
                float distance = DistanceBetweenObjectAndPoint(unit, owner.Position3D);
                if (unit is Champion && unit.Stats.CurrentHealth < lowestHealth)
                {
                    lowestHealth = unit.Stats.CurrentHealth;
                    lowest = unit;
                }
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = unit;
                }
            }
            return last ?? lowest ?? nearest;
        }
    }

    public class EvelynnPassive : SpellScript
    {
    }

    // Q — Hate Spike. Fires the line missile on extra slot 3.
    public class EvelynnQ : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusAd = Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            return data.Effect1Amount[rank]
                + GetFlatMagicDamageMod(owner) * (data.Effect2Amount[rank] / 100f)
                + bonusAd * (data.Effect3Amount[rank] / 100f);
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override float BotRange => 500f;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target == owner) return false;
            return System.Numerics.Vector2.Distance(owner.Position, target.Position) <= 500f;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override bool CanCast() => EvelynnKit.Pick(owner, 500f) != null && GetCanCast(owner);

        public override void SelfExecute()
        {
            AttackableUnit victim = EvelynnKit.Pick(owner, 500f);
            if (victim == null)
            {
                return;
            }
            FaceDirection(owner, GetUnitPosition(victim));
            SpellCast(owner, victim, victim.Position3D, victim.Position3D, 3, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
        }
    }

    public class HateSpikeLineMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        // The missile's own data effect is only a sound: the spikes are effects riding on it.
        public override void OnMissileUpdate(SpellMissile missile)
        {
            if (EvelynnKit.SpikeFx.ContainsKey(missile.NetId))
            {
                return;
            }
            EffectEmitter[] fx =
            {
                new("Evelynn_Q_mis.troy", owner, bindObj: missile, position: missile.Position, orientation: missile.Direction, flags: GameServerCore.Enums.FXFlags.BindDirection),
            };
            EvelynnKit.SpikeFx[missile.NetId] = fx;
            SpecialEffectService.SpawnFx(fx, owner.NetId);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            uint key = missileNetworkID?.NetId ?? 0;
            if (!EvelynnKit.SpikeHits.TryGetValue(key, out HashSet<uint> hit))
            {
                hit = EvelynnKit.SpikeHits[key] = new HashSet<uint>();
            }
            if (!hit.Add(target.NetId))
            {
                return;
            }
            var data = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float damage = data.Effect1Amount[rank]
                + GetFlatMagicDamageMod(owner) * (data.Effect2Amount[rank] / 100f)
                + bonusAd * (data.Effect3Amount[rank] / 100f);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            EvelynnKit.GrantDarkFrenzyStack(owner, target);
        }

        public override void OnMissileEnd(SpellMissile missile)
        {
            EvelynnKit.SpikeHits.Remove(missile.NetId);
            // The spikes last 1 s and the missile 0.3 s: they end on their own instead of being cut off with it.
            EvelynnKit.SpikeFx.Remove(missile.NetId);
        }
    }

    // W — Dark Frenzy. Speed and slow cleanse. Kill reset is on the char script.
    public class EvelynnW : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (HasBuffOfType(owner, BuffType.SLOW)) return true;
            if (target == owner)
            {
                float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
                return myHp < 0.45f;
            }
            if (target is Champion c)
            {
                float dist = System.Numerics.Vector2.Distance(owner.Position, c.Position);
                return dist > 250f && dist <= 900f;
            }
            return false;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
        };

        public override void SelfExecute()
        {
            SpellBuffRemoveType(owner, BuffType.SLOW);
            int rank = Math.Clamp(level, 1, 5);
            AddBuff(owner, owner, new Buffs.EvelynnW(spell.Data.Effect3Amount[rank] / 100f), 1, 1, spell.Data.Effect4Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }

    // E — Ravage. Two on-hit strikes, then the attack-speed buff.
    public class EvelynnE : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusAd = Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            // Two slashes: total Effect1 + 1.0 bonus AD + 1.0 AP.
            return data.Effect1Amount[rank] + bonusAd + GetFlatMagicDamageMod(owner);
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || !target.IsVisibleByTeam(owner.Team))
            {
                owner.Spells.E.SetCooldown(0);
                return;
            }
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            // Effect1 is total damage across both slashes; each hit deals half of base + 0.5 bonus AD + 0.5 AP.
            float damage = data.Effect1Amount[rank] * 0.5f + bonusAd * 0.5f + GetFlatMagicDamageMod(owner) * 0.5f;
            Strike(target, damage);
            EvelynnKit.GrantDarkFrenzyStack(owner, target);
            AttackableUnit second = target.Stats.IsDead ? NextVictim(target) : target;
            if (second != null)
            {
                Strike(second, damage);
                if (second != target)
                {
                    EvelynnKit.GrantDarkFrenzyStack(owner, second);
                }
            }
            AddBuff(owner, owner, new Buffs.EvelynnE(data.Effect4Amount[rank] / 100f), 1, 1, data.Effect2Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        void Strike(AttackableUnit unit, float damage)
        {
            ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, true, owner);
        }

        AttackableUnit NextVictim(AttackableUnit ignored)
        {
            AttackableUnit nearest = null;
            float best = 225f;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 225f, EvelynnKit.Enemies, default, true))
            {
                if (unit == ignored || unit.Stats.IsDead || !unit.IsVisibleByTeam(owner.Team))
                {
                    continue;
                }
                float distance = DistanceBetweenObjectAndPoint(unit, owner.Position3D);
                if (distance <= best)
                {
                    best = distance;
                    nearest = unit;
                }
            }
            return nearest;
        }
    }

    // R — Agony's Embrace. ExtraSpell2 (slot 1) and ExtraSpell5 (slot 4) are target missiles,
    // so the area effect runs from their SelfExecute rather than from a missile hit.
    public class EvelynnR : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float percent = data.Effect1Amount[rank] / 100f + GetFlatMagicDamageMod(owner) * data.Coefficient / 100f;
            float curHp = target?.Stats != null ? target.Stats.CurrentHealth : 0f;
            float damage = curHp * percent;
            if (target != null && target.Team == TeamId.TEAM_NEUTRAL)
            {
                damage = Math.Min(damage, 1000f);
            }
            return damage;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 650f, Radius: 250f, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 0.25f);

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c || c == owner) return false;
            if (System.Numerics.Vector2.Distance(owner.Position, c.Position) > 650f) return false;
            int hitCount = 0;
            foreach (var enemy in GetUnitsInArea(owner, c.Position3D, 300f, EvelynnKit.EnemyChampions, default, true))
            {
                if (enemy is Champion && !enemy.Stats.IsDead) hitCount++;
            }
            if (hitCount >= 2) return true;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.55f || targetHp >= 0.50f) return true;
            return null;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 pos = GetCastSpellTargetPos(spell);
            FaceDirection(owner, pos);

            var data = spell.Data;
            int rank = Math.Clamp(level, 1, 3);
            float percent = data.Effect1Amount[rank] / 100f + GetFlatMagicDamageMod(owner) * data.Coefficient / 100f;
            float slow = -data.Effect2Amount[rank] / 100f;
            float radius = data.CastRadius[0];
            SpellEffectCreate(out _, out _, "evelynn_r_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, default, false, default, default, pos, default, default, pos, true);

            int champions = 0;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, pos, radius, EvelynnKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead)
                {
                    continue;
                }
                if (unit is Champion)
                {
                    champions++;
                }
                float damage = unit.Stats.CurrentHealth * percent;
                if (unit.Team == TeamId.TEAM_NEUTRAL)
                {
                    damage = Math.Min(damage, 1000f);
                }
                SpellEffectCreate(out _, out _, "Evelynn_R_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, default, false, unit, default, default, unit, default, default, true);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                EvelynnKit.GrantDarkFrenzyStack(owner, unit);
                AddBuff(owner, unit, new Buffs.EvelynnRSlow(slow), 1, 1, data.Effect3Amount[rank],
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }

            if (champions > 0)
            {
                AddBuff(owner, owner, new Buffs.EvelynnRShield(data.Effect4Amount[rank] * champions), 1, 1, 6f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    public class EvelynnRHeal : SpellScript
    {
        public override void SelfExecute()
        {
            var data = owner.Spells.R.Data;
            int rank = Math.Clamp(owner.Spells.R.Level, 1, 3);
            int champions = 0;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, GetCastSpellTargetPos(spell), data.CastRadius[0], EvelynnKit.EnemyChampions, default, true))
            {
                if (unit is Champion && !unit.Stats.IsDead)
                {
                    champions++;
                }
            }
            if (champions <= 0)
            {
                return;
            }
            AddBuff(owner, owner, new Buffs.EvelynnRShield(data.Effect4Amount[rank] * champions), 1, 1, 6f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class EvelynnRNuke : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { IsDamagingSpell = true, NotSingleTargetSpell = true };

        public override void SelfExecute()
        {
            var data = owner.Spells.R.Data;
            int rank = Math.Clamp(owner.Spells.R.Level, 1, 3);
            float percent = data.Effect1Amount[rank] / 100f + GetFlatMagicDamageMod(owner) * data.Coefficient / 100f;
            float slow = -data.Effect2Amount[rank] / 100f;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, GetCastSpellTargetPos(spell), data.CastRadius[0], EvelynnKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead)
                {
                    continue;
                }
                float damage = unit.Stats.CurrentHealth * percent;
                if (unit.Team == TeamId.TEAM_NEUTRAL)
                {
                    damage = Math.Min(damage, 1000f);
                }
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                EvelynnKit.GrantDarkFrenzyStack(owner, unit);
                AddBuff(owner, unit, new Buffs.EvelynnRSlow(slow), 1, 1, data.Effect3Amount[rank],
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }
}

namespace Buffs
{
    public class EvelynnPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EvelynnPassive",
            BuffTextureName = "Evelynn_Stalk.dds",
            NonDispellable = true,
        };

        public override void OnDeactivate(bool expired)
        {
            if (expired && !IsDead(owner))
            {
                AddBuff((ObjAIBase)owner, owner, new EvelynnStealthMarker(), 1, 1, 25000,
                    BuffAddType.REPLACE_EXISTING, BuffType.INVISIBILITY, 0, true, false, false);
            }
        }
    }

    public class EvelynnStealthMarker : BuffScript
    {
        bool revealed;
        bool stealthed;
        float tick;
        EffectEmitter ring;

        // The ring's line sits at 0.871 of the particle's scale (780), so this draws it at 600.
        const float RevealRingScale = 600f / (780f * 0.871f);

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Silent Killer",
            BuffTextureName = "Evelynn_Stalk.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            revealed = false;
            ApplyStealth(true);
        }

        public override void OnDeactivate(bool expired)
        {
            ApplyStealth(false);
            var eve = (ObjAIBase)owner;
            SpellBuffRemove(owner, nameof(EvelynnRedEye), eve, 0);
            SpellBuffRemove(owner, nameof(EvelynnYellowEye), eve, 0);
            SpellBuffRemove(owner, nameof(EvelynnYikesReveal), eve, 0);
        }

        public override void OnUpdateStats() => ApplyStealth(!revealed);

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.25f, ref tick, true))
            {
                return;
            }
            var eve = (ObjAIBase)owner;
            float maxMana = GetMaxPAR(eve, PrimaryAbilityResourceType.MANA);
            if (!revealed && maxMana > 0f)
            {
                IncPAR(eve, maxMana * 0.01f * 0.25f, PrimaryAbilityResourceType.MANA);
            }
            bool red = false;
            bool yellow = false;
            foreach (AttackableUnit unit in GetUnitsInArea(eve, owner.Position3D, 800f, Spells.EvelynnKit.EnemyChampions, default, true))
            {
                if (unit is not Champion || unit.Stats.IsDead)
                {
                    continue;
                }
                float distance = DistanceBetweenObjectAndPoint(unit, owner.Position3D);
                if (distance <= 600f)
                {
                    red = true;
                }
                else if (unit.IsVisibleByTeam(owner.Team))
                {
                    yellow = true;
                }
            }
            revealed = red;
            ApplyStealth(!revealed);
            Hold(nameof(EvelynnRedEye), new EvelynnRedEye(), red);
            Hold(nameof(EvelynnYellowEye), new EvelynnYellowEye(), yellow && !red);
            Hold(nameof(EvelynnYikesReveal), new EvelynnYikesReveal(), red);
        }

        void Hold(string name, BuffScript buff, bool active)
        {
            var eve = (ObjAIBase)owner;
            if (active)
            {
                AddBuff(eve, owner, buff, 1, 1, 0.5f, BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
            else if (GetBuffCountFromCaster(owner, owner, name) > 0)
            {
                SpellBuffRemove(owner, name, eve, 0);
            }
        }

        void ApplyStealth(bool stealth)
        {
            TeamId enemy = owner.Team == TeamId.TEAM_ORDER ? TeamId.TEAM_CHAOS : TeamId.TEAM_ORDER;
            SetStealthed(owner, stealth);
            SetGhosted(owner, stealth);
            owner.SetVisibleByTeam(enemy, !stealth);
            if (stealth == stealthed)
            {
                return;
            }
            stealthed = stealth;
            ShowRevealRing(stealth);
            PushCharacterFade(owner, stealth ? 0.2f : 1f, 0);
        }

        // How close enemy champions must come to reveal her. Only her own player is ever sent it.
        void ShowRevealRing(bool show)
        {
            if (show)
            {
                ring = new EffectEmitter("Evelynn_Ring_Green.troy", owner, bindObj: owner, position: owner.Position,
                    scriptScale: RevealRingScale, visibilityOwner: (Champion)owner);
                SpecialEffectService.SpawnFx(new[] { ring }, owner.NetId);
            }
            else
            {
                ring?.SetToRemove();
                ring = null;
            }
        }
    }

    public class EvelynnRedEye : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EvelynnRedEye",
            BuffTextureName = "Evelynn_OnlyHellToPay.dds",
        };
    }

    public class EvelynnYellowEye : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EvelynnYellowEye",
            BuffTextureName = "Evelynn_ReadyToBetray.dds",
        };
    }

    public class EvelynnYikesReveal : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EvelynnYikesReveal",
            BuffTextureName = "Evelynn_Stalk.dds",
        };
    }

    public class EvelynnW : BuffScript
    {
        readonly float speed;

        public EvelynnW(float speed = 0)
        {
            this.speed = speed;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EvelynnW",
            BuffTextureName = "Evelynn_ReadyToBetray.dds",
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, speed);
    }

    public class EvelynnWPassive : BuffScript
    {
        readonly float flatSpeed;

        public EvelynnWPassive(float flatSpeed = 0)
        {
            this.flatSpeed = flatSpeed;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EvelynnWPassive",
            BuffTextureName = "Evelynn_ReadyToBetray.dds",
        };

        public override void OnUpdateStats()
        {
            // Runs once for every stack, so each adds only its own share.
            IncFlatMovementSpeedMod(owner, flatSpeed);
        }
    }

    public class EvelynnE : BuffScript
    {
        readonly float attackSpeed;

        public EvelynnE(float attackSpeed = 0)
        {
            this.attackSpeed = attackSpeed;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EvelynnE",
            BuffTextureName = "Evelynn_Ravage.dds",
        };

        public override void OnUpdateStats() => IncPercentAttackSpeedMod(owner, attackSpeed);
    }

    public class EvelynnRShield : BuffScript
    {
        readonly float amount;
        Shield shield;

        public EvelynnRShield(float amount = 0)
        {
            this.amount = amount;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EvelynnRShield",
            BuffTextureName = "Evelynn_AgonysEmbrace.dds",
        };

        public override void OnActivate() => shield = AddShield((ObjAIBase)owner, owner, amount, true, true);

        public override void OnDeactivate(bool expired)
        {
            if (shield != null)
            {
                RemoveShield(owner, shield);
            }
        }
    }

    public class EvelynnRSlow : BuffScript
    {
        readonly float slow;

        public EvelynnRSlow(float slow = 0)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "EvelynnR",
            BuffTextureName = "Evelynn_AgonysEmbrace.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }
}

namespace CharScripts
{
    public class CharScriptEvelynn : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [3, 2, 0];    // R -> E -> Q; exclude W
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.15f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.35f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            BeginStealthDelay();
        }

        public override void OnResurrect() => BeginStealthDelay();

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageAmount > 0f)
            {
                BreakStealth();
            }
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (target != null)
            {
                Spells.EvelynnKit.LastVictim[owner.NetId] = target.NetId;
            }
            if (damageAmount > 0f)
            {
                BreakStealth();
            }
        }

        public override void OnLaunchAttack(AttackableUnit target)
        {
            if (target != null)
            {
                Spells.EvelynnKit.LastVictim[owner.NetId] = target.NetId;
            }
            BreakStealth();
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars) => BreakStealth();

        public override void OnKill(AttackableUnit target) => ResetFrenzy(target);

        public override void OnAssist(ObjAIBase killer, AttackableUnit target) => ResetFrenzy(target);

        void BeginStealthDelay()
        {
            SpellBuffRemove(owner, nameof(Buffs.EvelynnStealthMarker), owner, 0);
            AddBuff(owner, owner, new Buffs.EvelynnPassive(), 1, 1, Spells.EvelynnKit.StealthDelay(owner),
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }

        void BreakStealth()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.EvelynnStealthMarker)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.EvelynnStealthMarker), owner, 0);
            }
            AddBuff(owner, owner, new Buffs.EvelynnPassive(), 1, 1, Spells.EvelynnKit.StealthDelay(owner),
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }

        void ResetFrenzy(AttackableUnit target)
        {
            if (target is Champion && GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) > 0)
            {
                owner.Spells.W.SetCooldown(0);
            }
        }
    }
}
