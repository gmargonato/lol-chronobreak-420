// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Zed). Numbers come from Patch 4.20 spell data.
// EffectNAmount and Cooldown are 1-based (index 0 is level 0).
using GameServerCore;
using FCS = Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    // Q — Razor Shuriken. This spell is only the wind-up: Zed and the W shadow throw ExtraSpell2, the R shadow ExtraSpell1.
    // ZedShurikenMisThree exists as data but is not an extra slot, so the R shadow reuses MisTwo.
    public class ZedShuriken : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusAd = System.Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            return data.Effect1Amount[rank] + bonusAd * data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "ZedShurikenMisOne");

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Buffs.ZedState.BeginVolley(owner);
            // The pressed point: TargetPosition is stretched to this spell's 25000 range.
            Vector3 end = spell.CurrentCastInfo?.TargetPositionEnd ?? owner.Position3D;
            Buffs.ZedState.ThrowShurikens(owner, end);
        }
    }

    public class ZedShurikenMisOne : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            Buffs.ZedState.ShurikenHit(owner, target, missile);
        }
    }

    public class ZedShurikenMisTwo : ZedShurikenMisOne
    {
    }

    // E — Shadow Slash. ExtraSpell3 repeats it from each living shadow.
    public class ZedPBAOEDummy : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusAd = System.Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            return data.Effect1Amount[rank] + bonusAd * data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // Slash breaks spell shields itself, before its damage.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Buffs.ZedState.BeginSlash(owner);
            Buffs.ZedState.Slash(owner, owner.Position3D, true);
            Buffs.ZedState.MimicSlash(owner);
        }
    }

    public class ZedPBAOE : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 center = spell.CurrentCastInfo?.TargetPosition ?? owner.Position3D;
            Buffs.ZedState.Slash(owner, center, false);
        }
    }

    // W — Living Shadow. The missile is ExtraSpell5. Arrival spawns the shadow; a fallback covers a missile that never ends.
    public class ZedShadowDash : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float duration = 4f;
            float readyAt = GetTime() + (owner.Spells.W.CurrentCooldown > 0 ? owner.Spells.W.CurrentCooldown : data.Cooldown[rank]);
            Vector3 dest = spell.CurrentCastInfo?.TargetPosition ?? owner.Position3D;
            Buffs.ZedState.ArmW(owner, readyAt, duration);
            SpellCast(owner, null, dest, dest, 4, SpellSlotType.ExtraSlots, level, true, false, false, true, false, false, default);
            CreateTimer(1.2f, () => Buffs.ZedState.TrySpawnW(owner, dest.ToVector2()), false, false);
        }

        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition)
        {
            Buffs.ZedState.TrySpawnW(owner, missileEndPosition.ToVector2());
        }
    }

    public class ZedShadowDashMissile : SpellScript
    {
        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition)
        {
            Buffs.ZedState.TrySpawnW(owner, missileEndPosition.ToVector2());
        }
    }

    // ExtraSpell4 — swap with the W shadow, then put Living Shadow back on cooldown.
    public class ZedW2 : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape;
        public override bool? BotWantsRecast(AttackableUnit? target) =>
            Buffs.ZedState.WantsShadowSwap(owner, false, target);
        public override bool? BotWantsCast(AttackableUnit target) =>
            BotWantsRecast(target == owner ? null : target);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CastingBreaksStealth = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Buffs.ZedState.Swap(owner, false);
        }
    }

    // R — Death Mark.
    public class ZedUlt : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float totalAd = GetTotalAttackDamage(owner);
            float flat = totalAd * (data.Coefficient > 0f ? data.Coefficient : 1f);
            float percent = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] / 100f : (0.05f + 0.15f * rank);
            float bonusAd = System.Math.Max(0f, totalAd - GetBaseAttackDamage(owner));
            float followUp = totalAd * 1.5f;
            if (owner.Spells.Q.Level > 0)
            {
                int qRank = System.Math.Clamp(owner.Spells.Q.Level, 1, 5);
                followUp += owner.Spells.Q.Data.Effect1Amount[qRank] + bonusAd * owner.Spells.Q.Data.Coefficient;
            }
            if (owner.Spells.E.Level > 0)
            {
                int eRank = System.Math.Clamp(owner.Spells.E.Level, 1, 5);
                followUp += owner.Spells.E.Data.Effect1Amount[eRank] + bonusAd * owner.Spells.E.Data.Coefficient;
            }
            return flat + followUp * percent;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Untargetable | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target == null || target == owner)
            {
                return;
            }
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float flat = GetTotalAttackDamage(owner) * (data.Coefficient > 0f ? data.Coefficient : 1f);
            float percent = data.Effect2Amount[rank] / 100f;
            float shadowLife = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 6f;
            float readyAt = GetTime() + (owner.Spells.R.CurrentCooldown > 0 ? owner.Spells.R.CurrentCooldown : data.Cooldown[rank]);

            Vector2 origin = owner.Position;
            Vector2 dir = target.Position - origin;
            if (dir.LengthSquared() < 1f)
            {
                dir = owner.Direction.ToVector2();
            }
            if (dir.LengthSquared() < 0.0001f)
            {
                dir = new Vector2(1, 0);
            }
            dir = Vector2.Normalize(dir);
            Vector2 land = target.Position + dir * 125f;
            if (!ApiFunctionManager.IsWalkable(land.X, land.Y))
            {
                land = target.Position;
            }

            Buffs.ZedState.Spawn(owner, origin, true, shadowLife, readyAt);
            owner.DashToLocation(land, 2200, 0, true, false);
            // Effect3 is 1 / 1.5 / 2 and is not the mark timer. Death Mark pops after 3 seconds.
            AddBuff(owner, target, new Buffs.ZedUltExecute(flat, percent), 1, 1, 3,
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.ZedUltDash(), 1, 1, 0.4f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // ExtraSpell6 — swap with the R shadow.
    public class ZedR2 : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape;
        public override bool? BotWantsRecast(AttackableUnit? target) =>
            Buffs.ZedState.WantsShadowSwap(owner, true, target);
        public override bool? BotWantsCast(AttackableUnit target) =>
            BotWantsRecast(target == owner ? null : target);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CastingBreaksStealth = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Buffs.ZedState.Swap(owner, true);
        }
    }

    // ExtraSpell10 — Death Mark dash missile slot.
    public class ZedUltMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = false,
        };
    }
}

namespace Buffs
{
    static class ZedState
    {
        const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
        const float MimicRange = 2000f;

        sealed class ShadowSlot
        {
            public Minion Unit;
            public float ReadyAt;
        }

        sealed class Arm
        {
            public bool Pending;
            public float ReadyAt;
            public float Duration;
        }

        sealed class Volley
        {
            public readonly Dictionary<uint, int> Hits = new();
            public readonly HashSet<uint> UsedMissiles = new();
            public bool Refunded;
        }

        static readonly Dictionary<uint, ShadowSlot> W = new();
        static readonly Dictionary<uint, ShadowSlot> R = new();
        static readonly Dictionary<uint, Arm> ArmedW = new();
        static readonly Dictionary<uint, Volley> Volleys = new();
        static readonly Dictionary<uint, Volley> Slashes = new();

        static ZedState()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                W.Remove(c.NetId);
                R.Remove(c.NetId);
                ArmedW.Remove(c.NetId);
                Volleys.Remove(c.NetId);
                Slashes.Remove(c.NetId);
            };
        }

        static ShadowSlot Slot(Dictionary<uint, ShadowSlot> map, uint id)
        {
            if (!map.TryGetValue(id, out var slot))
            {
                map[id] = slot = new ShadowSlot();
            }
            return slot;
        }

        public static void ArmW(ObjAIBase zed, float readyAt, float duration)
        {
            ArmedW[zed.NetId] = new Arm { Pending = true, ReadyAt = readyAt, Duration = duration };
        }

        public static void TrySpawnW(ObjAIBase zed, Vector2 position)
        {
            if (!ArmedW.TryGetValue(zed.NetId, out var arm) || !arm.Pending)
            {
                return;
            }
            arm.Pending = false;
            Spawn(zed, position, false, arm.Duration, arm.ReadyAt);
        }

        public static void Spawn(ObjAIBase zed, Vector2 position, bool ult, float duration, float readyAt)
        {
            var slot = Slot(ult ? R : W, zed.NetId);
            Minion previous = slot.Unit;
            slot.Unit = null;
            if (previous != null && !IsDead(previous))
            {
                ApplyDamage(zed, previous, 10000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_RAW, 1, 0, 0, false, false, zed);
            }
            Minion shadow = ApiFunctionManager.AddMinion(zed, "ZedShadow", ult ? "ZedUltShadow" : "ZedWShadow", position,
                zed.Team, zed.SkinID, true, false, false, true, "", true);
            slot.Unit = shadow;
            slot.ReadyAt = readyAt;
            AddBuff(zed, shadow, new ZedShadowHandler(ult), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            int index = ult ? 3 : 1;
            SetSpell(zed, index, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ult ? "ZedR2" : "ZedW2");
            (ult ? zed.Spells.R : zed.Spells.W).SetCooldown(0);
        }

        public static void OnShadowEnded(ObjAIBase zed, AttackableUnit shadow, bool ult)
        {
            var map = ult ? R : W;
            if (!map.TryGetValue(zed.NetId, out var slot) || slot.Unit != shadow)
            {
                return;
            }
            slot.Unit = null;
            int index = ult ? 3 : 1;
            string swap = ult ? "ZedR2" : "ZedW2";
            if (GetSlotSpellName(zed, index, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) == swap)
            {
                Finish(zed, ult, slot.ReadyAt);
            }
        }

        public static void Swap(ObjAIBase zed, bool ult)
        {
            var map = ult ? R : W;
            map.TryGetValue(zed.NetId, out var slot);
            if (slot?.Unit != null && !IsDead(slot.Unit))
            {
                Vector2 zedPos = zed.Position;
                Vector2 shadowPos = slot.Unit.Position;
                zed.TeleportTo(shadowPos, true);
                slot.Unit.TeleportTo(zedPos, true);
            }
            Finish(zed, ult, slot?.ReadyAt ?? GetTime());
        }

        static void Finish(ObjAIBase zed, bool ult, float readyAt)
        {
            int index = ult ? 3 : 1;
            SetSpell(zed, index, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ult ? "ZedUlt" : "ZedShadowDash");
            float left = System.Math.Max(0, readyAt - GetTime());
            (ult ? zed.Spells.R : zed.Spells.W).SetCooldown(left);
        }

        public static bool IsOurShadow(ObjAIBase zed, AttackableUnit unit)
        {
            if (unit == null)
            {
                return false;
            }
            return (W.TryGetValue(zed.NetId, out var w) && w.Unit == unit)
                || (R.TryGetValue(zed.NetId, out var r) && r.Unit == unit);
        }

        internal static bool WantsShadowSwap(ObjAIBase zed, bool ult, AttackableUnit? target)
        {
            var map = ult ? R : W;
            if (!map.TryGetValue(zed.NetId, out var slot) || slot.Unit == null || IsDead(slot.Unit))
            {
                return false;
            }

            Vector2 zedPos = zed.Position;
            Vector2 shadowPos = slot.Unit.Position;
            Vector3 shadowPos3 = slot.Unit.Position3D;

            float maxHp = GetMaxHealth(zed);
            float hp = maxHp > 0f ? zed.Stats.CurrentHealth / maxHp : 1f;

            int enemiesNearZed = 0;
            float closestEnemyToZed = float.MaxValue;
            foreach (var u in FCS.GetUnitsInArea(zed, zed.Position3D, 550f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes))
            {
                if (IsDead(u)) continue;
                enemiesNearZed++;
                float d = Vector2.Distance(zedPos, u.Position);
                if (d < closestEnemyToZed) closestEnemyToZed = d;
            }

            int enemiesNearShadow = 0;
            float closestEnemyToShadow = float.MaxValue;
            foreach (var u in FCS.GetUnitsInArea(zed, shadowPos3, 550f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes))
            {
                if (IsDead(u)) continue;
                enemiesNearShadow++;
                float d = Vector2.Distance(shadowPos, u.Position);
                if (d < closestEnemyToShadow) closestEnemyToShadow = d;
            }

            bool zedUnderTurret = false;
            foreach (var t in FCS.GetUnitsInArea(zed, zed.Position3D, 800f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets))
            {
                if (!IsDead(t)) { zedUnderTurret = true; break; }
            }
            bool shadowUnderTurret = false;
            foreach (var t in FCS.GetUnitsInArea(zed, shadowPos3, 800f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets))
            {
                if (!IsDead(t)) { shadowUnderTurret = true; break; }
            }

            bool shadowSafer = !shadowUnderTurret
                && (enemiesNearShadow < enemiesNearZed || (enemiesNearShadow == enemiesNearZed && closestEnemyToShadow > closestEnemyToZed + 120f));

            // Escape: low HP, turret dive exit, or surrounded while hurt.
            if (hp < 0.35f && shadowSafer)
            {
                return true;
            }
            if (zedUnderTurret && !shadowUnderTurret
                && (target == null || IsDead(target) || Vector2.Distance(zedPos, target.Position) > 450f))
            {
                return true;
            }
            if (enemiesNearZed >= 2 && hp < 0.55f && shadowSafer)
            {
                return true;
            }

            // Aggressive swap-in: healthy Zed chasing a killable target much closer to the shadow.
            if (target is Champion && !IsDead(target) && hp >= 0.50f && !shadowUnderTurret)
            {
                float targetMaxHp = GetMaxHealth(target);
                float targetHp = targetMaxHp > 0f ? target.Stats.CurrentHealth / targetMaxHp : 1f;
                if (targetHp <= 0.35f)
                {
                    float distZed = Vector2.Distance(zedPos, target.Position);
                    float distShadow = Vector2.Distance(shadowPos, target.Position);
                    if (distShadow <= 350f && distShadow + 200f < distZed)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        static Minion Living(ObjAIBase zed, bool ult)
        {
            var map = ult ? R : W;
            if (!map.TryGetValue(zed.NetId, out var slot) || slot.Unit == null || IsDead(slot.Unit))
            {
                return null;
            }
            if (Vector2.Distance(zed.Position, slot.Unit.Position) > MimicRange)
            {
                return null;
            }
            return slot.Unit;
        }

        public static void BeginVolley(ObjAIBase zed)
        {
            Volleys[zed.NetId] = new Volley();
        }

        public static void ThrowShurikens(ObjAIBase zed, Vector3 end)
        {
            // Read the shadows before Zed throws.
            Minion w = Living(zed, false);
            Minion r = Living(zed, true);
            int rank = System.Math.Max(zed.Spells.Q.Level, 1);
            SpellCast(zed, null, end, end, 1, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false, default);
            if (w != null)
            {
                SpellCast(zed, null, end, end, 1, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, true, w.Position3D);
            }
            if (r != null)
            {
                SpellCast(zed, null, end, end, 0, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, true, r.Position3D);
            }
        }

        public static void ShurikenHit(ObjAIBase zed, AttackableUnit target, SpellMissile missile)
        {
            if (!ApiFunctionManager.IsValidEnemyTarget(zed, target))
            {
                return;
            }
            if (!Volleys.TryGetValue(zed.NetId, out var volley))
            {
                volley = Volleys[zed.NetId] = new Volley();
            }
            int hits = volley.Hits.GetValueOrDefault(target.NetId) + 1;
            volley.Hits[target.NetId] = hits;
            int rank = System.Math.Clamp(zed.Spells.Q.Level, 1, 5);
            var data = zed.Spells.Q.Data;
            float bonusAd = GetTotalAttackDamage(zed) - GetBaseAttackDamage(zed);
            // A shuriken does less (Effect2 + Coefficient2) to the enemies it hits after its first.
            bool first = missile == null || volley.UsedMissiles.Add(missile.NetId);
            float full = first
                ? data.Effect1Amount[rank] + bonusAd * data.Coefficient
                : data.Effect2Amount[rank] + bonusAd * data.Coefficient2;
            // Additional shurikens hitting the same target deal 50% damage in Patch 4.20.
            float ratio = hits == 1 ? 1f : 0.5f;
            ApplyDamage(zed, target, full * ratio, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, zed);
            SpellEffectCreate(out _, out _, hits > 1 ? "Zed_Q_tar_Double.troy" : "Zed_Q_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default, false, default, default, false, false);
            if (hits == 2 && !volley.Refunded && zed.Spells.W.Level > 0)
            {
                volley.Refunded = true;
                int wRank = System.Math.Clamp(zed.Spells.W.Level, 1, 5);
                float energy = zed.Spells.W.Data.Effect3Amount[wRank];
                if (energy <= 0)
                {
                    energy = 20f + 5f * (wRank - 1);
                }
                IncPAR(zed, energy, PrimaryAbilityResourceType.Energy);
            }
        }

        public static void BeginSlash(ObjAIBase zed)
        {
            Slashes[zed.NetId] = new Volley();
        }

        public static void Slash(ObjAIBase zed, Vector3 center, bool fromZed)
        {
            int rank = System.Math.Clamp(zed.Spells.E.Level, 1, 5);
            var data = zed.Spells.E.Data;
            float radius = data.CastRadius[rank] > 0 ? data.CastRadius[rank] : 290f;
            float bonusAd = GetTotalAttackDamage(zed) - GetBaseAttackDamage(zed);
            float damage = data.Effect1Amount[rank] + bonusAd * data.Coefficient;
            if (!Slashes.TryGetValue(zed.NetId, out var slash))
            {
                slash = Slashes[zed.NetId] = new Volley();
            }
            foreach (var unit in FCS.GetUnitsInArea(zed, center, radius, Enemies))
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(zed, unit))
                {
                    continue;
                }
                int hits = slash.Hits.GetValueOrDefault(unit.NetId) + 1;
                slash.Hits[unit.NetId] = hits;
                // Enemies hit by both Shadow Slashes do not take additional damage.
                if (hits == 1)
                {
                    BreakSpellShields(unit);
                    ApplyDamage(zed, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, zed);
                }
                // Only mimicked Shadow Slashes slow; hitting with both applies the stronger Effect3 slow.
                if (!fromZed)
                {
                    float slow = (hits > 1 ? data.Effect3Amount[rank] : data.Effect2Amount[rank]) / 100f;
                    AddBuff(zed, unit, new ZedESlow(-slow), 1, 1, 1.5f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
                if (hits == 2 && !slash.Refunded && zed.Spells.W.Level > 0)
                {
                    slash.Refunded = true;
                    int wRank = System.Math.Clamp(zed.Spells.W.Level, 1, 5);
                    float energy = zed.Spells.W.Data.Effect3Amount[wRank];
                    if (energy <= 0)
                    {
                        energy = 20f + 5f * (wRank - 1);
                    }
                    IncPAR(zed, energy, PrimaryAbilityResourceType.Energy);
                }
                if (fromZed && unit is Champion)
                {
                    TrimW(zed, 2f);
                }
            }
        }

        public static void MimicSlash(ObjAIBase zed)
        {
            int rank = System.Math.Max(zed.Spells.E.Level, 1);
            foreach (var shadow in new[] { Living(zed, false), Living(zed, true) })
            {
                if (shadow == null)
                {
                    continue;
                }
                Vector3 pos = shadow.Position3D;
                SpellCast(zed, null, pos, pos, 2, SpellSlotType.ExtraSlots, rank, true, false, false, true, false, true, pos);
            }
        }

        static void TrimW(ObjAIBase zed, float seconds)
        {
            if (GetSlotSpellName(zed, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) == "ZedW2")
            {
                if (W.TryGetValue(zed.NetId, out var slot))
                {
                    slot.ReadyAt = System.Math.Max(GetTime(), slot.ReadyAt - seconds);
                }
                return;
            }
            zed.Spells.W.SetCooldown(System.Math.Max(0, zed.Spells.W.CurrentCooldown - seconds));
        }
    }

    public class ZedPassiveCD : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ZedPassiveCD",
            BuffTextureName = "shadowninja_P.dds",
        };
    }

    public class ZedWPassiveBuff : BuffScript
    {
        private readonly float percent;

        public ZedWPassiveBuff(float percent = 0.05f)
        {
            this.percent = percent;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ZedWPassiveBuff",
            BuffTextureName = "shadowninja_W.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            IncPercentPhysicalDamageMod(owner, percent);
        }
    }

    public class ZedShadowHandler : BuffScript
    {
        private readonly bool ult;

        public ZedShadowHandler(bool ult = false)
        {
            this.ult = ult;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ZedShadowHandler",
            BuffTextureName = "shadowninja_W.dds",
        };

        public override void OnDeactivate(bool expired)
        {
            ZedState.OnShadowEnded(attacker, owner, ult);
            if (!IsDead(owner))
            {
                ApplyDamage(attacker, owner, 10000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_RAW, 1, 0, 0, false, false, attacker);
            }
        }
    }

    public class ZedESlow : BuffScript
    {
        private readonly float slow;

        public ZedESlow(float slow = -0.2f)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "ZedESlow",
            BuffTextureName = "shadowninja_E.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slow);
        }
    }

    // Flat pop plus the percent of damage Zed dealt during the mark. The pool starts at 0.
    public class ZedUltExecute : BuffScript
    {
        private readonly float flat;
        private readonly float percent;
        private float pool;

        public ZedUltExecute(float flat = 0, float percent = 0.2f)
        {
            this.flat = flat;
            this.percent = percent;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Zed_Ult_DelayedDamage_tar.troy" },
            BuffName = "ZedUltExecute",
            BuffTextureName = "shadowninja_R.dds",
            IsDeathRecapSource = true,
        };

        public override void OnActivate()
        {
            ApiEventManager.OnPreMitigationDamage.AddListener(this, owner, Record);
        }

        // Before armor and shields: the pop is mitigated once, when it lands.
        private void Record(DamageData damage)
        {
            if (damage.Damage <= 0 || damage.DamageType == DamageType.DAMAGE_TYPE_TRUE)
            {
                return;
            }
            if (damage.Attacker != attacker && !ZedState.IsOurShadow(attacker, damage.Attacker))
            {
                return;
            }
            pool += damage.Damage;
        }

        public override void OnDeactivate(bool expired)
        {
            // Removed early (Quicksilver): the mark does not pop.
            if (!expired || IsDead(owner))
            {
                return;
            }
            float pop = flat + pool * percent;
            ApplyDamage(attacker, owner, pop, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            SpellEffectCreate(out _, out _, "Zed_Ult_DelayedDamage_proc.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, default, default, false, false);
        }
    }

    public class ZedUltDash : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ZedUltDash",
            BuffTextureName = "shadowninja_R.dds",
        };

        public override void OnActivate()
        {
            var zed = (ObjAIBase)owner;
            SetTargetable(owner, false);
            SetGhosted(owner, true);
            for (int slot = 0; slot < 4; slot++)
            {
                // Unlearned slots are sealed by the engine and must stay so.
                if (zed.Spells[slot].Level == 0) continue;
                SealSpellSlot(slot, SpellSlotType.SpellSlots, zed, true, SpellbookType.SPELLBOOK_CHAMPION);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            var zed = (ObjAIBase)owner;
            SetTargetable(owner, true);
            SetGhosted(owner, false);
            for (int slot = 0; slot < 4; slot++)
            {
                if (zed.Spells[slot].Level == 0) continue;
                SealSpellSlot(slot, SpellSlotType.SpellSlots, zed, false, SpellbookType.SPELLBOOK_CHAMPION);
            }
        }

        public override void OnUpdateStats()
        {
            SetTargetable(owner, false);
            SetGhosted(owner, true);
        }
    }
}

namespace CharScripts
{
    public class CharScriptZed : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [3, 1, 2, 0]; // R -> W -> E -> Q
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.35f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            LearnW();
        }

        public override void OnLevelUpSpell(int slot)
        {
            if (slot == 1)
            {
                LearnW();
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target == null || ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            if (hitResult is HitResult.HIT_Miss or HitResult.HIT_Dodge)
            {
                return;
            }
            if (GetBuffCountFromCaster(target, owner, nameof(Buffs.ZedPassiveCD)) > 0)
            {
                return;
            }
            float maxHealth = GetMaxHealth(target);
            if (maxHealth <= 0 || target.Stats.CurrentHealth / maxHealth >= 0.5f)
            {
                return;
            }
            int lvl = GetLevel(owner);
            float percent = lvl < 7 ? 0.06f : lvl < 17 ? 0.08f : 0.10f;
            ApplyDamage(owner, target, maxHealth * percent, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, owner);
            AddBuff(owner, target, new Buffs.ZedPassiveCD(), 1, 1, 10,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            SpellEffectCreate(out _, out _, "zed_passive_proc_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default, false, default, default, false, false);
        }

        void LearnW()
        {
            int rank = owner.Spells.W.Level;
            if (rank <= 0)
            {
                return;
            }
            rank = System.Math.Clamp(rank, 1, 5);
            float percent = owner.Spells.W.Data.Effect2Amount[rank] / 100f;
            if (percent <= 0)
            {
                percent = 0.05f * rank;
            }
            AddBuff(owner, owner, new Buffs.ZedWPassiveBuff(percent), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class CharScriptZedShadow : CharScript
    {
        public override void OnActivate()
        {
            SetGhosted(owner, true);
            SetTargetable(owner, false);
            SetCanAttack(owner, false);
        }

        public override void OnUpdateStats()
        {
            SetGhosted(owner, true);
            SetTargetable(owner, false);
            SetCanAttack(owner, false);
        }
    }
}
