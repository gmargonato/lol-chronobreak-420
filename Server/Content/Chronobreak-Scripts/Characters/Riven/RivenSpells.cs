// Patch 4.20 Gold Standard — Riven
// Passive: Runic Blade (3 stacks, 20-50% Total AD bonus physical AA damage)
// Q: Broken Wings (3-cast dash, 10/30/50/70/90 + 40/45/50/55/60% Total AD, 3rd cast wall-hop + 0.75s knockup)
// W: Ki Burst (50/80/110/140/170 + 100% Bonus AD, 0.75s stun)
// E: Valor (dash + 90/120/150/180/210 + 100% Bonus AD shield for 1.5s)
// R: Blade of the Exile (+20% AD, +75 AA range, larger Q/W AoE for 15s) + Wind Slash (80/120/160 + 60% Bonus AD, up to 3x execute)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class RivenKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public sealed class State
        {
            public int QStage;
            public float QFirstCastTime;
            public bool UltActive;
            public float UltStartTime;
            // Riven's own dash while a third Q is in the air.
            public object Leap;
            public bool WindSlashUsed;
            public readonly HashSet<uint> WindSlashHits = new();
        }

        private static readonly ConditionalWeakTable<ObjAIBase, State> States = new();

        public static State For(ObjAIBase unit) => States.GetOrCreateValue(unit);

        // Includes the ultimate's +20% total AD, which counts as bonus AD.
        public static float BonusAD(ObjAIBase unit) => GetTotalAttackDamage(unit) - GetBaseAttackDamage(unit);
        public static float TotalAD(ObjAIBase unit) => GetTotalAttackDamage(unit);

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        public static void GrantPassiveStack(ObjAIBase riven)
        {
            AddBuff(riven, riven, new Buffs.RivenPassiveAABoost(), 3, 1, 5f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public static void ApplyQCooldown(ObjAIBase riven)
        {
            var st = For(riven);
            st.QStage = 0;
            float baseCd = 13f * (1f + GetPercentCooldownMod(riven));
            float elapsed = GetTime() - st.QFirstCastTime;
            float remaining = Math.Max(0f, baseCd - elapsed);
            SetSlotSpellCooldownTimeVer2(remaining, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, riven, false);
        }

        public static void RestoreUltSlot(ObjAIBase riven)
        {
            var st = For(riven);
            if (riven.Spells.R.SpellName != nameof(RivenFengShuiEngine))
            {
                SetSpell(riven, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(RivenFengShuiEngine));
            }
            int rRank = Math.Clamp(riven.Spells.R.Level, 1, 3);
            float baseCd = riven.Spells.R.Data.Cooldown[rRank] * (1f + GetPercentCooldownMod(riven));
            float elapsed = GetTime() - st.UltStartTime;
            float remaining = Math.Max(0f, baseCd - elapsed);
            SetSlotSpellCooldownTimeVer2(remaining, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, riven, false);
        }
    }

    public class RivenPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // ---------------- Q: Broken Wings ----------------
    public class RivenTriCleave : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        // Bots: the second and third cast are the point of this ability.
        public override bool? BotWantsCast(AttackableUnit target) => HasBuff(owner, nameof(Buffs.RivenTriCleave)) ? true : null;

        private static readonly float[] BaseDamage = { 10f, 30f, 50f, 70f, 90f };
        private static readonly float[] AdRatio = { 0.40f, 0.45f, 0.50f, 0.55f, 0.60f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override bool CanCast() => GetCanMove(owner);

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var st = RivenKit.For(owner);

            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.RivenTriCleave)) == 0)
            {
                st.QStage = 0;
            }

            st.QStage++;
            if (st.QStage == 1)
            {
                st.QFirstCastTime = GetTime();
            }

            int stage = Math.Clamp(st.QStage, 1, 3);
            RivenKit.GrantPassiveStack(owner);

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

            float dashDist = stage == 3 ? 275f : 225f;
            Vector3 dest = start + dir * dashDist;
            FaceDirection(owner, dest);

            bool ult = st.UltActive;
            float radius = stage == 3 ? (ult ? 350f : 280f) : (ult ? 325f : 260f);
            float damage = BaseDamage[rank - 1] + AdRatio[rank - 1] * RivenKit.TotalAD(owner);

            if (stage < 3)
            {
                string anim = stage == 1 ? "Spell1a" : "Spell1b";
                string fx = stage == 1
                    ? (ult ? "Riven_Base_Q_01_Wpn_Trail_Ult.troy" : "Riven_Base_Q_01_Wpn_Trail.troy")
                    : (ult ? "Riven_Base_Q_02_Wpn_Trail_Ult.troy" : "Riven_Base_Q_02_Wpn_Trail.troy");

                owner.PlayAnimation(anim, flags: AnimationFlags.UniqueOverride);
                SpellEffectCreate(out _, out _, fx, default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

                owner.DashToLocation(dest.ToVector2(), 825f, 0f, false, false);

                Vector3 strikeCenter = start + dir * 130f;
                DealCleaveDamage(strikeCenter, radius, damage, knockup: false);

                // Keep Q ready for next cast within 4s
                AddBuff(owner, owner, new Buffs.RivenTriCleave(stage), 1, 1, 4f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                SetSlotSpellCooldownTimeVer2(0.25f, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            }
            else
            {
                // 3rd Cast: Wall-hop leap + AoE knockup
                string fx = ult ? "Riven_Base_Q_03_Wpn_Trail_Ult.troy" : "Riven_Base_Q_03_Wpn_Trail.troy";
                owner.PlayAnimation("Spell1c", flags: AnimationFlags.UniqueOverride);
                SpellEffectCreate(out _, out _, fx, default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

                SpellBuffRemove(owner, nameof(Buffs.RivenTriCleave), owner, 0);
                RivenKit.ApplyQCooldown(owner);

                // The slam lands where and when the leap ends.
                Action slam = () =>
                {
                    Vector3 landPos = GetUnitPosition(owner);
                    SpellEffectCreate(out _, out _, "Riven_Groundwave.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, landPos, default, default, landPos, true, false, false, false, false);
                    DealCleaveDamage(landPos, radius, damage, knockup: true);
                };
                AddBuff(owner, owner, new Buffs.RivenTriCleaveSlam(slam), 1, 1, 1.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

                // Wall-hop enabled (ignoreTerrain: true)
                owner.DashToLocation(dest.ToVector2(), 900f, 35f, true, false);
                st.Leap = owner.MovementParameters;

                if (owner.MovementParameters == null)
                {
                    SpellBuffRemove(owner, nameof(Buffs.RivenTriCleaveSlam), owner, 0);
                    slam();
                }
            }
        }

        private void DealCleaveDamage(Vector3 center, float radius, float damage, bool knockup)
        {
            foreach (AttackableUnit unit in GetUnitsInArea(owner, center, radius, RivenKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead) continue;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, owner);
                SpellEffectCreate(out _, out _, "RivenQ_tar.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);

                if (knockup && !unit.Stats.IsDead)
                {
                    AddBuff(owner, unit, new Buffs.RivenTriCleaveKnockup(), 1, 1, 0.75f,
                        BuffAddType.REPLACE_EXISTING, BuffType.KNOCKUP, 0, true, false, false);
                }
            }
        }
    }

    // ---------------- W: Ki Burst ----------------
    public class RivenMartyr : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        private static readonly float[] BaseDamage = { 50f, 80f, 110f, 140f, 170f };
        private const float StunDuration = 0.75f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var st = RivenKit.For(owner);
            RivenKit.GrantPassiveStack(owner);

            float radius = st.UltActive ? 325f : 260f;
            float damage = BaseDamage[rank - 1] + 1.0f * RivenKit.BonusAD(owner);
            Vector3 pos = GetUnitPosition(owner);

            string fx = st.UltActive ? "Riven_Base_W_Ult_Cas.troy" : "Riven_Base_W_Cast.troy";
            SpellEffectCreate(out _, out _, fx, default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, pos, owner, default, pos, true, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, pos, radius, RivenKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead) continue;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, owner);
                if (!unit.Stats.IsDead)
                {
                    AddBuff(owner, unit, new Buffs.RivenMartyrStun(), 1, 1, StunDuration,
                        BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
                }
            }
        }
    }

    // ---------------- E: Valor ----------------
    public class RivenFeint : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape;
        private static readonly float[] ShieldBase = { 90f, 120f, 150f, 180f, 210f };
        private const float DashDistance = 325f;
        private const float ShieldDuration = 1.5f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override bool CanCast() => GetCanMove(owner);

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            RivenKit.GrantPassiveStack(owner);

            float shieldAmount = ShieldBase[rank - 1] + 1.0f * RivenKit.BonusAD(owner);
            AddBuff(owner, owner, new Buffs.RivenFeint(shieldAmount), 1, 1, ShieldDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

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
            Vector3 dest = start + dir * DashDistance;
            FaceDirection(owner, dest);

            SpellEffectCreate(out _, out _, "Riven_Base_E_Mis.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            owner.DashToLocation(dest.ToVector2(), 1450f, 0f, false, false);
            // Valor during Broken Wings' leap carries the slam with it.
            RivenKit.For(owner).Leap = owner.MovementParameters;
        }
    }

    // ---------------- R: Blade of the Exile ----------------
    public class RivenFengShuiEngine : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        private const float Duration = 15f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            var st = RivenKit.For(owner);
            st.UltActive = true;
            st.UltStartTime = GetTime();
            st.WindSlashUsed = false;

            RivenKit.GrantPassiveStack(owner);

            AddBuff(owner, owner, new Buffs.RivenFengShuiEngine(), 1, 1, Duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            SetSpell(owner, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(RivenIzunaBlade));
            SetSlotSpellCooldownTimeVer2(0.5f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
        }
    }

    // ---------------- R2: Wind Slash ----------------
    public class RivenIzunaBlade : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true, // its missiles do
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            var st = RivenKit.For(owner);
            st.WindSlashUsed = true;
            st.WindSlashHits.Clear();

            RivenKit.GrantPassiveStack(owner);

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
            FaceDirection(owner, start + dir * 900f);

            int rRank = Math.Clamp(owner.Spells.R.Level, 1, 3);
            Vector3 centerEnd = start + dir * 900f;
            Vector3 leftEnd = start + RotateY(dir, -16f) * 900f;
            Vector3 rightEnd = start + RotateY(dir, 16f) * 900f;

            // ExtraSpell1 (slot 0) = center wave; ExtraSpell4 (slot 3) = side waves
            SpellCast(owner, default, centerEnd, centerEnd, 0, SpellSlotType.ExtraSlots, rRank, true, true, false, false, false, false, default);
            SpellCast(owner, default, leftEnd, leftEnd, 3, SpellSlotType.ExtraSlots, rRank, true, true, false, false, false, false, default);
            SpellCast(owner, default, rightEnd, rightEnd, 3, SpellSlotType.ExtraSlots, rRank, true, true, false, false, false, false, default);

            RivenKit.RestoreUltSlot(owner);
        }

        private static Vector3 RotateY(Vector3 v, float degrees)
        {
            float rad = degrees * (MathF.PI / 180f);
            float c = MathF.Cos(rad);
            float s = MathF.Sin(rad);
            return new Vector3(v.X * c - v.Z * s, 0f, v.X * s + v.Z * c);
        }
    }

    public class RivenLightsaberMissile : SpellScript
    {
        private static readonly float[] MinBaseDamage = { 80f, 120f, 160f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead) return;
            var st = RivenKit.For(owner);
            if (!st.WindSlashHits.Add(target.NetId)) return;

            int rank = Math.Clamp(level, 1, 3);
            float minDmg = MinBaseDamage[rank - 1] + 0.60f * RivenKit.BonusAD(owner);

            float maxHp = Math.Max(1f, GetMaxHealth(target, PrimaryAbilityResourceType.MANA));
            float curHp = Math.Clamp(GetHealth(target, PrimaryAbilityResourceType.MANA), 0f, maxHp);
            float missingPct = 1f - (curHp / maxHp);
            // Max damage (300%) at <= 25% HP (75%+ missing HP)
            float scale = 1f + 2f * Math.Clamp(missingPct / 0.75f, 0f, 1f);
            float finalDamage = minDmg * scale;

            BreakSpellShields(target);
            ApplyDamage(owner, target, finalDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, true, owner);
            SpellEffectCreate(out _, out _, "Riven_Base_R_Tar.troy", default, owner.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    public class RivenLightsaberMissileSide : RivenLightsaberMissile { }
}

namespace Buffs
{
    public class RivenPassiveAABoost : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "weapon" },
            AutoBuffActivateEffect = new[] { "Riven_Base_P_Buff.troy" },
            BuffName = "RivenPassiveAABoost",
            BuffTextureName = "RivenRunicBlades.dds",
        };
    }

    public class RivenTriCleave : BuffScript
    {
        public int Stage { get; }

        public RivenTriCleave(int stage = 1)
        {
            Stage = stage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RivenTriCleave",
            BuffTextureName = "Riven_BrokenWings.dds",
        };

        public override void OnDeactivate(bool expired)
        {
            if (expired && owner is ObjAIBase riven)
            {
                Spells.RivenKit.ApplyQCooldown(riven);
            }
        }
    }

    public class RivenTriCleaveSlam : BuffScript
    {
        private readonly Action slam;

        public RivenTriCleaveSlam(Action slam = null)
        {
            this.slam = slam;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
        };

        // Being knocked or grabbed out of the leap cancels the slam; a plain stun does not stop a dash.
        public override void OnUpdateActions()
        {
            var movement = owner.MovementParameters;
            if (owner.Stats.IsDead || (movement != null && movement != Spells.RivenKit.For((ObjAIBase)owner).Leap))
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnMoveEnd()
        {
            // Death ends the leap too.
            if (!owner.Stats.IsDead) slam?.Invoke();
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class RivenTriCleaveKnockup : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RivenTriCleaveKnockup",
            BuffTextureName = "Riven_BrokenWings.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup" },
        };

        public override void OnActivate()
        {
            SetStunned(owner, true);
            // A short hop timed to the knock-up: with no distance to cover the movement, and the lift, would end at once.
            Vector3 pos = GetRandomPointInAreaUnit(owner, 10, 10);
            Move(owner, pos, 10f / Buff.Duration, 18f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 10f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
        }

        public override void OnDeactivate(bool expired)
        {
            SetStunned(owner, false);
        }
    }

    public class RivenMartyrStun : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "head" },
            AutoBuffActivateEffect = new[] { "LOC_Stun.troy" },
            BuffName = "Stun",
            BuffTextureName = "Riven_KiBurst.dds",
            PopupMessage = new[] { "game_floatingtext_Stunned" },
        };

        public override void OnActivate() => SetStunned(owner, true);
        public override void OnDeactivate(bool expired) => SetStunned(owner, false);
    }

    public class RivenFeint : BuffScript
    {
        private readonly float amount;
        private Shield shield;

        public RivenFeint(float amount = 0f)
        {
            this.amount = amount;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Riven_Base_E_Shield.troy" },
            BuffName = "RivenFeint",
            BuffTextureName = "Riven_Valor.dds",
        };

        public override void OnActivate()
        {
            shield = AddShield((ObjAIBase)owner, owner, amount, true, true);
        }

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

    public class RivenFengShuiEngine : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "", "BUFFBONE_GLB_WEAPON_2" },
            AutoBuffActivateEffect = new[] { "Riven_Base_R_Buff.troy", "Riven_Base_R_Sword.troy" },
            BuffName = "RivenFengShuiEngine",
            BuffTextureName = "Riven_BladeoftheExile.dds",
        };

        // The whole sword needs its own animations: they hold it by another bone.
        private static readonly string[] Animations =
        {
            "Attack1", "Attack2", "Attack3", "Crit", "Idle1", "Run", "Spell1a", "Spell1b", "Spell1c", "Spell2", "Spell3",
        };

        public override void OnActivate()
        {
            foreach (string name in Animations) OverrideAnimation(name, name + "_ult", owner);
        }

        public override void OnUpdateStats()
        {
            IncPercentTotalAttackDamage(owner, 0.20f);
            IncFlatAttackRangeMod(owner, 75f);
        }

        public override void OnDeactivate(bool expired)
        {
            foreach (string name in Animations) ClearOverrideAnimation(name, owner);
            if (owner is ObjAIBase riven)
            {
                var st = Spells.RivenKit.For(riven);
                st.UltActive = false;
                if (!st.WindSlashUsed)
                {
                    Spells.RivenKit.RestoreUltSlot(riven);
                }
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptRiven : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [2, 0, 1, 3]; // E -> Q -> W -> R
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.32f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || Spells.RivenKit.IsBuilding(target))
            {
                return;
            }
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }

            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.RivenPassiveAABoost)) > 0)
            {
                int lvl = Math.Clamp(GetLevel(owner), 1, 18);
                // Patch 4.20 Runic Blade: 20/25/30/35/40/45/50% Total AD at levels 1/3/6/9/12/15/18
                float ratio = 0.20f + 0.05f * (lvl / 3);
                float bonusDamage = Spells.RivenKit.TotalAD(owner) * ratio;
                damageAmount += bonusDamage;
                SpellBuffRemoveStacks(owner, owner, nameof(Buffs.RivenPassiveAABoost), 1);
            }
        }
    }
}
