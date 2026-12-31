// Patch 4.20 Gold Standard — Urgot
// Passive: Zaun-Touched Bolt Augmenter (AA & Q reduce target's damage dealt by 15% for 2.5s)
// Q: Acid Hunter (10/40/70/100/130 + 85% Total AD physical; locks onto E-corroded targets; refunds 50% mana on kill)
// W: Terror Capacitor (80/130/180/230/280 + 80% AP shield for 7s; AA & Q slow by 20/25/30/35/40% for 1.5s while active)
//    Custom: also a minigun for 7s, locked in the direction of the cast (20/30/40/50/60 + 30% bonus AD per second, same slow)
// E: Noxian Corrosive Charge (75/130/185/240/295 + 60% Bonus AD physical over 5s; -12/14/16/18/20% Armor; enables Q lock-on)
// R: Custom, replaces the position swap: a harpoon marks the first champion it hits for 5s. A marked champion at 20/25/30%
//    health or less is executed, and explodes when they die: damage and fear around them.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class UrgotKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        public static void ApplyPassiveDebuff(ObjAIBase urgot, AttackableUnit target)
        {
            if (target.Stats.IsDead || IsBuilding(target)) return;
            AddBuff(urgot, target, new Buffs.UrgotEntropyDebuff(), 1, 1, 2.5f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }

        // The client looks an effect up in one character's files: here not Urgot's own (loaded by CharScriptUrgot).
        public static void BorrowedFx(string from, string effect, ObjAIBase urgot, AttackableUnit on, Vector3 at = default)
        {
            var fx = new EffectEmitter(from, effect, urgot, on, on, position: on?.Position ?? at.ToVector2(),
                targetPosition: on == null ? at.ToVector2() : null, flags: 0, packageSkin: 0);
            GameServerLib.Services.SpecialEffectService.SpawnFx([fx], urgot.NetId);
        }

        public static void ApplyCapacitorSlowIfShielded(ObjAIBase urgot, AttackableUnit target)
        {
            if (GetBuffCountFromCaster(urgot, urgot, nameof(Buffs.UrgotTerrorCapacitorActive2)) <= 0) return;
            ApplyCapacitorSlow(urgot, target);
        }

        public static void ApplyCapacitorSlow(ObjAIBase urgot, AttackableUnit target)
        {
            if (target.Stats.IsDead || IsBuilding(target)) return;

            int wRank = Math.Clamp(urgot.Spells.W.Level, 1, 5);
            float[] slows = { 0.20f, 0.25f, 0.30f, 0.35f, 0.40f };
            AddBuff(urgot, target, new Buffs.UrgotSlow(-slows[wRank - 1]), 1, 1, 1.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
        }

        public static void ApplyAcidHunterHit(ObjAIBase urgot, AttackableUnit target, int qRank)
        {
            if (target == null || target.Stats.IsDead) return;
            float[] baseDmg = { 10f, 40f, 70f, 100f, 130f };
            float dmg = baseDmg[Math.Clamp(qRank, 1, 5) - 1] + 0.85f * GetTotalAttackDamage(urgot);

            BreakSpellShields(target);
            ApplyDamage(urgot, target, dmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, true, urgot);
            SpellEffectCreate(out _, out _, "UrgotHeatSeekingMissile_tar.troy", default, urgot.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, urgot, false, target, default, default, target, default, default, true, false, false, false, false);

            if (target.Stats.IsDead)
            {
                // Refund 50% of Acid Hunter's 40 mana cost (20 mana) on kill
                IncPAR(urgot, 20f, PrimaryAbilityResourceType.MANA);
            }
            else
            {
                ApplyPassiveDebuff(urgot, target);
                ApplyCapacitorSlowIfShielded(urgot, target);
            }
        }
    }

    public class UrgotEntropyPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- Q: Acid Hunter ----------------
    public class UrgotHeatseekingMissile : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "UrgotHeatseekingLineMissile", Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units, Delay: 0.175f);

        private const float LockOnCursorRadius = 350f;
        private const float LockOnMaxRange = 1200f;
        private const float LineRange = 1000f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 cursorPos = GetCastSpellTargetPos(spell);

            // Check for E-corroded target near cursor within lock-on range
            AttackableUnit lockedTarget = null;
            float bestDist = float.MaxValue;
            bool bestIsChamp = false;

            foreach (AttackableUnit unit in GetUnitsInArea(owner, cursorPos, LockOnCursorRadius, UrgotKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead) continue;
                if (GetBuffCountFromCaster(unit, owner, nameof(Buffs.UrgotCorrosiveDebuff)) <= 0) continue;
                if (DistanceBetweenObjects(owner, unit) > LockOnMaxRange) continue;

                bool isChamp = unit is Champion;
                float d = DistanceBetweenPoints(cursorPos, GetUnitPosition(unit));
                if ((isChamp && !bestIsChamp) || (isChamp == bestIsChamp && d < bestDist))
                {
                    lockedTarget = unit;
                    bestDist = d;
                    bestIsChamp = isChamp;
                }
            }

            if (lockedTarget != null)
            {
                FaceDirection(owner, GetUnitPosition(lockedTarget));
                // ExtraSpell2 (slot 1) = UrgotHeatseekingHomeMissile
                SpellCast(owner, lockedTarget, GetUnitPosition(lockedTarget), GetUnitPosition(lockedTarget),
                    1, SpellSlotType.ExtraSlots, level, true, false, false, false, false, false, default);
            }
            else
            {
                Vector3 dir = cursorPos - start;
                dir.Y = 0f;
                if (dir.LengthSquared() < 1f) dir = owner.Direction;
                dir = dir.LengthSquared() > 0.0001f ? Vector3.Normalize(dir) : new Vector3(1, 0, 0);
                Vector3 end = start + dir * LineRange;
                FaceDirection(owner, end);

                // ExtraSpell1 (slot 0) = UrgotHeatseekingLineMissile
                SpellCast(owner, default, end, end, 0, SpellSlotType.ExtraSlots, level, true, false, false, false, false, false, default);
            }
        }
    }

    public class UrgotHeatseekingLineMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead) return;
            UrgotKit.ApplyAcidHunterHit(owner, target, level);
            DestroyMissile(missile);
        }
    }

    public class UrgotHeatseekingHomeMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead) return;
            UrgotKit.ApplyAcidHunterHit(owner, target, level);
        }
    }

    // ---------------- W: Terror Capacitor ----------------
    public class UrgotTerrorCapacitorActive2 : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line,
            Range: 600, Radius: 150, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant);

        private static readonly float[] ShieldBase = { 80f, 130f, 180f, 230f, 280f };
        private const float ShieldDuration = 7f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            float shieldAmount = ShieldBase[rank - 1] + 0.80f * GetFlatMagicDamageMod(owner);
            AddBuff(owner, owner, new Buffs.UrgotTerrorCapacitorActive2(shieldAmount), 1, 1, ShieldDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            Vector3 aim = (GetCastSpellTargetPos(spell) - GetUnitPosition(owner)) with { Y = 0f };
            if (aim.LengthSquared() < 1f) aim = owner.Direction with { Y = 0f };
            aim = aim.LengthSquared() > 0.0001f ? Vector3.Normalize(aim) : Vector3.UnitX;
            AddBuff(owner, owner, new Buffs.UrgotMinigun(aim, rank), 1, 1, ShieldDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ---------------- E: Noxian Corrosive Charge ----------------
    public class UrgotPlasmaGrenade : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: 1750, Range: 900, Radius: 250);

        private static readonly float[] TotalBaseDamage = { 75f, 130f, 185f, 240f, 295f };
        private static readonly float[] ArmorShredPct = { 0.12f, 0.14f, 0.16f, 0.18f, 0.20f };
        private const float ImpactRadius = 250f;
        private const float MissileSpeed = 1500f; // UrgotPlasmaGrenadeBoom.ini

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0f;
            float dist = delta.Length();
            if (dist > 900f && dist > 1f)
            {
                targetPos = start + (delta / dist) * 900f;
                dist = 900f;
            }
            targetPos.Y = start.Y;
            FaceDirection(owner, targetPos);

            SpellEffectCreate(out _, out _, "UrgotPlasmaGrenade_cas.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            float travelTime = Math.Clamp(dist / MissileSpeed, 0.15f, 0.65f);
            // The grenade: a real missile, flying to a hidden unit where it lands.
            Minion mark = ApiFunctionManager.AddMinion(owner, "TestCubeRender10Vision", "k", targetPos.ToVector2(), owner.Team,
                ignoreCollision: true, targetable: false);
            SetNoRender(mark, true);
            SpellCast(owner, mark, targetPos, targetPos, 2, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, true, start);
            float totalDmg = TotalBaseDamage[rank - 1] + 0.60f * GetFlatPhysicalDamageMod(owner);
            float shred = ArmorShredPct[rank - 1];

            CreateTimer(travelTime, () =>
            {
                mark.Die(CreateDeathData(false, 0, mark, mark, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 0));
                SpellEffectCreate(out _, out _, "UrgotPlasmaGrenade_tar.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, targetPos, default, default, targetPos, true, false, false, false, false);
                foreach (AttackableUnit unit in GetUnitsInArea(owner, targetPos, ImpactRadius, UrgotKit.Enemies, default, true).ToList())
                {
                    if (unit.Stats.IsDead) continue;
                    BreakSpellShields(unit);
                    SpellEffectCreate(out _, out _, "UrgotPlasmaGrenade_hit.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
                    AddBuff(owner, unit, new Buffs.UrgotCorrosiveDebuff(totalDmg / 10f, shred), 1, 1, 5f,
                        BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                }
            }, false, false);
        }
    }

    public class UrgotPlasmaGrenadeBoom : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- R: Harpoon (custom) ----------------
    public class UrgotSwap2 : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public const float Range = 1400f;
        private const int HarpoonSlot = 6; // ExtraSpell7 = RumbleGrenadeMissile

        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "RumbleGrenadeMissile", Range: Range,
            Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Champions);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            DoesntBreakShields = true, // the harpoon breaks them
        };

        public override void SelfExecute()
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 aim = (GetCastSpellTargetPos(spell) - start) with { Y = 0f };
            if (aim.LengthSquared() < 1f) aim = owner.Direction with { Y = 0f };
            aim = aim.LengthSquared() > 0.0001f ? Vector3.Normalize(aim) : Vector3.UnitX;
            Vector3 end = start + aim * Range;
            FaceDirection(owner, end);

            var harpoon = owner.Spells[(int)SpellSlotType.ExtraSlots + HarpoonSlot];
            harpoon.CastRangeOverride = Range;
            harpoon.PackageHashOverride = GameServerCore.Content.HashFunctions.HashStringNorm("[Character]Rumble00");
            UrgotKit.BorrowedFx("Rumble", "rumble_taze_cas.troy", owner, owner);
            SpellCast(owner, default, end, end, HarpoonSlot, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
        }
    }

    internal static class UrgotHarpoon
    {
        private static readonly float[] HitDamage = { 125f, 225f, 325f };
        private static readonly float[] BlastDamage = { 150f, 250f, 350f };
        private static readonly float[] ExecuteBelow = { 0.20f, 0.25f, 0.30f };
        private const float BonusAdRatio = 0.50f;
        private const float MarkDuration = 5f;
        private const float BlastRadius = 450f;
        private const float FearDuration = 1.5f;

        // Called by RumbleGrenadeMissile, which Urgot borrows for its look.
        public static void Hit(ObjAIBase urgot, AttackableUnit target, SpellMissile missile, int level)
        {
            if (target is not Champion || target.Stats.IsDead) return;
            int rank = Math.Clamp(level, 1, 3);
            BreakSpellShields(target);
            UrgotKit.BorrowedFx("Rumble", "rumble_taze_tar.troy", urgot, target);
            // The mark first, so that a champion the harpoon itself kills explodes too.
            AddBuff(urgot, target, new Buffs.UrgotHarpoonMark(rank), 1, 1, MarkDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            ApplyDamage(urgot, target, HitDamage[rank - 1] + BonusAdRatio * GetFlatPhysicalDamageMod(urgot),
                DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, true, urgot);
            if (missile != null) DestroyMissile(missile);
        }

        public static bool ShouldExecute(AttackableUnit target, int rank) =>
            !target.Stats.IsDead && GetHealthPercent(target) <= ExecuteBelow[rank - 1] && !GetInvulnerable(target);

        // Not raw damage: what saves a champion from death (Undying Rage, a revive) still does.
        public static void Execute(ObjAIBase urgot, AttackableUnit target) =>
            ApplyDamage(urgot, target, target.Stats.CurrentHealth + target.TotalShield + 1f, DamageType.DAMAGE_TYPE_TRUE,
                DamageSource.DAMAGE_SOURCE_DEFAULT, 1, 0, 0, false, false, urgot);

        public static void Explode(ObjAIBase urgot, AttackableUnit victim, int rank)
        {
            Vector3 center = GetUnitPosition(victim);
            UrgotKit.BorrowedFx("Heimerdinger", "Heimerdinger_Base_E_Explosion_Ult.troy", urgot, null, center);
            float damage = BlastDamage[rank - 1] + BonusAdRatio * GetFlatPhysicalDamageMod(urgot);
            foreach (AttackableUnit unit in GetUnitsInArea(urgot, center, BlastRadius, UrgotKit.Enemies, default, true).ToList())
            {
                if (unit == victim || unit.Stats.IsDead) continue;
                BreakSpellShields(unit);
                ApplyDamage(urgot, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, urgot);
                if (!unit.Stats.IsDead && !IsEpicMonster(unit)) ApplyFear(urgot, unit, FearDuration);
            }
        }

        private static bool IsEpicMonster(AttackableUnit unit) =>
            unit is NeutralMinion && new[] { "Dragon", "Worm", "Baron", "Spiderboss" }.Any(name =>
                unit.Model.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    public class UrgotSwapDef : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class UrgotSwapExecute : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class UrgotSwapMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }
}

namespace Buffs
{
    public class UrgotEntropyDebuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "UrgotEntropy_buf.troy" },
            BuffName = "UrgotEntropyDebuff",
            BuffTextureName = "Urgot_Passive.dds",
        };

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            // Zaun-Touched Bolt Augmenter: target deals 15% reduced damage
            damageAmount *= 0.85f;
        }
    }

    public class UrgotTerrorCapacitorActive2 : BuffScript
    {
        private readonly float amount;
        private Shield shield;

        public UrgotTerrorCapacitorActive2(float amount = 0f)
        {
            this.amount = amount;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "UrgotTerrorCapacitor_buf.troy" },
            BuffName = "UrgotTerrorCapacitorActive2",
            BuffTextureName = "Urgot_TerrorCapacitor.dds",
        };

        public override void OnActivate() => shield = AddShield((ObjAIBase)owner, owner, amount, true, true);

        public override void OnDeactivate(bool expired)
        {
            if (shield != null) RemoveShield(owner, shield);
        }

        public override void OnUpdateActions()
        {
            if (shield != null && shield.Amount <= 0f)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class UrgotSlow : BuffScript
    {
        private readonly float slow;

        public UrgotSlow(float slow = -0.20f)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "UrgotSlow",
            BuffTextureName = "Urgot_TerrorCapacitor.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }

    public class UrgotCorrosiveDebuff : BuffScript
    {
        private readonly float damagePerTick;
        private readonly float armorShred;
        private float lastTick;

        public UrgotCorrosiveDebuff(float damagePerTick = 7.5f, float armorShred = 0.12f)
        {
            this.damagePerTick = damagePerTick;
            this.armorShred = armorShred;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "UrgotCorrosiveDebuff_buf.troy" },
            BuffName = "UrgotCorrosiveDebuff",
            BuffTextureName = "Urgot_CorrosiveCharge.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentArmorMod(owner, -armorShred);
        }

        public override void OnUpdateActions()
        {
            if (owner.Stats.IsDead || attacker == null) return;
            if (ExecutePeriodically(0.5f, ref lastTick, true))
            {
                ApplyDamage(attacker, owner, damagePerTick, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST,
                    1, 0, 0, false, false, attacker);
            }
        }
    }

    // W: the minigun. It keeps the direction of the cast while he moves and turns, and outlasts the shield.
    public class UrgotMinigun : BuffScript
    {
        private static readonly float[] DamagePerSecond = { 20f, 30f, 40f, 50f, 60f };
        private const float BonusAdRatio = 0.30f;
        public const float Range = 600f;
        private const float HalfAngle = 28f * MathF.PI / 180f; // Corki's
        private const float Tick = 0.5f;

        private readonly Vector3 direction;
        private readonly int rank;
        private float lastTick;
        private EffectEmitter fx;

        public UrgotMinigun(Vector3 direction = default, int rank = 1)
        {
            this.direction = direction;
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GGun",
            BuffTextureName = "Corki_GatlingGun.dds",
        };

        public override void OnDeactivate(bool expired)
        {
            if (fx != null) SpellEffectRemove(fx);
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase urgot || owner.Stats.IsDead) return;
            if (!ExecutePeriodically(Tick, ref lastTick, true)) return;

            Vector3 pos = GetUnitPosition(urgot);
            // Every emitter in it lasts half a second.
            SpellEffectCreate(out fx, out _, "corki_gatlin_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, FXFlags.GivenDirection,
                TeamId.TEAM_UNKNOWN, default, urgot, false, urgot, default, default, urgot, default, default,
                false, false, false, false, false, pos + direction * Range);

            float damage = (DamagePerSecond[rank - 1] + BonusAdRatio * GetFlatPhysicalDamageMod(urgot)) * Tick;
            foreach (AttackableUnit unit in GetUnitsInArea(urgot, pos, Range + 200f, Spells.UrgotKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead || !IsInCone(urgot.Position, direction.ToVector2(), unit, HalfAngle, Range)) continue;
                ApplyDamage(urgot, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST,
                    1, 0, 0, false, false, urgot);
                Spells.UrgotKit.ApplyCapacitorSlow(urgot, unit);
            }
        }
    }

    // R: on the champion the harpoon hit.
    public class UrgotHarpoonMark : BuffScript
    {
        private readonly int rank;
        private float nextTry;

        public UrgotHarpoonMark(int rank = 1)
        {
            this.rank = rank;
        }

        private EffectEmitter ring;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "UrgotSwapTarget",
            BuffTextureName = "Urgot_PositionReverser.dds",
        };

        // Not an automatic effect: those are looked up in the files of the one who wears them.
        public override void OnActivate() =>
            SpellEffectCreate(out ring, out _, "UrgotSwapTarget.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, attacker, false,
                owner, default, default, owner, default, default, false, false, false, false, false);

        public override void OnDeactivate(bool expired)
        {
            if (ring != null) SpellEffectRemove(ring);
        }

        public override void OnUpdateActions()
        {
            // Again after a while for someone who cannot die right now.
            if (GetGameTime() < nextTry || !Spells.UrgotHarpoon.ShouldExecute(owner, rank)) return;
            nextTry = GetGameTime() + 0.5f;
            Spells.UrgotHarpoon.Execute((ObjAIBase)attacker, owner);
        }

        public override void OnDeath(ObjAIBase killer, ref bool becomeZombie) =>
            Spells.UrgotHarpoon.Explode((ObjAIBase)attacker, owner, rank);
    }
}

namespace CharScripts
{
    public class CharScriptUrgot : CharScript
    {
        public override string? BotCombatStyle => "Marksman";
        public override int[]? BotOffenseOrder => [2, 0, 1, 3];
        public override int[]? BotSkillOrder => [0, 2, 1];
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.36f;

        // Which ranks of W and R the client was told about (0: the ability not learned yet).
        private int wSent = -1, rSent = -1;

        // In the client's own data W is not aimed at all and R at a champion. Both are aimed at the cursor now.
        public override void OnUpdateActions()
        {
            if (owner is not Champion champion) return;
            // Not in OnActivate: nobody is connected yet.
            if (wSent < 0)
            {
                ApiFunctionManager.PreloadCharacter("Rumble", 0);
                ApiFunctionManager.PreloadCharacter("Heimerdinger", 0);
                ApiFunctionManager.PreloadCharacter("Corki", 0);
            }
            SendAim(champion, 1, Buffs.UrgotMinigun.Range, ref wSent);
            SendAim(champion, 3, Spells.UrgotSwap2.Range, ref rSent);
        }

        private static void SendAim(Champion champion, int slot, float reach, ref int sent)
        {
            var spell = champion.Spells[slot];
            int learned = Math.Min(spell.Level, 1);
            if (sent >= learned) return;
            sent = learned;
            if (ApiHandlers.PlayerManager.GetClientInfoByChampion(champion) is not { ClientId: >= 0 and var client }) return;
            var send = ApiHandlers.PacketNotifier;
            // Naming the spell again first: a targeting change alone only shows after the first cast.
            send.NotifyChangeSlotSpellData(client, champion, slot, ChangeSlotSpellDataType.SpellName, newName: spell.SpellName);
            send.NotifyS2C_SetSpellLevel(client, champion.NetId, slot, spell.Level);
            send.NotifyChangeSlotSpellData(client, champion, slot, ChangeSlotSpellDataType.TargetingType, targetingType: spell.TargetingType);
            send.NotifyChangeSlotSpellData(client, champion, slot, ChangeSlotSpellDataType.Range, newRange: 25000f);
            send.NotifyChangeSlotSpellData(client, champion, slot, ChangeSlotSpellDataType.RangeDisplay, newDisplayRange: reach);
            if (spell.CurrentCooldown > 0)
            {
                send.NotifyCHAR_SetCooldown(champion, slot, spell.CurrentCooldown, spell.Cooldown, client);
            }
        }

        // A reconnecting client has none of it.
        public override void OnReconnect() => wSent = rSent = -1;

        // A champion swap: the next champion's W and R must not keep these ranges.
        public override void OnDeactivate()
        {
            if (wSent >= 0 && owner is Champion champion
                && ApiHandlers.PlayerManager.GetClientInfoByChampion(champion) is { ClientId: >= 0 and var client })
            {
                foreach (int slot in new[] { 1, 3 })
                {
                    ApiHandlers.PacketNotifier.NotifyChangeSlotSpellData(client, champion, slot, ChangeSlotSpellDataType.RangeDisplay, newDisplayRange: 0f);
                }
            }
        }

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK) return;
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;

            Spells.UrgotKit.ApplyPassiveDebuff(owner, target);
            Spells.UrgotKit.ApplyCapacitorSlowIfShielded(owner, target);
        }
    }
}
