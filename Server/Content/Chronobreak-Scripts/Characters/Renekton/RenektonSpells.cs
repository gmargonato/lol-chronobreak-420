// Patch 4.20 Gold Standard — Renekton
// Passive: Reign of Anger (Fury 0-100: +5/AA, decays OOC after 12s; 50 Fury empowers Q/W/Dice; +50% Fury gain below 50% HP)
// Q: Cull the Meek (60/90/120/150/180 + 80% Bonus AD physical AoE + 5% heal [20% vs champs], cap 50-150; 50 Fury: 90-270 + 120% Bonus AD, 10% heal, cap 150-450)
// W: Ruthless Predator (AA reset hitting 2x for 10/30/50/70/90 + 150% Total AD + 0.75s stun; 50 Fury: 3x for 15-135 + 225% Total AD + 1.5s stun)
// E: Slice and Dice (dash dealing 30/60/90/120/150 + 90% Bonus AD; hitting enemy unlocks Dice 4s; 50 Fury Dice deals 45-225 + 135% Bonus AD & shreds 15/20/25/30/35% Armor 4s)
// R: Dominus (15s +200/400/800 bonus HP + 30/60/120 + 10% AP magic DPS aura + 5 Fury/s)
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
    internal static class RenektonKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public sealed class State
        {
            public float LastCombatTime;
            public float SliceCastTime;
        }

        private static readonly Dictionary<uint, State> States = new();

        static RenektonKit()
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

        public static float GetFury(ObjAIBase renek) => GetPAR(renek, PrimaryAbilityResourceType.Rage);

        public static bool HasEmpoweredFury(ObjAIBase renek) => GetFury(renek) >= 50f;

        public static void ConsumeEmpoweredFury(ObjAIBase renek) =>
            IncPAR(renek, -50f, PrimaryAbilityResourceType.Rage);

        public static void GainFury(ObjAIBase renek, float amount)
        {
            For(renek).LastCombatTime = GetTime();
            float hpPct = GetHealthPercent(renek, PrimaryAbilityResourceType.MANA);
            if (hpPct < 0.50f)
            {
                amount *= 1.5f;
            }
            IncPAR(renek, amount, PrimaryAbilityResourceType.Rage);
        }

        public static void RestoreSlice(ObjAIBase renek)
        {
            var st = For(renek);
            if (renek.Spells.E.SpellName != nameof(RenektonSliceAndDice))
            {
                SetSpell(renek, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(RenektonSliceAndDice));
            }
            int rank = Math.Clamp(renek.Spells.E.Level, 1, 5);
            float[] cds = { 18f, 17f, 16f, 15f, 14f };
            float baseCd = cds[rank - 1] * (1f + GetPercentCooldownMod(renek));
            float elapsed = GetTime() - st.SliceCastTime;
            float remaining = Math.Max(0f, baseCd - elapsed);
            SetSlotSpellCooldownTimeVer2(remaining, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, renek, false);
        }

        public static void Fx(ObjAIBase caster, string fx, AttackableUnit target) =>
            Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(
                out _, out _, fx, default, caster.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, caster,
                false, target, default, default, target, default, default, true, false, false, false, false);

        public static void FxPos(ObjAIBase caster, string fx, Vector3 pos) =>
            Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(
                out _, out _, fx, default, caster.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, caster,
                false, default, default, pos, default, default, pos, true, false, false, false, false);
    }

    // ---------------- Q: Cull the Meek ----------------
    public class RenektonCleave : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        private static readonly float[] NormalBase = { 60f, 90f, 120f, 150f, 180f };
        private static readonly float[] FuryBase = { 90f, 135f, 180f, 225f, 270f };
        private static readonly float[] NormalHealCap = { 50f, 75f, 100f, 125f, 150f };
        private static readonly float[] FuryHealCap = { 150f, 225f, 300f, 375f, 450f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            bool empowered = RenektonKit.HasEmpoweredFury(owner);
            if (empowered)
            {
                RenektonKit.ConsumeEmpoweredFury(owner);
            }

            float bonusAd = GetFlatPhysicalDamageMod(owner);
            float damage = empowered
                ? FuryBase[rank - 1] + 1.20f * bonusAd
                : NormalBase[rank - 1] + 0.80f * bonusAd;
            float healCap = empowered ? FuryHealCap[rank - 1] : NormalHealCap[rank - 1];
            float nonChampHealPct = empowered ? 0.10f : 0.05f;
            float champHealPct = 0.20f;

            Vector3 pos = GetUnitPosition(owner);
            RenektonKit.FxPos(owner, empowered ? "renektoncleave_trail_rage.troy" : "RenektonCleave_trail.troy", pos);

            float totalHeal = 0f;
            float furyGain = 0f;

            foreach (AttackableUnit unit in GetUnitsInArea(owner, pos, 325f, RenektonKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead || RenektonKit.IsBuilding(unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, owner);

                totalHeal += damage * (unit is Champion ? champHealPct : nonChampHealPct);
                if (!empowered)
                {
                    furyGain += 5f;
                }
            }

            if (totalHeal > 0f)
            {
                IncHealth(owner, Math.Min(totalHeal, healCap), owner);
            }
            if (!empowered && furyGain > 0f)
            {
                RenektonKit.GainFury(owner, Math.Min(furyGain, 25f));
            }
        }
    }

    // ---------------- W: Ruthless Predator ----------------
    public class RenektonPreExecute : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            AddBuff(owner, owner, new Buffs.RenektonPreExecute(rank), 1, 1, 7f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            CancelAutoAttack(owner, true);
        }
    }

    public class RenektonExecute : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class RenektonSuperExecute : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class RenektonExecuteAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- E1: Slice ----------------
    public class RenektonSliceAndDice : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        private static readonly float[] BaseDamage = { 30f, 60f, 90f, 120f, 150f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => GetCanMove(owner);

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var st = RenektonKit.For(owner);
            st.SliceCastTime = GetTime();

            float damage = BaseDamage[rank - 1] + 0.90f * GetFlatPhysicalDamageMod(owner);
            ExecuteDash(damage, empoweredDice: false, shredPercent: 0f);
        }

        protected void ExecuteDash(float damage, bool empoweredDice, float shredPercent)
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 dir = targetPos - start;
            dir.Y = 0f;
            if (dir.LengthSquared() < 1f)
            {
                dir = owner.Direction;
                dir.Y = 0f;
            }
            dir = dir.LengthSquared() > 0.0001f ? Vector3.Normalize(dir) : new Vector3(1, 0, 0);

            Vector3 dest = start + dir * 450f;
            FaceDirection(owner, dest);
            RenektonKit.Fx(owner, empoweredDice ? "RenektonSliceDice_buf_rage.troy" : "RenektonSliceDice_buf.troy", owner);
            owner.DashToLocation(dest.ToVector2(), 1200f, 0f, true, false);

            Vector2 a = start.ToVector2();
            Vector2 b = dest.ToVector2();
            Vector3 mid = (start + dest) * 0.5f;

            bool hitAny = false;
            float furyGain = 0f;

            foreach (AttackableUnit unit in GetUnitsInArea(owner, mid, 350f, RenektonKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead || RenektonKit.IsBuilding(unit)) continue;
                // Check distance to dash segment
                Vector2 ab = b - a;
                float lenSq = ab.LengthSquared();
                float t = lenSq > 0.0001f ? Math.Clamp(Vector2.Dot(unit.Position - a, ab) / lenSq, 0f, 1f) : 0f;
                float dist = Vector2.Distance(unit.Position, a + ab * t);
                if (dist > 150f) continue;

                hitAny = true;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, owner);
                RenektonKit.Fx(owner, "RenektonSliceDice_tar.troy", unit);

                if (empoweredDice && shredPercent > 0f && !unit.Stats.IsDead)
                {
                    AddBuff(owner, unit, new Buffs.RenektonSliceAndDiceShred(shredPercent), 1, 1, 4f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
                }
                else if (!empoweredDice)
                {
                    furyGain += 2f;
                }
            }

            if (!empoweredDice)
            {
                if (furyGain > 0f)
                {
                    RenektonKit.GainFury(owner, Math.Min(furyGain, 30f));
                }
                if (hitAny && this is not RenektonDice)
                {
                    AddBuff(owner, owner, new Buffs.RenektonSliceAndDiceTimer(), 1, 1, 4f,
                        BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                    SetSpell(owner, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(RenektonDice));
                    SetSlotSpellCooldownTimeVer2(0.15f, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
                }
            }
        }
    }

    // ---------------- E2: Dice ----------------
    public class RenektonDice : RenektonSliceAndDice
    {
        private static readonly float[] NormalBase = { 30f, 60f, 90f, 120f, 150f };
        private static readonly float[] FuryBase = { 45f, 90f, 135f, 180f, 225f };
        private static readonly float[] ArmorShred = { 0.15f, 0.20f, 0.25f, 0.30f, 0.35f };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            SpellBuffRemove(owner, nameof(Buffs.RenektonSliceAndDiceTimer), owner, 0);
            RenektonKit.RestoreSlice(owner);

            bool empowered = RenektonKit.HasEmpoweredFury(owner);
            if (empowered)
            {
                RenektonKit.ConsumeEmpoweredFury(owner);
            }

            float bonusAd = GetFlatPhysicalDamageMod(owner);
            float damage = empowered
                ? FuryBase[rank - 1] + 1.35f * bonusAd
                : NormalBase[rank - 1] + 0.90f * bonusAd;

            ExecuteDash(damage, empoweredDice: empowered, shredPercent: empowered ? ArmorShred[rank - 1] : 0f);
        }
    }

    // ---------------- R: Dominus ----------------
    public class RenektonReignOfTheTyrant : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        private static readonly float[] BonusHp = { 200f, 400f, 800f };
        private static readonly float[] AuraDps = { 30f, 60f, 120f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            RenektonKit.Fx(owner, "RenektonDominus_transform.troy", owner);
            AddBuff(owner, owner, new Buffs.RenektonReignOfTheTyrant(BonusHp[rank - 1], AuraDps[rank - 1]), 1, 1, 15f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class RenektonPassive : BuffScript
    {
        private float _lastTick;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RenektonPassive",
            BuffTextureName = "Renekton_Predator.dds",
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase renek || renek.Stats.IsDead) return;
            if (!ExecutePeriodically(0.5f, ref _lastTick, true)) return;

            var st = Spells.RenektonKit.For(renek);
            if (GetTime() - st.LastCombatTime >= 12f && Spells.RenektonKit.GetFury(renek) > 0f)
            {
                IncPAR(renek, -2.5f, PrimaryAbilityResourceType.Rage);
            }
        }
    }

    public class RenektonPreExecute : BuffScript
    {
        private static readonly float[] NormalBase = { 10f, 30f, 50f, 70f, 90f };
        private static readonly float[] FuryBase = { 15f, 45f, 75f, 105f, 135f };
        private readonly int _rank;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Renekton_Weapon_Hot.troy" },
            BuffName = "RenektonPreExecute",
            BuffTextureName = "Renekton_Execute.dds",
        };

        public RenektonPreExecute(int rank = 1)
        {
            _rank = Math.Clamp(rank, 1, 5);
        }

        public override void OnUpdateStats()
        {
            IncFlatAttackRangeMod(owner, 50f);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || Spells.RenektonKit.IsBuilding(target)) return;
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;
            if (owner is not ObjAIBase renek) return;

            bool empowered = Spells.RenektonKit.HasEmpoweredFury(renek);
            if (empowered)
            {
                Spells.RenektonKit.ConsumeEmpoweredFury(renek);
            }

            float totalAd = GetTotalAttackDamage(renek);
            // Total damage: Normal = Base + 150% Total AD (2 hits); Fury = FuryBase + 225% Total AD (3 hits)
            // Replace the base AA damageAmount with total physical damage
            damageAmount = empowered
                ? FuryBase[_rank - 1] + 2.25f * totalAd
                : NormalBase[_rank - 1] + 1.50f * totalAd;

            float stunDur = empowered ? 1.5f : 0.75f;
            if (!target.Stats.IsDead)
            {
                AddBuff(renek, target, new RenektonWStun(), 1, 1, stunDur,
                    BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
            }

            if (!empowered)
            {
                // 2 strikes grant +10 Fury total (+5 already from OnHitUnit passive -> +5 extra here)
                Spells.RenektonKit.GainFury(renek, 5f);
            }

            SpellBuffRemoveCurrent(owner);
        }
    }

    public class RenektonWStun : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RenektonWStun",
            BuffTextureName = "Renekton_Execute.dds",
        };

        public override void OnActivate() => SetStunned(owner, true);
        public override void OnDeactivate(bool expired) => SetStunned(owner, false);
    }

    public class RenektonSliceAndDiceTimer : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RenektonSliceAndDiceTimer",
            BuffTextureName = "Renekton_Dice.dds",
            PersistsThroughDeath = true,
        };

        public override void OnDeactivate(bool expired)
        {
            if (expired && owner is ObjAIBase renek)
            {
                Spells.RenektonKit.RestoreSlice(renek);
            }
        }
    }

    public class RenektonSliceAndDiceShred : BuffScript
    {
        private readonly float _shred;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RenektonSliceAndDiceShred",
            BuffTextureName = "Renekton_Dice.dds",
        };

        public RenektonSliceAndDiceShred(float shred = 0.15f)
        {
            _shred = shred;
        }

        public override void OnUpdateStats()
        {
            IncPercentArmorMod(owner, -_shred);
        }
    }

    public class RenektonReignOfTheTyrant : BuffScript
    {
        private readonly float _bonusHp;
        private readonly float _dps;
        private float _lastTick;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "RenektonDominus_aura.troy" },
            BuffName = "RenektonReignOfTheTyrant",
            BuffTextureName = "Renekton_Dominus.dds",
        };

        public RenektonReignOfTheTyrant(float bonusHp = 200f, float dps = 30f)
        {
            _bonusHp = bonusHp;
            _dps = dps;
        }

        public override void OnActivate()
        {
            IncHealth(owner, _bonusHp, owner);
        }

        public override void OnUpdateStats()
        {
            IncFlatHPPoolMod(owner, _bonusHp);
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase renek || renek.Stats.IsDead) return;
            if (!ExecutePeriodically(0.5f, ref _lastTick, true)) return;

            // +5 Fury per second
            IncPAR(renek, 2.5f, PrimaryAbilityResourceType.Rage);

            float tickDmg = (_dps + 0.10f * GetFlatMagicDamageMod(renek)) * 0.5f;
            Vector3 pos = GetUnitPosition(renek);
            foreach (AttackableUnit unit in GetUnitsInArea(renek, pos, 375f, Spells.RenektonKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead || Spells.RenektonKit.IsBuilding(unit)) continue;
                ApplyDamage(renek, unit, tickDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, renek);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptRenekton : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [2, 1, 0, 3]; // E -> W -> Q -> R
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.RenektonPassive(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK) return;
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;
            Spells.RenektonKit.GainFury(owner, 5f);
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            Spells.RenektonKit.For(owner).LastCombatTime = GetTime();
        }
    }
}
