// Patch 4.20 Gold Standard — Vladimir
// Passive: Crimson Pact (+1 AP per 40 Bonus HP; +1.4 Bonus HP per 1 AP; non-recursive)
// Q: Transfusion (90/125/160/195/230 + 60% AP magic dmg; heals 15/25/35/45/55 + 25% AP)
// W: Sanguine Pool (20% current HP cost; 2s untargetable + 40% slow; 80/135/190/245/300 + 15% Bonus HP magic dmg over 2s; heals 15% of dmg dealt)
// E: Tides of Blood (30/40/50/60/70 HP cost, +25%/stack; 60/85/110/135/160 base +25%/stack + 45% AP magic AoE; max 4 stacks granting +4/5/6/7/8% healing/regen each for 10s)
// R: Hemoplague (+12% damage taken amp for 5s, then detonates for 150/250/350 + 70% AP magic damage)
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
    internal static class VladimirKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static void PayHealth(ObjAIBase vlad, float cost)
        {
            float curHp = GetHealth(vlad, PrimaryAbilityResourceType.MANA);
            float actual = Math.Min(cost, Math.Max(0f, curHp - 1f));
            if (actual > 0f)
            {
                IncHealth(vlad, -actual, vlad);
            }
        }
    }

    public class VladimirBloodGorged : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- Q: Transfusion ----------------
    public class VladimirTransfusion : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;
        private static readonly float[] BaseDamage = { 90f, 125f, 160f, 195f, 230f };
        private static readonly float[] BaseHeal = { 15f, 25f, 35f, 45f, 55f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead) return;
            int rank = Math.Clamp(level, 1, 5);
            float ap = GetFlatMagicDamageMod(owner);

            float damage = BaseDamage[rank - 1] + 0.60f * ap;
            float heal = BaseHeal[rank - 1] + 0.25f * ap;

            SpellEffectCreate(out _, out _, "Vladimir_Base_Q_cas.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            SpellEffectCreate(out _, out _, "Vladimir_Base_Q_tar.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, true, owner);

            IncHealth(owner, heal, owner);
            SpellEffectCreate(out _, out _, "Vladimir_Base_Q_heal_tar.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }
    }

    public class VladimirTransfusionHeal : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- W: Sanguine Pool ----------------
    public class VladimirSanguinePool : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Untargetable;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (target == owner) return myHp <= 0.45f;
            if (target is Champion c)
                return myHp <= 0.35f && Vector2.Distance(owner.Position, c.Position) <= 400f;
            return false;
        }
        private static readonly float[] TotalBaseDamage = { 80f, 135f, 190f, 245f, 300f };
        private const float PoolDuration = 2.0f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            float curHp = GetHealth(owner, PrimaryAbilityResourceType.MANA);
            VladimirKit.PayHealth(owner, curHp * 0.20f);

            float totalDmg = TotalBaseDamage[rank - 1] + 0.15f * GetFlatHPPoolMod(owner);
            AddBuff(owner, owner, new Buffs.VladimirSanguinePool(totalDmg / 4f), 1, 1, PoolDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ---------------- E: Tides of Blood ----------------
    public class VladimirTidesofBlood : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.25f) return false;
            if (target is not Champion && myHp < 0.45f) return false;
            if (Vector2.Distance(owner.Position, target.Position) > Radius) return false;
            return null;
        }
        private static readonly float[] BaseDamage = { 60f, 85f, 110f, 135f, 160f };
        private static readonly float[] BaseHpCost = { 30f, 40f, 50f, 60f, 70f };
        private const float Radius = 610f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            int stacks = GetBuffCountFromCaster(owner, owner, nameof(Buffs.VladimirTidesofBloodCost));
            float stackMult = 1f + 0.25f * stacks;

            float hpCost = BaseHpCost[rank - 1] * stackMult;
            VladimirKit.PayHealth(owner, hpCost);

            float damage = BaseDamage[rank - 1] * stackMult + 0.45f * GetFlatMagicDamageMod(owner);
            Vector3 pos = GetUnitPosition(owner);

            SpellEffectCreate(out _, out _, "Vladimir_Base_E_cas.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, pos, owner, default, pos, true, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, pos, Radius, VladimirKit.Enemies, default, true).ToList())
            {
                if (!IsValidEnemyTarget(owner, unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, owner);
                SpellEffectCreate(out _, out _, "Vladimir_Base_E_tar.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }

            AddBuff(owner, owner, new Buffs.VladimirTidesofBloodCost(), 4, 1, 10f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class VladimirTidesofBloodNuke : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class VladimirTidesofBloodHeal : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- R: Hemoplague ----------------
    public class VladimirHemoplague : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 700f, Radius: Radius, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant);

        public override bool? BotWantsCast(AttackableUnit target) => target is Champion ? null : false;
        private static readonly float[] PopDamage = { 150f, 250f, 350f };
        private const float Radius = 375f;
        private const float Duration = 5f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            float popDmg = PopDamage[rank - 1] + 0.70f * GetFlatMagicDamageMod(owner);

            SpellEffectCreate(out _, out _, "Vladimir_Base_R_AoE_nova.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, targetPos, default, default, targetPos, true, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, targetPos, Radius, VladimirKit.Enemies, default, true).ToList())
            {
                if (!IsValidEnemyTarget(owner, unit)) continue;
                BreakSpellShields(unit);
                AddBuff(owner, unit, new Buffs.VladimirHemoplagueDebuff(popDmg), 1, 1, Duration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }
    }

    public class VladimirHemoplagueMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }
}

namespace Buffs
{
    public class VladimirBloodGorged : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VladimirBloodGorged",
            BuffTextureName = "Vladimir_BloodGorged.dds",
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase vlad) return;

            // Both are read before adding either: this tick's stats don't hold last tick's grants, so no feedback.
            float bonusHp = GetFlatHPPoolMod(vlad);
            float ap = GetFlatMagicDamageMod(vlad);
            IncFlatMagicDamageMod(owner, bonusHp / 40f);
            IncFlatHPPoolMod(owner, ap * 1.4f);
            IncPercentHPRegenMod(owner, TidesHealAmp(vlad));
        }

        // Tides of Blood's healing bonus is applied here, once: each of its stacks is its own script instance.
        public override float OnHeal(float health) => owner is ObjAIBase vlad ? health * (1f + TidesHealAmp(vlad)) : health;

        private static float TidesHealAmp(ObjAIBase vlad)
        {
            int stacks = GetBuffCountFromCaster(vlad, vlad, nameof(VladimirTidesofBloodCost));
            int rank = Math.Clamp(vlad.Spells.E.Level, 1, 5);
            return stacks * vlad.Spells.E.Data.Effect4Amount[rank] / 100f;
        }
    }

    public class VladimirSanguinePool : BuffScript
    {
        private readonly float damagePerTick;
        private float startTime;
        private float lastTick;

        public VladimirSanguinePool(float damagePerTick = 20f)
        {
            this.damagePerTick = damagePerTick;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Vladimir_Base_W_buf.troy" },
            BuffName = "VladimirSanguinePool",
            BuffTextureName = "Vladimir_SanguinePool.dds",
        };

        public override void OnActivate()
        {
            startTime = GetTime();
            SetTargetable(owner, false);
            SetGhosted(owner, true);
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetTargetable(owner, true);
            SetGhosted(owner, false);
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
        }

        public override void OnUpdateStats()
        {
            // Brief 37.5% decaying movement speed burst over the first 1.0s
            float elapsed = GetTime() - startTime;
            if (elapsed < 1.0f)
            {
                IncPercentMovementSpeedMod(owner, 0.375f * (1f - elapsed));
            }
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase vlad || owner.Stats.IsDead) return;
            if (!ExecutePeriodically(0.5f, ref lastTick, true)) return;

            Vector3 pos = GetUnitPosition(vlad);
            float totalHeal = 0f;
            foreach (AttackableUnit unit in GetUnitsInArea(vlad, pos, 350f, Spells.VladimirKit.Enemies, default, true).ToList())
            {
                if (!IsValidEnemyTarget(vlad, unit)) continue;
                float healthBefore = unit.Stats.CurrentHealth;
                ApplyDamage(vlad, unit, damagePerTick, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, vlad);
                totalHeal += Math.Max(0f, healthBefore - unit.Stats.CurrentHealth) * 0.15f;
                if (!unit.Stats.IsDead)
                {
                    AddBuff(vlad, unit, new VladimirSanguinePoolSlow(), 1, 1, 1.0f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
            if (totalHeal > 0f)
            {
                IncHealth(vlad, totalHeal, vlad);
            }
        }
    }

    public class VladimirSanguinePoolSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "VladimirSanguinePoolSlow",
            BuffTextureName = "Vladimir_SanguinePool.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, -0.40f);
    }

    public class VladimirTidesofBloodCost : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VladimirTidesofBloodCost",
            BuffTextureName = "Vladimir_TidesofBlood.dds",
        };
    }

    public class VladimirHemoplagueDebuff : BuffScript
    {
        private readonly float popDamage;

        public VladimirHemoplagueDebuff(float popDamage = 150f)
        {
            this.popDamage = popDamage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Vladimir_Base_R_debuff.troy" },
            BuffName = "VladimirHemoplagueDebuff",
            BuffTextureName = "Vladimir_Hemoplague.dds",
        };

        public override void OnPreMitigationDamage(AttackableUnit unit, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            // Patch 4.20: +12% increased damage from all sources
            damageAmount *= 1.12f;
        }

        public override void OnDeactivate(bool expired)
        {
            if (expired && !owner.Stats.IsDead && attacker != null)
            {
                SpellEffectCreate(out _, out _, "Vladimir_Base_R_damageproc.troy", default, attacker.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, attacker, false, owner, default, default, owner, default, default, true, false, false, false, false);
                ApplyDamage(attacker, owner, popDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, attacker);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptVladimir : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [3, 0, 2]; // R -> Q -> E; W (Sanguine Pool) omitted from offense
        public override int[]? BotSkillOrder => [0, 2, 1];
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.35f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.VladimirBloodGorged(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }
    }
}
