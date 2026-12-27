// Patch 4.20 Gold Standard — Shyvana
// Passive: Dragonborn (+5/10/15/20 Armor & MR at levels 1/6/11/16, doubled in Dragon Form; Fury regen + on-hit)
// Q: Twin Bite (AA reset, 2nd hit 80/85/90/95/100% Total AD, -0.5s CD per AA; Dragon Form cleaves cone)
// W: Burnout (20/35/50/65/80 + 20% Bonus AD magic DPS, 30/35/40/45/50% decaying MS, +1s per AA up to +4s; Dragon trail)
// E: Flame Breath (60/100/140/180/220 + 60% AP piercing line / Dragon cone; 5s mark for 2% max HP magic on-hit, max 100 vs monsters)
// R: Dragon's Descent (100 Fury, dash + knockback + 175/300/425 + 70% AP magic damage, Dragon Form drains 5 Fury/s)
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
            public readonly HashSet<uint> UltHits = new();
            public readonly Dictionary<uint, float> LastBurn = new();
            public Vector3 LeapDestination;
            public float LeapDamage;
        }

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

        public static void GrantFury(ObjAIBase shyvana, float amount)
        {
            if (shyvana.Spells.R.Level <= 0) return;
            IncPAR(shyvana, amount, PrimaryAbilityResourceType.Other);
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

    // ---------------- E: Flame Breath (Human) ----------------
    public class ShyvanaFireball : SpellScript
    {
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

    // ---------------- R: Dragon's Descent ----------------
    public class ShyvanaTransformCast : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash, Delay: 0.25f);

        private static readonly float[] BaseDamage = { 175f, 300f, 425f };
        private const float MaxRange = 1000f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override bool CanCast()
        {
            return GetCanMove(owner) && !ShyvanaKit.For(owner).IsDragon && GetPAR(owner, PrimaryAbilityResourceType.Other) >= 100f;
        }

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var st = ShyvanaKit.For(owner);

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0f;
            float dist = delta.Length();
            if (dist < 1f)
            {
                delta = owner.Direction;
                delta.Y = 0f;
                dist = delta.Length();
            }
            Vector3 dir = dist > 0.0001f ? delta / dist : new Vector3(1, 0, 0);
            float clampedDist = Math.Clamp(dist, 200f, MaxRange);
            Vector3 dest = start + dir * clampedDist;
            FaceDirection(owner, dest);

            st.LeapDestination = dest;
            st.LeapDamage = BaseDamage[rank - 1] + 0.70f * GetFlatMagicDamageMod(owner);

            // The wind-up belongs to ExtraSpell3 (slot 2); breaking it leaves Shyvana human with her Fury.
            SpellCast(owner, default, dest, dest, 2, SpellSlotType.ExtraSlots, rank, true, false, false, false, false, false, default);
        }
    }

    public class ShyvanaTransformLeap : SpellScript
    {
        private const float DashSpeed = 1100f;

        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false, DoesntBreakShields = true };

        public override void SelfExecute()
        {
            var st = ShyvanaKit.For(owner);
            st.UltHits.Clear();
            Vector3 dest = st.LeapDestination;
            float flightTime = Vector3.Distance(GetUnitPosition(owner), dest) / DashSpeed;
            FaceDirection(owner, dest);

            AddBuff(owner, owner, new Buffs.ShyvanaTransform(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.ShyvanaTransformLeap(dest, st.LeapDamage), 1, 1, flightTime + 0.1f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            SpellEffectCreate(out _, out _, "Shyvana_Base_ult_cast_02.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            owner.DashToLocation(dest.ToVector2(), DashSpeed, 0f, true, false);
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

        private float furyTick;

        public override void OnUpdateStats()
        {
            int lvl = Math.Clamp(GetLevel(owner), 1, 18);
            float bonusResist = lvl >= 16 ? 20f : lvl >= 11 ? 15f : lvl >= 6 ? 10f : 5f;
            if (owner is ObjAIBase shyv && Spells.ShyvanaKit.For(shyv).IsDragon)
            {
                bonusResist *= 2f;
            }
            IncFlatArmorMod(owner, bonusResist);
            IncFlatSpellBlockMod(owner, bonusResist);
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase shyv || owner.Stats.IsDead) return;
            if (Spells.ShyvanaKit.For(shyv).IsDragon) return;

            int rRank = shyv.Spells.R.Level;
            if (rRank <= 0) return;

            if (ExecutePeriodically(1.5f, ref furyTick, false))
            {
                // Patch 4.20: 1/2/3 Fury every 1.5 seconds
                Spells.ShyvanaKit.GrantFury(shyv, rRank);
            }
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

    public class ShyvanaTransformLeap : BuffScript
    {
        private readonly Vector3 destination;
        private readonly float damage;
        private float lastCheck;

        public ShyvanaTransformLeap(Vector3 destination = default, float damage = 175f)
        {
            this.destination = destination;
            this.damage = damage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShyvanaTransformLeap",
        };

        // A spell cast in flight would cut the leap short.
        public override void OnActivate() => SetCanCast(owner, false);

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            // Unstoppable during Dragon's Descent flight
            if (type is BuffType.STUN or BuffType.SNARE or BuffType.TAUNT or BuffType.FEAR or BuffType.CHARM or BuffType.SUPPRESSION or BuffType.KNOCKUP or BuffType.KNOCKBACK or BuffType.SLOW)
            {
                return false;
            }
            return true;
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase shyv || owner.Stats.IsDead) return;
            if (!ExecutePeriodically(0.05f, ref lastCheck, true)) return;

            var st = Spells.ShyvanaKit.For(shyv);
            Vector3 pos = GetUnitPosition(shyv);
            foreach (AttackableUnit unit in GetUnitsInArea(shyv, pos, 220f, Spells.ShyvanaKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead || !st.UltHits.Add(unit.NetId)) continue;
                BreakSpellShields(unit);
                ApplyDamage(shyv, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, shyv);
                SpellEffectCreate(out _, out _, "Shyvana_Base_ult_tar.troy", default, shyv.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, shyv, false, unit, default, default, unit, default, default, true, false, false, false, false);
                if (!unit.Stats.IsDead)
                {
                    Move(unit, destination, 900f, 15f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 300f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
                }
            }
        }
    }

    public class ShyvanaTransform : BuffScript
    {
        private int modelId;
        private float lastDrain;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShyvanaTransform",
            BuffTextureName = "ShyvanaDragonsDescent.dds",
        };

        public override void OnActivate()
        {
            if (owner is not ObjAIBase shyv) return;
            Spells.ShyvanaKit.For(shyv).IsDragon = true;
            modelId = PushCharacterData("ShyvanaDragon", shyv, false);

            SwapSpell(shyv, 0, nameof(Spells.ShyvanaDoubleAttackDragon));
            SwapSpell(shyv, 1, nameof(Spells.ShyvanaImmolateDragon));
            SwapSpell(shyv, 2, nameof(Spells.ShyvanaFireballDragon2));
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is not ObjAIBase shyv) return;
            Spells.ShyvanaKit.For(shyv).IsDragon = false;
            PopCharacterData(shyv, modelId);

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
            if (owner is not ObjAIBase shyv) return;
            if (owner.Stats.IsDead)
            {
                IncPAR(shyv, -100f, PrimaryAbilityResourceType.Other);
                SpellBuffRemoveCurrent(owner);
                return;
            }
            if (ExecutePeriodically(0.5f, ref lastDrain, false))
            {
                // Drains 5 Fury per second
                IncPAR(shyv, -2.5f, PrimaryAbilityResourceType.Other);
                if (GetPAR(shyv, PrimaryAbilityResourceType.Other) <= 0.1f)
                {
                    SpellBuffRemoveCurrent(owner);
                }
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptShyvana : CharScript
    {
        private static readonly float[] TwinBiteRatio = { 0.80f, 0.85f, 0.90f, 0.95f, 1.00f };

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.ShyvanaPassive(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK) return;
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;

            var st = Spells.ShyvanaKit.For(owner);

            // Passive: +2 Fury per AA
            Spells.ShyvanaKit.GrantFury(owner, 2f);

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

                // Second strike also procs E mark and Fury
                Spells.ShyvanaKit.GrantFury(owner, 2f);
                Spells.ShyvanaKit.ProcFlameBreathOnHit(owner, target);

                // Dragon Form: cleave all enemies in front
                if (st.IsDragon)
                {
                    Vector3 pos = GetUnitPosition(owner);
                    Vector3 forward = GetUnitPosition(target) - pos;
                    forward.Y = 0f;
                    forward = forward.LengthSquared() > 0.001f ? Vector3.Normalize(forward) : owner.Direction;
                    float totalCleave = GetTotalAttackDamage(owner) + bonusHit;
                    foreach (AttackableUnit unit in GetUnitsInArea(owner, pos, 325f, Spells.ShyvanaKit.Enemies, default, true).ToList())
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
