#nullable enable
// Patch 4.20 Gold Standard implementation for Tristana.
// Numbers come from 4.20 spell data (RapidFire, RocketJump, DetonatingShot, BusterShot)
// and fontconfig_en_US.txt.
// EffectNAmount is 1-based (index 0 is Level0).
using System;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class TristanaKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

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

    // Q — Rapid Fire.
    // 5s Attack Speed steroid (Effect1Amount: 30/50/70/90/110% in 4.20 INI), 0 mana cost.
    public class RapidFire : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            float bonusAs = spell.Data.Effect1Amount[rank] / 100f;

            SpellEffectCreate(out _, out _, "RapidFire_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            AddBuff(owner, owner, new Buffs.RapidFire(bonusAs), 1, 1, 5.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // W — Rocket Jump.
    // Leaps to target location (900 range), deals 70/115/160/205/250 (+0.8 AP) magic damage + 60% slow for 1/1.5/2/2.5/3s.
    // Resets CD on champion kill or assist (handled in CharScriptTristana).
    public class RocketJump : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slowDuration = data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : (0.5f + 0.5f * rank);

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = TristanaKit.ClampPoint(start, GetCastSpellTargetPos(spell), 900f);
            FaceDirection(owner, targetPos);

            SpellEffectCreate(out _, out _, "tristana_rocketJump_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            Move(owner, targetPos, 1150f, 35f, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 0, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            AddBuff(owner, owner, new Buffs.RocketJump(damage, slowDuration), 1, 1, 2.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // E — Explosive Shot (DetonatingShot).
    // Passive (in CharScriptTristana): enemies killed by basic attacks explode for 50/75/100/125/150 (+0.25 AP) magic dmg.
    // Active: 5s magic DoT dealing 80/125/170/215/260 (+1.0 AP) total magic dmg + 50% Grievous Wounds.
    public class DetonatingShot : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || TristanaKit.IsBuilding(target))
            {
                return;
            }

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float totalDamage = data.Effect3Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            BreakSpellShields(target);

            SpellEffectCreate(out _, out _, "tristana_explosiveShot_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            SpellEffectCreate(out _, out _, "tristana_explosiveShot_unit_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            AddBuff(owner, target, new Buffs.DetonatingShot(totalDamage / 5f), 1, 1, 5.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
            AddBuff(owner, target, new Buffs.DetonatingShotGrievousWounds(), 1, 1, 5.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }
    }

    // R — Buster Shot.
    // Single-target 300/400/500 (+1.5 AP) magic nuke + AoE knockback (600/800/1000 distance) to target and enemies within 200.
    public class BusterShot : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || TristanaKit.IsBuilding(target))
            {
                return;
            }

            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float knockbackDist = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : (400f + 200f * rank);

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);

            SpellEffectCreate(out _, out _, "BusterShot_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            Vector3 origin = owner.Position3D;
            Vector3 impactPos = target.Position3D;

            // Knock back primary target and surrounding enemies within 200 range.
            AddBuff(owner, target, new Buffs.BusterShotKnockback(origin, knockbackDist), 1, 1, 0.75f,
                BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, impactPos, 200f, TristanaKit.Enemies, default, true))
            {
                if (unit.NetId == target.NetId || unit.Stats.IsDead || TristanaKit.IsBuilding(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                AddBuff(owner, unit, new Buffs.BusterShotKnockback(origin, knockbackDist), 1, 1, 0.75f,
                    BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
                SpellEffectCreate(out _, out _, "tristana_busterShot_unit_impact.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }
        }
    }
}

namespace Buffs
{
    public class RapidFire : BuffScript
    {
        private readonly float bonusAs;

        public RapidFire(float bonusAs = 0.3f)
        {
            this.bonusAs = bonusAs;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            // The client shows RapidFire_buf on her weapon by itself.
            BuffName = "RapidFire",
            BuffTextureName = "Tristana_RapidFire.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, bonusAs);
        }
    }

    public class RocketJump : BuffScript
    {
        private readonly float damage;
        private readonly float slowDuration;
        private bool landed;

        public RocketJump(float damage = 70f, float slowDuration = 1.0f)
        {
            this.damage = damage;
            this.slowDuration = slowDuration;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RocketJump",
            BuffTextureName = "Tristana_RocketJump.dds",
        };

        // The jump replaces the pose of the cast.
        public override void OnActivate() => owner.PlayAnimation("Spell2", 0, speedScale: 1, flags: AnimationFlags.Lock);

        // The landing waits for OnDeactivate: effects created before it end together with this buff.
        public override void OnDeactivate(bool expired)
        {
            owner.StopAnimation("Spell2", fade: true);
            if (landed)
            {
                Land();
            }
        }

        public override void OnMoveSuccess() => EndJump();

        public override void OnMoveEnd() => EndJump();

        private void EndJump()
        {
            if (!landed)
            {
                landed = true;
                SpellBuffRemoveCurrent(owner);
            }
        }

        private void Land()
        {
            if (owner is not ObjAIBase tristana)
            {
                return;
            }

            SpellEffectCreate(out _, out _, "tristana_rocketJump_land.troy", default, GetTeamID_CS(tristana), 270, 0,
                TeamId.TEAM_UNKNOWN, default, tristana, false, default, default, tristana.Position3D, default, default, tristana.Position3D, true, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(tristana, tristana.Position3D, 270f, Spells.TristanaKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || Spells.TristanaKit.IsBuilding(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(tristana, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, tristana);
                AddBuff(tristana, unit, new RocketJumpSlow(), 1, 1, slowDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                SpellEffectCreate(out _, out _, "tristana_rocketJump_unit_tar.troy", default, GetTeamID_CS(tristana), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, tristana, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }
        }
    }

    public class RocketJumpSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RocketJumpSlow",
            BuffTextureName = "Tristana_RocketJump.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -0.6f);
        }
    }

    public class DetonatingShot : BuffScript
    {
        private readonly float tickDamage;
        private float lastTickTime;
        private EffectEmitter? fx;

        public DetonatingShot(float tickDamage = 16f)
        {
            this.tickDamage = tickDamage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DetonatingShot",
            BuffTextureName = "Tristana_ExplosiveShot.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "DetonatingShot_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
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
            if (ExecutePeriodically(1.0f, ref lastTickTime, true) && attacker != null && !owner.Stats.IsDead)
            {
                ApplyDamage(attacker, owner, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST, 1, 0, 0, false, false, attacker);
            }
        }
    }

    public class DetonatingShotGrievousWounds : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "head" },
            AutoBuffActivateEffect = new[] { "ExplosiveShot_buf.troy" },
            BuffName = "Internal_50MS",
            BuffTextureName = "Tristana_ExplosiveShot.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentHPRegenMod(owner, -0.5f);
        }
    }

    public class BusterShotKnockback : BuffScript
    {
        private readonly Vector3 origin;
        private readonly float distance;

        public BusterShotKnockback(Vector3 origin = default, float distance = 600f)
        {
            this.origin = origin;
            this.distance = distance;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BusterShotKnockback",
            BuffTextureName = "Tristana_BusterShot.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup" },
        };

        public override void OnActivate()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
            Vector3 away = origin == default && attacker != null ? attacker.Position3D : origin;
            MoveAway(owner, away, 1400f, 15f, distance, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 0, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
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
}

namespace CharScripts
{
    public class CharScriptTristana : CharScript
    {
        public override string? BotCombatStyle => "Marksman";
        public override int[]? BotOffenseOrder => [2, 0, 3]; // E -> Q -> R; W (Rocket Jump) omitted from offense
        public override int[]? BotSkillOrder => [2, 0, 1];
        public override float BotManaReserve => 0.16f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnUpdateStats()
        {
            // Passive — Draw a Bead: +9 attack range per level after level 1 (550 -> 703 at level 18).
            int lvl = Math.Clamp(GetLevel(owner), 1, 18);
            float bonusRange = (lvl - 1) * 9f;
            if (bonusRange > 0f)
            {
                IncFlatAttackRangeMod(owner, bonusRange);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            // W reset on champion kill.
            if (target is Champion)
            {
                ResetRocketJump();
            }

            // E passive — Explosive Shot: enemies killed explode for 50/75/100/125/150 (+0.25 AP) magic damage.
            int eRank = GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (eRank > 0 && !Spells.TristanaKit.IsBuilding(target))
            {
                int rank = Math.Clamp(eRank, 1, 5);
                var data = owner.Spells.E.Data;
                float apCoeff = data.Coefficient2 > 0f ? data.Coefficient2 : 0.25f;
                float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * apCoeff;
                Vector3 pos = target.Position3D;

                SpellEffectCreate(out _, out _, "tristana_explosiveShot_tar.troy", default, GetTeamID_CS(owner), 300, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos, default, default, pos, true, false, false, false, false);

                foreach (AttackableUnit unit in GetUnitsInArea(owner, pos, 300f, Spells.TristanaKit.Enemies, default, true))
                {
                    if (unit.NetId == target.NetId || unit.Stats.IsDead || Spells.TristanaKit.IsBuilding(unit))
                    {
                        continue;
                    }
                    ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                }
            }
        }

        public override void OnAssist(ObjAIBase killer, AttackableUnit target)
        {
            if (target is Champion)
            {
                ResetRocketJump();
            }
        }

        private void ResetRocketJump()
        {
            int wRank = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (wRank > 0)
            {
                SetSlotSpellCooldownTimeVer2(0f, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            }
        }
    }
}
