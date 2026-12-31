#nullable enable
// Patch 4.20 Gold Standard implementation for Janna.
// Numbers come from 4.20 spell data (HowlingGale, SowTheWind, EyeOfTheStorm, ReapTheWhirlwind).
// EffectNAmount is 1-based (index 0 is Level0).
using System;
using System.Collections.Generic;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class JannaKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public sealed class GaleData
        {
            public float Damage;
            public float KnockupDuration;
            public readonly HashSet<uint> HitTargets = new();
        }

        public static readonly Dictionary<uint, GaleData> ActiveGale = new();

        static JannaKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => ActiveGale.Remove(c.NetId);
        }

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;
    }

    // Q — Howling Gale (HowlingGale + HowlingGaleSpell).
    // Charges up to 3s. Base: 60/85/110/135/160 (+0.35 AP), +15/20/25/30/35 (+0.10 AP) per sec charged.
    // Knockup: 0.5s + 0.25s per sec charged (up to 1.25s). Range: 1100 * (1 + 0.20 * sec) (up to 1760).
    public class HowlingGale : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        // Bots: charge briefly, then let it go. Without charge it travels 1100.
        public override float BotRange => 1000f;
        public override bool? BotWantsCast(AttackableUnit target) => HasBuff(owner, nameof(Buffs.HowlingGale)) ? true : null;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.HowlingGale)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.HowlingGale), owner, 0);
                return;
            }

            SetSlotSpellCooldownTime(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0f);
            PlayAnimation("Spell1", 0f, owner, false, false, false);

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            FaceDirection(owner, targetPos);

            Vector3 dir = targetPos - start;
            dir.Y = 0f;
            if (dir.LengthSquared() < 1f)
            {
                dir = Vector3.UnitX;
            }
            else
            {
                dir = Vector3.Normalize(dir);
            }

            AddBuff(owner, owner, new Buffs.HowlingGale(start, dir, Math.Clamp(level, 1, 5)), 1, 1, 3f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class HowlingGaleSpell : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (JannaKit.IsBuilding(target))
            {
                return;
            }

            if (!JannaKit.ActiveGale.TryGetValue(owner.NetId, out var gale))
            {
                var data = owner.Spells.Q.Data;
                int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
                gale = new JannaKit.GaleData
                {
                    Damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient,
                    KnockupDuration = 0.5f,
                };
            }

            if (!gale.HitTargets.Add(target.NetId))
            {
                return;
            }

            BreakSpellShields(target);
            ApplyDamage(owner, target, gale.Damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            AddBuff(owner, target, new Buffs.JannaKnockup(), 1, 1, gale.KnockupDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
        }
    }

    // W — Zephyr (SowTheWind).
    // Passive (off CD): ghosting + 4/6/8/10/12% (+0.02% per AP) MS.
    // Active: 60/115/170/225/280 (+0.50 AP) magic damage + 24/28/32/36/40% (+0.06% per AP, cap 80%) slow for 3s.
    public class SowTheWind : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect2Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            SpellBuffRemove(owner, nameof(Buffs.SowTheWind), owner, 0);

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float dmg = data.Effect2Amount[rank] + ap * data.Coefficient;
            float slowPct = Math.Min(0.80f, data.Effect3Amount[rank] / 100f + ap * 0.0006f);
            float slowDur = data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : 3f;

            SpellEffectCreate(out _, out _, "SowTheWind_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            ApplyDamage(owner, target, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            AddBuff(owner, target, new Buffs.SowTheWindSlow(-slowPct), 1, 1, slowDur,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
        }
    }

    // E — Eye of the Storm (EyeOfTheStorm).
    // Shields an allied Champion or Turret for 5s: 80/120/160/200/240 (+0.70 AP) shield + 14/23/32/41/50 (+0.10 AP) AD.
    public class EyeOfTheStorm : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float shield = data.Effect1Amount[rank] + ap * data.Coefficient;
            float bonusAd = data.Effect2Amount[rank] + ap * data.Coefficient2;
            float duration = data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 5f;

            ApplyAssistMarker(owner, target, 10f);
            AddBuff(owner, target, new Buffs.EyeOfTheStorm(shield, bonusAd), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // R — Monsoon (ReapTheWhirlwind).
    // Instant knockback to enemies within 725 range + 3s channel healing allies for 100/150/200 (+0.60 AP) HP/s.
    public class ReapTheWhirlwind : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Peel;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            ChannelDuration = 3.0f,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void ChannelingStart()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float healPerSec = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float healPerHalfSec = healPerSec * 0.5f;

            AddBuff(owner, owner, new Buffs.ReapTheWhirlwind(healPerHalfSec), 1, 1, 3.25f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public override void ChannelingSuccessStop()
        {
            SpellBuffRemove(owner, nameof(Buffs.ReapTheWhirlwind), owner, 0);
        }

        public override void ChannelingCancelStop()
        {
            SpellBuffRemove(owner, nameof(Buffs.ReapTheWhirlwind), owner, 0);
        }
    }
}

namespace Buffs
{
    // Passive — Tailwind (Patch 4.17+: +5% Movement Speed to nearby allied Champions within 1000 range).
    public class TailwindSelf : BuffScript
    {
        private float auraTimer;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TailwindSelf",
            BuffTextureName = "Janna_Tailwind.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions()
        {
            if (IsDead(owner) || owner is not ObjAIBase ai)
            {
                return;
            }
            if (ExecutePeriodically(0.5f, ref auraTimer, true))
            {
                foreach (AttackableUnit ally in GetUnitsInArea(ai, owner.Position3D, 1000f,
                    SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
                {
                    AddBuff(ai, ally, new Tailwind(), 1, 1, 1f,
                        BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
                }
            }
        }
    }

    public class Tailwind : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Tailwind",
            BuffTextureName = "Janna_Tailwind.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, 0.05f);
        }
    }

    public class HowlingGale : BuffScript
    {
        private readonly Vector3 castPos;
        private readonly Vector3 direction;
        private readonly int rank;
        private EffectEmitter? chargeFx;
        private float startTime;

        public HowlingGale(Vector3 castPos = default, Vector3 direction = default, int rank = 1)
        {
            this.castPos = castPos;
            this.direction = direction;
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Howling Gale",
            BuffTextureName = "Janna_HowlingGale.dds",
            SpellToggleSlot = 1,
        };

        public override void OnActivate()
        {
            startTime = GetGameTime();
            SetTargetingType(0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, TargetingType.Self, owner);
            SpellEffectCreate(out chargeFx, out _, "HowlingGale_cas.troy", default, TeamId.TEAM_NEUTRAL, 900, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, default, default, castPos, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetTargetingType(0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, TargetingType.Location, owner);
            if (chargeFx != null)
            {
                SpellEffectRemove(chargeFx);
            }

            if (owner is not ObjAIBase ai)
            {
                return;
            }

            float chargeSeconds = Math.Clamp(GetGameTime() - startTime, 0f, 3f);
            var data = ai.Spells.Q.Data;
            int r = Math.Clamp(rank, 1, 5);
            float ap = GetFlatMagicDamageMod(ai);

            float baseDmg = data.Effect1Amount[r] + ap * data.Coefficient;
            float bonusPerSec = data.Effect2Amount[r] + ap * data.Coefficient2;
            float totalDmg = baseDmg + bonusPerSec * chargeSeconds;

            float baseKnockup = data.Effect4Amount[r] > 0f ? data.Effect4Amount[r] : 0.5f;
            float extraKnockup = data.Effect5Amount[r] > 0f ? data.Effect5Amount[r] : 0.25f;
            float knockupDur = baseKnockup + extraKnockup * chargeSeconds;

            float rangeBonusPerSec = (data.Effect3Amount[r] > 0f ? data.Effect3Amount[r] : 20f) / 100f;
            float travelDist = 1100f * (1f + rangeBonusPerSec * chargeSeconds);

            Spells.JannaKit.ActiveGale[ai.NetId] = new Spells.JannaKit.GaleData
            {
                Damage = totalDmg,
                KnockupDuration = knockupDur,
            };

            Vector3 endPos = castPos + direction * travelDist;
            endPos.Y = castPos.Y;

            // ExtraSpell1 (slot 0) = HowlingGaleSpell
            SpellCast(ai, default, endPos, endPos, 0, SpellSlotType.ExtraSlots, r, true, true, false, false, false, true, castPos);

            float baseCd = data.Cooldown[r];
            float cd = baseCd * (1f + GetPercentCooldownMod(ai));
            SetSlotSpellCooldownTime(ai, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, cd);
        }
    }

    public class JannaKnockup : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HowlingGaleKnockup",
            BuffTextureName = "Janna_HowlingGale.dds",
        };

        public override void OnActivate()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
            // A move to its own position ends at once and shows no lift: hop 10 units over the whole knock-up.
            Vector3 pos = GetRandomPointInAreaUnit(owner, 10, 10);
            Move(owner, pos, 10f / Buff.Duration, 45f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, 100f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            SetCanMove(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
        }
    }

    // W Passive aura while Zephyr is off cooldown.
    public class SowTheWind : BuffScript
    {
        private EffectEmitter? fx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SowTheWind",
            BuffTextureName = "Janna_Zephyr.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            SetGhosted(owner, true);
            SpellEffectCreate(out fx, out _, "SowTheWind_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetGhosted(owner, false);
            if (fx != null) SpellEffectRemove(fx);
        }

        public override void OnUpdateStats()
        {
            SetGhosted(owner, true);
            if (owner is ObjAIBase ai && ai.Spells.W.Level > 0)
            {
                int r = Math.Clamp(ai.Spells.W.Level, 1, 5);
                float baseMs = ai.Spells.W.Data.Effect1Amount[r] / 100f;
                float apMs = GetFlatMagicDamageMod(ai) * 0.0002f;
                IncPercentMovementSpeedMod(owner, baseMs + apMs);
            }
        }
    }

    public class SowTheWindSlow : BuffScript
    {
        private readonly float slowPct;

        public SowTheWindSlow(float slowPct = -0.24f)
        {
            this.slowPct = slowPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SowTheWindSlow",
            BuffTextureName = "Janna_Zephyr.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slowPct);
        }
    }

    public class EyeOfTheStorm : BuffScript
    {
        private float shieldHealth;
        private readonly float bonusAd;
        private EffectEmitter? shieldFx;

        public EyeOfTheStorm(float shieldHealth = 80f, float bonusAd = 14f)
        {
            this.shieldHealth = shieldHealth;
            this.bonusAd = bonusAd;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EyeOfTheStorm",
            BuffTextureName = "Janna_EyeOfTheStorm.dds",
            OnPreDamagePriority = 3,
            DoOnPreDamageInExpirationOrder = true,
        };

        public override void OnActivate()
        {
            IncreaseShield(owner, shieldHealth, true, true);
            bool tower = owner is BaseTurret;
            string fxName = tower ? "EyeoftheStorm_Tower_buf.troy" : "EyeoftheStorm_buf.troy";
            // Without a bone the shield is drawn at floor level; turrets keep their own placement.
            string bone = tower ? "" : "C_BUFFBONE_GLB_CENTER_LOC";
            SpellEffectCreate(out shieldFx, out _, fxName, default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, bone, default, owner, bone, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (shieldFx != null) SpellEffectRemove(shieldFx);
            if (shieldHealth > 0f)
            {
                RemoveShield(owner, shieldHealth, true, true);
            }
            else
            {
                SpellEffectCreate(out _, out _, "EyeoftheStorm_Break.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                    default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            }
        }

        public override void OnUpdateStats()
        {
            if (shieldHealth > 0f)
            {
                IncFlatPhysicalDamageMod(owner, bonusAd);
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType == DamageType.DAMAGE_TYPE_TRUE || shieldHealth <= 0f || damageAmount <= 0f)
            {
                return;
            }

            float absorbed = Math.Min(shieldHealth, damageAmount);
            shieldHealth -= absorbed;
            damageAmount -= absorbed;
            ReduceShield(owner, absorbed, true, true);

            if (shieldHealth <= 0f)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class ReapTheWhirlwind : BuffScript
    {
        private readonly float healPerTick;
        private EffectEmitter? greenFx;
        private EffectEmitter? redFx;
        private float healTimer;

        public ReapTheWhirlwind(float healPerTick = 50f)
        {
            this.healPerTick = healPerTick;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Reap The Whirlwind",
            BuffTextureName = "Janna_ReapTheWhirlwind.dds",
        };

        public override void OnActivate()
        {
            TeamId teamID = GetTeamID_CS(owner);
            SpellEffectCreate(out greenFx, out redFx, "ReapTheWhirlwind_green_cas.troy", "ReapTheWhirlwind_red_cas.troy",
                teamID, 0, 0, TeamId.TEAM_UNKNOWN, default, default, false, owner, default, default, owner, default, default, false, false, false, false, false);

            if (owner is not ObjAIBase ai)
            {
                return;
            }

            Vector3 center = GetUnitPosition(ai);
            foreach (AttackableUnit unit in GetUnitsInArea(ai, center, 725f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                if (Spells.JannaKit.IsBuilding(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                Vector3 dir = GetUnitPosition(unit) - center;
                dir.Y = 0f;
                if (dir.LengthSquared() < 1f)
                {
                    dir = Vector3.UnitX;
                }
                else
                {
                    dir = Vector3.Normalize(dir);
                }
                Vector3 knockPos = center + dir * 875f;
                knockPos.Y = center.Y;
                AddBuff(ai, unit, new JannaMonsoonKnockback(knockPos), 1, 1, 0.75f,
                    BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
            }

            HealAllies(ai);
        }

        public override void OnDeactivate(bool expired)
        {
            if (greenFx != null) SpellEffectRemove(greenFx);
            if (redFx != null) SpellEffectRemove(redFx);
        }

        public override void OnUpdateActions()
        {
            if (owner is ObjAIBase ai && ExecutePeriodically(0.5f, ref healTimer, false))
            {
                HealAllies(ai);
            }
        }

        private void HealAllies(ObjAIBase janna)
        {
            foreach (AttackableUnit ally in GetUnitsInArea(janna, owner.Position3D, 725f,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes, default, true))
            {
                if (GetHealthPercent(ally, PrimaryAbilityResourceType.MANA) < 1f)
                {
                    ApplyAssistMarker(janna, ally, 10f);
                    IncHealth(ally, healPerTick, janna);
                }
            }
        }
    }

    public class JannaMonsoonKnockback : BuffScript
    {
        private readonly Vector3 targetPos;

        public JannaMonsoonKnockback(Vector3 targetPos = default)
        {
            this.targetPos = targetPos;
        }

        public override void OnActivate()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
            Move(owner, targetPos, 1200f, 10f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, 875f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            SetCanMove(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
        }
    }
}

namespace CharScripts
{
    public class CharScriptJanna : CharScript
    {
        public override string? BotCombatStyle => "Enchanter";
        public override int[]? BotOffenseOrder => [1, 0];    // W -> Q; E (shield) and R (Monsoon) reserved for allies/peel
        public override int[]? BotSkillOrder => [2, 1, 0];   // Max E -> W -> Q
        public override float BotManaReserve => 0.30f;
        public override int BotSpikeLevel => 3;
        public override float BotEscapeHealth => 0.43f;

        private float checkTimer;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.TailwindSelf(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(0.25f, ref checkTimer, true))
            {
                int wLevel = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (wLevel > 0)
                {
                    float wCd = GetSlotSpellCooldownTime(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                    bool hasPassive = GetBuffCountFromCaster(owner, owner, nameof(Buffs.SowTheWind)) > 0;
                    if (wCd <= 0f && !hasPassive)
                    {
                        AddBuff(owner, owner, new Buffs.SowTheWind(), 1, 1, 25000f,
                            BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
                    }
                    else if (wCd > 0f && hasPassive)
                    {
                        SpellBuffRemove(owner, nameof(Buffs.SowTheWind), owner, 0);
                    }
                }
            }
        }
    }
}
