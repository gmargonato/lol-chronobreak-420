#nullable enable
// Patch 4.20 Gold Standard implementation for Kog'Maw.
// Numbers come from 4.20 spell data (KogMawQ, KogMawBioArcaneBarrage, KogMawVoidOoze, KogMawLivingArtillery).
// EffectNAmount is 1-based (index 0 is Level0).
using System;
using System.Collections.Generic;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class KogMawKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static readonly Dictionary<uint, bool> QHit = new();
        public static readonly Dictionary<uint, HashSet<uint>> EHit = new();
        public static readonly Dictionary<uint, Vector3> ELastNode = new();

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        // Skillshots and area spells pass over wards; Void Ooze leaves from inside Kog'Maw, so allies need excluding too.
        public static bool CanDamage(ObjAIBase kogMaw, AttackableUnit target) =>
            !target.Stats.IsDead && target.Team != kogMaw.Team && !IsBuilding(target) && !ApiFunctionManager.IsWard(target);

        public static Vector3 ClampPoint(Vector3 start, Vector3 target, float maxRange)
        {
            Vector3 delta = target - start;
            delta.Y = 0;
            float len = delta.Length();
            if (len < 1f)
            {
                return start + Vector3.UnitX * maxRange;
            }
            if (len > maxRange)
            {
                Vector3 clamped = start + delta / len * maxRange;
                clamped.Y = start.Y;
                return clamped;
            }
            return target;
        }
    }

    // Passive slot — Icathian Surprise lives in CharScriptKogMaw and Buffs.KogMawIcathianDisplay/Surprise.
    public class KogMawIcathianDisplay : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Caustic Spittle (Patch 4.4+ skillshot rework).
    // Passive: +10/15/20/25/30% Attack Speed.
    // Active: Launches KogMawQMis (975 range) dealing 80/130/180/230/280 + 0.5 AP magic dmg and shredding 12/16/20/24/28% Armor & MR for 4s.
    public class KogMawQ : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            return spell.Data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Range: 975, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units, Delay: 0.25f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = KogMawKit.ClampPoint(start, GetCastSpellTargetPos(spell), 975f);
            FaceDirection(owner, targetPos);
            KogMawKit.QHit[owner.NetId] = false;

            SpellEffectCreate(out _, out _, "KogMaw_Base_Q_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            // ExtraSpell3 (slot 2) = KogMawQMis
            SpellCast(owner, default, targetPos, targetPos, 2, SpellSlotType.ExtraSlots, level, true, false, false, false, false, false, default);
        }
    }

    // ExtraSpell3 — Caustic Spittle skillshot missile (stops on first enemy hit).
    public class KogMawQMis : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (!KogMawKit.CanDamage(owner, target))
            {
                return;
            }
            if (KogMawKit.QHit.TryGetValue(owner.NetId, out bool alreadyHit) && alreadyHit)
            {
                return;
            }
            KogMawKit.QHit[owner.NetId] = true;
            DestroyMissile(missileNetworkID);

            var data = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float shredPercent = data.Effect3Amount[rank] / 100f;
            float shredDuration = data.Effect4Amount[rank];

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            if (!target.Stats.IsDead)
            {
                AddBuff(owner, target, new Buffs.KogMawQShred(shredPercent), 1, 1, shredDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
            }

            SpellEffectCreate(out _, out _, "KogMaw_Base_Q_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    // W — Bio-Arcane Barrage.
    // For 8s: +130/150/170/190/210 attack range, basic attacks deal 2/3/4/5/6% (+1% per 100 AP) target max HP magic damage (max 100 vs monsters).
    public class KogMawBioArcaneBarrage : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            TriggersSpellCasts = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusRange = data.Effect1Amount[rank];
            float maxHpPercent = data.Effect2Amount[rank] / 100f;
            float duration = data.Effect3Amount[rank];

            AddBuff(owner, owner, new Buffs.KogMawBioArcaneBarrage(bonusRange, maxHpPercent, rank), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell1 — Bio-Arcane Barrage overridden basic attack missile.
    public class KogMawBioArcaneBarrageAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // An attack, not a spell: it goes through spell shields.
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            float baseDamage = GetBaseAttackDamage(owner);
            // The physical ratio adds bonus AD to the base; AP only counts in the max health damage.
            ApplyDamage(attacker, target, baseDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, attacker);
        }
    }

    // E — Void Ooze.
    // Launches KogMawVoidOozeMissile (1200 range) dealing 60/110/160/210/260 + 0.7 AP magic dmg and leaving a 4s trail slowing by 20/28/36/44/52%.
    public class KogMawVoidOoze : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            return spell.Data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        // Bots: the missile's own wind-up.
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Delay: 0.25f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = KogMawKit.ClampPoint(start, GetCastSpellTargetPos(spell), 1200f);
            FaceDirection(owner, targetPos);

            KogMawKit.EHit[owner.NetId] = new HashSet<uint>();
            KogMawKit.ELastNode[owner.NetId] = start;

            SpellEffectCreate(out _, out _, "KogMaw_Base_E_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            // ExtraSpell2 (slot 1) = KogMawVoidOozeMissile
            SpellCast(owner, default, targetPos, targetPos, 1, SpellSlotType.ExtraSlots, level, true, false, false, false, false, false, default);
        }
    }

    // ExtraSpell2 — Void Ooze piercing line missile + slow trail spawner.
    public class KogMawVoidOozeMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void OnMissileUpdate(SpellMissile missile)
        {
            Vector3 pos = missile.Position3D;
            if (!KogMawKit.ELastNode.TryGetValue(owner.NetId, out Vector3 lastPos) ||
                DistanceBetweenPoints(pos, lastPos) >= 120f)
            {
                KogMawKit.ELastNode[owner.NetId] = pos;
                var data = owner.Spells.E.Data;
                int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
                float slow = data.Effect2Amount[rank] / 100f;
                float duration = data.Effect3Amount[rank];

                AddBuff(owner, owner, new Buffs.KogMawVoidOozeZone(pos, slow), 20, 1, duration,
                    BuffAddType.STACKS_AND_OVERLAPS, BuffType.INTERNAL, 0, true, false, false);
            }
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (!KogMawKit.CanDamage(owner, target))
            {
                return;
            }
            if (!KogMawKit.EHit.TryGetValue(owner.NetId, out var hitSet))
            {
                hitSet = KogMawKit.EHit[owner.NetId] = new HashSet<uint>();
            }
            if (!hitSet.Add(target.NetId))
            {
                return;
            }

            var data = owner.Spells.E.Data;
            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            SpellEffectCreate(out _, out _, "KogMaw_Base_E_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    // R — Living Artillery.
    // Range 1200/1500/1800, 0.6s delay, 80/120/160 (+0.5 bonus AD + 0.3 AP) magic dmg, +100% bonus BASE dmg vs Champions (2x base).
    // Reveals non-stealthed enemies for 4s. Subsequent casts within 6s cost +40 mana up to 400 max.
    public class KogMawLivingArtillery : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float baseDmg = data.Effect1Amount[rank];
            float champMult = target == null || target is Champion ? 1f + data.Effect3Amount[rank] / 100f : 1f;
            float bonusAd = Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            float ap = GetFlatMagicDamageMod(owner);
            return baseDmg * champMult + bonusAd * 0.5f + ap * data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 0.6f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float baseDmg = data.Effect1Amount[rank];
            float castRange = data.Effect2Amount[rank];
            float champBonusMult = 1f + (data.Effect3Amount[rank] / 100f); // 2.0x base vs Champions
            float stackWindow = data.Effect4Amount[rank];
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 225f;

            float bonusAd = Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            float ap = GetFlatMagicDamageMod(owner);
            float scalingDmg = bonusAd * 0.5f + ap * data.Coefficient;

            Vector3 targetPos = KogMawKit.ClampPoint(GetUnitPosition(owner), GetCastSpellTargetPos(spell), castRange);

            // Stack mana cost debuff (up to 9 stacks = +360 extra mana -> 400 total).
            AddBuff(owner, owner, new Buffs.KogMawLivingArtilleryCost(), 9, 1, stackWindow,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_DEHANCER, 0, true, false, false);

            SpellEffectCreate(out var greenFx, out var redFx,
                "KogMaw_Base_R_cas_green.troy", "KogMaw_Base_R_cas_red.troy",
                GetTeamID_CS(owner), radius, 0, TeamId.TEAM_UNKNOWN, default, default, false,
                default, default, targetPos, default, default, targetPos, false, false, false, false, false);

            CreateTimer(0.6f, () =>
            {
                if (greenFx != null) SpellEffectRemove(greenFx);
                if (redFx != null) SpellEffectRemove(redFx);

                SpellEffectCreate(out _, out _, "KogMaw_Base_R_aoe_explosion.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, default, false, default, default, targetPos, default, default, targetPos, true, false, false, false, false);

                AddPosPerceptionBubble(owner.Team, radius + 100f, targetPos, 4f, null, false);

                foreach (AttackableUnit unit in GetUnitsInArea(owner, targetPos, radius, KogMawKit.Enemies, default, true))
                {
                    if (!KogMawKit.CanDamage(owner, unit))
                    {
                        continue;
                    }
                    BreakSpellShields(unit);
                    float dmg = (unit is Champion ? baseDmg * champBonusMult : baseDmg) + scalingDmg;
                    ApplyDamage(owner, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                    if (!unit.Stats.IsDead && !GetStealthed(unit))
                    {
                        AddBuff(owner, unit, new Buffs.KogMawLivingArtillerySight(), 1, 1, 4f,
                            BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                    }
                }
            }, false, false);
        }
    }
}

namespace Buffs
{
    // Permanent passive aura: Icathian Surprise trigger + Caustic Spittle passive Attack Speed.
    public class KogMawIcathianDisplay : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KogMawIcathianDisplay",
            BuffTextureName = "KogMaw_IcathianSurprise.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase ai)
            {
                return;
            }
            int qRank = GetSlotSpellLevel(ai, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (qRank >= 1)
            {
                float bonusAs = ai.Spells.Q.Data.Effect2Amount[Math.Clamp(qRank, 1, 5)] / 100f;
                IncPercentAttackSpeedMod(ai, bonusAs);
            }
        }

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(KogMawIcathianSurprise)) == 0)
            {
                becomeZombie = true;
            }
        }

        public override void OnZombie(ObjAIBase attacker)
        {
            if (owner is ObjAIBase ai)
            {
                AddBuff(ai, ai, new KogMawIcathianSurprise(), 1, 1, 4f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    // 4-second zombie state: untargetable, invulnerable, +40% MS, explodes for 100 + 25*lvl true damage on expiry.
    public class KogMawIcathianSurprise : BuffScript
    {
        private EffectEmitter? fx;
        private float startTime;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KogMawIcathianSurprise",
            BuffTextureName = "KogMaw_IcathianSurprise.dds",
            NonDispellable = true,
            // Given during the death itself, which strips every other buff.
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            startTime = GetTime();
            SetTargetable(owner, false);
            SetInvulnerable(owner, true);
            SetCanAttack(owner, false);
            SetCanCast(owner, false);

            SpellEffectCreate(out fx, out _, "KogMaw_Base_P_idle.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnUpdateStats()
        {
            // Ramps up to +40% MS over 4s.
            float progress = Math.Clamp((GetTime() - startTime) / 4f, 0f, 1f);
            IncPercentMovementSpeedMod(owner, 0.4f * progress);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
            if (owner is ObjAIBase ai)
            {
                Vector3 pos = GetUnitPosition(ai);
                float trueDamage = 100f + 25f * GetLevel(ai);
                SpellEffectCreate(out _, out _, "KogMaw_Base_P_aoe_explosion.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, default, false, default, default, pos, default, default, pos, true, false, false, false, false);

                foreach (AttackableUnit unit in GetUnitsInArea(ai, pos, 400f, Spells.KogMawKit.Enemies, default, true))
                {
                    if (Spells.KogMawKit.CanDamage(ai, unit))
                    {
                        ApplyDamage(ai, unit, trueDamage, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_RAW, 1, 0, 0, false, false, ai);
                    }
                }
            }

            SetTargetable(owner, true);
            SetInvulnerable(owner, false);
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            ForceDead(owner);
        }
    }

    public class KogMawQShred : BuffScript
    {
        private readonly float shredPercent;
        private EffectEmitter? fx;

        public KogMawQShred(float shredPercent = 0.12f)
        {
            this.shredPercent = shredPercent;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KogMawQShred",
            BuffTextureName = "KogMaw_CausticSpittle.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "KogMaw_Base_Q_shred.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }

        public override void OnUpdateStats()
        {
            IncPercentArmorMod(owner, -shredPercent);
            IncPercentSpellBlockMod(owner, -shredPercent);
        }
    }

    public class KogMawBioArcaneBarrage : BuffScript
    {
        private readonly float bonusRange;
        private readonly float maxHpPercent;
        private readonly int rank;
        private EffectEmitter? fx;

        public KogMawBioArcaneBarrage(float bonusRange = 130f, float maxHpPercent = 0.02f, int rank = 1)
        {
            this.bonusRange = bonusRange;
            this.maxHpPercent = maxHpPercent;
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KogMawBioArcaneBarrage",
            BuffTextureName = "KogMaw_BioArcaneBarrage.dds",
        };

        public override void OnActivate()
        {
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, rank, false);
            SpellEffectCreate(out fx, out _, "KogMaw_Base_W_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, false);
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }

        public override void OnUpdateStats()
        {
            IncFlatAttackRangeMod(owner, bonusRange);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            if (owner is not ObjAIBase ai || target.Stats.IsDead || Spells.KogMawKit.IsBuilding(target))
            {
                return;
            }
            float pct = maxHpPercent + GetFlatMagicDamageMod(ai) * 0.0001f; // +1% per 100 AP
            float bonusDmg = target.Stats.HealthPoints.Total * pct;
            if (target.Team == TeamId.TEAM_NEUTRAL)
            {
                bonusDmg = Math.Min(bonusDmg, 100f);
            }
            ApplyDamage(ai, target, bonusDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, ai);
        }
    }

    public class KogMawVoidOozeZone : BuffScript
    {
        private readonly Vector3 pos;
        private readonly float slow;
        private EffectEmitter? greenFx;
        private EffectEmitter? redFx;
        private float lastTick;

        public KogMawVoidOozeZone(Vector3 pos = default, float slow = 0.2f)
        {
            this.pos = pos;
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KogMawVoidOozeZone",
            BuffTextureName = "KogMaw_VoidOoze.dds",
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out greenFx, out redFx,
                "KogMaw_Base_E_zone_green.troy", "KogMaw_Base_E_zone_red.troy",
                GetTeamID_CS(owner), 140f, 0, TeamId.TEAM_UNKNOWN, default, default, false,
                default, default, pos, default, default, pos, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (greenFx != null) SpellEffectRemove(greenFx);
            if (redFx != null) SpellEffectRemove(redFx);
        }

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.25f, ref lastTick, true) || owner is not ObjAIBase ai)
            {
                return;
            }
            foreach (AttackableUnit unit in GetUnitsInArea(ai, pos, 140f, Spells.KogMawKit.Enemies, default, true))
            {
                if (!unit.Stats.IsDead && !Spells.KogMawKit.IsBuilding(unit))
                {
                    AddBuff(ai, unit, new KogMawVoidOozeSlow(slow), 1, 1, 0.5f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }
    }

    public class KogMawVoidOozeSlow : BuffScript
    {
        private readonly float slow;

        public KogMawVoidOozeSlow(float slow = 0.2f)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "KogMawVoidOozeSlow",
            BuffTextureName = "KogMaw_VoidOoze.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -slow);
        }
    }

    public class KogMawLivingArtilleryCost : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KogMawLivingArtilleryCost",
            BuffTextureName = "KogMaw_LivingArtillery.dds",
        };

        public override void OnActivate() => UpdateCost();

        public override void OnUpdateActions() => UpdateCost();

        public override void OnDeactivate(bool expired)
        {
            if (owner is ObjAIBase ai)
            {
                SetPARCostInc(ai, 3, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
            }
        }

        private void UpdateCost()
        {
            if (owner is ObjAIBase ai)
            {
                int stacks = Math.Clamp(GetBuffCountFromCaster(ai, ai, nameof(KogMawLivingArtilleryCost)), 1, 9);
                SetPARCostInc(ai, 3, SpellSlotType.SpellSlots, stacks * 40f, PrimaryAbilityResourceType.MANA);
            }
        }
    }

    public class KogMawLivingArtillerySight : BuffScript
    {
        private Region? vision;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KogMawLivingArtillerySight",
            BuffTextureName = "KogMaw_LivingArtillery.dds",
        };

        public override void OnActivate()
        {
            ObjAIBase caster = GetBuffCasterUnit();
            if (caster != null)
            {
                vision = AddUnitPerceptionBubble(caster.Team, 200f, owner, 4f, null, null, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (vision != null)
            {
                RemovePerceptionBubble(vision);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptKogMaw : CharScript
    {
        public override string? BotCombatStyle => "Marksman";
        public override int[]? BotOffenseOrder => [1, 0, 2, 3];
        public override int[]? BotSkillOrder => [1, 0, 2];
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.40f;

        private float lastTooltipUpdate;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.KogMawIcathianDisplay(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1f, ref lastTooltipUpdate, true))
            {
                float bonusAd = Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
                SetSpellToolTipVar(bonusAd * 0.5f, 1, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            }
        }
    }
}
