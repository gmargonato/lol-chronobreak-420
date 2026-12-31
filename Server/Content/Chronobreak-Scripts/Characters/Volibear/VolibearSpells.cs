#nullable enable
// Patch 4.20 Gold Standard implementation for Volibear.
// Numbers come from 4.20 spell data (VolibearQ, VolibearW, VolibearE, VolibearR)
// and fontconfig_en_US.txt.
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
    internal static class VolibearKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public const SpellDataFlags EnemyChampions =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

        // Structures and wards take neither the fling nor the on-hit procs.
        public static bool IsStructureOrWard(AttackableUnit target) =>
            ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target);
    }

    // Passive slot — Chosen of the Storm logic lives in CharScriptVolibear and Buffs.VolibearPassiveHeal.
    public class VolibearPassiveBuff : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Rolling Thunder.
    // 4s MS boost (+15%, increased to 30/35/40/45/50% toward enemy champions);
    // next AA deals 30/60/90/120/150 bonus physical dmg and flings target behind Volibear.
    public class VolibearQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            return Vector2.Distance(owner.Position, c.Position) <= 750f;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusDamage = data.Effect1Amount[rank];
            float chaseMs = data.Effect2Amount[rank] / 100f;
            float duration = data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 4.0f;
            float baseMs = (data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : 15f) / 100f;

            SpellEffectCreate(out _, out _, "Volibear_Q_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            CancelAutoAttack(owner, true);
            AddBuff(owner, owner, new Buffs.VolibearQ(bonusDamage, baseMs, chaseMs), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }

    // ExtraSpell1 — VolibearQAttack.
    public class VolibearQAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            float baseAd = GetTotalAttackDamage(owner);
            ApplyDamage(owner, target, baseAd, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, owner);
        }
    }

    // W — Frenzy.
    // Passive (in CharScriptVolibear): 3-stack AS (+8/11/14/17/20% per stack) on AA.
    // Active (at 3 stacks): bites for 80/125/170/215/260 (+15% bonus HP) physical dmg, +1% per 1% target missing HP.
    public class VolibearW : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDamage = data.Effect3Amount[rank];
            float bonusHpPct = (data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : 15f) / 100f;
            float bonusHealth = GetFlatHPPoolMod(owner);
            float missingHpPct = target?.Stats != null && target.Stats.HealthPoints.Total > 0f
                ? 1f - Math.Clamp(target.Stats.CurrentHealth / target.Stats.HealthPoints.Total, 0f, 1f)
                : 0f;
            return (baseDamage + bonusHealth * bonusHpPct) * (1f + missingHpPct);
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.VolibearWStats)) < 3) return false;
            if (target is Champion c)
            {
                float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
                float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
                return targetHp <= 0.55f || myHp <= 0.35f;
            }
            return target is NeutralMinion ? GetHealthPercent(target) <= 0.55f : false;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override bool CanCast() =>
            GetBuffCountFromCaster(owner, owner, nameof(Buffs.VolibearWStats)) >= 3;

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || ApiFunctionManager.IsStructure(target))
            {
                return;
            }

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDamage = data.Effect3Amount[rank];
            float bonusHpPct = (data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : 15f) / 100f;

            float bonusHealth = GetFlatHPPoolMod(owner);

            float missingHpPct = 1f - Math.Clamp(GetHealthPercent(target), 0f, 1f);
            float totalDamage = (baseDamage + bonusHealth * bonusHpPct) * (1f + missingHpPct);

            BreakSpellShields(target);
            ApplyDamage(owner, target, totalDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);

            SpellEffectCreate(out _, out _, "VolibearW_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    // E — Majestic Roar.
    // AoE 60/105/150/195/240 (+0.6 AP) magic dmg + 30/35/40/45/50% slow for 3s + fears non-champions for 3s.
    public class VolibearE : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            return data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float slowPct = data.Effect1Amount[rank] / 100f;
            float damage = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float duration = data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 3.0f;

            SpellEffectCreate(out _, out _, "Volibear_E_cas.troy", default, GetTeamID_CS(owner), 425, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 425f, VolibearKit.Enemies, default, true))
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(owner, unit))
                {
                    continue;
                }

                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                AddBuff(owner, unit, new Buffs.VolibearE(slowPct), 1, 1, duration,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);

                if (unit is not Champion)
                {
                    ApplyFear(owner, unit, duration);
                }

                SpellEffectCreate(out _, out _, "volibear_E_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }
        }
    }

    // R — Thunder Claws.
    // 12s basic attacks deal 75/115/155 (+0.3 AP) bonus magic dmg and chain to up to 4 nearby enemies.
    public class VolibearR : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float duration = data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 12.0f;
            int maxTargets = (int)(data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : 4);

            SpellEffectCreate(out _, out _, "Volibear_R_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            AddBuff(owner, owner, new Buffs.VolibearR(damage, maxTargets), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class VolibearPassiveHeal : BuffScript
    {
        private float lastTickTime;
        private EffectEmitter? fx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VolibearPassiveHeal",
            BuffTextureName = "VolibearPassive.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "volibear_passive_heal.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }

        public override void OnUpdateActions()
        {
            // 30% max HP over 6s = 2.5% max HP every 0.5s (12 ticks).
            if (ExecutePeriodically(0.5f, ref lastTickTime, true) && !owner.Stats.IsDead)
            {
                float tickHeal = GetMaxHealth(owner) * 0.025f;
                IncHealth(owner, tickHeal, owner);
            }
        }
    }

    public class VolibearPassiveCD : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VolibearPassiveCD",
            BuffTextureName = "VolibearPassive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class VolibearQ : BuffScript
    {
        private readonly float bonusDamage;
        private readonly float baseMs;
        private readonly float chaseMs;
        private bool consumed;
        private EffectEmitter? fx;

        public VolibearQ(float bonusDamage = 30f, float baseMs = 0.15f, float chaseMs = 0.30f)
        {
            this.bonusDamage = bonusDamage;
            this.baseMs = baseMs;
            this.chaseMs = chaseMs;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VolibearQ",
            BuffTextureName = "VolibearQ.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "volibear_q_speed_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            if (owner is ObjAIBase ai)
            {
                SealSpellSlot(0, SpellSlotType.SpellSlots, ai, true, SpellbookType.SPELLBOOK_CHAMPION);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
            if (owner is ObjAIBase ai)
            {
                SealSpellSlot(0, SpellSlotType.SpellSlots, ai, false, SpellbookType.SPELLBOOK_CHAMPION);
                RemoveOverrideAutoAttack(ai, false);
                int qRank = Math.Clamp(ai.Spells.Q.Level, 1, 5);
                float baseCd = ai.Spells.Q.Data.Cooldown[qRank];
                float cd = baseCd * (1f + GetPercentCooldownMod(ai));
                SetSlotSpellCooldownTimeVer2(Math.Max(0.5f, cd), 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ai, false);
            }
        }

        public override void OnPreAttack(AttackableUnit target)
        {
            if (owner is not ObjAIBase ai)
            {
                return;
            }
            RemoveOverrideAutoAttack(ai, false);
            if (!Spells.VolibearKit.IsStructureOrWard(target))
            {
                // ExtraSpell1 (slot 0) = VolibearQAttack, the swing that flings.
                OverrideAutoAttack(0, SpellSlotType.ExtraSlots, ai, 1, false);
            }
        }

        public override void OnUpdateStats()
        {
            float msBonus = IsMovingTowardEnemyChampion() ? chaseMs : baseMs;
            IncPercentMovementSpeedMod(owner, msBonus);
        }

        private bool IsMovingTowardEnemyChampion()
        {
            if (owner is not ObjAIBase voli)
            {
                return false;
            }
            Vector3 facing = voli.Direction;
            Vector2 fwd = new(facing.X, facing.Z);
            if (fwd.LengthSquared() < 0.001f)
            {
                return false;
            }
            fwd = Vector2.Normalize(fwd);
            Vector2 myPos = new(voli.Position3D.X, voli.Position3D.Z);

            foreach (AttackableUnit unit in GetUnitsInArea(voli, voli.Position3D, 2000f, Spells.VolibearKit.EnemyChampions, default, true))
            {
                if (unit.Stats.IsDead || !CanSeeTarget(voli, unit))
                {
                    continue;
                }
                Vector2 toEnemy = new Vector2(unit.Position3D.X, unit.Position3D.Z) - myPos;
                if (toEnemy.LengthSquared() < 1f)
                {
                    return true;
                }
                if (Vector2.Dot(fwd, Vector2.Normalize(toEnemy)) > 0.35f)
                {
                    return true;
                }
            }
            return false;
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (consumed || hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss || owner is not ObjAIBase voli)
            {
                return;
            }
            if (Spells.VolibearKit.IsStructureOrWard(target))
            {
                return;
            }

            consumed = true;
            ApplyDamage(voli, target, bonusDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, voli);

            // Flip target behind Volibear.
            Vector3 delta = target.Position3D - voli.Position3D;
            delta.Y = 0;
            Vector3 dir = delta.LengthSquared() > 1f ? Vector3.Normalize(delta) : Vector3.UnitX;
            Vector3 behindPos = voli.Position3D - dir * 250f;
            behindPos.Y = target.Position3D.Y;

            BreakSpellShields(target);
            AddBuff(voli, target, new VolibearQFling(behindPos), 1, 1, 0.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);

            SpellEffectCreate(out _, out _, "Volibear_Q_tar.troy", default, GetTeamID_CS(voli), 10, 0,
                TeamId.TEAM_UNKNOWN, default, voli, false, target, default, default, target, default, default, true, false, false, false, false);

            SpellBuffRemoveCurrent(owner);
        }
    }

    public class VolibearQFling : BuffScript
    {
        private readonly Vector3 destPos;

        public VolibearQFling(Vector3 destPos = default)
        {
            this.destPos = destPos;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VolibearQFling",
            BuffTextureName = "VolibearQ.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup" },
        };

        public override void OnActivate()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
            Move(owner, destPos, 850f, 35f, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 0, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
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

        public override void OnMoveEnd()
        {
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class VolibearWStats : BuffScript
    {
        private readonly float asPerStack;

        public VolibearWStats(float asPerStack = 0.08f)
        {
            this.asPerStack = asPerStack;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VolibearWStats",
            BuffTextureName = "VolibearW.dds",
        };

        public override void OnUpdateStats()
        {
            // Runs once for every stack, so each adds only its own share.
            IncPercentAttackSpeedMod(owner, asPerStack);
        }
    }

    public class VolibearWReady : BuffScript
    {
        private EffectEmitter? fx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VolibearWReady",
            BuffTextureName = "VolibearW.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "Volibear_maxStack_indicator.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }
    }

    public class VolibearE : BuffScript
    {
        private readonly float slowPct;

        public VolibearE(float slowPct = 0.3f)
        {
            this.slowPct = slowPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VolibearE",
            BuffTextureName = "VolibearE.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -slowPct);
        }
    }

    public class VolibearR : BuffScript
    {
        private readonly float chainDamage;
        private readonly int maxTargets;
        private EffectEmitter? fx;

        public VolibearR(float chainDamage = 75f, int maxTargets = 4)
        {
            this.chainDamage = chainDamage;
            this.maxTargets = maxTargets;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VolibearR",
            BuffTextureName = "VolibearR.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "volibear_R_lightning_arms.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss || owner is not ObjAIBase voli)
            {
                return;
            }
            if (Spells.VolibearKit.IsStructureOrWard(target))
            {
                return;
            }

            // Primary target + up to (maxTargets - 1) chained nearby enemies (4 total).
            var hit = new HashSet<uint> { target.NetId };
            ApplyDamage(voli, target, chainDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, voli);
            SpellEffectCreate(out _, out _, "Volibear_R_tar.troy", default, GetTeamID_CS(voli), 10, 0,
                TeamId.TEAM_UNKNOWN, default, voli, false, target, default, default, target, default, default, true, false, false, false, false);

            AttackableUnit current = target;
            for (int bounce = 1; bounce < maxTargets; bounce++)
            {
                AttackableUnit? next = null;
                float bestDist = float.MaxValue;
                foreach (AttackableUnit unit in GetUnitsInArea(voli, current.Position3D, 300f, Spells.VolibearKit.Enemies, default, true))
                {
                    if (!ApiFunctionManager.IsValidEnemyTarget(voli, unit) || hit.Contains(unit.NetId))
                    {
                        continue;
                    }
                    float d = DistanceBetweenObjects(current, unit);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        next = unit;
                    }
                }
                if (next == null)
                {
                    break;
                }

                hit.Add(next.NetId);
                ApplyDamage(voli, next, chainDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, voli);
                SpellEffectCreate(out _, out _, "volibear_R_chain_lighting_01.troy", default, GetTeamID_CS(voli), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, voli, false, current, "root", default, next, "root", default, true, false, false, false, false);
                SpellEffectCreate(out _, out _, "Volibear_R_tar.troy", default, GetTeamID_CS(voli), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, voli, false, next, default, default, next, default, default, true, false, false, false, false);
                current = next;
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptVolibear : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [0, 2, 3, 1]; // Q -> E -> R -> W
        public override int[]? BotSkillOrder => [1, 0, 2];      // Max W -> Q -> E
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.25f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            TryTriggerPassive();
        }

        public override void OnUpdateActions()
        {
            TryTriggerPassive();
        }

        private void TryTriggerPassive()
        {
            // On a lethal hit OnTakeDamage runs before IsDead is set: don't spend the cooldown dying.
            if (owner.Stats.IsDead || owner.Stats.CurrentHealth <= 0f)
            {
                return;
            }
            if (GetHealthPercent(owner) >= 0.30f)
            {
                return;
            }
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.VolibearPassiveCD)) > 0)
            {
                return;
            }

            AddBuff(owner, owner, new Buffs.VolibearPassiveHeal(), 1, 1, 6.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.HEAL, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.VolibearPassiveCD(), 1, 1, 60f, // 120 s in 4.20; no ability may exceed 60 s
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            int wRank = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (wRank <= 0 || hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss)
            {
                return;
            }

            int rank = Math.Clamp(wRank, 1, 5);
            float asPerStack = owner.Spells.W.Data.Effect1Amount[rank] / 100f;
            AddBuff(owner, owner, new Buffs.VolibearWStats(asPerStack), 3, 1, 4.0f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.VolibearWStats)) >= 3)
            {
                AddBuff(owner, owner, new Buffs.VolibearWReady(), 1, 1, 4.0f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }
}
