// Patch 4.20 Gold Standard — Lee Sin
// Passive: Flurry (after spell cast, next 2 AAs within 3s gain +40% AS and restore 15 Energy each)
// Q: Sonic Wave (50/80/110/140/170 + 90% Bonus AD physical, reveals 3s) -> Resonating Strike (dash + 50/80/110/140/170 + 90% Bonus AD + 8% missing HP physical, max 400 bonus vs monsters)
// W: Safeguard (dash to ally/ward; if ally champion, shields self & ally 40/80/120/160/200 + 80% AP for 2s & refunds 50% CD) -> Iron Will (4s 5/10/15/20/25% Lifesteal & Spell Vamp)
// E: Tempest (60/95/130/165/200 + 100% Bonus AD magic AoE + reveals 4s) -> Cripple (4s decaying 20/30/40/50/60% MS slow on Tempest-marked enemies)
// R: Dragon's Rage (200/400/600 + 200% Bonus AD physical + 1200 knockback; collided enemies take same physical damage + 1s knockup)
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
    internal static class LeeSinKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public sealed class State
        {
            public float Q1CastTime;
            public float W1CastTime;
            public bool W1ChampRefund;
            public float E1CastTime;
            public AttackableUnit QMarkedTarget;
        }

        private static readonly Dictionary<uint, State> States = new();

        static LeeSinKit()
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

        public static float BonusAD(ObjAIBase unit) => GetFlatPhysicalDamageMod(unit);

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        public static void GrantFlurry(ObjAIBase lee)
        {
            AddBuff(lee, lee, new Buffs.BlindMonkPassive(), 1, 1, 3f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public static void RestoreQ1(ObjAIBase lee)
        {
            var st = For(lee);
            if (lee.Spells.Q.SpellName != nameof(BlindMonkQOne))
            {
                SetSpell(lee, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(BlindMonkQOne));
            }
            int rank = Math.Clamp(lee.Spells.Q.Level, 1, 5);
            float[] cds = { 11f, 10f, 9f, 8f, 7f };
            float baseCd = cds[rank - 1] * (1f + GetPercentCooldownMod(lee));
            float elapsed = GetTime() - st.Q1CastTime;
            float remaining = Math.Max(0f, baseCd - elapsed);
            SetSlotSpellCooldownTimeVer2(remaining, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, lee, false);
        }

        public static void RestoreW1(ObjAIBase lee)
        {
            var st = For(lee);
            if (lee.Spells.W.SpellName != nameof(BlindMonkWOne))
            {
                SetSpell(lee, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(BlindMonkWOne));
            }
            float baseCd = 14f * (1f + GetPercentCooldownMod(lee));
            if (st.W1ChampRefund)
            {
                baseCd *= 0.5f;
            }
            float elapsed = GetTime() - st.W1CastTime;
            float remaining = Math.Max(0f, baseCd - elapsed);
            SetSlotSpellCooldownTimeVer2(remaining, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, lee, false);
        }

        public static void RestoreE1(ObjAIBase lee)
        {
            var st = For(lee);
            if (lee.Spells.E.SpellName != nameof(BlindMonkEOne))
            {
                SetSpell(lee, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(BlindMonkEOne));
            }
            float baseCd = 10f * (1f + GetPercentCooldownMod(lee));
            float elapsed = GetTime() - st.E1CastTime;
            float remaining = Math.Max(0f, baseCd - elapsed);
            SetSlotSpellCooldownTimeVer2(remaining, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, lee, false);
        }

        public static void Fx(ObjAIBase caster, string fx, AttackableUnit target) =>
            Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(
                out _, out _, fx, default, caster.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, caster,
                false, target, default, default, target, default, default, true, false, false, false, false);

        public static Chronobreak.GameServer.GameObjects.EffectEmitter FxEmit(ObjAIBase caster, string fx, AttackableUnit target)
        {
            Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(
                out var effect, out _, fx, default, caster.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, caster,
                false, target, default, default, target, default, default, true, false, false, false, false);
            return effect;
        }

        public static void FxRemove(Chronobreak.GameServer.GameObjects.EffectEmitter effect)
        {
            if (effect != null)
            {
                Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectRemove(effect);
            }
        }

        public static void FxPos(ObjAIBase caster, string fx, Vector3 pos) =>
            Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(
                out _, out _, fx, default, caster.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, caster,
                false, default, default, pos, default, default, pos, true, false, false, false, false);
    }

    // ---------------- Q1: Sonic Wave ----------------
    public class BlindMonkQOne : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        private static readonly float[] BaseDamage = { 50f, 80f, 110f, 140f, 170f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void SelfExecute()
        {
            var st = LeeSinKit.For(owner);
            st.Q1CastTime = GetTime();
            st.QMarkedTarget = null;
            LeeSinKit.GrantFlurry(owner);
            LeeSinKit.Fx(owner, "blindMonk_Q_cas.troy", owner);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead || LeeSinKit.IsBuilding(target))
            {
                return;
            }

            int rank = Math.Clamp(level, 1, 5);
            float damage = BaseDamage[rank - 1] + 0.90f * LeeSinKit.BonusAD(owner);

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, true, owner);
            var hitFx = LeeSinKit.FxEmit(owner, "blindMonk_Q_tar.troy", target);
            CreateTimer(0.5f, () => LeeSinKit.FxRemove(hitFx), false, false);

            if (!target.Stats.IsDead)
            {
                var st = LeeSinKit.For(owner);
                st.QMarkedTarget = target;
                AddBuff(owner, target, new Buffs.BlindMonkQOne(), 1, 1, 3f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                AddBuff(owner, owner, new Buffs.BlindMonkQManager(), 1, 1, 3f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

                SetSpell(owner, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(BlindMonkQTwo));
                SetSlotSpellCooldownTimeVer2(0.1f, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            }

            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // ---------------- Q2: Resonating Strike ----------------
    public class BlindMonkQTwo : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        private static readonly float[] BaseDamage = { 50f, 80f, 110f, 140f, 170f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast()
        {
            if (!GetCanMove(owner)) return false;
            var target = FindMarkedTarget();
            return target != null && !target.Stats.IsDead && Vector2.Distance(owner.Position, target.Position) <= 1300f;
        }

        private AttackableUnit FindMarkedTarget()
        {
            var st = LeeSinKit.For(owner);
            if (st.QMarkedTarget != null && !st.QMarkedTarget.Stats.IsDead &&
                GetBuffCountFromCaster(st.QMarkedTarget, owner, nameof(Buffs.BlindMonkQOne)) > 0)
            {
                return st.QMarkedTarget;
            }
            foreach (AttackableUnit unit in GetUnitsInArea(owner, GetUnitPosition(owner), 1300f, LeeSinKit.Enemies, default, true))
            {
                if (!unit.Stats.IsDead && GetBuffCountFromCaster(unit, owner, nameof(Buffs.BlindMonkQOne)) > 0)
                {
                    return unit;
                }
            }
            return null;
        }

        public override void SelfExecute()
        {
            AttackableUnit target = FindMarkedTarget();
            LeeSinKit.GrantFlurry(owner);
            SpellBuffRemove(owner, nameof(Buffs.BlindMonkQManager), owner, 0);
            LeeSinKit.RestoreQ1(owner);

            if (target == null || target.Stats.IsDead)
            {
                return;
            }

            int rank = Math.Clamp(level, 1, 5);
            float baseDmg = BaseDamage[rank - 1] + 0.90f * LeeSinKit.BonusAD(owner);
            float dist = Vector2.Distance(owner.Position, target.Position);
            float dashSpeed = 1800f;
            float travelTime = Math.Clamp(dist / dashSpeed, 0.05f, 0.85f);

            FaceDirection(owner, GetUnitPosition(target));
            var dashFx = LeeSinKit.FxEmit(owner, "blindMonk_Q_resonatingStrike_mis.troy", owner);
            owner.DashToLocation(target.Position, dashSpeed, 0f, false, false);

            CreateTimer(travelTime, () =>
            {
                LeeSinKit.FxRemove(dashFx);
                if (owner.Stats.IsDead || target.Stats.IsDead) return;
                SpellBuffRemove(target, nameof(Buffs.BlindMonkQOne), owner, 0);
                LeeSinKit.For(owner).QMarkedTarget = null;

                float maxHp = GetMaxHealth(target, PrimaryAbilityResourceType.MANA);
                float curHp = GetHealth(target, PrimaryAbilityResourceType.MANA);
                float missingHp = Math.Max(0f, maxHp - curHp);
                float execBonus = missingHp * 0.08f;
                if (target is not Champion && execBonus > 400f)
                {
                    execBonus = 400f;
                }

                BreakSpellShields(target);
                ApplyDamage(owner, target, baseDmg + execBonus, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                    1, 0, 0, false, true, owner);
                LeeSinKit.Fx(owner, "blindMonk_Q_resonatingStrike_tar.troy", target);
            }, false, false);
        }
    }

    public class BlindMonkQTwoDash : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- W1: Safeguard ----------------
    public class BlindMonkWOne : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose;
        private static readonly float[] ShieldBase = { 40f, 80f, 120f, 160f, 200f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
        };

        public override bool CanCast() => GetCanMove(owner);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead)
            {
                target = owner;
            }

            int rank = Math.Clamp(level, 1, 5);
            var st = LeeSinKit.For(owner);
            st.W1CastTime = GetTime();
            bool isChamp = target is Champion;
            st.W1ChampRefund = isChamp;

            LeeSinKit.GrantFlurry(owner);
            LeeSinKit.Fx(owner, "blindMonk_W_cas_01.troy", owner);

            float shieldAmt = ShieldBase[rank - 1] + 0.80f * GetFlatMagicDamageMod(owner);

            if (target != owner)
            {
                float dist = Vector2.Distance(owner.Position, target.Position);
                float travelTime = Math.Clamp(dist / 1500f, 0.05f, 0.85f);
                FaceDirection(owner, GetUnitPosition(target));
                var dashFx = LeeSinKit.FxEmit(owner, "blindMonk_W_self_mis.troy", owner);
                owner.DashToLocation(target.Position, 1500f, 0f, false, false);
                CreateTimer(travelTime, () => LeeSinKit.FxRemove(dashFx), false, false);
            }

            if (isChamp)
            {
                AddBuff(owner, owner, new Buffs.BlindMonkWOneShield(shieldAmt), 1, 1, 2f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                if (target != owner)
                {
                    AddBuff(owner, target, new Buffs.BlindMonkWOneShield(shieldAmt), 1, 1, 2f,
                        BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                }
            }

            AddBuff(owner, owner, new Buffs.BlindMonkWManager(), 1, 1, 3f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            SetSpell(owner, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(BlindMonkWTwo));
            SetSlotSpellCooldownTimeVer2(0.1f, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
        }
    }

    // ---------------- W2: Iron Will ----------------
    public class BlindMonkWTwo : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        private static readonly float[] VampPercents = { 0.05f, 0.10f, 0.15f, 0.20f, 0.25f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            LeeSinKit.GrantFlurry(owner);
            SpellBuffRemove(owner, nameof(Buffs.BlindMonkWManager), owner, 0);
            LeeSinKit.RestoreW1(owner);

            AddBuff(owner, owner, new Buffs.BlindMonkWTwo(VampPercents[rank - 1]), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ---------------- E1: Tempest ----------------
    public class BlindMonkEOne : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        private static readonly float[] BaseDamage = { 60f, 95f, 130f, 165f, 200f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var st = LeeSinKit.For(owner);
            st.E1CastTime = GetTime();
            LeeSinKit.GrantFlurry(owner);

            Vector3 pos = GetUnitPosition(owner);
            LeeSinKit.FxPos(owner, "blindMonk_E_cas.troy", pos);

            float damage = BaseDamage[rank - 1] + 1.00f * LeeSinKit.BonusAD(owner);
            bool hitAny = false;

            foreach (AttackableUnit unit in GetUnitsInArea(owner, pos, 350f, LeeSinKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead || LeeSinKit.IsBuilding(unit)) continue;
                hitAny = true;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, owner);
                LeeSinKit.Fx(owner, "blindMonk_E_thunderCrash_tar.troy", unit);

                if (!unit.Stats.IsDead)
                {
                    AddBuff(owner, unit, new Buffs.BlindMonkEOne(), 1, 1, 4f,
                        BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                }
            }

            if (hitAny)
            {
                AddBuff(owner, owner, new Buffs.BlindMonkEManager(), 1, 1, 3f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                SetSpell(owner, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(BlindMonkETwo));
                SetSlotSpellCooldownTimeVer2(0.1f, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            }
        }
    }

    // ---------------- E2: Cripple ----------------
    public class BlindMonkETwo : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        private static readonly float[] SlowPercents = { 0.20f, 0.30f, 0.40f, 0.50f, 0.60f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            LeeSinKit.GrantFlurry(owner);
            SpellBuffRemove(owner, nameof(Buffs.BlindMonkEManager), owner, 0);
            LeeSinKit.RestoreE1(owner);

            float slow = SlowPercents[rank - 1];
            Vector3 pos = GetUnitPosition(owner);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, pos, 575f, LeeSinKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead) continue;
                if (GetBuffCountFromCaster(unit, owner, nameof(Buffs.BlindMonkEOne)) > 0)
                {
                    BreakSpellShields(unit);
                    AddBuff(owner, unit, new Buffs.BlindMonkETwo(slow), 1, 1, 4f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }
    }

    // ExtraSpell1 — BlindMonkETwoMissile
    public class BlindMonkETwoMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- R: Dragon's Rage ----------------
    public class BlindMonkRKick : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        private static readonly float[] BaseDamage = { 200f, 400f, 600f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead)
            {
                return;
            }

            int rank = Math.Clamp(level, 1, 3);
            LeeSinKit.GrantFlurry(owner);

            float damage = BaseDamage[rank - 1] + 2.00f * LeeSinKit.BonusAD(owner);
            Vector3 origin = GetUnitPosition(owner);
            Vector3 targetPos = GetUnitPosition(target);

            FaceDirection(owner, targetPos);
            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, true, owner);

            if (!target.Stats.IsDead)
            {
                AddBuff(owner, target, new Buffs.BlindMonkRKick(damage, origin), 1, 1, 0.85f,
                    BuffAddType.REPLACE_EXISTING, BuffType.KNOCKBACK, 0, true, false, false);
            }
        }
    }
}

namespace Buffs
{
    public class BlindMonkPassive : BuffScript
    {
        private int _charges = 2;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "L_hand", "R_hand", },
            AutoBuffActivateEffect = new[] { "blindMonk_passive_buf.troy", "blindMonk_passive_buf.troy", },
            BuffName = "BlindMonkFlurry",
            BuffTextureName = "BlindMonkPassive.dds",
        };

        public override void OnActivate()
        {
            _charges = 2;
        }

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, 0.40f);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK) return;
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;
            if (owner is ObjAIBase lee)
            {
                IncPAR(lee, 15f, PrimaryAbilityResourceType.Energy);
                _charges--;
                if (_charges <= 0)
                {
                    SpellBuffRemoveCurrent(lee);
                }
            }
        }
    }

    public class BlindMonkQOne : BuffScript
    {
        private Region _vision;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "blindMonk_Q_tar_indicator.troy" },
            BuffName = "BlindMonkQOne",
            BuffTextureName = "BlindMonkQOne.dds",
        };

        public override void OnActivate()
        {
            if (attacker != null)
            {
                _vision = AddUnitPerceptionBubble(owner, 50f, 3.2f, attacker.Team, true, owner);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (_vision != null)
            {
                RemovePerceptionBubble(_vision);
            }
        }
    }

    public class BlindMonkQManager : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BlindMonkQManager",
            PersistsThroughDeath = true,
        };

        public override void OnDeactivate(bool expired)
        {
            if (expired && owner is ObjAIBase lee)
            {
                Spells.LeeSinKit.RestoreQ1(lee);
            }
        }
    }

    public class BlindMonkWManager : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BlindMonkWManager",
            PersistsThroughDeath = true,
        };

        public override void OnDeactivate(bool expired)
        {
            if (expired && owner is ObjAIBase lee)
            {
                Spells.LeeSinKit.RestoreW1(lee);
            }
        }
    }

    public class BlindMonkWOneShield : BuffScript
    {
        private readonly float _amount;
        private Shield _shield;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "blindMonk_W_shield_self.troy" },
            BuffName = "BlindMonkWOneShield",
            BuffTextureName = "BlindMonkWOne.dds",
        };

        public BlindMonkWOneShield(float amount = 40f)
        {
            _amount = amount;
        }

        public override void OnActivate()
        {
            _shield = AddShield((ObjAIBase)attacker, owner, _amount, true, true);
        }

        public override void OnDeactivate(bool expired)
        {
            if (_shield != null)
            {
                RemoveShield(owner, _shield);
            }
        }

        public override void OnUpdateActions()
        {
            if (_shield != null && _shield.Amount <= 0f)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class BlindMonkWTwo : BuffScript
    {
        private readonly float _vamp;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "blindMonk_W_ironWill_armor.troy" },
            BuffName = "BlindMonkWTwo",
            BuffTextureName = "BlindMonkWTwo.dds",
        };

        public BlindMonkWTwo(float vamp = 0.05f)
        {
            _vamp = vamp;
        }

        public override void OnUpdateStats()
        {
            IncPercentLifeStealMod(owner, _vamp);
            IncPercentSpellVampMod(owner, _vamp);
        }
    }

    public class BlindMonkEOne : BuffScript
    {
        private Region _vision;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BlindMonkEOne",
            BuffTextureName = "BlindMonkEOne.dds",
        };

        public override void OnActivate()
        {
            if (attacker != null)
            {
                _vision = AddUnitPerceptionBubble(owner, 50f, 4.2f, attacker.Team, true, owner);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (_vision != null)
            {
                RemovePerceptionBubble(_vision);
            }
        }
    }

    public class BlindMonkEManager : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BlindMonkEManager",
            PersistsThroughDeath = true,
        };

        public override void OnDeactivate(bool expired)
        {
            if (expired && owner is ObjAIBase lee)
            {
                Spells.LeeSinKit.RestoreE1(lee);
            }
        }
    }

    public class BlindMonkETwo : BuffScript
    {
        private readonly float _initialSlow;
        private float _startTime;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "blindMonk_E_tempestFist_cripple.troy" },
            BuffName = "BlindMonkETwo",
            BuffTextureName = "BlindMonkETwo.dds",
        };

        public BlindMonkETwo(float initialSlow = 0.20f)
        {
            _initialSlow = initialSlow;
        }

        public override void OnActivate()
        {
            _startTime = GetTime();
        }

        public override void OnUpdateStats()
        {
            float elapsed = Math.Clamp(GetTime() - _startTime, 0f, 4f);
            float factor = 1f - (elapsed / 4f);
            IncPercentMultiplicativeMovementSpeedMod(owner, -_initialSlow * factor);
        }
    }

    public class BlindMonkRKick : BuffScript
    {
        private readonly float _collisionDamage;
        private readonly Vector3 _origin;
        private readonly HashSet<uint> _hitIds = new();
        private float _lastCheck;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "" },
            AutoBuffActivateEffect = new[] { "blindMonk_R_self_mis.troy" },
            BuffName = "BlindMonkDragonsRage",
            BuffTextureName = "BlindMonkR.dds",
        };

        public BlindMonkRKick(float collisionDamage = 200f, Vector3 origin = default)
        {
            _collisionDamage = collisionDamage;
            _origin = origin;
        }

        public override void OnActivate()
        {
            _hitIds.Add(owner.NetId);
            SetCanMove(owner, false);
            SetCanCast(owner, false);
            SetCanAttack(owner, false);
            // Knock target back 1200 units and check collisions along the flight path
            MoveAway(owner, _origin, 1500f, 10f, 1200f, 0f,
                ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 0f,
                ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
            SetCanCast(owner, true);
            SetCanAttack(owner, true);
        }

        public override void OnUpdateActions()
        {
            if (attacker is not ObjAIBase lee || owner.Stats.IsDead) return;
            if (!ExecutePeriodically(0.05f, ref _lastCheck, true)) return;

            Vector3 pos = GetUnitPosition(owner);
            foreach (AttackableUnit unit in GetUnitsInArea(lee, pos, 160f, Spells.LeeSinKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead || _hitIds.Contains(unit.NetId) || Spells.LeeSinKit.IsBuilding(unit)) continue;
                _hitIds.Add(unit.NetId);

                BreakSpellShields(unit);
                ApplyDamage(lee, unit, _collisionDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, lee);
                Spells.LeeSinKit.Fx(lee, "blind_monk_ult_unit_impact.troy", unit);

                if (!unit.Stats.IsDead)
                {
                    AddBuff(lee, unit, new BlindMonkRDamage(), 1, 1, 1f,
                        BuffAddType.REPLACE_EXISTING, BuffType.KNOCKUP, 0, true, false, false);
                }
            }
        }
    }

    public class BlindMonkRDamage : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BlindMonkRDamage",
            BuffTextureName = "BlindMonkR.dds",
        };

        public override void OnActivate()
        {
            SetCanMove(owner, false);
            SetCanCast(owner, false);
            SetCanAttack(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
            SetCanCast(owner, true);
            SetCanAttack(owner, true);
        }
    }
}

namespace CharScripts
{
    public class CharScriptLeeSin : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [0, 2, 3];    // Q -> E -> R; exclude W
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.30f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }
    }
}
