// Patch 4.20 Gold Standard — Wukong (MonkeyKing)
// Passive: Stone Skin (+4/6/8 Armor & MR per nearby visible enemy champion within 1400 range at levels 1/7/13)
// Q: Crushing Blow (+125 range AA reset, +30/60/90/120/150 + 10% Total AD bonus physical dmg + 10/15/20/25/30% Armor shred for 3s)
// W: Decoy (1.5s stealth leaving uncontrollable decoy that explodes for 70/115/160/205/250 + 60% AP magic dmg in 325 AoE)
// E: Nimbus Strike (dash + 2 clones hitting up to 3 targets for 60/105/150/195/240 + 80% Bonus AD physical dmg + 30/35/40/45/50% AS for 4s)
// R: Cyclone (4s spin dealing 20/110/200 + 110% Total AD physical DPS, 1s knockup once per target, ramping MS, recastable to cancel)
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
    internal static class MonkeyKingKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
        public const SpellDataFlags EnemyChamps =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

        public sealed class State
        {
            public float UltStartTime;
        }

        private static readonly Dictionary<uint, State> States = new();

        static MonkeyKingKit()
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

        public static void RestoreUltSlot(ObjAIBase wukong)
        {
            var st = For(wukong);
            if (wukong.Spells.R.SpellName != nameof(MonkeyKingSpinToWin))
            {
                SetSpell(wukong, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(MonkeyKingSpinToWin));
            }
            int rank = Math.Clamp(wukong.Spells.R.Level, 1, 3);
            // 120 / 105 / 90 s in 4.20; no ability may exceed 60 s.
            float baseCd = 60f * (1f + GetPercentCooldownMod(wukong));
            float elapsed = GetTime() - st.UltStartTime;
            float remaining = Math.Max(0f, baseCd - elapsed);
            SetSlotSpellCooldownTimeVer2(remaining, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, wukong, false);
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

    // ---------------- Q: Crushing Blow ----------------
    public class MonkeyKingDoubleAttack : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
            CastingBreaksStealth = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            AddBuff(owner, owner, new Buffs.MonkeyKingDoubleAttack(rank), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            CancelAutoAttack(owner, true);
            MonkeyKingKit.Fx(owner, "MonkeyKing_Base_Q_Cas.troy", owner);
        }
    }

    public class MonkeyKingDoubleAttackHit : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class MonkeyKingQAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- W: Decoy ----------------
    public class MonkeyKingDecoy : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.MonkeyKingSpinToWin)) > 0) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (target == owner) return myHp < 0.45f;
            if (target is Champion) return myHp < 0.45f;
            return false;
        }
        private static readonly float[] BaseDamage = { 70f, 115f, 160f, 205f, 250f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            float damage = BaseDamage[rank - 1] + 0.60f * GetFlatMagicDamageMod(owner);
            Vector3 clonePos = GetUnitPosition(owner);

            // Enter stealth for 1.5s
            AddBuff(owner, owner, new Buffs.MonkeyKingDecoyStealth(), 1, 1, 1.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INVISIBILITY, 0, true, false, false);

            // Spawn decoy clone at Wukong's cast position
            Pet clone = CloneUnitPet(owner, nameof(Buffs.MonkeyKingDecoyDummy), 1.5f, clonePos, 0, 0, true);
            if (clone != null)
            {
                // Full health would give the decoy away.
                IncHealth(clone, GetHealth(owner) / GetMaxHealth(owner) * GetMaxHealth(clone) - GetHealth(clone), clone);
                AddBuff(owner, clone, new Buffs.MonkeyKingDecoyClone(damage), 1, 1, 1.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
            else
            {
                // Fallback detonation timer if clone pet could not be spawned
                CreateTimer(1.5f, () =>
                {
                    MonkeyKingKit.FxPos(owner, "MonkeyKing_Base_W_Copy.troy", clonePos);
                    foreach (AttackableUnit unit in GetUnitsInArea(owner, clonePos, 325f, MonkeyKingKit.Enemies, default, true).ToList())
                    {
                        if (unit.Stats.IsDead || MonkeyKingKit.IsBuilding(unit)) continue;
                        ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                            1, 0, 0, false, true, owner);
                        MonkeyKingKit.Fx(owner, "MonkeyKing_Base_W_Tar_Decoy.troy", unit);
                    }
                }, false, false);
            }
        }
    }

    public class MonkeyKingDecoySwipe : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- E: Nimbus Strike ----------------
    public class MonkeyKingNimbus : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is LaneMinion || target == owner) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.MonkeyKingDecoyStealth)) > 0 && myHp < 0.40f)
            {
                return false; // don't break stealth while escaping
            }
            if (target is not Champion c) return null;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.25f && targetHp > 0.25f) return false;
            foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.60f || targetHp > 0.30f) return false;
                }
            }
            return null;
        }
        private static readonly float[] BaseDamage = { 60f, 105f, 150f, 195f, 240f };
        private static readonly float[] AttackSpeedBonus = { 0.30f, 0.35f, 0.40f, 0.45f, 0.50f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            CastingBreaksStealth = true,
            // The strike lands, and breaks the shield, when the leap arrives.
            DoesntBreakShields = true,
        };

        public override bool CanCast() => GetCanMove(owner);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead)
            {
                return;
            }

            int rank = Math.Clamp(level, 1, 5);
            float damage = BaseDamage[rank - 1] + 0.80f * GetFlatPhysicalDamageMod(owner);
            float asBonus = AttackSpeedBonus[rank - 1];

            // Collect primary target + up to 2 additional enemies within 290 of primary target
            var targets = new List<AttackableUnit> { target };
            Vector3 targetPos = GetUnitPosition(target);
            foreach (AttackableUnit extra in GetUnitsInArea(owner, targetPos, 290f, MonkeyKingKit.Enemies, default, true)
                .Where(u => u != target && !u.Stats.IsDead && !MonkeyKingKit.IsBuilding(u))
                .OrderBy(u => Vector2.DistanceSquared(target.Position, u.Position))
                .Take(2))
            {
                targets.Add(extra);
            }

            FaceDirection(owner, targetPos);
            MonkeyKingKit.Fx(owner, "MonkeyKing_Base_E_Mis_Self.troy", owner);
            AddBuff(owner, owner, new Buffs.MonkeyKingNimbusDash(target, targets, damage, asBonus), 1, 1, 1f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    public class MonkeyKingNimbusKick : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class MonkeyKingNimbusKickClone : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- R: Cyclone ----------------
    public class MonkeyKingSpinToWin : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override float BotRange => 315f;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c || c == owner) return false;
            if (Vector2.Distance(owner.Position, c.Position) > 325f) return false;
            int inSpin = 0;
            foreach (var enemy in GetUnitsInArea(owner, owner.Position3D, 350f, MonkeyKingKit.EnemyChamps, default, true))
            {
                if (enemy is Champion && !enemy.Stats.IsDead) inSpin++;
            }
            return inSpin >= 2 ? true : null;
        }
        private static readonly float[] BaseDps = { 20f, 110f, 200f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            CastingBreaksStealth = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var st = MonkeyKingKit.For(owner);
            st.UltStartTime = GetTime();

            AddBuff(owner, owner, new Buffs.MonkeyKingSpinToWin(BaseDps[rank - 1]), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            SetSpell(owner, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(MonkeyKingSpinToWinLeave));
            SetSlotSpellCooldownTimeVer2(1f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
        }
    }

    public class MonkeyKingSpinToWinLeave : SpellScript
    {
        public override bool BotUsesRecast => false;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            foreach (var enemy in GetUnitsInArea(owner, owner.Position3D, 500f, MonkeyKingKit.EnemyChamps, default, true))
            {
                if (enemy is Champion && !enemy.Stats.IsDead) return false;
            }
            return true;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            SpellBuffRemove(owner, nameof(Buffs.MonkeyKingSpinToWin), owner, 0);
        }
    }
}

namespace Buffs
{
    public class MonkeyKingPassive : BuffScript
    {
        private int _nearbyEnemies;
        private float _lastCheck;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MonkeyKingPassive",
            BuffTextureName = "MonkeyKingStoneSkin.dds",
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.5f, ref _lastCheck, true)) return;
            if (owner is not ObjAIBase wukong || wukong.Stats.IsDead)
            {
                _nearbyEnemies = 0;
                return;
            }
            _nearbyEnemies = GetUnitsInArea(wukong, GetUnitPosition(wukong), 1400f, Spells.MonkeyKingKit.EnemyChamps, default, true)
                .Count(u => !u.Stats.IsDead && CanSeeTarget(wukong, u));
        }

        public override void OnUpdateStats()
        {
            if (_nearbyEnemies <= 0) return;
            int lvl = Math.Clamp(GetLevel(owner), 1, 18);
            float perChamp = lvl >= 13 ? 8f : (lvl >= 7 ? 6f : 4f);
            float bonus = perChamp * _nearbyEnemies;
            IncFlatArmorMod(owner, bonus);
            IncFlatSpellBlockMod(owner, bonus);
        }
    }

    public class MonkeyKingDoubleAttack : BuffScript
    {
        private static readonly float[] BonusBase = { 30f, 60f, 90f, 120f, 150f };
        private static readonly float[] ArmorShred = { 0.10f, 0.15f, 0.20f, 0.25f, 0.30f };
        private readonly int _rank;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "MonkeyKing_Base_Q_Buf_A.troy" },
            BuffName = "MonkeyKingDoubleAttack",
            BuffTextureName = "MonkeyKingCrushingBlow.dds",
        };

        public MonkeyKingDoubleAttack(int rank = 1)
        {
            _rank = Math.Clamp(rank, 1, 5);
        }

        public override void OnUpdateStats()
        {
            IncFlatAttackRangeMod(owner, 125f);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK) return;
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;
            if (owner is not ObjAIBase wukong) return;

            float bonusDmg = BonusBase[_rank - 1] + 0.10f * GetTotalAttackDamage(wukong);
            damageAmount += bonusDmg;

            Spells.MonkeyKingKit.Fx(wukong, "MonkeyKing_Base_Q_Tar.troy", target);

            if (!Spells.MonkeyKingKit.IsBuilding(target) && !target.Stats.IsDead)
            {
                AddBuff(wukong, target, new MonkeyKingDoubleAttackDebuff(ArmorShred[_rank - 1]), 1, 1, 3f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
            }

            SpellBuffRemoveCurrent(owner);
        }
    }

    public class MonkeyKingDoubleAttackDebuff : BuffScript
    {
        private readonly float _shred;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "MonkeyKing_Base_Q_Tar_Debuff.troy" },
            BuffName = "MonkeyKingDoubleAttackDebuff",
            BuffTextureName = "MonkeyKingCrushingBlow.dds",
        };

        public MonkeyKingDoubleAttackDebuff(float shred = 0.10f)
        {
            _shred = shred;
        }

        public override void OnUpdateStats()
        {
            IncPercentArmorMod(owner, -_shred);
        }
    }

    public class MonkeyKingDecoyStealth : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MonkeyKingDecoyStealth",
            BuffTextureName = "MonkeyKingDecoy.dds",
        };

        public override void OnActivate()
        {
            SetStealthed(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            SetStealthed(owner, false);
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellVars.CastingBreaksStealth)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnLaunchAttack(AttackableUnit target)
        {
            SpellBuffRemoveCurrent(owner);
        }
    }

    // Marks the pet for the client. The engine creates it by name, so it takes no arguments.
    public class MonkeyKingDecoyDummy : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MonkeyKingDecoyDummy",
            BuffTextureName = "MonkeyKingDecoy.dds",
            IsPetDurationBuff = true,
        };
    }

    public class MonkeyKingDecoyClone : BuffScript
    {
        private readonly float _damage;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MonkeyKingDecoyClone",
            BuffTextureName = "MonkeyKingDecoy.dds",
        };

        public MonkeyKingDecoyClone(float damage = 70f)
        {
            _damage = damage;
        }

        public override void OnActivate()
        {
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (attacker is not ObjAIBase wukong) return;
            Vector3 pos = GetUnitPosition(owner);
            Spells.MonkeyKingKit.FxPos(wukong, "MonkeyKing_Base_W_Copy.troy", pos);

            foreach (AttackableUnit unit in GetUnitsInArea(wukong, pos, 325f, Spells.MonkeyKingKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead || Spells.MonkeyKingKit.IsBuilding(unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(wukong, unit, _damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, wukong);
                Spells.MonkeyKingKit.Fx(wukong, "MonkeyKing_Base_W_Tar_Decoy.troy", unit);
            }

            if (!owner.Stats.IsDead)
            {
                ApplyDamage((ObjAIBase)owner, owner, 99999f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, (ObjAIBase)owner);
            }
        }
    }

    // Nimbus Strike's leap. It follows the target, and the strike only lands if the leap arrives.
    public class MonkeyKingNimbusDash : BuffScript
    {
        private const float Speed = 1600f;

        private readonly AttackableUnit _primary;
        private readonly List<AttackableUnit> _targets;
        private readonly float _damage;
        private readonly float _asBonus;
        private Vector3 _aim;
        private bool _reaiming;
        private bool _ended;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MonkeyKingNimbusDash",
            BuffTextureName = "MonkeyKingNimbusStrike.dds",
        };

        public MonkeyKingNimbusDash(AttackableUnit primary = null, List<AttackableUnit> targets = null, float damage = 0f, float asBonus = 0f)
        {
            _primary = primary;
            _targets = targets;
            _damage = damage;
            _asBonus = asBonus;
        }

        public override void OnActivate()
        {
            Leap();
        }

        private void Leap()
        {
            _aim = _primary.Position3D;
            _reaiming = true;
            Move(owner, _aim, Speed, 0f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, DistanceBetweenObjects(owner, _primary), ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            _reaiming = false;
        }

        public override void OnUpdateActions()
        {
            if (_ended)
            {
                SpellBuffRemoveCurrent(owner);
            }
            else if (!_primary.Stats.IsDead && Vector3.Distance(_aim, _primary.Position3D) > 100f &&
                     DistanceBetweenObjects(owner, _primary) <= 1000f)
            {
                Leap();
            }
        }

        public override void OnMoveSuccess()
        {
            if (_ended || owner is not ObjAIBase wukong || wukong.Stats.IsDead) return;
            _ended = true;

            foreach (AttackableUnit u in _targets)
            {
                if (u.Stats.IsDead) continue;
                BreakSpellShields(u);
                ApplyDamage(wukong, u, _damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, wukong);
                Spells.MonkeyKingKit.Fx(wukong, "MonkeyKing_Base_E_Tar.troy", u);
            }

            AddBuff(wukong, wukong, new MonkeyKingNimbusAS(_asBonus), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public override void OnMoveEnd()
        {
            if (!_reaiming) _ended = true;
        }
    }

    public class MonkeyKingNimbusAS : BuffScript
    {
        private readonly float _bonus;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MonkeyKingNimbusAS",
            BuffTextureName = "MonkeyKingNimbusStrike.dds",
        };

        public MonkeyKingNimbusAS(float bonus = 0.30f)
        {
            _bonus = bonus;
        }

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, _bonus);
        }
    }

    public class MonkeyKingSpinToWin : BuffScript
    {
        private readonly float _baseDps;
        private readonly HashSet<uint> _knockedUp = new();
        private float _lastTick;
        private float _startTime;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "MonkeyKing_Base_R_Cas.troy", "MonkeyKing_Base_R_Cas_Glow.troy" },
            BuffName = "MonkeyKingSpinToWin",
            BuffTextureName = "MonkeyKingCyclone.dds",
        };

        public MonkeyKingSpinToWin(float baseDps = 20f)
        {
            _baseDps = baseDps;
        }

        public override void OnActivate()
        {
            _startTime = GetTime();
            SetCanAttack(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            if (owner is ObjAIBase wukong)
            {
                Spells.MonkeyKingKit.RestoreUltSlot(wukong);
            }
        }

        public override void OnUpdateStats()
        {
            // +5% MS per second ramping up to +20% over 4s
            float elapsed = Math.Clamp(GetTime() - _startTime, 0f, 4f);
            float msBonus = 0.05f + 0.05f * (float)Math.Floor(elapsed);
            IncPercentMovementSpeedMod(owner, Math.Min(0.20f, msBonus));
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase wukong || wukong.Stats.IsDead) return;
            if (!ExecutePeriodically(0.5f, ref _lastTick, true)) return;

            float tickDmg = (_baseDps + 1.10f * GetTotalAttackDamage(wukong)) * 0.5f;
            Vector3 pos = GetUnitPosition(wukong);

            foreach (AttackableUnit unit in GetUnitsInArea(wukong, pos, 325f, Spells.MonkeyKingKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead || Spells.MonkeyKingKit.IsBuilding(unit)) continue;
                bool firstHit = _knockedUp.Add(unit.NetId);
                if (firstHit) BreakSpellShields(unit);
                ApplyDamage(wukong, unit, tickDmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, wukong);
                Spells.MonkeyKingKit.Fx(wukong, "MonkeyKing_Base_R_Tar.troy", unit);

                if (firstHit && !unit.Stats.IsDead)
                {
                    AddBuff(wukong, unit, new MonkeyKingSpinToWinKnockup(), 1, 1, 1f,
                        BuffAddType.REPLACE_EXISTING, BuffType.KNOCKUP, 0, true, false, false);
                }
            }
        }
    }

    public class MonkeyKingSpinToWinKnockup : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MonkeyKingSpinToWinKnockup",
            BuffTextureName = "MonkeyKingCyclone.dds",
        };

        public override void OnActivate()
        {
            SetCanMove(owner, false);
            SetCanCast(owner, false);
            SetCanAttack(owner, false);
            Move(owner, GetUnitPosition(owner), 100f, 20f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, 100f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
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
    public class CharScriptMonkeyKing : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [2, 0, 3];    // E -> Q -> R (exclude W decoy from offense)
        public override int[]? BotSkillOrder => [2, 0, 1];      // Max E -> Q -> W
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.30f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.MonkeyKingPassive(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
        }
    }
}
