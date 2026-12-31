// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Malphite).
// Numbers come from the 4.20 spell data: SeismicShard.ini, Obduracy.ini, Landslide.ini, UFSlash.ini.
// EffectNAmount is 1-based (index 0 is EffectNLevel0Amount).
using System;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Q — Seismic Shard. The missile comes from the spell data; this runs when it hits.
    public class SeismicShard : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            BreakSpellShields(target);
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            // Effect2 is the percent of the target's move speed that is stolen. Effect3 is the duration.
            float stolen = GetMovementSpeed(target) * (data.Effect2Amount[rank] / 100f);
            AddBuff(attacker, target, new Buffs.SeismicShardBuff(stolen), 1, 1, data.Effect3Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            // His share sits on him, so it lasts its full time even if the target dies.
            AddBuff(owner, owner, new Buffs.SeismicShardHaste(stolen), 1, 1, data.Effect3Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }

    // W — Brutal Strikes. Passive cleave is MalphiteCleave; this is the armor/AD active.
    public class Obduracy : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float percent = data.Effect2Amount[rank] / 100f;
            AddBuff(owner, owner, new Buffs.ObduracyBuff(percent), 1, 1, data.Effect3Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell1. The W active replaces the auto attack with this slot.
    public class ObduracyAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            ApplyDamage(attacker, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
        }
    }

    // E — Ground Slam.
    public class Landslide : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect2Amount[System.Math.Clamp(level, 1, 5)] + GetArmor(owner) * spell.Data.Effect3Amount[System.Math.Clamp(level, 1, 5)] / 100f + GetFlatMagicDamageMod(owner) * 0.2f;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            // Effect2 is base damage. Effect3 is percent of total armor (30%). Patch 4.20 AP ratio is 0.2.
            float apRatio = data.Coefficient > 0f ? data.Coefficient : 0.2f;
            float damage = data.Effect2Amount[rank]
                + GetArmor(owner) * (data.Effect3Amount[rank] / 100f)
                + GetFlatMagicDamageMod(owner) * apRatio;
            float slow = -data.Effect1Amount[rank] / 100f;
            float duration = data.Effect4Amount[rank];
            SpellEffectCreate(out _, out _, "landslide_nova.troy", default, TeamId.TEAM_NEUTRAL, 900, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, owner.Position3D, target, default, default, true, default, default, false, false);
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, 400,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                AddBuff(attacker, unit, new Buffs.LandslideDebuff(slow), 1, 1, duration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }
    }

    // R — Unstoppable Force. Spell name in the character data is UFSlash.
    public class UFSlash : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect2Amount[System.Math.Clamp(level, 1, 3)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => GetCanMove(owner);

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            Vector3 targetPos = GetSpellTargetPos(spell);
            Vector3 ownerPos = GetUnitPosition(owner);
            float distance = DistanceBetweenPoints(ownerPos, targetPos);
            const float maxRange = 1000f;
            if (distance > maxRange)
            {
                Vector3 dir = targetPos - ownerPos;
                dir.Y = 0;
                targetPos = ownerPos + dir / distance * maxRange;
                distance = maxRange;
            }
            float speed = GetMovementSpeed(owner) + 1000f;
            float travel = distance > 1f ? distance / speed : 0.05f;
            float damage = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float knockup = data.Effect3Amount[rank];
            AddBuff(attacker, owner, new Buffs.UFSlash(targetPos, damage, knockup, speed), 1, 1, travel + 0.25f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.UnstoppableForceMarker(), 1, 1, travel + 0.25f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // Passive spell. The shield itself lives on the buffs started from CharScriptMalphite.
    public class MalphiteShield : SpellScript
    {
        public override void UpdateTooltip(int spellSlot)
        {
            float shield = MathF.Floor(GetMaxHealth(owner) * 0.1f);
            SetSpellToolTipVar(shield, 1, 0, SpellSlotType.PassiveSpellSlot, SpellbookType.SPELLBOOK_CHAMPION, owner);
            SetSpellToolTipVar(10f, 2, 0, SpellSlotType.PassiveSpellSlot, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }
    }
}

namespace Buffs
{
    public class SeismicShardBuff : BuffScript
    {
        private readonly float stolen;

        public SeismicShardBuff(float stolen = 0)
        {
            this.stolen = stolen;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "SeismicShard",
            BuffTextureName = "Malphite_SeismicShard.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnActivate()
        {
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnUpdateStats()
        {
            IncFlatMovementSpeedMod(owner, -stolen);
        }
    }

    public class SeismicShardHaste : BuffScript
    {
        private readonly float stolen;

        public SeismicShardHaste(float stolen = 0)
        {
            this.stolen = stolen;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SeismicShardBuff",
            BuffTextureName = "Malphite_SeismicShard.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatMovementSpeedMod(owner, stolen);
        }
    }

    public class ObduracyBuff : BuffScript
    {
        private readonly float percent;
        private float bonusAttack;
        private float bonusArmor;

        public ObduracyBuff(float percent = 0)
        {
            this.percent = percent;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "root", "R_thumb_b", "L_finger_b" },
            AutoBuffActivateEffect = new[] { "Malphite_Enrage_glow.troy", "Malphite_Enrage_buf.troy", "Malphite_Enrage_buf.troy" },
            BuffName = "MalphiteDamageBuff",
            BuffTextureName = "Malphite_BrutalStrikes.dds",
        };

        public override void OnActivate()
        {
            bonusAttack = GetTotalAttackDamage(owner) * percent;
            bonusArmor = GetArmor(owner) * percent;
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, 1, true);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, true);
        }

        public override void OnUpdateStats()
        {
            IncFlatPhysicalDamageMod(owner, bonusAttack);
            IncFlatArmorMod(owner, bonusArmor);
        }
    }

    public class LandslideDebuff : BuffScript
    {
        private readonly float attackSpeedMod;

        public LandslideDebuff(float attackSpeedMod = 0)
        {
            this.attackSpeedMod = attackSpeedMod;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "L_hand", "R_hand" },
            AutoBuffActivateEffect = new[] { "Landslide_buf.troy", "Landslide_buf.troy" },
            BuffName = "LandslideDebuff",
            BuffTextureName = "Malphite_GroundSlam.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeAttackSpeedMod(owner, attackSpeedMod);
        }
    }

    public class MalphiteCleave : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MalphiteCleave",
            BuffTextureName = "Malphite_BrutalStrikes.dds",
            IsDeathRecapSource = true,
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (ApiFunctionManager.IsStructure(target) || damageSource != DamageSource.DAMAGE_SOURCE_ATTACK
                || hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss)
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel((ObjAIBase)owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            float cleave = damageAmount * (((ObjAIBase)owner).Spells.W.Data.Effect1Amount[rank] / 100f);
            bool enraged = SpellBuffCount(owner, nameof(ObduracyBuff), (ObjAIBase)owner) > 0;
            string hitFx = enraged ? "MalphiteCleaveEnragedHit.troy" : "MalphiteCleaveHit.troy";
            SpellEffectCreate(out _, out _, hitFx, default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
            foreach (var unit in GetUnitsInArea((ObjAIBase)owner, target.Position3D, 325,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (unit == target || unit is BaseTurret)
                {
                    continue;
                }
                if (DistanceBetweenObjects(owner, unit) >= 200 || !IsInFront(owner, unit))
                {
                    continue;
                }
                ApplyDamage((ObjAIBase)owner, unit, cleave, damageType, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, (ObjAIBase)owner);
                SpellEffectCreate(out _, out _, hitFx, default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }
        }
    }

    public class UFSlash : BuffScript
    {
        private readonly Vector3 targetPos;
        private readonly float damage;
        private readonly float knockup;
        private readonly float speed;
        private bool landed;

        public UFSlash(Vector3 targetPos = default, float damage = 0, float knockup = 1.5f, float speed = 1000f)
        {
            this.targetPos = targetPos;
            this.damage = damage;
            this.knockup = knockup;
            this.speed = speed;
        }

        public override void OnActivate()
        {
            PlayAnimation("Spell4", 0, owner, true, false, true);
            Move(owner, targetPos, speed, 0, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 0);
            SpellEffectCreate(out _, out _, "UnstoppableForce_cas.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            UnlockAnimation(owner, false);
            SpellBuffRemove(owner, nameof(UnstoppableForceMarker), (ObjAIBase)owner, 0);
        }

        public override void OnMoveEnd()
        {
            SpellBuffRemoveCurrent(owner);
        }

        public override void OnMoveSuccess()
        {
            if (landed)
            {
                return;
            }
            landed = true;
            foreach (var unit in GetUnitsInArea((ObjAIBase)owner, owner.Position3D, 300,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                BreakSpellShields(unit);
                SpellEffectCreate(out _, out _, "UnstoppableForce_tar.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
                ApplyDamage((ObjAIBase)owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, (ObjAIBase)owner);
                AddBuff((ObjAIBase)owner, unit, new UnstoppableForceStun(), 1, 1, knockup,
                    BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
            }
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class UnstoppableForceMarker : BuffScript
    {
        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            return type is not (BuffType.SNARE or BuffType.CHARM or BuffType.SLOW or BuffType.FEAR
                or BuffType.SLEEP or BuffType.STUN or BuffType.TAUNT or BuffType.SUPPRESSION or BuffType.SILENCE
                or BuffType.KNOCKUP or BuffType.KNOCKBACK);
        }
    }

    public class UnstoppableForceStun : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "UnstoppableForce_stun.troy" },
            BuffName = "UnstoppableForceStun",
            BuffTextureName = "Malphite_UnstoppableForce.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup" },
        };

        public override void OnActivate()
        {
            Vector3 position = GetUnitPosition(owner);
            position.X += 40f;
            position.Z += 40f;
            Move(owner, position, 100, 20, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 100);
            SetStunned(owner, true);
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnDeactivate(bool expired)
        {
            SetStunned(owner, false);
        }

        public override void OnUpdateStats()
        {
            SetStunned(owner, true);
        }
    }

    public class MalphiteShield : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MalphiteShield",
            BuffTextureName = "Malphite_GraniteShield.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            SetBuffToolTipVar(1, MathF.Floor(GetMaxHealth(owner) * 0.1f));
            SetBuffToolTipVar(2, 10f);
        }
    }

    public class MalphiteShieldEffect : BuffScript
    {
        private float shieldHealth;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MalphiteObduracyEffect",
            BuffTextureName = "Malphite_GraniteShield.dds",
            NonDispellable = true,
            OnPreDamagePriority = 3,
            DoOnPreDamageInExpirationOrder = true,
        };

        public override void OnActivate()
        {
            shieldHealth = GetMaxHealth(owner) * 0.1f;
            SpellBuffRemove(owner, nameof(MalphiteShieldRemoval), (ObjAIBase)owner, 0);
            IncreaseShield(owner, shieldHealth, true, true);
        }

        // 10s without damage tops the shield back up, also when only part of it was spent.
        public override void OnUpdateActions()
        {
            float full = GetMaxHealth(owner) * 0.1f;
            if (shieldHealth < full && SpellBuffCount(owner, nameof(MalphiteShieldBeenHit), (ObjAIBase)owner) == 0)
            {
                IncreaseShield(owner, full - shieldHealth, true, true);
                shieldHealth = full;
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (shieldHealth > 0)
            {
                RemoveShield(owner, shieldHealth, true, true);
            }
            AddBuff((ObjAIBase)owner, owner, new MalphiteShieldRemoval(), 1, 1, 3,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            AddBuff((ObjAIBase)owner, owner, new MalphiteShieldBeenHit(), 1, 1, 10,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            if (shieldHealth <= 0 || damageAmount <= 0)
            {
                return;
            }
            float absorbed = System.Math.Min(shieldHealth, damageAmount);
            shieldHealth -= absorbed;
            damageAmount -= absorbed;
            ReduceShield(owner, absorbed, true, true);
            if (shieldHealth <= 0)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class MalphiteShieldBeenHit : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MalphiteShieldBeenHit",
            BuffTextureName = "Malphite_GraniteShield.dds",
        };
    }

    public class MalphiteShieldRemoval : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "root" },
            AutoBuffActivateEffect = new[] { "Obduracy_off.troy" },
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }
}

namespace CharScripts
{
    public class CharScriptMalphite : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [3, 2, 0, 1]; // R -> E -> Q -> W
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.22f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        private float nextPulse;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.MalphiteShield(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.MalphiteShieldEffect(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnUpdateActions()
        {
            if (GetGameTime() < nextPulse)
            {
                return;
            }
            nextPulse = GetGameTime() + 0.5f;
            if (SpellBuffCount(owner, nameof(Buffs.MalphiteShieldBeenHit), owner) == 0
                && SpellBuffCount(owner, nameof(Buffs.MalphiteShieldEffect), owner) == 0)
            {
                AddBuff(owner, owner, new Buffs.MalphiteShieldEffect(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
            int wRank = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (wRank > 0)
            {
                AddBuff(owner, owner, new Buffs.MalphiteCleave(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            int eRank = GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (eRank > 0)
            {
                eRank = System.Math.Clamp(eRank, 1, 5);
                float armorDamage = GetArmor(owner) * (owner.Spells.E.Data.Effect3Amount[eRank] / 100f);
                SetSpellToolTipVar(armorDamage, 1, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
                SetSpellToolTipVar(GetFlatMagicDamageMod(owner) * 0.2f, 2, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageAmount > 0)
            {
                AddBuff(owner, owner, new Buffs.MalphiteShieldBeenHit(), 1, 1, 10, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
