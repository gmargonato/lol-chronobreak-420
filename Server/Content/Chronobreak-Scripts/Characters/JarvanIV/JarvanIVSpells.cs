#nullable enable
// Patch 4.20 Gold Standard implementation for Jarvan IV.
// Numbers come from 4.20 spell data (JarvanIVDragonStrike, JarvanIVGoldenAegis, JarvanIVDemacianStandard, JarvanIVCataclysm).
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
    internal static class JarvanIVKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static bool IsStructureOrWard(AttackableUnit target) =>
            ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target);

        // Patch 4.20 Martial Cadence per-target cooldown: 10s (lv 1-6), 8s (lv 7-12), 6s (lv 13-18).
        public static float GetMartialCadenceCooldown(ObjAIBase j4)
        {
            int lvl = GetLevel(j4);
            if (lvl >= 13) return 6f;
            if (lvl >= 7) return 8f;
            return 10f;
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

    // ExtraSpell1 (slot 0) — Martial Cadence empowered basic attack.
    // Deals +10% target's current HP as bonus physical damage (max 400). Per-target CD 10/8/6s.
    public class JarvanIVMartialCadenceAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            DoesntBreakShields = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            float baseDmg = GetTotalAttackDamage(owner);
            ApplyDamage(owner, target, baseDmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, owner);

            // The engine already zeroes a dodged or missed hit; the proc and its cooldown must not happen either.
            if (hitResult is not (HitResult.HIT_Dodge or HitResult.HIT_Miss) && !JarvanIVKit.IsStructureOrWard(target) &&
                GetBuffCountFromCaster(target, owner, nameof(Buffs.JarvanIVMartialCadenceCheck)) == 0)
            {
                float bonusDmg = Math.Min(400f, GetHealth(target, PrimaryAbilityResourceType.MANA) * 0.10f);
                if (bonusDmg > 0f)
                {
                    ApplyDamage(owner, target, bonusDmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, owner);
                }

                float cd = JarvanIVKit.GetMartialCadenceCooldown(owner);
                AddBuff(owner, target, new Buffs.JarvanIVMartialCadenceCheck(), 1, 1, cd,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }

            // Not cancelled: that would cut off the swing and start the next attack at once.
            RemoveOverrideAutoAttack(owner, false);
        }
    }

    // Q — Dragon Strike (JarvanIVDragonStrike).
    // Line physical damage: 70/115/160/205/250 (+1.2 Bonus AD) + 10/14/18/22/26% Armor shred for 3s.
    // Hitting own Demacian Standard pulls Jarvan to the flag, knocking up enemies in his path for 0.75s.
    public class JarvanIVDragonStrike : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Range: 770f, Radius: 70f, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 0.4f);

        private AttackableUnit? FindOwnFlag(float maxDist)
        {
            foreach (var u in GetUnitsInArea(owner, owner.Position3D, maxDist,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectMinions | SpellDataFlags.AffectUntargetable | SpellDataFlags.NotAffectSelf, default, true))
            {
                if (!u.Stats.IsDead && GetBuffCountFromCaster(u, owner, nameof(Buffs.JarvanIVDemacianStandard)) > 0)
                {
                    return u;
                }
            }
            return null;
        }

        public override Vector2? BotAim(AttackableUnit target)
        {
            if (target is not Champion c) return null;
            var flag = FindOwnFlag(820f);
            if (flag == null) return null;
            if (Vector2.Distance(flag.Position, c.Position) <= 240f)
            {
                return flag.Position;
            }
            return null;
        }

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return null;
            var flag = FindOwnFlag(820f);
            if (flag == null || Vector2.Distance(flag.Position, c.Position) > 240f) return null;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            foreach (var obj in GetUnitsInArea(owner, flag.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && Vector2.Distance(t.Position, flag.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.60f && targetHp > 0.30f) return false;
                }
            }
            return true;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastTime = 0.4f,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            FaceDirection(owner, targetPos);

            Vector3 damageCenter = GetPointByUnitFacingOffset(owner, 425f, 0f);
            float bonusAd = GetFlatPhysicalDamageMod(owner);
            float dmg = data.Effect1Amount[rank] + bonusAd * data.Coefficient;
            float armorShred = -data.Effect2Amount[rank] / 100f;

            foreach (AttackableUnit unit in GetUnitsInRectangle(owner, damageCenter, 68f, 360f,
                JarvanIVKit.Enemies | SpellDataFlags.NotAffectSelf, default, true))
            {
                if (JarvanIVKit.IsStructureOrWard(unit))
                {
                    continue;
                }
                if (GetStealthed(unit) && unit is not Champion && !CanSeeTarget(owner, unit))
                {
                    continue;
                }

                BreakSpellShields(unit);
                ApplyDamage(owner, unit, dmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                AddBuff(owner, unit, new Buffs.JarvanIVDragonStrikeDebuff(armorShred), 1, 1, 3f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
                SpellEffectCreate(out _, out _, "JarvanDragonStrike_hit.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                    default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }

            // E-Q Combo: check if lance hits Jarvan's own Demacian Standard flag.
            foreach (AttackableUnit unit in GetUnitsInRectangle(owner, damageCenter, 150f, 425f,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectMinions | SpellDataFlags.AffectUntargetable | SpellDataFlags.NotAffectSelf, default, true))
            {
                if (GetBuffCountFromCaster(unit, owner, nameof(Buffs.JarvanIVDemacianStandard)) > 0)
                {
                    Vector3 flagPos = GetUnitPosition(unit);
                    AddBuff(owner, owner, new Buffs.JarvanIVDragonStrikeDash(flagPos), 1, 1, 0.75f,
                        BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                    SpellEffectCreate(out _, out _, "JarvanDemacianStandard_flag_hit.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                        default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
                    break;
                }
            }
        }
    }

    // W — Golden Aegis (JarvanIVGoldenAegis).
    // 5s shield: 50/90/130/170/210 (+20/30/40/50/60 per nearby enemy champ within 525 range) + 2s 15/20/25/30/35% slow.
    public class JarvanIVGoldenAegis : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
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
            float baseShield = data.Effect1Amount[rank];
            float slowPct = -data.Effect2Amount[rank] / 100f;
            float bonusPerChamp = data.Effect3Amount[rank];

            int enemyChamps = 0;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 525f, JarvanIVKit.Enemies, default, true))
            {
                if (JarvanIVKit.IsStructureOrWard(unit))
                {
                    continue;
                }
                if (unit is Champion)
                {
                    enemyChamps++;
                }
                BreakSpellShields(unit);
                AddBuff(owner, unit, new Buffs.JarvanIVGoldenAegisSlow(slowPct), 1, 1, 2f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }

            float totalShield = baseShield + enemyChamps * bonusPerChamp;
            AddBuff(owner, owner, new Buffs.JarvanIVGoldenAegis(totalShield), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            SpellEffectCreate(out _, out _, "JarvanGoldenAegis_nova.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }
    }

    // E — Demacian Standard (JarvanIVDemacianStandard).
    // Passive: +10/13/16/19/22% AS and +10/13/16/19/22 Armor.
    // Active: throws flag (0.25s delay), deals 60/105/150/195/240 (+0.80 AP) magic damage, lasts 8s granting allies +10/13/16/19/22% AS.
    public class JarvanIVDemacianStandard : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 850f, Radius: 200f, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 0.36f);

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion
                && owner.Stats.ManaPoints.Total > 0
                && owner.Stats.CurrentMana < owner.Stats.ManaPoints.Total * 0.45f)
            {
                return false;
            }
            return null;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastTime = 0.115f,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = JarvanIVKit.ClampPoint(start, GetCastSpellTargetPos(spell), 860f);
            FaceDirection(owner, targetPos);
            PlayAnimation("Spell3", 0.75f, owner, false, true, false);

            TeamId teamID = GetTeamID_CS(owner);
            SpellEffectCreate(out _, out _, "JarvanDemacianStandard_mis.troy", default, teamID, 100, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, "R_Hand", default, owner, default, default, true, false, false, false, false);

            float dmg = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            Minion marker = SpawnMinion("HiddenMinion", "TestCube", "idle.lua", targetPos, teamID,
                false, true, false, true, true, false, 0, false, false, (Champion)owner);
            AddBuff(owner, marker, new Buffs.JarvanIVDemacianStandardDelay(rank, dmg), 1, 1, 0.25f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // R — Cataclysm (JarvanIVCataclysm + JarvanIVCataclysmAttack).
    // Unstoppable leap to enemy Champion: 200/325/450 (+1.5 Bonus AD) physical damage + 3.5s impassable arena. Recastable to collapse.
    public class JarvanIVCataclysm : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override bool BotUsesRecast => false;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.JarvanIVCataclysm)) > 0)
            {
                if (myHp < 0.25f) return true;
                foreach (var u in GetUnitsInArea(owner, owner.Position3D, 380f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
                {
                    if (!u.Stats.IsDead) return false;
                }
                return true;
            }

            if (target is not Champion c) return false;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.35f && targetHp > 0.25f) return false;
            foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.65f || targetHp > 0.35f) return false;
                }
            }
            return null;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override bool CanCast()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.JarvanIVCataclysm)) > 0)
            {
                return true;
            }
            return GetCanMove(owner) && GetCanCast(owner);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.JarvanIVCataclysm)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.JarvanIVCataclysm), owner, 0);
                return;
            }

            int rank = Math.Clamp(level, 1, 3);
            AddBuff(owner, owner, new Buffs.JarvanIVCataclysm(rank), 1, 1, 3.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.JarvanIVUnstoppable(), 1, 1, 2f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            Vector3 targetPos = GetUnitPosition(target);
            Move(owner, targetPos, 2000f, 150f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, 700f, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            SetSlotSpellCooldownTimeVer2(1f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
        }
    }

    public class JarvanIVCataclysmAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };
    }
}

namespace Buffs
{
    public class JarvanIVMartialCadence : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JarvanIVMartialCadence",
            BuffTextureName = "JarvanIV_MartialCadence.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class JarvanIVMartialCadenceCheck : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JarvanIVMartialCadenceCheck",
            BuffTextureName = "JarvanIV_MartialCadence.dds",
        };
    }

    public class JarvanIVDragonStrikeDebuff : BuffScript
    {
        private readonly float armorShred;
        private EffectEmitter? fx;

        public JarvanIVDragonStrikeDebuff(float armorShred = -0.10f)
        {
            this.armorShred = armorShred;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JarvanIVDragonStrikeDebuff",
            BuffTextureName = "JarvanIV_DragonStrike.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "JarvanDragonStrike_debuff.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null) SpellEffectRemove(fx);
        }

        public override void OnUpdateStats()
        {
            IncPercentArmorMod(owner, armorShred);
        }
    }

    public class JarvanIVDragonStrikeDash : BuffScript
    {
        private readonly Vector3 destination;
        private readonly HashSet<uint> knockedUp = new();

        public JarvanIVDragonStrikeDash(Vector3 destination = default)
        {
            this.destination = destination;
        }

        public override void OnActivate()
        {
            Move(owner, destination, 1800f, 0f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, 900f, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            // Riot's way: he runs with the lance forward while he is pulled to the flag.
            OverrideAnimation("Run", "Run3", owner);
        }

        public override void OnDeactivate(bool expired) => ClearOverrideAnimation("Run", owner);

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase ai)
            {
                return;
            }
            foreach (AttackableUnit unit in GetUnitsInArea(ai, owner.Position3D, 180f, Spells.JarvanIVKit.Enemies, default, true))
            {
                if (Spells.JarvanIVKit.IsStructureOrWard(unit) || !knockedUp.Add(unit.NetId))
                {
                    continue;
                }
                BreakSpellShields(unit);
                AddBuff(ai, unit, new JarvanIVKnockup(), 1, 1, 0.75f,
                    BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
            }
        }

        public override void OnMoveEnd()
        {
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class JarvanIVKnockup : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JarvanIVKnockup",
            BuffTextureName = "JarvanIV_DragonStrike.dds",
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

    public class JarvanIVGoldenAegis : BuffScript
    {
        private float shieldHealth;
        private EffectEmitter? fx;

        public JarvanIVGoldenAegis(float shieldHealth = 50f)
        {
            this.shieldHealth = shieldHealth;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JarvanIVGoldenAegis",
            BuffTextureName = "JarvanIV_GoldenAegis.dds",
            OnPreDamagePriority = 3,
            DoOnPreDamageInExpirationOrder = true,
        };

        public override void OnActivate()
        {
            IncreaseShield(owner, shieldHealth, true, true);
            SpellEffectCreate(out fx, out _, "JarvanGoldenAegis_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null) SpellEffectRemove(fx);
            if (shieldHealth > 0f)
            {
                RemoveShield(owner, shieldHealth, true, true);
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (shieldHealth <= 0f || damageAmount <= 0f)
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

    public class JarvanIVGoldenAegisSlow : BuffScript
    {
        private readonly float slowPct;
        private EffectEmitter? fx;

        public JarvanIVGoldenAegisSlow(float slowPct = -0.15f)
        {
            this.slowPct = slowPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JarvanIVGoldenAegisSlow",
            BuffTextureName = "JarvanIV_GoldenAegis.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "JarvanGoldenAegis_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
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

    // E Passive stats on Jarvan IV (+10/13/16/19/22% AS and +10/13/16/19/22 Armor).
    public class JarvanIVDemacianStandardPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JarvanIVDemacianStandardPassive",
            BuffTextureName = "JarvanIV_DemacianStandard.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            if (owner is ObjAIBase ai && ai.Spells.E.Level > 0)
            {
                int r = Math.Clamp(ai.Spells.E.Level, 1, 5);
                var data = ai.Spells.E.Data;
                IncPercentAttackSpeedMod(owner, data.Effect1Amount[r] / 100f);
                IncFlatArmorMod(owner, data.Effect3Amount[r]);
            }
        }
    }

    public class JarvanIVDemacianStandardDelay : BuffScript
    {
        private readonly int rank;
        private readonly float damageToDeal;
        private EffectEmitter? greenFx;
        private EffectEmitter? redFx;

        public JarvanIVDemacianStandardDelay(int rank = 1, float damageToDeal = 60f)
        {
            this.rank = rank;
            this.damageToDeal = damageToDeal;
        }

        public override void OnActivate()
        {
            TeamId teamID = GetTeamID_CS(attacker);
            SpellEffectCreate(out greenFx, out redFx, "JarvanDemacianStandard_tar_green.troy", "JarvanDemacianStandard_tar_red.troy",
                teamID, 200, 0, TeamId.TEAM_UNKNOWN, default, default, false, owner, default, default, owner, default, default, true, false, false, false, false);
            SetNoRender(owner, true);
            SetForceRenderParticles(owner, true);
            SetGhosted(owner, true);
            SetTargetable(owner, false);
            SetInvulnerable(owner, true);
            SetSuppressCallForHelp(owner, true);
            SetIgnoreCallForHelp(owner, true);
            SetCallForHelpSuppresser(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            if (greenFx != null) SpellEffectRemove(greenFx);
            if (redFx != null) SpellEffectRemove(redFx);

            if (attacker != null)
            {
                TeamId teamID = GetTeamID_CS(attacker);
                SpellEffectCreate(out _, out _, "JarvanDemacianStandard_hit.troy", default, teamID, 100, 0, TeamId.TEAM_UNKNOWN,
                    default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

                foreach (AttackableUnit unit in GetUnitsInArea(attacker, owner.Position3D, 200f, Spells.JarvanIVKit.Enemies, default, true))
                {
                    if (Spells.JarvanIVKit.IsStructureOrWard(unit))
                    {
                        continue;
                    }
                    BreakSpellShields(unit);
                    ApplyDamage(attacker, unit, damageToDeal, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                }

                var data = attacker.Spells.E.Data;
                int r = Math.Clamp(rank, 1, 5);
                float asAura = data.Effect1Amount[r] / 100f;
                float flagDur = data.Effect4Amount[r] > 0f ? data.Effect4Amount[r] : 8f;

                Minion flag = SpawnMinion("Beacon", "JarvanIVStandard", "idle.lua", GetUnitPosition(owner), teamID,
                    true, true, false, false, true, true, 0, false, false, (Champion)attacker);
                flag.IsImmovable = true;
                AddBuff(attacker, flag, new JarvanIVDemacianStandard(asAura), 1, 1, flagDur,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }

            SetInvulnerable(owner, false);
            if (owner is ObjAIBase ai)
            {
                ApplyDamage(ai, owner, 10000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 1, 1, false, false, attacker ?? ai);
            }
        }
    }

    public class JarvanIVDemacianStandard : BuffScript
    {
        private readonly float attackSpeedAura;
        private EffectEmitter? greenFx;
        private EffectEmitter? redFx;
        private float auraTimer;

        public JarvanIVDemacianStandard(float attackSpeedAura = 0.10f)
        {
            this.attackSpeedAura = attackSpeedAura;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JarvanIVDemacianStandard",
            BuffTextureName = "JarvanIV_DemacianStandard.dds",
        };

        public override void OnActivate()
        {
            SetInvulnerable(owner, true);
            SetTargetable(owner, false);
            SetCanMove(owner, false);
            SetSuppressCallForHelp(owner, true);
            SetCallForHelpSuppresser(owner, true);
            SetIgnoreCallForHelp(owner, true);

            TeamId teamID = GetTeamID_CS(attacker);
            SpellEffectCreate(out greenFx, out redFx, "JarvanDemacianStandard_buf_green.troy", "JarvanDemacianStandard_buf_red.troy",
                teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, default, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (greenFx != null) SpellEffectRemove(greenFx);
            if (redFx != null) SpellEffectRemove(redFx);
            SetInvulnerable(owner, false);
            if (owner is ObjAIBase ai)
            {
                ApplyDamage(ai, owner, 10000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 1, 1, false, false, attacker ?? ai);
            }
        }

        public override void OnUpdateActions()
        {
            if (attacker != null && ExecutePeriodically(0.25f, ref auraTimer, true))
            {
                foreach (AttackableUnit ally in GetUnitsInArea(attacker, owner.Position3D, 1000f,
                    SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes, default, true))
                {
                    AddBuff(attacker, ally, new JarvanIVDemacianStandardBuff(attackSpeedAura), 1, 1, 0.5f,
                        BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
                }
            }
        }
    }

    public class JarvanIVDemacianStandardBuff : BuffScript
    {
        private readonly float attackSpeedMod;

        public JarvanIVDemacianStandardBuff(float attackSpeedMod = 0.10f)
        {
            this.attackSpeedMod = attackSpeedMod;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JarvanIVDemacianStandardBuff",
            BuffTextureName = "JarvanIV_DemacianStandard.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, attackSpeedMod);
        }
    }

    public class JarvanIVUnstoppable : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JarvanIVUnstoppable",
            BuffTextureName = "JarvanIV_Cataclysm.dds",
        };

        // A spell cast in flight would bring Cataclysm down short of its target.
        public override void OnActivate() => SetCanCast(owner, false);

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            if (owner.Team != attacker.Team)
            {
                if (type is BuffType.STUN or BuffType.SNARE or BuffType.TAUNT or BuffType.FEAR or BuffType.CHARM
                    or BuffType.SUPPRESSION or BuffType.KNOCKUP or BuffType.KNOCKBACK or BuffType.SLOW or BuffType.SILENCE or BuffType.SLEEP or BuffType.POLYMORPH)
                {
                    return false;
                }
            }
            return true;
        }
    }

    public class JarvanIVCataclysm : BuffScript
    {
        private readonly int rank;
        private readonly List<Minion> walls = new();
        private bool hasImpacted;
        private float castTime;
        private EffectEmitter? soundFx;

        private const float ArenaRadius = 350f;
        // A longer step than this in one tick was not walked: a blink, which crosses the ring.
        private const float LongestStep = 60f;
        private Vector2? arenaCenter;
        private float turnWallsAt = float.MaxValue;
        // Where each nearby unit was on the last tick: that says which side of the ring it is on.
        private Dictionary<uint, Vector2> lastPositions = new();

        public JarvanIVCataclysm(int rank = 1)
        {
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JarvanIVCataclysm",
            BuffTextureName = "JarvanIV_Cataclysm.dds",
            SpellToggleSlot = 4,
        };

        public override void OnActivate()
        {
            hasImpacted = false;
            castTime = GetGameTime();
            SpellEffectCreate(out soundFx, out _, "JarvanCataclysm_sound.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            if (owner is ObjAIBase ai)
            {
                int r = Math.Clamp(rank, 1, 3);
                float manaCost = ai.Spells.R.Data.ManaCost[r];
                SetPARCostInc(ai, 3, SpellSlotType.SpellSlots, -manaCost, PrimaryAbilityResourceType.MANA);
            }
            SetTargetingType(3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, TargetingType.Self, owner);
        }

        public override void OnMoveSuccess()
        {
            TriggerImpact();
        }

        public override void OnMoveEnd()
        {
            TriggerImpact();
        }

        private void TriggerImpact()
        {
            if (hasImpacted || owner is not ObjAIBase ai || IsDead(ai))
            {
                return;
            }
            hasImpacted = true;
            SpellBuffRemove(owner, nameof(JarvanIVUnstoppable), ai, 0);

            int r = Math.Clamp(rank, 1, 3);
            var data = ai.Spells.R.Data;
            float dmg = data.Effect1Amount[r] + GetFlatPhysicalDamageMod(ai) * 1.5f;

            // Everyone around the landing spot is hit; a target that blinked away is not.
            Vector3 centerPos = GetUnitPosition(ai);
            foreach (AttackableUnit unit in GetUnitsInArea(ai, centerPos, 350f, Spells.JarvanIVKit.Enemies, default, true))
            {
                if (Spells.JarvanIVKit.IsStructureOrWard(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(ai, unit, dmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, ai);
            }

            TeamId teamID = GetTeamID_CS(ai);
            SpellEffectCreate(out _, out _, "JarvanCataclysm_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, ai, false, ai, "weapon_C", default, ai, default, default, false, false, false, false, false);

            foreach (Vector3 pos in GetPointsAroundCircle(centerPos, ArenaRadius, 12))
            {
                Minion wall = SpawnMinion("JarvanIVWall", "JarvanIVWall", "idle.lua", pos, teamID,
                    true, true, true, true, true, false, 0, false, false, (Champion)ai);
                wall.IsImmovable = true;
                FaceDirection(wall, centerPos);
                SetGhostProof(wall, true);
                walls.Add(wall);
            }
            arenaCenter = new Vector2(centerPos.X, centerPos.Z);
            turnWallsAt = GetGameTime() + 0.1f;

            foreach (AttackableUnit unit in GetUnitsInArea(ai, centerPos, 1200f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes, default, true))
            {
                ForceRefreshPath(unit);
            }
        }

        // Unit collision alone is a soft push that a walking champion beats, so the walls are held as one closed
        // ring: who is inside stays inside, who is outside stays outside. Dashes and blinks still cross it.
        public override void OnUpdateActions()
        {
            // The client does not know the rocks yet when they are placed and ignores their facing: send it again.
            if (arenaCenter is { } middle && GetGameTime() >= turnWallsAt)
            {
                turnWallsAt = float.MaxValue;
                foreach (Minion wall in walls)
                {
                    wall.FaceDirection((middle - wall.Position).ToVector3(0));
                }
            }
            if (arenaCenter is not Vector2 center || owner is not ObjAIBase ai || walls.Count == 0)
            {
                return;
            }
            float halfThickness = walls[0].CollisionRadius;
            var seen = new Dictionary<uint, Vector2>();
            foreach (AttackableUnit unit in GetUnitsInArea(ai, new Vector3(center.X, ai.Position3D.Y, center.Y), ArenaRadius + 400f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectFriends | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectUntargetable,
                default, false))
            {
                // A unit mid-dash is left out, so that it counts from wherever it lands.
                if (unit.MovementParameters != null || !unit.IsDisplaceable || Spells.JarvanIVKit.IsStructureOrWard(unit)
                    || (unit is Minion && !unit.Status.HasFlag(StatusFlags.Targetable)))
                {
                    continue;
                }
                Vector2 position = unit.Position;
                bool walked = lastPositions.TryGetValue(unit.NetId, out Vector2 last) && Vector2.Distance(last, position) <= LongestStep;
                Vector2 offset = position - center;
                float distance = offset.Length();
                bool inside = Vector2.Distance(walked ? last : position, center) < ArenaRadius;
                float reach = halfThickness + unit.CollisionRadius;
                float face = inside ? ArenaRadius - reach : ArenaRadius + reach;
                if (inside ? distance > face : distance < face)
                {
                    Vector2 held = center + (distance > 1f ? offset / distance : Vector2.UnitX) * face;
                    if (IsPathable(new Vector3(held.X, unit.Position3D.Y, held.Y)))
                    {
                        unit.SetPosition(held, false);
                        // Drop the rest of the path: the client would keep walking it, through the wall.
                        unit.StopMovement();
                        position = held;
                    }
                    // No room at the face: refuse only a step towards the ring, so terrain never traps the unit.
                    else if (walked && MathF.Abs(distance - ArenaRadius) < MathF.Abs(Vector2.Distance(last, center) - ArenaRadius))
                    {
                        unit.SetPosition(last, false);
                        unit.StopMovement();
                        position = last;
                    }
                }
                seen[unit.NetId] = position;
            }
            lastPositions = seen;
        }

        public override void OnDeactivate(bool expired)
        {
            arenaCenter = null;
            if (soundFx != null) SpellEffectRemove(soundFx);
            foreach (Minion wall in walls)
            {
                if (wall != null && !IsDead(wall))
                {
                    SpellEffectCreate(out _, out _, "JarvanWallCrumble.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                        default, owner, false, default, default, wall.Position3D, wall, default, default, true, false, false, false, false);
                    SetInvulnerable(wall, false);
                    ApplyDamage(wall, wall, 10000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 1, 1, false, false, wall);
                }
            }
            walls.Clear();

            SetTargetingType(3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, TargetingType.Target, owner);
            if (owner is ObjAIBase ai)
            {
                SetPARCostInc(ai, 3, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
                int r = Math.Clamp(rank, 1, 3);
                float baseCd = ai.Spells.R.Data.Cooldown[r];
                // The cooldown runs from the cast, not from the moment the arena comes down.
                float cd = baseCd * (1f + GetPercentCooldownMod(ai)) - (GetGameTime() - castTime);
                SetSlotSpellCooldownTimeVer2(cd, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ai, true);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptJarvanIV : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [2, 0, 3, 1]; // E -> Q -> R -> W
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.JarvanIVMartialCadence(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.JarvanIVDemacianStandardPassive(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnUpdateActions()
        {
            float bonusAd = GetFlatPhysicalDamageMod(owner);
            SetSpellToolTipVar(bonusAd * 1.2f, 1, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            SetSpellToolTipVar(bonusAd * 1.5f, 1, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }

        public override void OnPreAttack(AttackableUnit target)
        {
            if (target is ObjAIBase && !Spells.JarvanIVKit.IsStructureOrWard(target) &&
                GetBuffCountFromCaster(target, owner, nameof(Buffs.JarvanIVMartialCadenceCheck)) == 0)
            {
                // ExtraSpell1 (slot 0) = JarvanIVMartialCadenceAttack
                OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, 1, false);
            }
            else
            {
                RemoveOverrideAutoAttack(owner, false);
            }
        }
    }
}
