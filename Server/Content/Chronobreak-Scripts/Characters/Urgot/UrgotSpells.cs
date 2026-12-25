// Patch 4.20 Gold Standard — Urgot
// Passive: Zaun-Touched Bolt Augmenter (AA & Q reduce target's damage dealt by 15% for 2.5s)
// Q: Acid Hunter (10/40/70/100/130 + 85% Total AD physical; locks onto E-corroded targets; refunds 50% mana on kill)
// W: Terror Capacitor (80/130/180/230/280 + 80% AP shield for 7s; AA & Q slow by 20/25/30/35/40% for 1.5s while active)
// E: Noxian Corrosive Charge (75/130/185/240/295 + 60% Bonus AD physical over 5s; -12/14/16/18/20% Armor; enables Q lock-on)
// R: Hyper-Kinetic Position Reverser (1s suppression channel, swap positions, +60/90/120 Armor & MR for 5s, 40% slow for 3s)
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

        public static void ApplyCapacitorSlowIfShielded(ObjAIBase urgot, AttackableUnit target)
        {
            if (target.Stats.IsDead || IsBuilding(target)) return;
            if (GetBuffCountFromCaster(urgot, urgot, nameof(Buffs.UrgotTerrorCapacitorActive2)) <= 0) return;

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
        }
    }

    // ---------------- E: Noxian Corrosive Charge ----------------
    public class UrgotPlasmaGrenade : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: 1750, Range: 900, Radius: 250);

        private static readonly float[] TotalBaseDamage = { 75f, 130f, 185f, 240f, 295f };
        private static readonly float[] ArmorShredPct = { 0.12f, 0.14f, 0.16f, 0.18f, 0.20f };
        private const float ImpactRadius = 250f;
        private const float MissileSpeed = 1750f;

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
            float totalDmg = TotalBaseDamage[rank - 1] + 0.60f * GetFlatPhysicalDamageMod(owner);
            float shred = ArmorShredPct[rank - 1];

            CreateTimer(travelTime, () =>
            {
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

    // ---------------- R: Hyper-Kinetic Position Reverser ----------------
    public class UrgotSwap2 : SpellScript
    {
        private static readonly float[] BonusResists = { 60f, 90f, 120f };
        private const float ChannelTime = 1.0f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead || target is not Champion) return;
            int rank = Math.Clamp(level, 1, 3);

            // Grant Armor & MR immediately (lasts 5 seconds, during and after channel)
            AddBuff(owner, owner, new Buffs.UrgotSwapDef(BonusResists[rank - 1]), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            // Suppress target and channel for 1.0s
            AddBuff(owner, target, new Buffs.UrgotSwapTarget(), 1, 1, ChannelTime,
                BuffAddType.REPLACE_EXISTING, BuffType.SUPPRESSION, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.UrgotSwapChannel(target), 1, 1, ChannelTime,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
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

    public class UrgotSwapDef : BuffScript
    {
        private readonly float bonusResist;

        public UrgotSwapDef(float bonusResist = 60f)
        {
            this.bonusResist = bonusResist;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "UrgotSwapDef.troy" },
            BuffName = "UrgotSwapDef",
            BuffTextureName = "Urgot_PositionReverser.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, bonusResist);
            IncFlatSpellBlockMod(owner, bonusResist);
        }
    }

    public class UrgotSwapTarget : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "UrgotSwapTarget.troy" },
            BuffName = "UrgotSwapTarget",
            BuffTextureName = "Urgot_PositionReverser.dds",
            PopupMessage = new[] { "game_floatingtext_Suppressed" },
        };

        public override void OnActivate() => SetSuppressed(owner, true);
        public override void OnDeactivate(bool expired) => SetSuppressed(owner, false);
    }

    public class UrgotSwapChannel : BuffScript
    {
        private readonly AttackableUnit swapTarget;
        private bool interrupted;

        public UrgotSwapChannel(AttackableUnit swapTarget = null)
        {
            this.swapTarget = swapTarget;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "UrgotSwapChannel",
            BuffTextureName = "Urgot_PositionReverser.dds",
        };

        public override void OnActivate()
        {
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
        }

        public override bool OnAllowAdd(ObjAIBase source, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            if (type is BuffType.STUN or BuffType.SILENCE or BuffType.TAUNT or BuffType.FEAR or BuffType.CHARM or BuffType.SUPPRESSION or BuffType.KNOCKUP or BuffType.KNOCKBACK or BuffType.POLYMORPH)
            {
                interrupted = true;
                SpellBuffRemoveCurrent(owner);
            }
            return true;
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
            SetCanAttack(owner, true);
            SetCanCast(owner, true);

            if (swapTarget == null) return;
            if (!expired || interrupted || owner.Stats.IsDead || swapTarget.Stats.IsDead)
            {
                SpellBuffRemove(swapTarget, nameof(UrgotSwapTarget), (ObjAIBase)owner, 0);
                return;
            }

            Vector3 urgotPos = GetUnitPosition(owner);
            Vector3 targetPos = GetUnitPosition(swapTarget);

            TeleportToPosition(owner, targetPos);
            TeleportToPosition(swapTarget, urgotPos);

            SpellEffectCreate(out _, out _, "UrgotTeleportGreen.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, targetPos, owner, default, targetPos, true, false, false, false, false);
            SpellEffectCreate(out _, out _, "UrgotTeleportRed.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, swapTarget, default, urgotPos, swapTarget, default, urgotPos, true, false, false, false, false);

            // Target is slowed by 40% for 3 seconds after being swapped
            AddBuff((ObjAIBase)owner, swapTarget, new UrgotSlow(-0.40f), 1, 1, 3f,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
        }
    }
}

namespace CharScripts
{
    public class CharScriptUrgot : CharScript
    {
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
