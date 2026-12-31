#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Patch 4.20 Poppy — Valiant Fighter, Devastating Blow, Paragon of Demacia, Heroic Charge, Diplomatic Immunity.

    // Q — Devastating Blow
    public class PoppyDevastatingBlow : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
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
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDmg = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (20f * rank);
            float cap = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (75f * rank);
            float apRatio = data.Coefficient > 0 ? data.Coefficient : 0.6f;
            float adRatio = data.Coefficient2 > 0 ? data.Coefficient2 : 1.0f;

            CancelAutoAttack(owner, true);
            AddBuff(owner, owner, new Buffs.PoppyDevastatingBlow(baseDmg, cap, apRatio, adRatio),
                1, 1, 10.0f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // W — Paragon of Demacia
    public class PoppyParagonOfDemacia : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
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
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float perStack = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (1.0f + 0.5f * rank);
            float moveSpeedPct = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (15f + 2f * rank)) / 100f;

            // Active: immediately grant max (10) stacks + 5s MS boost
            AddBuff(owner, owner, new Buffs.PoppyParagonStats(perStack),
                10, 10, 5.0f, BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.PoppyParagonSpeed(moveSpeedPct),
                1, 1, 5.0f, BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }

    // E — Heroic Charge
    public class PoppyHeroicCharge : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is LaneMinion || target == owner) return false;
            if (target is not Champion c) return null;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            Vector3 poppyPos = GetUnitPosition(owner);
            Vector3 targetPos = GetUnitPosition(c);
            Vector3 dir = targetPos - poppyPos;
            dir.Y = 0;
            dir = dir.LengthSquared() > 0.001f ? Vector3.Normalize(dir) : Vector3.UnitZ;
            bool willWallStun = false;
            Vector3 endPos = targetPos;
            for (float d = 30f; d <= 300f; d += 30f)
            {
                Vector3 sample = targetPos + dir * d;
                sample.Y = targetPos.Y;
                if (!IsPathable(sample))
                {
                    willWallStun = true;
                    break;
                }
                endPos = sample;
            }
            bool immune = GetBuffCountFromCaster(owner, owner, nameof(Buffs.PoppyDiplomaticImmunity)) > 0;
            if (!immune)
            {
                Vector2 end2D = new(endPos.X, endPos.Z);
                foreach (var obj in GetUnitsInArea(owner, endPos, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
                {
                    if (obj is BaseTurret t && !t.Stats.IsDead
                        && Vector2.Distance(t.Position, end2D) <= t.GetTotalAttackRange() + 80f)
                    {
                        if (myHp < 0.65f || targetHp > 0.30f) return false;
                    }
                }
            }
            if (willWallStun) return true;
            if (myHp < 0.30f && targetHp > 0.20f) return false;
            return null;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float initialDmg = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (25f + 25f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.4f);
            float wallDmg = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (25f + 50f * rank))
                + ap * (data.Coefficient2 > 0 ? data.Coefficient2 : 0.4f);
            float stunDuration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 1.5f;

            SpellEffectCreate(out _, out _, "HeroicCharge_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            AddBuff(owner, owner, new Buffs.PoppyHeroicChargeDash(target, initialDmg, wallDmg, stunDuration),
                1, 1, 1.0f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // R — Diplomatic Immunity
    public class PoppyDiplomaticImmunity : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c || c == owner) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            int nearbyEnemies = 0;
            foreach (var enemy in GetUnitsInArea(owner, owner.Position3D, 900f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (enemy is Champion && !enemy.Stats.IsDead) nearbyEnemies++;
            }
            if (nearbyEnemies >= 2)
            {
                return (myHp < 0.65f || targetHp < 0.65f) ? true : null;
            }
            return (targetHp < 0.60f || myHp < 0.45f) ? true : false;
        }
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
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float duration = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (5f + rank);
            float bonusDmgPct = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (10f + 10f * rank)) / 100f;

            AddBuff(owner, target, new Buffs.PoppyDITarget(),
                1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.PoppyDiplomaticImmunity(target, bonusDmgPct),
                1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    // Passive — Valiant Fighter: halves non-true, non-structure damage exceeding 10% of current HP
    public class PoppyValiantFighter : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PoppyValiantFighter",
            BuffTextureName = "Poppy_ValiantFighter.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            ApiEventManager.OnPreTakeDamage.AddListener(this, owner, HandlePreTakeDamage);
        }

        public override void OnDeactivate(bool expired)
        {
            ApiEventManager.OnPreTakeDamage.RemoveListener(this);
        }

        private void HandlePreTakeDamage(DamageData damageData)
        {
            if (damageData.DamageType == DamageType.DAMAGE_TYPE_TRUE)
            {
                return;
            }
            if (damageData.Attacker is BaseTurret || damageData.Attacker is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }

            float threshold = 0.10f * owner.Stats.CurrentHealth;
            if (damageData.Damage > threshold)
            {
                damageData.Damage = threshold + (damageData.Damage - threshold) * 0.5f;
                SpellEffectCreate(out _, out _, "PoppyValiantFighter_eff.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                    true, false, false, false, false);
            }
        }
    }

    // Q — Devastating Blow AA empowerment
    public class PoppyDevastatingBlow : BuffScript
    {
        private readonly float baseDmg;
        private readonly float cap;
        private readonly float apRatio;
        private readonly float adRatio;
        private EffectEmitter? bufFx;

        public PoppyDevastatingBlow(float baseDmg = 20f, float cap = 75f, float apRatio = 0.6f, float adRatio = 1.0f)
        {
            this.baseDmg = baseDmg;
            this.cap = cap;
            this.apRatio = apRatio;
            this.adRatio = adRatio;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PoppyDevastatingBlow",
            BuffTextureName = "Poppy_DevastatingBlow.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out bufFx, out _, "Poppy_DevastatingBlow_buf.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, "hammer_b", default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            bufFx?.SetToRemove();
            bufFx = null;
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding || target is not ObjAIBase)
            {
                return;
            }

            var poppy = (ObjAIBase)owner;
            float basePlusPct = Math.Min(baseDmg + 0.08f * GetMaxHealth(target), cap);
            float totalMagic = basePlusPct + GetTotalAttackDamage(poppy) * adRatio + GetFlatMagicDamageMod(poppy) * apRatio;

            // Convert the entire basic attack into Magic Damage
            damageAmount = 0f;
            ApplyDamage(poppy, target, totalMagic, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, poppy);

            SpellEffectCreate(out _, out _, "Poppy_DevastatingBlow_tar.troy", default, GetTeamID_CS(poppy), 10, 0,
                TeamId.TEAM_UNKNOWN, default, poppy, false, target, default, default, target, default, default,
                true, false, false, false, false);

            SpellBuffRemoveCurrent(owner);
        }
    }

    // W Passive manager — grants Paragon stacks on dealing or taking basic attack hits
    public class PoppyParagonManager : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            GrantParagonStack();
        }

        public override void OnBeingHit(ObjAIBase hitter, ref float damageAmount, DamageType damageType, DamageSource damageSource, HitResult hitResult)
        {
            GrantParagonStack();
        }

        private void GrantParagonStack()
        {
            var poppy = (ObjAIBase)owner;
            int wRank = GetSlotSpellLevel(poppy, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (wRank <= 0)
            {
                return;
            }
            int clamped = Math.Clamp(wRank, 1, 5);
            float perStack = poppy.Spells.W.Data.Effect1Amount[clamped] > 0
                ? poppy.Spells.W.Data.Effect1Amount[clamped]
                : (1.0f + 0.5f * clamped);

            AddBuff(poppy, poppy, new PoppyParagonStats(perStack),
                10, 1, 5.0f, BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // W Stacking AD + Armor buff (up to 10 stacks)
    public class PoppyParagonStats : BuffScript
    {
        private readonly float perStack;

        public PoppyParagonStats(float perStack = 1.5f)
        {
            this.perStack = perStack;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PoppyParagonStats",
            BuffTextureName = "Poppy_MightOfDemacia.dds",
        };

        public override void OnUpdateStats()
        {
            // Runs once for every stack, so each adds only its own share.
            IncFlatPhysicalDamageMod(owner, perStack);
            IncFlatArmorMod(owner, perStack);
        }
    }

    // W Active Movement Speed buff
    public class PoppyParagonSpeed : BuffScript
    {
        private readonly float moveSpeedPct;
        private EffectEmitter? maxFx;

        public PoppyParagonSpeed(float moveSpeedPct = 0.17f)
        {
            this.moveSpeedPct = moveSpeedPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PoppyParagonSpeed",
            BuffTextureName = "Poppy_MightOfDemacia.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out maxFx, out _, "PoppyDemacia_max.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            maxFx?.SetToRemove();
            maxFx = null;
        }

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, moveSpeedPct);
        }
    }

    // E — Heroic Charge dash + carry + wall collision stun
    public class PoppyHeroicChargeDash : BuffScript
    {
        private const float ChargeSpeed = 1450f;
        private const float PushDistance = 300f;
        private const float StepSize = 30f;

        private readonly AttackableUnit? chargeTarget;
        private readonly float initialDmg;
        private readonly float wallDmg;
        private readonly float stunDuration;
        private bool impacted;

        public PoppyHeroicChargeDash(AttackableUnit? chargeTarget = null, float initialDmg = 50f, float wallDmg = 75f, float stunDuration = 1.5f)
        {
            this.chargeTarget = chargeTarget;
            this.initialDmg = initialDmg;
            this.wallDmg = wallDmg;
            this.stunDuration = stunDuration;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            if (chargeTarget == null || IsDead(chargeTarget))
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }

            Vector3 targetPos = GetUnitPosition(chargeTarget);
            if (DistanceBetweenObjects(owner, chargeTarget) <= 135f)
            {
                ResolveImpact();
                return;
            }

            Move(owner, targetPos, ChargeSpeed, 0f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, 0f, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
        }

        public override void OnUpdateActions()
        {
            if (impacted)
            {
                return;
            }
            if (chargeTarget == null || IsDead(chargeTarget) || IsDead(owner))
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            if (DistanceBetweenObjects(owner, chargeTarget) <= 145f)
            {
                ResolveImpact();
            }
        }

        public override void OnMoveSuccess()
        {
            if (!impacted && chargeTarget != null && !IsDead(chargeTarget) && DistanceBetweenObjects(owner, chargeTarget) <= 220f)
            {
                ResolveImpact();
            }
            else if (!impacted)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        private void ResolveImpact()
        {
            if (impacted || chargeTarget == null || IsDead(chargeTarget))
            {
                return;
            }
            impacted = true;

            var poppy = (ObjAIBase)owner;
            Vector3 poppyPos = GetUnitPosition(poppy);
            Vector3 targetPos = GetUnitPosition(chargeTarget);
            Vector3 dir = targetPos - poppyPos;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f)
            {
                dir = Vector3.UnitZ;
            }
            dir = Vector3.Normalize(dir);

            // Initial impact magic damage
            ApplyDamage(poppy, chargeTarget, initialDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, poppy);
            SpellEffectCreate(out _, out _, "HeroicCharge_tar.troy", default, GetTeamID_CS(poppy), 10, 0,
                TeamId.TEAM_UNKNOWN, default, poppy, false, chargeTarget, default, default, chargeTarget, default, default,
                true, false, false, false, false);

            // Raycast along PushDistance for wall collision
            bool hitWall = false;
            Vector3 finalTargetPos = targetPos;
            for (float d = StepSize; d <= PushDistance; d += StepSize)
            {
                Vector3 sample = targetPos + dir * d;
                sample.Y = targetPos.Y;
                if (!IsPathable(sample))
                {
                    hitWall = true;
                    break;
                }
                finalTargetPos = sample;
            }

            Vector3 poppyEndPos = finalTargetPos - dir * 55f;
            poppyEndPos.Y = targetPos.Y;
            if (!IsPathable(poppyEndPos))
            {
                poppyEndPos = finalTargetPos;
            }

            Move(chargeTarget, finalTargetPos, ChargeSpeed, 0f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, 0f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
            Move(poppy, poppyEndPos, ChargeSpeed, 0f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.POSTPONE_CURRENT_ORDER, 0f, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);

            if (hitWall)
            {
                ApplyDamage(poppy, chargeTarget, wallDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                    1, 0, 0, false, false, poppy);
                ApplyStun(poppy, chargeTarget, stunDuration);
                SpellEffectCreate(out _, out _, "HeroicCharge_tar2.troy", default, GetTeamID_CS(poppy), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, poppy, false, chargeTarget, default, default, chargeTarget, default, default,
                    true, false, false, false, false);
            }

            SpellBuffRemoveCurrent(owner);
        }
    }

    // R — Diplomatic Immunity mark on enemy champion
    public class PoppyDITarget : BuffScript
    {
        private EffectEmitter? tarFx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PoppyDITarget",
            BuffTextureName = "Poppy_DiplomaticImmunity.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out tarFx, out _, "DiplomaticImmunity_tar.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            tarFx?.SetToRemove();
            tarFx = null;
        }
    }

    // R — Diplomatic Immunity self buff (damage + CC immunity from everyone except marked target, +20/30/40% dmg vs target)
    public class PoppyDiplomaticImmunity : BuffScript
    {
        private readonly AttackableUnit? markedTarget;
        private readonly float bonusDmgPct;
        private EffectEmitter? bufFx;

        public PoppyDiplomaticImmunity(AttackableUnit? markedTarget = null, float bonusDmgPct = 0.2f)
        {
            this.markedTarget = markedTarget;
            this.bonusDmgPct = bonusDmgPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PoppyDiplomaticImmunity",
            BuffTextureName = "Poppy_DiplomaticImmunity.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out bufFx, out _, "DiplomaticImmunity_buf.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
            ApiEventManager.OnPreTakeDamage.AddListener(this, owner, HandlePreTakeDamage);
        }

        public override void OnDeactivate(bool expired)
        {
            ApiEventManager.OnPreTakeDamage.RemoveListener(this);
            bufFx?.SetToRemove();
            bufFx = null;
        }

        public override void OnUpdateActions()
        {
            if (markedTarget == null || IsDead(markedTarget))
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        private void HandlePreTakeDamage(DamageData damageData)
        {
            if (damageData.Attacker != markedTarget && damageData.Attacker != owner)
            {
                damageData.Damage = 0f;
            }
        }

        public override bool OnAllowAdd(ObjAIBase source, BuffType type, string name, int stacks, ref float duration)
        {
            if (source == null || source.Team == owner.Team || source == markedTarget)
            {
                return true;
            }
            return type is BuffType.COMBAT_ENCHANCER or BuffType.INTERNAL or BuffType.AURA;
        }

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (target == markedTarget)
            {
                damageAmount *= 1f + bonusDmgPct;
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptPoppy : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [2, 0, 1, 3]; // E -> Q -> W -> R
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.PoppyValiantFighter(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.PoppyParagonManager(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }
}
