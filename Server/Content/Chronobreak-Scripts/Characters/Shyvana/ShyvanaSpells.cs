// Patch 4.20 Gold Standard — Shyvana
// Passive: Dragonborn (+5/10/15/20 Armor & MR at levels 1/6/11/16, doubled in Dragon Form)
// Q: Twin Bite (AA reset, 2nd hit 80/85/90/95/100% Total AD, -0.5s CD per AA; Dragon Form cleaves cone)
// W: Burnout (20/35/50/65/80 + 20% Bonus AD magic DPS, 30/35/40/45/50% decaying MS, +1s per AA up to +4s; Dragon trail)
// E: Flame Breath (60/100/140/180/220 + 60% AP piercing line / Dragon cone; 5s mark for 2% max HP magic on-hit, max 100 vs monsters)
// R: Custom, no Fury and no leap: swaps between the two forms at will (3s cooldown, learned for free at level 1).
//    Human: +15/25/35% attack speed. Dragon: never more than 1 attack per second, 300/350/400 attack range, attacks splash
//    for 60/80/100% AD within 150/175/200, +100/250/400 health, -30/15/0 movement speed, and she grows with the rank.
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
    internal static class ShyvanaKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public sealed class State
        {
            public bool IsDragon;
            public int BurnoutExtensions;
            public readonly Dictionary<uint, float> LastBurn = new();
            // A form swap changes her maximum health: the share of it she had, until the new maximum is in.
            public float? KeepHealth;
            public float OldMaxHealth;
            public float SwappedAt;
        }

        public const int FireballSlot = 6;

        public static int RRank(ObjAIBase shyvana) => Math.Clamp(shyvana.Spells.R.Level, 1, 3);

        private static readonly Dictionary<uint, State> States = new();

        static ShyvanaKit()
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

        public static void ApplyFlameBreathMark(ObjAIBase shyvana, AttackableUnit target)
        {
            AddBuff(shyvana, target, new Buffs.ShyvanaFireballMissile(), 1, 1, 5f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }

        public static void ProcFlameBreathOnHit(ObjAIBase shyvana, AttackableUnit target)
        {
            if (target.Stats.IsDead || IsBuilding(target)) return;
            if (GetBuffCountFromCaster(target, shyvana, nameof(Buffs.ShyvanaFireballMissile)) <= 0) return;

            float maxHp = GetMaxHealth(target, PrimaryAbilityResourceType.MANA);
            float dmg = maxHp * 0.02f;
            if (target is not Champion && dmg > 100f)
            {
                dmg = 100f;
            }
            ApplyDamage(shyvana, target, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                1, 0, 0, false, true, shyvana);
            SpellEffectCreate(out _, out _, "Shyvana_Base_flameBreath_reignite.troy", default, shyvana.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, shyvana, false, target, default, default, target, default, default, true, false, false, false, false);
        }

        public static void RememberHealth(ObjAIBase shyvana)
        {
            var st = For(shyvana);
            st.OldMaxHealth = shyvana.Stats.HealthPoints.Total;
            st.KeepHealth = shyvana.Stats.CurrentHealth / Math.Max(1f, st.OldMaxHealth);
            st.SwappedAt = GetGameTime();
        }

        public static void RestoreHealth(ObjAIBase shyvana)
        {
            var st = For(shyvana);
            if (st.KeepHealth is not { } share) return;
            float max = shyvana.Stats.HealthPoints.Total;
            bool changed = Math.Abs(max - st.OldMaxHealth) > 0.5f;
            if (!changed && GetGameTime() - st.SwappedAt < 0.5f) return;
            st.KeepHealth = null;
            if (changed && !shyvana.Stats.IsDead) ApiFunctionManager.SetHealth(shyvana, share * max);
        }

        // The Dragon's attacks burst into the fire of the Map 11 Dragon's.
        public static void DragonFx(string effect, ObjAIBase shyvana, AttackableUnit target, bool blast)
        {
            // The blast sprays away from the direction it is given.
            Vector2 back = shyvana.Position - target.Position;
            back = back.LengthSquared() > 0.01f ? Vector2.Normalize(back) : Vector2.UnitX;
            var fx = new EffectEmitter("SRU_Dragon", effect, shyvana, bindObj: blast ? null : target, position: target.Position,
                orientation: new Vector3(back.X, 0f, back.Y), flags: blast ? FXFlags.GivenDirection : 0, packageSkin: 0);
            GameServerLib.Services.SpecialEffectService.SpawnFx([fx], shyvana.NetId);
        }

        // The Dragon's attack lands with her fireball, as a basic attack.
        public static void FireballHit(ObjAIBase shyvana, AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            hitResult = missile?.CastInfo.Target?.HitResult ?? hitResult;
            ApplyDamage(shyvana, target, GetBaseAttackDamage(shyvana), DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, shyvana);
        }

        public static void ApplyBurnoutTick(ObjAIBase shyvana, Vector3 center, float radius, int wRank)
        {
            float[] dps = { 20f, 35f, 50f, 65f, 80f };
            float tickDamage = (dps[Math.Clamp(wRank, 1, 5) - 1] + 0.20f * GetFlatPhysicalDamageMod(shyvana)) * 0.5f;
            foreach (AttackableUnit unit in GetUnitsInArea(shyvana, center, radius, Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead) continue;
                // The aura and every trail patch share one burn per unit, so overlaps do not stack.
                var lastBurn = For(shyvana).LastBurn;
                if (lastBurn.TryGetValue(unit.NetId, out float burnedAt) && GetGameTime() - burnedAt < 0.45f) continue;
                lastBurn[unit.NetId] = GetGameTime();
                ApplyDamage(shyvana, unit, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, shyvana);
                SpellEffectCreate(out _, out _, "Shyvana_Base_W_tar.troy", default, shyvana.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, shyvana, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }
        }
    }

    public class ShyvanaPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- Q: Twin Bite (Human & Dragon) ----------------
    public class ShyvanaDoubleAttack : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            AddBuff(owner, owner, new Buffs.ShyvanaDoubleAttack(rank), 1, 1, 6f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            CancelAutoAttack(owner, true);
        }
    }

    public class ShyvanaDoubleAttackDragon : ShyvanaDoubleAttack { }

    public class ShyvanaDoubleAttackHit : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class ShyvanaDoubleAttackHitDragon : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- W: Burnout (Human & Dragon) ----------------
    public class ShyvanaImmolationAura : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        private static readonly float[] MoveSpeedPct = { 0.30f, 0.35f, 0.40f, 0.45f, 0.50f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var st = ShyvanaKit.For(owner);
            st.BurnoutExtensions = 0;

            AddBuff(owner, owner, new Buffs.ShyvanaImmolationAura(rank, MoveSpeedPct[rank - 1]), 1, 1, 3f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class ShyvanaImmolateDragon : ShyvanaImmolationAura { }

    // ---------------- Basic attacks: the Dragon spits the fireball of the Map 11 Dragon ----------------
    internal class ShyvanaBasicAttack : BasicAttack, IBasicAttackProjectile
    {
        public Spell SelectProjectile(AttackableUnit victim, HitResult result) =>
            ShyvanaKit.For(owner).IsDragon ? owner.Spells.Extra[ShyvanaKit.FireballSlot] : null;
    }
    internal class ShyvanaBasicAttack2 : ShyvanaBasicAttack { }
    internal class ShyvanaBasicAttack3 : ShyvanaBasicAttack { }
    internal class ShyvanaCritAttack : ShyvanaBasicAttack { }

    // ---------------- E: Flame Breath (Human) ----------------
    public class ShyvanaFireball : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 dir = targetPos - start;
            dir.Y = 0f;
            if (dir.LengthSquared() < 1f) dir = owner.Direction;
            dir = dir.LengthSquared() > 0.0001f ? Vector3.Normalize(dir) : new Vector3(1, 0, 0);
            Vector3 end = start + dir * 925f;
            FaceDirection(owner, end);

            SpellEffectCreate(out _, out _, "Shyvana_Base_flameBreath_cas_02.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            // ExtraSpell2 (slot 1) = ShyvanaFireballMissile
            SpellCast(owner, default, end, end, 1, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
        }
    }

    public class ShyvanaFireballMissile : SpellScript
    {
        private static readonly float[] BaseDamage = { 60f, 100f, 140f, 180f, 220f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead) return;
            int rank = Math.Clamp(level, 1, 5);
            float damage = BaseDamage[rank - 1] + 0.60f * GetFlatMagicDamageMod(owner);

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, true, owner);
            SpellEffectCreate(out _, out _, "Shyvana_Base_flameBreath_tar_02.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
            if (!target.Stats.IsDead)
            {
                ShyvanaKit.ApplyFlameBreathMark(owner, target);
            }
        }
    }

    // ---------------- E: Flame Breath (Dragon Cone) ----------------
    public class ShyvanaFireballDragon2 : SpellScript
    {
        private static readonly float[] BaseDamage = { 60f, 100f, 140f, 180f, 220f };
        private const float ConeRange = 650f;
        private const float ConeCosHalfAngle = 0.80f; // ~74 degree cone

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
            Vector3 dir = targetPos - start;
            dir.Y = 0f;
            if (dir.LengthSquared() < 1f) dir = owner.Direction;
            dir = dir.LengthSquared() > 0.0001f ? Vector3.Normalize(dir) : new Vector3(1, 0, 0);
            Vector3 end = start + dir * ConeRange;
            FaceDirection(owner, end);

            // Launch visual dragon cone FX missile (ExtraSpell5 = slot 4)
            SpellCast(owner, default, end, end, 4, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false, default);
            SpellEffectCreate(out _, out _, "Shyvana_Base_flameBreath_dragon_burn.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, start + dir * 300f, default, default, start + dir * 300f, true, false, false, false, false);

            float damage = BaseDamage[rank - 1] + 0.60f * GetFlatMagicDamageMod(owner);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, start, ConeRange, ShyvanaKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead) continue;
                Vector3 toUnit = GetUnitPosition(unit) - start;
                toUnit.Y = 0f;
                float dist = toUnit.Length();
                if (dist > 1f && Vector3.Dot(toUnit / dist, dir) < ConeCosHalfAngle && dist > 150f)
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, owner);
                SpellEffectCreate(out _, out _, "Shyvana_Base_flameBreath_tar_02.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
                if (!unit.Stats.IsDead)
                {
                    ShyvanaKit.ApplyFlameBreathMark(owner, unit);
                }
            }
        }
    }

    public class ShyvanaFireballDragonFxMissile : SpellScript
    {
        // Only a visual: the cone breaks the shields of those it hits.
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false, DoesntBreakShields = true };
    }

    // ---------------- R: form swap (custom) ----------------
    public class ShyvanaTransformCast : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        // Bots: a Dragon as soon as a champion is near, and from then on.
        public override bool? BotWantsCast(AttackableUnit target) =>
            !ShyvanaKit.For(owner).IsDragon && target is Champion && target.Team != owner.Team
            && Vector2.Distance(target.Position, owner.Position) < 900f;

        public override void SelfExecute()
        {
            if (ShyvanaKit.For(owner).IsDragon)
            {
                SpellBuffRemove(owner, nameof(Buffs.ShyvanaTransform), owner, 0);
                return;
            }
            AddBuff(owner, owner, new Buffs.ShyvanaTransform(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class ShyvanaPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShyvanaPassive",
            BuffTextureName = "ShyvanaReinforcedScales.dds",
            PersistsThroughDeath = true,
        };

        private static readonly float[] HumanAttackSpeed = { 0.15f, 0.25f, 0.35f };

        public override void OnUpdateStats()
        {
            int lvl = Math.Clamp(GetLevel(owner), 1, 18);
            float bonusResist = lvl >= 16 ? 20f : lvl >= 11 ? 15f : lvl >= 6 ? 10f : 5f;
            if (owner is ObjAIBase shyv && Spells.ShyvanaKit.For(shyv).IsDragon)
            {
                bonusResist *= 2f;
            }
            else if (owner is ObjAIBase { Spells.R.Level: > 0 } human)
            {
                IncPercentAttackSpeedMod(owner, HumanAttackSpeed[Spells.ShyvanaKit.RRank(human) - 1]);
            }
            IncFlatArmorMod(owner, bonusResist);
            IncFlatSpellBlockMod(owner, bonusResist);
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase shyv) return;
            Spells.ShyvanaKit.RestoreHealth(shyv);
            int lvl = GetLevel(owner);
            float resist = lvl >= 16 ? 20f : lvl >= 11 ? 15f : lvl >= 6 ? 10f : 5f;
            SetBuffToolTipVar(1, Spells.ShyvanaKit.For(shyv).IsDragon ? resist * 2f : resist);
        }
    }

    public class ShyvanaDoubleAttack : BuffScript
    {
        public int Rank { get; }

        public ShyvanaDoubleAttack(int rank = 1)
        {
            Rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "L_hand", "R_hand" },
            AutoBuffActivateEffect = new[] { "Shyvana_Base_doubleAttack_buf.troy", "Shyvana_Base_doubleAttack_buf.troy" },
            BuffName = "ShyvanaDoubleAttack",
            BuffTextureName = "ShyvanaTwinBite.dds",
        };
    }

    public class ShyvanaImmolationAura : BuffScript
    {
        private readonly int rank;
        private readonly float initialMs;
        private float startTime;
        private float lastTick;
        private float lastTrail;

        public ShyvanaImmolationAura(int rank = 1, float initialMs = 0.30f)
        {
            this.rank = rank;
            this.initialMs = initialMs;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Shyvana_Base_W_Burnout.troy" },
            BuffName = "ShyvanaImmolationAura",
            BuffTextureName = "ShyvanaScorchedEarth.dds",
        };

        public override void OnActivate()
        {
            startTime = GetTime();
        }

        public override void OnUpdateStats()
        {
            float elapsed = Math.Max(0f, GetTime() - startTime);
            // Movement speed decays by 15% of initial value per second
            float currentMs = Math.Max(0f, initialMs * (1f - 0.15f * elapsed));
            IncPercentMovementSpeedMod(owner, currentMs);
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase shyv || owner.Stats.IsDead) return;
            if (ExecutePeriodically(0.5f, ref lastTick, true))
            {
                Spells.ShyvanaKit.ApplyBurnoutTick(shyv, GetUnitPosition(shyv), 325f, rank);
            }
            if (Spells.ShyvanaKit.For(shyv).IsDragon && ExecutePeriodically(0.5f, ref lastTrail, true))
            {
                Vector3 trailPos = GetUnitPosition(shyv);
                EffectEmitter trailFx;
                SpellEffectCreate(out trailFx, out _, "shyvana_Base_scorchedEarth_dragon_01_trail.troy", default, shyv.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, shyv, false, default, default, trailPos, default, default, trailPos, false, false, false, false, false);
                for (int i = 1; i <= 7; i++)
                {
                    CreateTimer(i * 0.5f, () =>
                    {
                        if (!shyv.Stats.IsDead)
                        {
                            Spells.ShyvanaKit.ApplyBurnoutTick(shyv, trailPos, 175f, rank);
                        }
                    }, false, false);
                }
                CreateTimer(4f, () => trailFx?.SetToRemove(), false, false);
            }
        }
    }

    public class ShyvanaFireballMissile : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Shyvana_Base_flameBreath_indicator.troy" },
            BuffName = "ShyvanaFireballMissile",
            BuffTextureName = "ShyvanaFlameBreath.dds",
        };
    }

    public class ShyvanaTransform : BuffScript
    {
        private static readonly float[] BonusHealth = { 100f, 250f, 400f };
        private static readonly float[] SlowerBy = { 30f, 15f, 0f };
        private static readonly float[] BonusRange = { 175f, 225f, 275f }; // 300/350/400 in all
        // Of the Map 11 Dragon, which hides whoever it attacks. It grows as much as the range does.
        private static readonly float[] Size = { 0.64f, 0.75f, 0.86f };
        private const float MaxAttackSpeed = 1f;
        // She looks like the Map 11 Dragon, which fights in the air and spits fire (Spell1) for every attack.
        // Its Spell2 is the takeoff. It has no emotes or recall of its own: others stand in.
        private static readonly (string Hers, string Dragons)[] Animations =
        {
            ("Idle1", "FlyingIdle"), ("Attack1", "Spell1"), ("Attack2", "Spell1"), ("Attack3", "Spell1"), ("Crit", "Spell1"),
            ("Spell3", "Spell1"),
            ("Taunt", "idle_aggro7_BASE"), ("Laugh", "idle_al2ag_BASE"), ("Joke", "idle_alert3_BASE"), ("Dance", "Spell2"),
            ("Recall", "landing"),
        };

        private int? modelId;
        private bool sizeSet;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShyvanaTransform",
            BuffTextureName = "ShyvanaDragonsDescent.dds",
        };

        public override void OnActivate()
        {
            if (owner is not ObjAIBase shyv) return;
            Spells.ShyvanaKit.RememberHealth(shyv);
            Spells.ShyvanaKit.For(shyv).IsDragon = true;
            shyv.Stats.AttackSpeedMultiplier.MaxTotal = MaxAttackSpeed / shyv.Stats.AttackSpeedFlat;
            SwapSpell(shyv, 0, nameof(Spells.ShyvanaDoubleAttackDragon));
            SwapSpell(shyv, 1, nameof(Spells.ShyvanaImmolateDragon));
            SwapSpell(shyv, 2, nameof(Spells.ShyvanaFireballDragon2));

            SpellEffectCreate(out _, out _, "Shyvana_Base_ult_cast_02.troy", default, shyv.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, shyv, false, shyv, default, default, shyv, default, default, true, false, false, false, false);
        }

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase shyv) return;
            int i = Spells.ShyvanaKit.RRank(shyv) - 1;
            IncFlatAttackRangeMod(owner, BonusRange[i]);
            IncFlatHPPoolMod(owner, BonusHealth[i]);
            IncFlatMovementSpeedMod(owner, -SlowerBy[i]);
            IncScaleSkinCoef(Size[i] - 1f, owner);
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is not ObjAIBase shyv) return;
            Spells.ShyvanaKit.RememberHealth(shyv);
            Spells.ShyvanaKit.For(shyv).IsDragon = false;
            shyv.Stats.AttackSpeedMultiplier.MaxTotal = null;
            if (modelId is { } id)
            {
                PopCharacterData(shyv, id);
                foreach (var (hers, _) in Animations) ClearOverrideAnimation(hers, shyv);
            }

            SwapSpell(shyv, 0, nameof(Spells.ShyvanaDoubleAttack));
            SwapSpell(shyv, 1, nameof(Spells.ShyvanaImmolationAura));
            SwapSpell(shyv, 2, nameof(Spells.ShyvanaFireball));

            SpellEffectCreate(out _, out _, "Shyvana_Base_ult_transform_end.troy", default, shyv.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, shyv, false, shyv, default, default, shyv, default, default, true, false, false, false, false);
        }

        // Both forms share the basic ability cooldowns.
        private static void SwapSpell(ObjAIBase shyv, int slot, string name)
        {
            float cooldown = GetSlotSpellCooldownTime(shyv, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            SetSpell(shyv, slot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, name);
            SetSlotSpellCooldownTimeVer2(cooldown, slot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, shyv, false);
        }

        public override void OnUpdateActions()
        {
            // Dying returns her to human.
            if (owner.Stats.IsDead)
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            // The model waits for the new size to reach the clients, or she would flash up as large as the real Dragon.
            if (modelId != null || owner is not ObjAIBase shyv || shyv.Stats.Size.Total >= 1f) return;
            if (!sizeSet)
            {
                sizeSet = true;
                return;
            }
            modelId = PushCharacterData("SRU_Dragon", shyv, false);
            foreach (var (hers, dragons) in Animations) OverrideAnimation(hers, dragons, shyv);
        }
    }
}

namespace CharScripts
{
    public class CharScriptShyvana : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [2, 1, 0, 3]; // E -> W -> Q -> R
        public override int[]? BotSkillOrder => [1, 2, 0];      // Max W -> E -> Q
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        private static readonly float[] TwinBiteRatio = { 0.80f, 0.85f, 0.90f, 0.95f, 1.00f };
        private static readonly float[] SplashRatio = { 0.60f, 0.80f, 1.00f };
        private static readonly float[] SplashRadius = { 150f, 175f, 200f };
        private const int RSlot = 3;
        private bool clientTold;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.ShyvanaPassive(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);

            SetSpell(owner, Spells.ShyvanaKit.FireballSlot, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.DragonFireBall2));
            owner.Spells.Extra[Spells.ShyvanaKit.FireballSlot].PackageHashOverride =
                GameServerCore.Content.HashFunctions.HashStringNorm("[Character]SRU_Dragon00");

            // She has both forms from the start.
            if (owner.Spells.R.Level == 0)
            {
                IncSpellLevel(owner, RSlot, SpellSlotType.SpellSlots);
            }
        }

        // The client's data gives her a Fury bar and an aimed R.
        public override void OnUpdateActions()
        {
            if (clientTold || owner is not Champion champion) return;
            clientTold = true; // not in OnActivate: nobody is connected yet
            ApiFunctionManager.PreloadCharacter("SRU_Dragon", 0);
            champion.SetPARType((byte)PrimaryAbilityResourceType.None);
            if (ApiHandlers.PlayerManager.GetClientInfoByChampion(champion) is not { ClientId: >= 0 and var client }) return;
            var send = ApiHandlers.PacketNotifier;
            var r = champion.Spells.R;
            // Naming the spell again first: a targeting change alone only shows after the first cast.
            send.NotifyChangeSlotSpellData(client, champion, RSlot, ChangeSlotSpellDataType.SpellName, newName: r.SpellName);
            send.NotifyS2C_SetSpellLevel(client, champion.NetId, RSlot, r.Level);
            send.NotifyChangeSlotSpellData(client, champion, RSlot, ChangeSlotSpellDataType.TargetingType, targetingType: r.TargetingType);
            send.NotifyChangeSlotSpellData(client, champion, RSlot, ChangeSlotSpellDataType.RangeDisplay, newDisplayRange: 1f);
            if (r.CurrentCooldown > 0)
            {
                send.NotifyCHAR_SetCooldown(champion, RSlot, r.CurrentCooldown, r.Cooldown, client);
            }
        }

        // A reconnecting client has none of it.
        public override void OnReconnect() => clientTold = false;

        // A champion swap: the next champion's R must not keep this range circle.
        public override void OnDeactivate()
        {
            if (clientTold && owner is Champion champion
                && ApiHandlers.PlayerManager.GetClientInfoByChampion(champion) is { ClientId: >= 0 and var client })
            {
                ApiHandlers.PacketNotifier.NotifyChangeSlotSpellData(client, champion, RSlot, ChangeSlotSpellDataType.RangeDisplay, newDisplayRange: 0f);
            }
        }

        // Dragon attacks: no on-hit effects and no E mark for the ones around the target.
        private void Splash(AttackableUnit target)
        {
            Spells.ShyvanaKit.DragonFx("SRU_Dragon_BA2_Impact.troy", owner, target, true);
            int i = Spells.ShyvanaKit.RRank(owner) - 1;
            float damage = GetTotalAttackDamage(owner) * SplashRatio[i];
            foreach (AttackableUnit unit in GetUnitsInArea(owner, GetUnitPosition(target), SplashRadius[i], Spells.ShyvanaKit.Enemies, default, true).ToList())
            {
                if (unit == target || unit.Stats.IsDead) continue;
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
                Spells.ShyvanaKit.DragonFx("SRU_Dragon_BA2_tar.troy", owner, unit, false);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK) return;
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;

            var st = Spells.ShyvanaKit.For(owner);

            if (st.IsDragon) Splash(target);

            // E mark: 2% max HP magic on-hit
            Spells.ShyvanaKit.ProcFlameBreathOnHit(owner, target);

            // W: extend Burnout by 1s per AA (up to 4 extensions)
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.ShyvanaImmolationAura)) > 0 && st.BurnoutExtensions < 4)
            {
                st.BurnoutExtensions++;
                float remaining = GetBuffRemainingDuration(owner, nameof(Buffs.ShyvanaImmolationAura));
                int wRank = Math.Clamp(owner.Spells.W.Level, 1, 5);
                float[] ms = { 0.30f, 0.35f, 0.40f, 0.45f, 0.50f };
                AddBuff(owner, owner, new Buffs.ShyvanaImmolationAura(wRank, ms[wRank - 1]), 1, 1, remaining + 1f,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }

            // Q: Twin Bite second strike (+ Dragon cleave) or -0.5s Q cooldown
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.ShyvanaDoubleAttack)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.ShyvanaDoubleAttack), owner, 0);
                int qRank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
                float bonusHit = GetTotalAttackDamage(owner) * TwinBiteRatio[qRank - 1];

                ApplyDamage(owner, target, bonusHit, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_PROC,
                    1, 0, 0, false, false, owner);
                SpellEffectCreate(out _, out _, "Shyvana_Base_doubleAttack_tar.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

                // Second strike also procs E mark
                Spells.ShyvanaKit.ProcFlameBreathOnHit(owner, target);

                // Dragon Form: cleave all enemies in front
                if (st.IsDragon)
                {
                    Vector3 pos = GetUnitPosition(owner);
                    Vector3 forward = GetUnitPosition(target) - pos;
                    forward.Y = 0f;
                    forward = forward.LengthSquared() > 0.001f ? Vector3.Normalize(forward) : owner.Direction;
                    float totalCleave = GetTotalAttackDamage(owner) + bonusHit;
                    foreach (AttackableUnit unit in GetUnitsInArea(owner, pos, Math.Max(325f, owner.Stats.Range.Total), Spells.ShyvanaKit.Enemies, default, true).ToList())
                    {
                        if (unit == target || unit.Stats.IsDead) continue;
                        Vector3 toU = GetUnitPosition(unit) - pos;
                        toU.Y = 0f;
                        if (toU.LengthSquared() > 1f && Vector3.Dot(Vector3.Normalize(toU), forward) < 0.25f) continue;

                        ApplyDamage(owner, unit, totalCleave, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                            1, 0, 0, false, false, owner);
                        Spells.ShyvanaKit.ProcFlameBreathOnHit(owner, unit);
                    }
                }
            }
            else if (owner.Spells.Q.Level > 0)
            {
                float qCd = GetSlotSpellCooldownTime(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (qCd > 0f)
                {
                    SetSlotSpellCooldownTimeVer2(Math.Max(0f, qCd - 0.5f), 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
                }
            }
        }
    }
}
