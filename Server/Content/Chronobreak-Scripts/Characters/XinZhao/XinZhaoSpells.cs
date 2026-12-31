// Patch 4.20 Gold Standard — Xin Zhao
// Passive: Challenge (basic attacks & E reduce target's Armor by 15% for 3s; one challenged target at a time)
// Q: Three Talon Strike (AA reset; next 3 AAs deal +15/30/45/60/75 + 20% Total AD bonus physical dmg & -1s other CDs; 3rd hit knocks up 0.75s)
// W: Battle Cry (Passive: every 3rd AA heals 26/32/38/44/50 + 70% AP; Active: +40/50/60/70/80% AS for 5s)
// E: Audacious Charge (dash to target + Challenge; 70/105/140/175/210 + 60% AP AoE magic dmg + 25/30/35/40/45% slow for 2s)
// R: Crescent Sweep (75/175/275 + 100% Bonus AD + 15% target current HP physical AoE, max 600 vs monsters/minions; knocks back non-challenged; +15/20/25 Armor & MR per champion hit for 6s)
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
    internal static class XinZhaoKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public sealed class State
        {
            public AttackableUnit ChallengedTarget;
            public int QHitsRemaining;
            public int WPassiveCount;
        }

        private static readonly Dictionary<uint, State> States = new();

        static XinZhaoKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => States.Remove(c.NetId);
        }

        public static State For(ObjAIBase unit)
        {
            if (!States.TryGetValue(unit.NetId, out var s))
            {
                s = new State();
                States[unit.NetId] = s;
            }
            return s;
        }

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        public static void ApplyChallenge(ObjAIBase xin, AttackableUnit target)
        {
            if (target == null || target.Stats.IsDead || IsBuilding(target)) return;
            var st = For(xin);
            if (st.ChallengedTarget != null && st.ChallengedTarget != target && !st.ChallengedTarget.Stats.IsDead)
            {
                SpellBuffRemove(st.ChallengedTarget, nameof(Buffs.XenZhaoPuncture), xin, 0);
            }
            st.ChallengedTarget = target;
            AddBuff(xin, target, new Buffs.XenZhaoPuncture(), 1, 1, 3f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }
    }

    public class XenZhaoPuncture : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- Q: Three Talon Strike ----------------
    public class XenZhaoComboTarget : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var st = XinZhaoKit.For(owner);
            st.QHitsRemaining = 3;

            AddBuff(owner, owner, new Buffs.XenZhaoComboTarget(rank), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            CancelAutoAttack(owner, true);
        }
    }

    public class XenZhaoThrust : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class XenZhaoThrust2 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class XenZhaoThrust3 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- W: Battle Cry ----------------
    public class XenZhaoBattleCry : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        private static readonly float[] AttackSpeedBonus = { 0.40f, 0.50f, 0.60f, 0.70f, 0.80f };
        private const float Duration = 5f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            AddBuff(owner, owner, new Buffs.XenZhaoBattleCry(AttackSpeedBonus[rank - 1]), 1, 1, Duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ---------------- E: Audacious Charge ----------------
    public class XenZhaoSweep : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return target is LaneMinion ? false : null;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.25f && targetHp > 0.30f) return false;
            foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.65f || targetHp > 0.30f) return false;
                }
            }
            return null;
        }
        private static readonly float[] BaseDamage = { 70f, 105f, 140f, 175f, 210f };
        private static readonly float[] SlowPct = { 0.25f, 0.30f, 0.35f, 0.40f, 0.45f };
        private const float AoERadius = 250f;
        private const float SlowDuration = 2.0f;
        private const float DashSpeed = 2500f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override bool CanCast() => GetCanMove(owner);

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead) return;
            int rank = Math.Clamp(level, 1, 5);

            Vector3 start = GetUnitPosition(owner);
            Vector3 dest = GetUnitPosition(target);
            float dist = DistanceBetweenPoints(start, dest);
            float travelTime = Math.Clamp(dist / DashSpeed, 0.05f, 0.35f);

            FaceDirection(owner, dest);
            SpellEffectCreate(out _, out _, "xenZiou_AudaciousCharge_self_trail_01.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            owner.DashToLocation(dest.ToVector2(), DashSpeed, 0f, true, false);

            float damage = BaseDamage[rank - 1] + 0.60f * GetFlatMagicDamageMod(owner);
            float slow = SlowPct[rank - 1];

            CreateTimer(travelTime, () =>
            {
                if (owner.Stats.IsDead) return;
                Vector3 impactPos = target.Stats.IsDead ? GetUnitPosition(owner) : GetUnitPosition(target);
                SpellEffectCreate(out _, out _, "xenZiou_AudaciousCharge_tar_unit_instant.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, impactPos, default, default, impactPos, true, false, false, false, false);

                if (!target.Stats.IsDead)
                {
                    XinZhaoKit.ApplyChallenge(owner, target);
                }

                foreach (AttackableUnit unit in GetUnitsInArea(owner, impactPos, AoERadius, XinZhaoKit.Enemies, default, true).ToList())
                {
                    if (unit.Stats.IsDead) continue;
                    BreakSpellShields(unit);
                    ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, true, owner);
                    SpellEffectCreate(out _, out _, "xenZiou_AudaciousCharge_tar_03_unit_tar.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
                    if (!unit.Stats.IsDead)
                    {
                        AddBuff(owner, unit, new Buffs.XenZhaoSweepSlow(-slow), 1, 1, SlowDuration,
                            BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                    }
                }
            }, false, false);
        }
    }

    // ---------------- R: Crescent Sweep ----------------
    public class XenZhaoParry : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            int champsInRange = 0;
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, SweepRadius, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (unit is Champion && !unit.Stats.IsDead) champsInRange++;
            }
            if (champsInRange == 0) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            bool challenged = GetBuffCountFromCaster(c, owner, nameof(Buffs.XenZhaoPuncture)) > 0;
            if (champsInRange == 1 && !challenged && myHp > 0.40f && targetHp > 0.25f) return false;
            return champsInRange >= 2 || myHp <= 0.45f || targetHp <= 0.35f || challenged;
        }
        private static readonly float[] BaseDamage = { 75f, 175f, 275f };
        private static readonly float[] ResistsPerChamp = { 15f, 20f, 25f };
        private const float SweepRadius = 500f;
        private const float BuffDuration = 6f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            Vector3 center = GetUnitPosition(owner);
            float basePlusAd = BaseDamage[rank - 1] + 1.0f * GetFlatPhysicalDamageMod(owner);

            SpellEffectCreate(out _, out _, "xenZiou_ult_cas.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, center, owner, default, center, true, false, false, false, false);

            int champsHit = 0;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, center, SweepRadius, XinZhaoKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead) continue;
                bool isChallenged = GetBuffCountFromCaster(unit, owner, nameof(Buffs.XenZhaoPuncture)) > 0;

                float curHp = GetHealth(unit, PrimaryAbilityResourceType.MANA);
                float totalDamage = basePlusAd + curHp * 0.15f;
                if (unit is not Champion && totalDamage > 600f)
                {
                    totalDamage = 600f;
                }

                BreakSpellShields(unit);
                ApplyDamage(owner, unit, totalDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, owner);
                SpellEffectCreate(out _, out _, "xenZiou_utl_tar.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);

                if (unit is Champion)
                {
                    champsHit++;
                }

                // Knock back non-challenged targets
                if (!unit.Stats.IsDead && !isChallenged)
                {
                    MoveAway(unit, center, 1200f, 15f, 450f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 0f);
                    AddBuff(owner, unit, new Buffs.XenZhaoParryStun(), 1, 1, 0.5f,
                        BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
                }
            }

            if (champsHit > 0)
            {
                float bonusResist = ResistsPerChamp[rank - 1] * champsHit;
                AddBuff(owner, owner, new Buffs.XenZhaoParry(bonusResist), 1, 1, BuffDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }
}

namespace Buffs
{
    public class XenZhaoPuncture : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "XenZhaoPuncture",
            BuffTextureName = "XinZhao_TirelessWarrior.dds",
        };

        public override void OnUpdateStats()
        {
            // Challenge: -15% Armor
            IncPercentArmorMod(owner, -0.15f);
        }
    }

    public class XenZhaoComboTarget : BuffScript
    {
        public int Rank { get; }

        public XenZhaoComboTarget(int rank = 1)
        {
            Rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "weapon" },
            AutoBuffActivateEffect = new[] { "xenZiou_ChainAttack_cas_01.troy" },
            BuffName = "XenZhaoComboTarget",
            BuffTextureName = "XinZhao_ThreeTalon.dds",
        };

        public override void OnDeactivate(bool expired)
        {
            if (expired && owner is ObjAIBase xin)
            {
                Spells.XinZhaoKit.For(xin).QHitsRemaining = 0;
            }
        }
    }

    public class XenZhaoKnockup : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "XenZhaoKnockup",
            BuffTextureName = "XinZhao_ThreeTalon.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup" },
        };

        public override void OnActivate()
        {
            SetStunned(owner, true);
            // A short hop timed to the knock-up: with no distance to cover the movement, and the lift, would end at once.
            Vector3 pos = GetRandomPointInAreaUnit(owner, 10, 10);
            Move(owner, pos, 10f / Buff.Duration, 18f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 10f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
        }

        public override void OnDeactivate(bool expired) => SetStunned(owner, false);
    }

    public class XenZhaoBattleCry : BuffScript
    {
        private readonly float attackSpeedBonus;

        public XenZhaoBattleCry(float attackSpeedBonus = 0.40f)
        {
            this.attackSpeedBonus = attackSpeedBonus;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "weapon" },
            AutoBuffActivateEffect = new[] { "xenZiou_battle_cry_weapon_01.troy" },
            BuffName = "XenZhaoBattleCry",
            BuffTextureName = "XinZhao_BattleCry.dds",
        };

        public override void OnUpdateStats() => IncPercentAttackSpeedMod(owner, attackSpeedBonus);
    }

    public class XenZhaoSweepSlow : BuffScript
    {
        private readonly float slow;

        public XenZhaoSweepSlow(float slow = -0.25f)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "XenZhaoSweepSlow",
            BuffTextureName = "XinZhao_CrescentSweepNew.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }

    public class XenZhaoParryStun : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Stun",
            BuffTextureName = "XinZhao_CrescentSweep.dds",
        };

        public override void OnActivate() => SetStunned(owner, true);
        public override void OnDeactivate(bool expired) => SetStunned(owner, false);
    }

    public class XenZhaoParry : BuffScript
    {
        private readonly float bonusResist;

        public XenZhaoParry(float bonusResist = 15f)
        {
            this.bonusResist = bonusResist;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "xenZiou_SelfShield_01.troy" },
            BuffName = "XenZhaoParry",
            BuffTextureName = "XinZhao_CrescentSweep.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, bonusResist);
            IncFlatSpellBlockMod(owner, bonusResist);
        }
    }
}

namespace CharScripts
{
    public class CharScriptXinZhao : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [2, 0, 1, 3]; // E -> Q -> W -> R
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.15f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.30f;

        private static readonly float[] QBonusDamage = { 15f, 30f, 45f, 60f, 75f };
        private static readonly float[] WPassiveHeal = { 26f, 32f, 38f, 44f, 50f };

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK) return;
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;

            var st = Spells.XinZhaoKit.For(owner);

            // Passive: Challenge (-15% Armor for 3s)
            Spells.XinZhaoKit.ApplyChallenge(owner, target);

            // W Passive: heal every 3rd basic attack
            int wRank = owner.Spells.W.Level;
            if (wRank > 0)
            {
                st.WPassiveCount++;
                if (st.WPassiveCount >= 3)
                {
                    st.WPassiveCount = 0;
                    float heal = WPassiveHeal[Math.Clamp(wRank, 1, 5) - 1] + 0.70f * GetFlatMagicDamageMod(owner);
                    IncHealth(owner, heal, owner);
                    SpellEffectCreate(out _, out _, "xenZiou_heal_passive.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
                }
            }

            // Q: Three Talon Strike (3 empowered hits, -1s CD on W/E/R per hit, 3rd hit knocks up)
            if (st.QHitsRemaining > 0 && GetBuffCountFromCaster(owner, owner, nameof(Buffs.XenZhaoComboTarget)) > 0)
            {
                int qRank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
                int hitIndex = 4 - st.QHitsRemaining; // 1, 2, 3
                st.QHitsRemaining--;

                // Bonus physical damage: 15/30/45/60/75 + 20% Total AD
                damageAmount += QBonusDamage[qRank - 1] + 0.20f * GetTotalAttackDamage(owner);

                // Reduce W, E, R cooldowns by 1 second
                for (int slot = 1; slot <= 3; slot++)
                {
                    float cd = GetSlotSpellCooldownTime(owner, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                    if (cd > 0f)
                    {
                        SetSlotSpellCooldownTimeVer2(Math.Max(0f, cd - 1f), slot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
                    }
                }

                string hitFx = hitIndex switch
                {
                    1 => "xenZiou_ChainAttack_01.troy",
                    2 => "xenZiou_ChainAttack_02.troy",
                    _ => "xenZiou_ChainAttack_03.troy",
                };
                SpellEffectCreate(out _, out _, hitFx, default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

                if (st.QHitsRemaining <= 0)
                {
                    SpellBuffRemove(owner, nameof(Buffs.XenZhaoComboTarget), owner, 0);
                    if (!target.Stats.IsDead && !Spells.XinZhaoKit.IsBuilding(target))
                    {
                        AddBuff(owner, target, new Buffs.XenZhaoKnockup(), 1, 1, 0.75f,
                            BuffAddType.REPLACE_EXISTING, BuffType.KNOCKUP, 0, true, false, false);
                    }
                }
            }
        }
    }
}
