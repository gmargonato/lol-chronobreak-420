// Patch 4.20 Gold Standard — Blitzcrank
// Verified against Blitzcrank.ini, RocketGrab.ini, Overdrive.ini, PowerFist.ini, StaticField.ini, and 4.20 tooltips.
using System;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Q — Rocket Grab (fires ExtraSpell1: RocketGrabMissile)
    public class RocketGrab : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units, Delay: 0.25f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void SelfExecute()
        {
            Vector3 targetPos = GetSpellTargetPos(spell);
            FaceDirection(owner, targetPos);
            targetPos = GetPointByUnitFacingOffset(owner, 925f, 0f);
            SpellCast(owner, default, targetPos, targetPos, 0, SpellSlotType.ExtraSlots, level, true, false, false, false, false, false);
        }
    }

    // ExtraSpell1 — Rocket Grab missile
    public class RocketGrabMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (GetStealthed(target) && target is not Champion && !CanSeeTarget(owner, target))
            {
                return;
            }

            var qData = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float damage = qData.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * qData.Coefficient;

            float distance = DistanceBetweenObjects(target, attacker);
            float pullTime = Math.Max(0.15f, distance / 1800f);

            SpellEffectCreate(out EffectEmitter chainVfx, out _, "FistReturn_mis.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, "head", default, owner, "R_hand", default, false, false, false, false, false);
            AddBuff((ObjAIBase)target, attacker, new Buffs.RocketGrabMissile(chainVfx), 1, 1, pullTime, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            BreakSpellShields(target);
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            ApplyStun(attacker, target, 0.5f);
            AddBuff(attacker, target, new Buffs.RocketGrab2(), 1, 1, Math.Max(0.5f, pullTime), BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);

            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // W — Overdrive (8s MS + AS boost)
    public class Overdrive : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            SpellFXOverrideSkins = new[] { "PiltoverCustomsBlitz" },
        };

        public override void SelfExecute()
        {
            var data = spell.Data;
            int rank = Math.Clamp(level, 1, 5);
            float moveSpeedMod = data.Effect1Amount[rank] / 100f;
            float attackSpeedMod = data.Effect2Amount[rank] / 100f;
            AddBuff(owner, owner, new Buffs.Overdrive(attackSpeedMod, moveSpeedMod), 1, 1, 8f, BuffAddType.RENEW_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }

    // E — Power Fist (AA reset dealing 2x total AD + knockup)
    public class PowerFist : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Peel;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            float baseCooldown = spell.Data.Cooldown[rank];
            AddBuff(owner, owner, new Buffs.PowerFist(baseCooldown), 1, 1, 10f, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SetSlotSpellCooldownTime(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0f);
        }
    }

    // ExtraSpell2 — Power Fist empowered attack
    public class PowerFistAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            float totalAd = GetTotalAttackDamage(owner);
            ApplyDamage(attacker, target, totalAd, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
        }
    }

    // R — Static Field (Active AoE magic dmg + 0.5s silence; passive lightning while off CD)
    public class StaticField : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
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
            SpellBuffRemove(owner, nameof(Buffs.StaticField), owner, 0);

            var data = spell.Data;
            int rank = Math.Clamp(level, 1, 3);
            float damage = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient2;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 600f;

            SpellEffectCreate(out _, out _, "StaticField_nova.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                if (ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }

                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                ApplySilence(attacker, unit, 0.5f);
            }
        }
    }
}

namespace Buffs
{
    public class ManaBarrierIcon : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ManaBarrierIcon",
            BuffTextureName = "Blitzcrank_ManaBarrier.dds",
            NonDispellable = true,
            OnPreDamagePriority = 8,
            PersistsThroughDeath = true,
        };

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            float currentHealth = GetHealth(owner, PrimaryAbilityResourceType.MANA);
            float maxHealth = GetMaxHealth(owner, PrimaryAbilityResourceType.MANA);
            if (maxHealth <= 0f || damageAmount <= 0f)
            {
                return;
            }

            float remainingHealth = currentHealth - damageAmount;
            float percentRemaining = remainingHealth / maxHealth;

            if (percentRemaining < 0.2f
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.ManaBarrier)) == 0
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.ManaBarrierCooldown)) == 0)
            {
                float curMana = GetPAR(owner, PrimaryAbilityResourceType.MANA);
                float manaShield = curMana * 0.5f;
                if (manaShield > 0f)
                {
                    float thresholdHealth = 0.2f * maxHealth;
                    float damageToLetThrough = Math.Max(0f, currentHealth - thresholdHealth);
                    float damageToBlock = Math.Max(0f, damageAmount - damageToLetThrough);

                    if (manaShield > damageToBlock)
                    {
                        damageAmount -= damageToBlock;
                        float remainingShield = manaShield - damageToBlock;
                        SpellEffectCreate(out _, out _, "SteamGolemShield_hit.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
                        AddBuff((ObjAIBase)owner, owner, new Buffs.ManaBarrier(remainingShield), 1, 1, 10f, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                    }
                    else
                    {
                        damageAmount -= manaShield;
                        SpellEffectCreate(out _, out _, "SteamGolemShield_hit.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
                    }
                }
                // 90 s in 4.20; no ability may exceed 60 s.
                AddBuff((ObjAIBase)owner, owner, new Buffs.ManaBarrierCooldown(), 1, 1, 60f, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }
    }

    public class ManaBarrier : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ManaBarrier",
            BuffTextureName = "Blitzcrank_ManaBarrier.dds",
            NonDispellable = true,
            DoOnPreDamageInExpirationOrder = true,
        };

        private float manaShield;
        private EffectEmitter shieldVfx;

        public ManaBarrier(float manaShield = 0f)
        {
            this.manaShield = manaShield;
        }

        public override void OnActivate()
        {
            SpellEffectCreate(out shieldVfx, out _, "SteamGolemShield.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            IncreaseShield(owner, manaShield, true, true);
        }

        public override void OnDeactivate(bool expired)
        {
            if (shieldVfx != null)
            {
                SpellEffectRemove(shieldVfx);
            }
            if (manaShield > 0f)
            {
                RemoveShield(owner, manaShield, true, true);
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            float oldShield = manaShield;
            TeamId teamID = GetTeamID_CS(owner);
            if (manaShield >= damageAmount)
            {
                manaShield -= damageAmount;
                damageAmount = 0f;
                ReduceShield(owner, oldShield - manaShield, true, true);
                SpellEffectCreate(out _, out _, "SteamGolemShield_hit.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            }
            else
            {
                damageAmount -= manaShield;
                manaShield = 0f;
                ReduceShield(owner, oldShield, true, true);
                SpellEffectCreate(out _, out _, "SteamGolemShield_hit.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class ManaBarrierCooldown : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ManaBarrierCooldown",
            BuffTextureName = "Blitzcrank_ManaBarrier.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class RocketGrabSelfRoot : BuffScript
    {
        public override void OnActivate()
        {
            SetCanMove(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetCanMove(owner, false);
        }
    }

    public class RocketGrabMissile : BuffScript
    {
        private readonly EffectEmitter particleID;

        public RocketGrabMissile(EffectEmitter particleID = default)
        {
            this.particleID = particleID;
        }

        public override void OnDeactivate(bool expired)
        {
            if (particleID != null)
            {
                SpellEffectRemove(particleID);
            }
        }
    }

    public class RocketGrab2 : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RocketGrab",
            BuffTextureName = "Blitzcrank_RocketGrab.dds",
        };

        public override void OnActivate()
        {
            Vector3 landPos = GetUnitPosition(attacker);
            SetCanAttack(owner, false);
            SetCanMove(owner, false);
            SetCanCast(owner, false);
            Move(owner, landPos, 1800f, 5f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 0f, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            SetCanMove(owner, true);
            if (owner is Champion)
            {
                IssueOrder(attacker, OrderType.AttackTo, default, owner);
            }
        }

        public override void OnMoveEnd()
        {
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class Overdrive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Overdrive",
            BuffTextureName = "Blitzcrank_Overdrive.dds",
        };

        private readonly float attackSpeedMod;
        private readonly float moveSpeedMod;
        private int skinId;
        private EffectEmitter classicOverdrive;
        private EffectEmitter wheelOne;
        private EffectEmitter wheelTwo;
        private readonly EffectEmitter[] pipes = new EffectEmitter[8];

        public Overdrive(float attackSpeedMod = 0f, float moveSpeedMod = 0f)
        {
            this.attackSpeedMod = attackSpeedMod;
            this.moveSpeedMod = moveSpeedMod;
        }

        public override void OnActivate()
        {
            skinId = GetSkinID(owner);
            SpellEffectCreate(out classicOverdrive, out _, "Overdrive_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            if (skinId == 4)
            {
                string[] bones =
                {
                    "BUFFBONE_CSTM_PIPE_L_1", "BUFFBONE_CSTM_PIPE_L_2", "BUFFBONE_CSTM_PIPE_L_3", "BUFFBONE_CSTM_PIPE_L_4",
                    "BUFFBONE_CSTM_PIPE_R_1", "BUFFBONE_CSTM_PIPE_R_2", "BUFFBONE_CSTM_PIPE_R_3", "BUFFBONE_CSTM_PIPE_R_4"
                };
                for (int i = 0; i < bones.Length; i++)
                {
                    SpellEffectCreate(out pipes[i], out _, "SteamGolem_Piltover_Overdrive.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, bones[i], default, owner, default, default, false, false, false, false, false);
                }
                SpellEffectCreate(out wheelOne, out _, "SteamGolem_Piltover_Overdrive_Tires.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "BL_wheel", default, owner, default, default, false, false, false, false, false);
                SpellEffectCreate(out wheelTwo, out _, "SteamGolem_Piltover_Overdrive_Tires.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "BR_wheel", default, owner, default, default, false, false, false, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (classicOverdrive != null) SpellEffectRemove(classicOverdrive);
            if (skinId == 4)
            {
                for (int i = 0; i < pipes.Length; i++)
                {
                    if (pipes[i] != null) SpellEffectRemove(pipes[i]);
                }
                if (wheelOne != null) SpellEffectRemove(wheelOne);
                if (wheelTwo != null) SpellEffectRemove(wheelTwo);
            }
        }

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, moveSpeedMod);
            IncPercentAttackSpeedMod(owner, attackSpeedMod);
        }
    }

    public class PowerFist : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "R_hand", "L_hand" },
            AutoBuffActivateEffect = new[] { "Powerfist_buf.troy", "Powerfist_buf.troy" },
            BuffName = "PowerFist",
            BuffTextureName = "Blitzcrank_PowerFist.dds",
            IsDeathRecapSource = true,
        };

        private readonly float baseCooldown;

        public PowerFist(float baseCooldown = 9f)
        {
            this.baseCooldown = baseCooldown;
        }

        public override void OnActivate()
        {
            SealSpellSlot(2, SpellSlotType.SpellSlots, (ObjAIBase)owner, true, SpellbookType.SPELLBOOK_CHAMPION);
            SetDodgePiercing(owner, true);
            CancelAutoAttack(owner, true);
            OverrideAutoAttack(1, SpellSlotType.ExtraSlots, owner, 1, true);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, true);
            float newCooldown = baseCooldown * (1f + GetPercentCooldownMod(owner));
            SetSlotSpellCooldownTime((ObjAIBase)owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, Math.Max(0f, newCooldown));
            SealSpellSlot(2, SpellSlotType.SpellSlots, (ObjAIBase)owner, false, SpellbookType.SPELLBOOK_CHAMPION);
            SetDodgePiercing(owner, false);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                return;
            }

            // A blinded swing spends the fist without the bonus or the knockup.
            if (hitResult is HitResult.HIT_Miss or HitResult.HIT_Dodge)
            {
                SpellBuffRemove(owner, nameof(Buffs.PowerFist), (ObjAIBase)owner, 0);
                return;
            }

            damageAmount += GetTotalAttackDamage(owner);
            if (target is ObjAIBase && target is not BaseTurret && target is not ObjBuilding)
            {
                BreakSpellShields(target);
                AddBuff((ObjAIBase)owner, target, new Buffs.PowerFistSlow(), 1, 1, 1f, BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
            }
            SpellBuffRemove(owner, nameof(Buffs.PowerFist), (ObjAIBase)owner, 0);
        }
    }

    public class PowerFistSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PowerFistSlow",
            BuffTextureName = "Blitzcrank_PowerFist.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup" },
        };

        public override void OnActivate()
        {
            Vector3 bouncePos = GetRandomPointInAreaUnit(owner, 80f, 80f);
            Move(owner, bouncePos, 90f, 20f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 80f, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
            ApplyAssistMarker(attacker, owner, 10);
            SpellEffectCreate(out _, out _, "Powerfist_tar.troy", default, GetTeamID_CS(attacker), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "head", default, owner, default, default, true, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
        }
    }

    public class StaticField : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "weapon" },
            AutoBuffActivateEffect = new[] { "StaticField_ready.troy" },
            BuffName = "StaticField",
            BuffTextureName = "Blitzcrank_StaticField.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private float lastTimeExecuted;

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(2.5f, ref lastTimeExecuted, true))
            {
                if (IsDead(owner))
                {
                    SpellBuffRemoveCurrent(owner);
                    return;
                }

                var ai = (ObjAIBase)owner;
                int rank = GetSlotSpellLevel(ai, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (rank < 1)
                {
                    return;
                }

                var data = ai.Spells.R.Data;
                float damage = data.Effect1Amount[Math.Clamp(rank, 1, 3)] + GetFlatMagicDamageMod(owner) * data.Coefficient;
                TeamId teamID = GetTeamID_CS(owner);

                foreach (AttackableUnit unit in GetRandomUnitsInArea(ai, owner.Position3D, 450f,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, 99, default, true))
                {
                    // One bolt per tick, on a random unit it can actually hurt.
                    if (!ApiFunctionManager.IsWard(unit) && CanSeeTarget(owner, unit))
                    {
                        ApplyDamage(ai, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, ai);
                        SpellEffectCreate(out _, out _, "StaticField_tar.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, unit, false, unit, default, default, unit, default, default, true, false, false, false, false);
                        break;
                    }
                }
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptBlitzcrank : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [0, 2, 3];    // Q -> E -> R; exclude W
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.25f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.30f;

        private float lastTooltipUpdate;

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.ManaBarrierIcon(), 1, 1, 25000f, BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnUpdateActions()
        {
            int rLevel = GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (!IsDead(owner) && rLevel > 0)
            {
                float rCooldown = GetSlotSpellCooldownTime(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (rCooldown <= 0f && GetBuffCountFromCaster(owner, owner, nameof(Buffs.StaticField)) == 0)
                {
                    AddBuff(owner, owner, new Buffs.StaticField(), 1, 1, 25000f, BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
                }
            }

            if (ExecutePeriodically(1f, ref lastTooltipUpdate, true))
            {
                SetSpellToolTipVar(GetFlatMagicDamageMod(owner), 1, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            }
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (GetSpellName(spell) == nameof(Spells.RocketGrab))
            {
                AddBuff(owner, owner, new Buffs.RocketGrabSelfRoot(), 1, 1, 0.5f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
