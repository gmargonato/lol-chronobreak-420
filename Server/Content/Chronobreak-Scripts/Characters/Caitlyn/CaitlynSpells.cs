#nullable enable
// Patch 4.20 Gold Standard implementation for Caitlyn.
// Numbers come from 4.20 spell data (CaitlynPiltoverPeacemaker, CaitlynYordleTrap, CaitlynEntrapment, CaitlynAceintheHole).
// EffectNAmount is 1-based (index 0 is Level0).
using System;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class CaitlynKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        // Structures and wards: skillshots pass them by and Headshot is not spent on them.
        public static bool IsStructureOrWard(AttackableUnit target) =>
            ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target);

        // Patch 4.20 Headshot cadence: every 8th AA (lv 1-6), 7th AA (lv 7-12), 6th AA (lv 13-18).
        // Stacks required before gaining Headshot Ready = 7 / 6 / 5.
        public static int GetHeadshotThreshold(ObjAIBase caitlyn)
        {
            int lvl = GetLevel(caitlyn);
            if (lvl >= 13) return 5;
            if (lvl >= 7) return 6;
            return 7;
        }

        public static Vector3 ClampPoint(Vector3 start, Vector3 target, float maxRange)
        {
            Vector3 delta = target - start;
            delta.Y = 0f;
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

    // Q — Piltover Peacemaker.
    // 1s windup line physical damage: 20/60/100/140/180 (+1.3 Total AD). -10% per subsequent target, min 50%.
    public class CaitlynPiltoverPeacemaker : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetTotalAttackDamage(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        // Targets already pierced by the shot in flight.
        private int hits;

        public override void SelfExecute()
        {
            hits = 0;
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (CaitlynKit.IsStructureOrWard(target))
            {
                return;
            }

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;

            float falloff = (data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : 10f) / 100f;
            float minMult = (data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 50f) / 100f;
            float mult = Math.Max(minMult, 1f - falloff * hits++);

            float baseDmg = data.Effect1Amount[rank] + GetTotalAttackDamage(owner) * data.Coefficient;
            ApplyDamage(owner, target, baseDmg * mult, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);

            SpellEffectCreate(out _, out _, "caitlyn_Base_peaceMaker_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    // W — Yordle Snap Trap.
    // Up to 3 traps active (4 min duration). 1.5s root + 80/130/180/230/280 (+0.6 AP) magic DoT over 1.5s + reveal.
    public class CaitlynYordleTrap : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            const int maxTraps = 3;
            int found = 0;
            float minRemaining = float.MaxValue;
            AttackableUnit? oldest = null;

            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 25000f,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectMinions | SpellDataFlags.AffectUntargetable,
                nameof(Buffs.CaitlynYordleTrap), true))
            {
                if (GetBuffCountFromCaster(unit, owner, nameof(Buffs.CaitlynYordleTrap)) <= 0)
                {
                    continue;
                }
                found++;
                float rem = GetBuffRemainingDuration(unit, nameof(Buffs.CaitlynYordleTrap));
                if (rem < minRemaining)
                {
                    minRemaining = rem;
                    oldest = unit;
                }
            }

            if (found >= maxTraps && oldest is ObjAIBase oldestAi)
            {
                SpellBuffRemove(oldest, nameof(Buffs.CaitlynYordleTrap), owner, 0);
                SetInvulnerable(oldest, false);
                ApplyDamage(oldestAi, oldest, 10000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 1, false, false, oldestAi);
            }

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = CaitlynKit.ClampPoint(start, GetCastSpellTargetPos(spell), 800f);
            TeamId teamID = GetTeamID_CS(owner);

            Minion trap = SpawnMinion("Yordle Trap", "CaitlynTrap", "idle.lua", targetPos, teamID,
                false, true, false, true, true, false, 0, false, false, (Champion)owner);
            trap.IsImmovable = true;
            PlayAnimation("Spell1", 1f, trap, false, false, true);
            AddBuff(owner, trap, new Buffs.CaitlynYordleTrap(Math.Clamp(level, 1, 5)), 1, 1, 240f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // E — 90 Caliber Net (CaitlynEntrapment + CaitlynEntrapmentMissile).
    // Fires net (80/130/180/230/280 + 0.8 AP magic damage, 50% slow for 1/1.25/1.5/1.75/2s) and recoils Caitlyn backward.
    public class CaitlynEntrapment : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Recoil;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = CaitlynKit.ClampPoint(start, GetCastSpellTargetPos(spell), 950f);
            FaceDirection(owner, targetPos);

            // ExtraSpell2 (slot 1) = CaitlynEntrapmentMissile
            SpellCast(owner, default, targetPos, targetPos, 1, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false, default);

            Vector3 recoilPos = GetPointByUnitFacingOffset(owner, -400f, 0f);
            Move(owner, recoilPos, 1000f, 0f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, 400f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
        }
    }

    public class CaitlynEntrapmentMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (CaitlynKit.IsStructureOrWard(target))
            {
                return;
            }
            if (GetStealthed(target) && target is not Champion && !CanSeeTarget(owner, target))
            {
                return;
            }

            var data = owner.Spells.E.Data;
            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            float dmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slowDur = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : 1f;
            float slowPct = -(data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 50f) / 100f;

            BreakSpellShields(target);
            ApplyDamage(owner, target, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            AddBuff(owner, target, new Buffs.CaitlynEntrapmentSlow(slowPct), 1, 1, slowDur,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);

            SpellEffectCreate(out _, out _, "caitlyn_Base_entrapment_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // R — Ace in the Hole (CaitlynAceintheHole + CaitlynAceintheHoleMissile).
    // 1s channel lock-on snipe (2000/2500/3000 range), 250/475/700 (+2.0 Bonus AD) physical damage. Interceptable by enemy champions.
    public class CaitlynAceintheHole : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 3)] + (GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner)) * 2f;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        private EffectEmitter? laserFx;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            ChannelDuration = 1.0f,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void ChannelingStart()
        {
            FaceDirection(owner, target.Position3D);
            AddBuff(owner, target, new Buffs.CaitlynAceintheHole(), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            SpellEffectCreate(out laserFx, out _, "caitlyn_Base_laser_beam_01.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, "BUFFBONE_CSTM_WEAPON_5", default, target, "spine", default, false, false, false, false, false);
        }

        public override void ChannelingSuccessStop()
        {
            if (laserFx != null)
            {
                SpellEffectRemove(laserFx);
                laserFx = null;
            }
            if (target != null && !IsDead(target))
            {
                FaceDirection(owner, target.Position3D);
                // ExtraSpell1 (slot 0) = CaitlynAceintheHoleMissile
                SpellCast(owner, target, target.Position3D, target.Position3D, 0, SpellSlotType.ExtraSlots,
                    Math.Clamp(level, 1, 3), true, true, false, false, false, false, default);
            }
        }

        public override void ChannelingCancelStop()
        {
            if (laserFx != null)
            {
                SpellEffectRemove(laserFx);
                laserFx = null;
            }
            SetSlotSpellCooldownTime(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 5f);
            if (target != null)
            {
                SpellBuffRemove(target, nameof(Buffs.CaitlynAceintheHole), owner, 0);
            }
        }
    }

    public class CaitlynAceintheHoleMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        // The missile homes on its target, so interception by other enemy champions is checked here.
        public override void OnMissileUpdate(SpellMissile missile)
        {
            if (missile.TargetUnit == null)
            {
                return;
            }
            foreach (AttackableUnit unit in GetUnitsInArea(owner, missile.Position3D, spell.Data.LineWidth,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (unit != missile.TargetUnit && unit is Champion && ApiFunctionManager.IsValidEnemyTarget(owner, unit))
                {
                    HitResult hitResult = HitResult.HIT_Normal;
                    TargetExecute(unit, missile, ref hitResult);
                    missile.SetToRemove();
                    return;
                }
            }
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target is not Champion)
            {
                return;
            }

            var data = owner.Spells.R.Data;
            int rank = Math.Clamp(owner.Spells.R.Level, 1, 3);
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float dmg = data.Effect1Amount[rank] + bonusAd * 2f;

            BreakSpellShields(target);
            ApplyDamage(owner, target, dmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);

            SpellEffectCreate(out _, out _, "caitlyn_Base_ace_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }

            if (GetBuffCountFromCaster(target, owner, nameof(Buffs.CaitlynAceintheHole)) > 0)
            {
                SpellBuffRemove(target, nameof(Buffs.CaitlynAceintheHole), owner, 0);
            }
            else
            {
                foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 25000f,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, nameof(Buffs.CaitlynAceintheHole), true))
                {
                    SpellBuffRemove(unit, nameof(Buffs.CaitlynAceintheHole), owner, 0);
                }
            }
        }
    }

    // ExtraSpell3 (slot 2) — Headshot empowered basic attack.
    // Deals +50% total AD bonus physical damage vs Champions (150% total), +150% vs Minions/Monsters (250% total).
    public class CaitlynHeadshotMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            DoesntBreakShields = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            float totalAd = GetTotalAttackDamage(owner);
            // totalAd already holds the bonus AD: a physical ratio here would count it twice.
            ApplyDamage(owner, target, totalAd, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, owner);

            if (hitResult != HitResult.HIT_Miss && !CaitlynKit.IsStructureOrWard(target))
            {
                float bonusMult = target is Champion ? 0.5f : 1.5f;
                ApplyDamage(owner, target, totalAd * bonusMult, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, owner);
                SpellEffectCreate(out _, out _, "caitlyn_Base_headshot_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                    default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
            }

            SpellBuffRemove(owner, nameof(Buffs.CaitlynHeadshot), owner, 0);
            RemoveOverrideAutoAttack(owner, false);
        }
    }
}

namespace Buffs
{
    public class CaitlynHeadshotpassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Headshot Marker",
            BuffTextureName = "Caitlyn_Headshot.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class CaitlynHeadshotCount : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CaitlynHeadshotCount",
            BuffTextureName = "Caitlyn_Headshot.dds",
        };
    }

    public class CaitlynHeadshot : BuffScript
    {
        private EffectEmitter? rHandFx;
        private EffectEmitter? lHandFx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CaitlynHeadshotReady",
            BuffTextureName = "Caitlyn_Headshot2.dds",
        };

        public override void OnActivate()
        {
            SetDodgePiercing(owner, true);
            SpellEffectCreate(out rHandFx, out _, "caitlyn_Base_headshot_rdy_indicator.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, "R_BUFFBONE_GLB_HAND_LOC", default, owner, default, default, false, false, false, false, false);
            SpellEffectCreate(out lHandFx, out _, "caitlyn_Base_headshot_rdy_indicator.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, "L_BUFFBONE_GLB_HAND_LOC", default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetDodgePiercing(owner, false);
            if (rHandFx != null) SpellEffectRemove(rHandFx);
            if (lHandFx != null) SpellEffectRemove(lHandFx);
            if (owner is ObjAIBase ai)
            {
                RemoveOverrideAutoAttack(ai, false);
            }
        }

        public override void OnPreAttack(AttackableUnit target)
        {
            if (owner is not ObjAIBase ai)
            {
                return;
            }
            RemoveOverrideAutoAttack(ai, false);
            if (target is ObjAIBase && !Spells.CaitlynKit.IsStructureOrWard(target))
            {
                // ExtraSpell3 (slot 2) = CaitlynHeadshotMissile
                OverrideAutoAttack(2, SpellSlotType.ExtraSlots, ai, 1, true);
            }
        }
    }

    public class CaitlynYordleTrap : BuffScript
    {
        private readonly int rank;
        private EffectEmitter? greenFx;
        private EffectEmitter? redFx;
        private float armTimer;
        private bool armed;

        public CaitlynYordleTrap(int rank = 1)
        {
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CaitlynYordleTrap",
            BuffTextureName = "Caitlyn_YordleSnapTrap.dds",
        };

        public override void OnActivate()
        {
            SetGhosted(owner, true);
            SetInvulnerable(owner, true);
            SetCanMove(owner, false);
            SetTargetable(owner, false);
            armed = false;

            TeamId teamID = GetTeamID_CS(owner);
            SpellEffectCreate(out greenFx, out redFx, "caitlyn_Base_yordleTrap_idle_green.troy", "caitlyn_Base_yordleTrap_idle_red.troy",
                teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, default, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (greenFx != null) SpellEffectRemove(greenFx);
            if (redFx != null) SpellEffectRemove(redFx);

            SetInvulnerable(owner, false);
            if (owner is ObjAIBase ai)
            {
                ApplyDamage(ai, owner, 4000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 1, 1, false, false, attacker ?? ai);
            }
        }

        public override void OnUpdateStats()
        {
            IncPercentBubbleRadiusMod(owner, -1f);
        }

        public override void OnUpdateActions()
        {
            if (!armed)
            {
                if (ExecutePeriodically(1f, ref armTimer, false))
                {
                    armed = true;
                }
                return;
            }
            if (attacker == null)
            {
                return;
            }

            foreach (AttackableUnit unit in GetClosestUnitsInArea(attacker, owner.Position3D, 135f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, 1, default, true))
            {
                BreakSpellShields(unit);
                TeamId teamID = GetTeamID_CS(attacker);
                SpellEffectCreate(out _, out _, "caitlyn_Base_yordleTrap_trigger_02.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN,
                    default, owner, false, default, default, owner.Position3D, owner, default, default, true, false, false, false, false);

                var data = attacker.Spells.W.Data;
                int r = Math.Clamp(rank, 1, 5);
                float totalDmg = data.Effect2Amount[r] + GetFlatMagicDamageMod(attacker) * data.Coefficient;
                float rootDur = data.Effect3Amount[r] > 0f ? data.Effect3Amount[r] : 1.5f;

                AddBuff(attacker, unit, new CaitlynYordleTrapDebuff(totalDmg / 3f), 1, 1, rootDur,
                    BuffAddType.REPLACE_EXISTING, BuffType.SNARE, 0, true, false, false);
                AddBuff(attacker, unit, new CaitlynYordleTrapSight(), 1, 1, 9f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);

                SpellBuffRemoveCurrent(owner);
                return;
            }
        }
    }

    public class CaitlynYordleTrapDebuff : BuffScript
    {
        private readonly float tickDamage;
        private EffectEmitter? fx;
        private float tickTimer;

        public CaitlynYordleTrapDebuff(float tickDamage = 0f)
        {
            this.tickDamage = tickDamage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CaitlynYordleTrapDebuff",
            BuffTextureName = "Caitlyn_YordleSnapTrap.dds",
        };

        public override void OnActivate()
        {
            SetCanMove(owner, false);
            SpellEffectCreate(out fx, out _, "caitlyn_Base_yordleTrap_impact_debuf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            if (attacker != null && tickDamage > 0f)
            {
                ApplyDamage(attacker, owner, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST, 1, 0, 0, false, false, attacker);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
            if (fx != null) SpellEffectRemove(fx);
        }

        public override void OnUpdateStats()
        {
            SetCanMove(owner, false);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(0.5f, ref tickTimer, false) && attacker != null && tickDamage > 0f)
            {
                ApplyDamage(attacker, owner, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST, 1, 0, 0, false, false, attacker);
            }
        }
    }

    public class CaitlynYordleTrapSight : BuffScript
    {
        private Region? bubble;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CaitlynYordleTrapSight",
            BuffTextureName = "Caitlyn_YordleSnapTrap.dds",
        };

        public override void OnActivate()
        {
            if (attacker != null)
            {
                bubble = AddUnitPerceptionBubble(GetTeamID_CS(attacker), 50f, owner, 9f, default, default, true);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (bubble != null)
            {
                RemovePerceptionBubble(bubble);
            }
        }
    }

    public class CaitlynEntrapmentSlow : BuffScript
    {
        private readonly float slowPct;
        private EffectEmitter? fx;

        public CaitlynEntrapmentSlow(float slowPct = -0.5f)
        {
            this.slowPct = slowPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CaitlynEntrapmentSlow",
            BuffTextureName = "Caitlyn_90CaliberNet.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "caitlyn_Base_entrapment_slow.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null) SpellEffectRemove(fx);
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slowPct);
        }
    }

    public class CaitlynAceintheHole : BuffScript
    {
        private Region? bubble;
        private EffectEmitter? fx1;
        private EffectEmitter? fx2;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CaitlynAceintheHole",
            BuffTextureName = "Caitlyn_AceintheHole.dds",
        };

        public override void OnActivate()
        {
            if (attacker != null)
            {
                bubble = AddUnitPerceptionBubble(GetTeamID_CS(attacker), 50f, owner, 4f, default, default, true);
            }
            SpellEffectCreate(out fx1, out _, "caitlyn_Base_ace_target_indicator.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            SpellEffectCreate(out fx2, out _, "caitlyn_Base_ace_target_indicator_02.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (bubble != null) RemovePerceptionBubble(bubble);
            if (fx1 != null) SpellEffectRemove(fx1);
            if (fx2 != null) SpellEffectRemove(fx2);
        }
    }
}

namespace CharScripts
{
    public class CharScriptCaitlyn : CharScript
    {
        public override string? BotCombatStyle => "Marksman";
        public override int[]? BotOffenseOrder => [0, 1, 3]; // Q -> W -> R; E (90 Caliber Net) omitted from offense
        public override int[]? BotSkillOrder => [0, 1, 2];
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.CaitlynHeadshotpassive(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnUpdateActions()
        {
            float bonusAd = GetFlatPhysicalDamageMod(owner) * 2f;
            SetSpellToolTipVar(bonusAd, 1, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss || damageSource != DamageSource.DAMAGE_SOURCE_ATTACK
                || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.CaitlynHeadshot)) > 0)
            {
                return;
            }

            int gain = IsInBrush(owner) ? 2 : 1;
            int current = GetBuffCountFromCaster(owner, owner, nameof(Buffs.CaitlynHeadshotCount));
            int threshold = Spells.CaitlynKit.GetHeadshotThreshold(owner);

            if (current + gain >= threshold)
            {
                SpellBuffRemoveStacks(owner, owner, nameof(Buffs.CaitlynHeadshotCount), 0);
                AddBuff(owner, owner, new Buffs.CaitlynHeadshot(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            else
            {
                AddBuff(owner, owner, new Buffs.CaitlynHeadshotCount(), 8, gain, 25000f,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }
}
