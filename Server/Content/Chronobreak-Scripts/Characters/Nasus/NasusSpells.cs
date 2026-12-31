#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Patch 4.20 Nasus — Soul Eater, Siphoning Strike, Wither, Spirit Fire, Fury of the Sands.
    public class NasusPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Siphoning Strike
    public class NasusQ : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target) =>
            Buffs.NasusQ.Bonus(owner, Math.Clamp(level, 1, 5));
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        // Bots: never as a defensive button, and not again while it is loaded (the cooldown only starts on the hit).
        public override bool? BotWantsCast(AttackableUnit target) => 
            target == owner || HasBuff(owner, nameof(Buffs.NasusQ)) ? false : null;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            CancelAutoAttack(owner, true);
            AddBuff(owner, owner, new Buffs.NasusQ(rank), 1, 1, 10f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SetSlotSpellCooldownTimeVer2(0f, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
        }
    }

    // ExtraSpell1 — Siphoning Strike attack slot (handled cleanly by Buffs.NasusQ.OnHitUnit)
    public class NasusQAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };
    }

    // W — Wither
    public class NasusW : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || IsDead(target)) return;
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float initialSlow = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 35f) / 100f;
            float maxSlow = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (35f + 12f * rank)) / 100f;
            float duration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 5f;

            BreakSpellShields(target);
            AddBuff(owner, target, new Buffs.NasusW(initialSlow, maxSlow, duration), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            ApplyAssistMarker(owner, target, 10f);
        }
    }

    // E — Spirit Fire
    public class NasusE : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float initialDmg = (data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : (15f + 40f * rank))
                + ap * (data.Coefficient2 > 0 ? data.Coefficient2 : 0.6f);
            float dotDmg = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (3f + 8f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.12f);
            return initialDmg + dotDmg * 2f;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        private const float MaxRange = 650f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 380f;
            float duration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 5f;
            float ap = GetFlatMagicDamageMod(owner);
            float initialDmg = (data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : (15f + 40f * rank))
                + ap * (data.Coefficient2 > 0 ? data.Coefficient2 : 0.6f);
            float dotDmg = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (3f + 8f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.12f);
            float armorShred = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (15f + 5f * rank);

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            if (delta.Length() > MaxRange)
            {
                targetPos = start + Vector3.Normalize(delta) * MaxRange;
            }
            targetPos.Y = start.Y;

            SpellEffectCreate(out _, out _, "Nasus_Base_E_SpiritFire.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, targetPos, default, default, targetPos,
                true, false, false, false, false);

            var burned = new HashSet<AttackableUnit>();
            foreach (var unit in GetUnitsInArea(owner, targetPos, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit)) continue;
                burned.Add(unit);
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, initialDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
                AddBuff(owner, unit, new Buffs.NasusEArmorShred(armorShred), 1, 1, 1.1f,
                    BuffAddType.RENEW_EXISTING, BuffType.SHRED, 0, true, false, false);
            }

            AddBuff(owner, owner, new Buffs.NasusEZone(targetPos, radius, dotDmg, armorShred, burned), 1, 1, duration,
                BuffAddType.STACKS_AND_OVERLAPS, BuffType.INTERNAL, 0, true, false, true);
        }
    }

    // R — Fury of the Sands
    public class NasusR : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float bonusHp = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (150f + 150f * rank);
            float bonusRange = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 50f;
            float pctPerSec = ((data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (2f + rank))
                + GetFlatMagicDamageMod(owner) * 0.01f) / 100f;
            float maxPerSec = data.Effect5Amount[rank] > 0 ? data.Effect5Amount[rank] : 240f;

            SpellEffectCreate(out _, out _, "Nasus_Base_R_Transform.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            AddBuff(owner, owner, new Buffs.NasusR(bonusHp, bonusRange, pctPerSec, maxPerSec), 1, 1, 15f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    /// <summary>
    /// The icon with the damage Siphoning Strike has gained. The client never loads its own "NasusQStacks" and
    /// draws nothing for it, so this goes out as "NasusQ". The client ignores case; the server does not, which
    /// keeps it apart from the active Q.
    /// </summary>
    public class NasusQStacks : BuffScript, IBuffScript
    {
        private const string ClientName = "nasusq";

        string IBuffScript.Name => ClientName;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NasusQStacks",
            BuffTextureName = "Nasus_Q.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public static void Show(ObjAIBase unit, float total)
        {
            if (!HasBuff(unit, ClientName))
            {
                Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS.AddBuff(unit, unit, new NasusQStacks(), 1, 1, 25000f, BuffAddType.RENEW_EXISTING, BuffType.COUNTER, 0, true, false, false);
            }
            if (unit.GetBuffWithName(ClientName) is { } icon)
            {
                icon.SetToolTipVar(0, total);
                ApiHandlers.PacketNotifier.NotifyBuffCounter(icon, (int)total);
            }
        }
    }

    public class NasusPassive : BuffScript
    {
        private static readonly Dictionary<uint, int> QStacks = new();

        static NasusPassive()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                QStacks.Remove(c.NetId);
                Strikes.Remove(c.NetId);
            };
        }

        public static int GetStacks(uint netId) => QStacks.TryGetValue(netId, out int s) ? s : 0;

        public static int AddStacks(ObjAIBase nasus, int delta)
        {
            int next = GetStacks(nasus.NetId) + delta;
            QStacks[nasus.NetId] = next;
            SetSpellToolTipVar(next, 1, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nasus);
            NasusQStacks.Show(nasus, next);
            return next;
        }

        // The unit the current Siphoning Strike attack is landing on: stacks come only if that attack kills it.
        private static readonly Dictionary<uint, (AttackableUnit Target, int Stacks)> Strikes = new();

        public static void Expect(uint netId, AttackableUnit target, int stacks) => Strikes[netId] = (target, stacks);

        public static void Reset(uint netId)
        {
            QStacks[netId] = 0;
            Strikes.Remove(netId);
        }

        // Raised after armor, shields and health are applied.
        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || owner is not ObjAIBase nasus
                || !Strikes.Remove(nasus.NetId, out var strike))
            {
                return;
            }
            if (strike.Target == target && target.Stats.CurrentHealth <= 0)
            {
                AddStacks(nasus, strike.Stacks);
            }
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NasusPassive",
            BuffTextureName = "Nasus_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnUpdateStats()
        {
            int lvl = GetLevel(owner);
            float lifesteal = lvl >= 13 ? 0.20f : (lvl >= 7 ? 0.15f : 0.10f);
            IncPercentLifeStealMod(owner, lifesteal);
        }

        // A bot doesn't press Q before a last hit. When one would kill, use it here: same mana, damage, stacks and cooldown.
        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (owner is not ObjAIBase { IsBot: true } nasus || target is not Minion || target.Team == nasus.Team
                || damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss
                || HasBuff(nasus, nameof(NasusQ))
                || nasus.Status.HasFlag(StatusFlags.Silenced) || !nasus.Status.HasFlag(StatusFlags.CanCast))
            {
                return;
            }
            var q = nasus.Spells.Q;
            if (q.Level < 1 || q.State != SpellState.READY || q.CurrentCooldown > 0 || nasus.Stats.CurrentMana < q.ManaCost
                || damageAmount + NasusQ.Bonus(nasus, q.Level) < target.Stats.CurrentHealth)
            {
                return;
            }
            IncPAR(nasus, -q.ManaCost, PrimaryAbilityResourceType.MANA);
            // Counts as a cast for Sheen and the like.
            ApiEventManager.OnSpellCast.Publish(q);
            NasusQ.Strike(nasus, target, q.Level, ref damageAmount);
            NasusQ.StartCooldown(nasus, q.Level);
        }
    }

    public class NasusQ : BuffScript
    {
        private readonly int rank;
        private EffectEmitter? glow;
        private bool consumed;

        public NasusQ(int rank = 1)
        {
            this.rank = Math.Clamp(rank, 1, 5);
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NasusQ",
            BuffTextureName = "Nasus_Q.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatAttackRangeMod(owner, 25f);
        }

        public override void OnActivate()
        {
            SpellEffectCreate(out glow, out _, "Nasus_Base_Q_Buf.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, "weapon", default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            glow?.SetToRemove();
            if (owner is ObjAIBase nasus)
            {
                StartCooldown(nasus, rank);
            }
        }

        internal static void StartCooldown(ObjAIBase nasus, int rank)
        {
            float cd = nasus.Spells.Q.Data.Cooldown[rank];
            if (cd <= 0) cd = 9f - rank;
            float cdr = GetPercentCooldownMod(nasus);
            SetSlotSpellCooldownTimeVer2(cd * (1f + cdr), 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nasus, false);
        }

        internal static float Bonus(ObjAIBase nasus, int rank)
        {
            var data = nasus.Spells.Q.Data;
            float baseBonus = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (10f + 20f * rank);
            return baseBonus + NasusPassive.GetStacks(nasus.NetId);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (consumed || damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target == null || owner is not ObjAIBase nasus)
            {
                return;
            }
            if (hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss)
            {
                return;
            }

            consumed = true;
            Strike(nasus, target, rank, ref damageAmount);
            SpellBuffRemoveCurrent(owner);
        }

        internal static void Strike(ObjAIBase nasus, AttackableUnit target, int rank, ref float damageAmount)
        {
            var data = nasus.Spells.Q.Data;
            float bonus = Bonus(nasus, rank);

            damageAmount += bonus;
            if (!IsStructure(target))
            {
                int perKill = data.Effect2Amount[rank] > 0 ? (int)data.Effect2Amount[rank] : 3;
                NasusPassive.Expect(nasus.NetId, target, IsLargeUnit(target) ? perKill * 2 : perKill);
            }

            Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(out _, out _, "Nasus_Base_Q_Tar.troy", default, GetTeamID_CS(nasus), 10, 0,
                TeamId.TEAM_UNKNOWN, default, nasus, false, target, default, default, target, default, default,
                true, false, false, false, false);
        }

        // Champions, large monsters and siege/super minions give double stacks.
        private static bool IsLargeUnit(AttackableUnit unit)
        {
            return unit switch
            {
                Champion => true,
                NeutralMinion monster => !monster.Model.Contains("Mini", StringComparison.OrdinalIgnoreCase),
                LaneMinion minion => minion.Model.Contains("Siege", StringComparison.OrdinalIgnoreCase)
                    || minion.Model.Contains("Super", StringComparison.OrdinalIgnoreCase)
                    || minion.Model.Contains("Mech", StringComparison.OrdinalIgnoreCase),
                _ => false,
            };
        }
    }

    public class NasusW : BuffScript
    {
        private readonly float initialSlow;
        private readonly float maxSlow;
        private readonly float duration;
        private float startTime;
        private EffectEmitter? fx;

        public NasusW(float initialSlow = 0.35f, float maxSlow = 0.47f, float duration = 5f)
        {
            this.initialSlow = initialSlow;
            this.maxSlow = maxSlow;
            this.duration = duration > 0 ? duration : 5f;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NasusW",
            BuffTextureName = "Nasus_W.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnActivate()
        {
            startTime = GetGameTime();
            SpellEffectCreate(out fx, out _, "Nasus_Base_W_tar.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
        }

        public override void OnUpdateStats()
        {
            float elapsed = Math.Clamp(GetGameTime() - startTime, 0f, duration);
            float t = elapsed / duration;
            float slow = initialSlow + (maxSlow - initialSlow) * t;
            IncPercentMultiplicativeMovementSpeedMod(owner, -slow);
            IncPercentAttackSpeedMod(owner, -slow * 0.5f);
        }
    }

    public class NasusEZone : BuffScript
    {
        private readonly Vector3 center;
        private readonly float radius;
        private readonly float dotDamage;
        private readonly float armorShred;
        // Units this cast has already burned: a spell shield stops one hit of it, not every tick.
        private readonly HashSet<AttackableUnit> burned;
        private float nextTick;
        private EffectEmitter? greenRing;
        private EffectEmitter? redRing;

        public NasusEZone(Vector3 center = default, float radius = 380f, float dotDamage = 11f, float armorShred = 20f,
            HashSet<AttackableUnit>? burned = null)
        {
            this.burned = burned ?? new();
            this.center = center;
            this.radius = radius;
            this.dotDamage = dotDamage;
            this.armorShred = armorShred;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NasusEZone",
        };

        public override void OnActivate()
        {
            nextTick = GetGameTime() + 1f;
            SpellEffectCreate(out greenRing, out redRing, "Nasus_E_Green_Ring.troy", "Nasus_E_Red_Ring.troy",
                GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, center,
                default, default, center, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            greenRing?.SetToRemove();
            redRing?.SetToRemove();
            // The last tick falls due on the frame the zone ends.
            if (expired && owner is ObjAIBase nasus && GetGameTime() >= nextTick - 0.05f)
            {
                Burn(nasus);
            }
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase nasus) return;
            foreach (var unit in GetUnitsInArea(nasus, center, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit)) continue;
                AddBuff(nasus, unit, new NasusEArmorShred(armorShred), 1, 1, 0.5f,
                    BuffAddType.RENEW_EXISTING, BuffType.SHRED, 0, true, false, false);
            }

            float now = GetGameTime();
            if (now < nextTick) return;
            nextTick += 1f;
            Burn(nasus);
        }

        private void Burn(ObjAIBase nasus)
        {
            foreach (var unit in GetUnitsInArea(nasus, center, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit)) continue;
                if (burned.Add(unit)) BreakSpellShields(unit);
                ApplyDamage(nasus, unit, dotDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, nasus);
            }
        }
    }

    public class NasusEArmorShred : BuffScript
    {
        private readonly float armorShred;

        public NasusEArmorShred(float armorShred = 20f)
        {
            this.armorShred = armorShred;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NasusEArmorShred",
            BuffTextureName = "Nasus_E.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, -armorShred);
        }
    }

    public class NasusR : BuffScript
    {
        private readonly float bonusHp;
        private readonly float bonusRange;
        private readonly float pctPerSec;
        private readonly float maxPerSec;
        private float bonusAd;
        private float nextTick;
        private EffectEmitter? auraFx;

        public NasusR(float bonusHp = 300f, float bonusRange = 50f, float pctPerSec = 0.03f, float maxPerSec = 240f)
        {
            this.bonusHp = bonusHp;
            this.bonusRange = bonusRange;
            this.pctPerSec = pctPerSec;
            this.maxPerSec = maxPerSec;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NasusR",
            BuffTextureName = "Nasus_R.dds",
        };

        public override void OnActivate()
        {
            IncHealth(owner, bonusHp, owner);
            nextTick = GetGameTime() + 1f;
            SpellEffectCreate(out auraFx, out _, "Nasus_Base_R_Aura.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            auraFx?.SetToRemove();
            if (expired && owner is ObjAIBase nasus && !IsDead(nasus) && GetGameTime() >= nextTick - 0.05f)
            {
                Burn(nasus);
            }
        }

        public override void OnUpdateStats()
        {
            IncFlatHPPoolMod(owner, bonusHp);
            IncFlatAttackRangeMod(owner, bonusRange);
            if (bonusAd > 0f)
            {
                IncFlatPhysicalDamageMod(owner, bonusAd);
            }
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase nasus || IsDead(nasus)) return;
            float now = GetGameTime();
            if (now < nextTick) return;
            nextTick += 1f;
            Burn(nasus);
        }

        private void Burn(ObjAIBase nasus)
        {
            float totalDealt = 0f;
            foreach (var unit in GetUnitsInArea(nasus, GetUnitPosition(nasus), 350f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit)) continue;
                float dmg = Math.Min(maxPerSec, GetMaxHealth(unit) * pctPerSec);
                float before = unit.Stats.CurrentHealth;
                ApplyDamage(nasus, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, nasus);
                // The bonus AD comes from the health actually taken, not from the damage before resistances.
                totalDealt += before - Math.Max(0f, unit.Stats.CurrentHealth);
            }
            bonusAd = Math.Min(300f, bonusAd + totalDealt * 0.06375f);
        }
    }
}

namespace CharScripts
{
    public class CharScriptNasus : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [1, 2, 0, 3]; // W -> E -> Q -> R
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        public override void OnActivate()
        {
            Buffs.NasusPassive.Reset(owner.NetId);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.NasusPassive(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1,
                true, false, false, false, false, false);
        }
    }
}
