// Patch 4.20 Gold Standard — Orianna
// Passive: Clockwork Windup (10/18/26/34/42/50 + 15% AP bonus magic dmg on-hit; +20% per consecutive hit on same target up to 2 stacks)
// Ball Tracking: Attached to Orianna, ally champion, or ground; snaps back to Orianna if >1125 range
// Q: Command: Attack (moves Ball dealing 60/90/120/150/180 + 50% AP magic dmg, -10% per target min 40%)
// W: Command: Dissonance (70/115/160/205/250 + 70% AP magic AoE around Ball + 3s field hasting allies & slowing enemies 20/25/30/35/40% for 2s decaying)
// E: Command: Protect (passive +10/15/20/25/30 Armor/MR on Ball carrier; active flies Ball to ally for 80/120/160/200/240 + 40% AP shield 4s + 60/90/120/150/180 + 30% AP path magic dmg)
// R: Command: Shockwave (0.5s delay, 150/225/300 + 70% AP magic AoE in 410 radius around Ball + fling toward Ball & 0.75s knockup)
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
    internal static class OriannaKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
        public const SpellDataFlags Allies =
            SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes;

        public const float LeashRange = 1125f;

        public sealed class State
        {
            public ObjAIBase Carrier; // Orianna or allied champion; null if on ground
            public Vector3 GroundPos;
            public EffectEmitter GroundBallFx;
            public uint LastAttackTargetId;
            public int WindupStacks;
            public float LastAttackTime;
            public float LastSent = float.NegativeInfinity; // Q; bots wait for the ball to arrive
        }

        private static readonly Dictionary<uint, State> States = new();

        public static State For(ObjAIBase ori)
        {
            if (!States.TryGetValue(ori.NetId, out var s))
            {
                s = new State
                {
                    Carrier = ori,
                    GroundPos = GetUnitPosition(ori),
                };
                States[ori.NetId] = s;
            }
            return s;
        }

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        public static Vector3 GetBallPos(ObjAIBase ori)
        {
            var st = For(ori);
            if (st.Carrier != null && !st.Carrier.Stats.IsDead)
            {
                return GetUnitPosition(st.Carrier);
            }
            return st.GroundPos;
        }

        /// <summary>Bots: whether the ball, not Orianna, is close enough to hit this unit.</summary>
        public static bool BallReaches(ObjAIBase ori, AttackableUnit unit, float radius) => unit != ori
            && Vector2.Distance(GetBallPos(ori).ToVector2(), unit.Position) <= radius;

        public static void ClearBallVisuals(ObjAIBase ori)
        {
            var st = For(ori);
            if (st.GroundBallFx != null)
            {
                SpellEffectRemove(st.GroundBallFx);
                st.GroundBallFx = null;
            }
            if (st.Carrier != null && st.Carrier != ori)
            {
                SpellBuffRemove(st.Carrier, nameof(Buffs.OrianaGhost), ori, 0);
            }
        }

        public static void AttachBallTo(ObjAIBase ori, ObjAIBase carrier)
        {
            var st = For(ori);
            ClearBallVisuals(ori);
            st.Carrier = carrier;
            st.GroundPos = GetUnitPosition(carrier);
            if (carrier != ori)
            {
                AddBuff(ori, carrier, new Buffs.OrianaGhost(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }

        public static void PlaceBallAt(ObjAIBase ori, Vector3 pos)
        {
            var st = For(ori);
            ClearBallVisuals(ori);
            st.Carrier = null;
            st.GroundPos = pos;
            Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(
                out st.GroundBallFx, out _, "OrianaBall.troy", default, ori.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, ori,
                false, default, default, pos, default, default, pos, false, false, false, false, false);
        }

        public static float GetPassiveResist(ObjAIBase ori)
        {
            int eRank = ori.Spells.E.Level;
            if (eRank <= 0) return 0f;
            float[] resists = { 10f, 15f, 20f, 25f, 30f };
            return resists[Math.Clamp(eRank, 1, 5) - 1];
        }

        public static float DistancePointToSegment2D(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.LengthSquared();
            if (lenSq < 0.0001f) return Vector2.Distance(p, a);
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
            Vector2 proj = a + ab * t;
            return Vector2.Distance(p, proj);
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

    // ---------------- Q: Command: Attack ----------------
    public class OrianaIzunaCommand : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: 1200, Range: 825, Radius: 175);

        private static readonly float[] BaseDamage = { 60f, 90f, 120f, 150f, 180f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            OriannaKit.For(owner).LastSent = GetGameTime();
            int rank = Math.Clamp(level, 1, 5);
            Vector3 ownerPos = GetUnitPosition(owner);
            Vector3 startPos = OriannaKit.GetBallPos(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);

            // Clamp destination within 825 of Orianna
            Vector3 delta = targetPos - ownerPos;
            delta.Y = 0f;
            if (delta.Length() > 825f)
            {
                targetPos = ownerPos + Vector3.Normalize(delta) * 825f;
                targetPos.Y = ownerPos.Y;
            }

            float dist = Vector2.Distance(startPos.ToVector2(), targetPos.ToVector2());
            float travelTime = Math.Clamp(dist / 1200f, 0.05f, 1.0f);
            float rawDamage = BaseDamage[rank - 1] + 0.50f * GetFlatMagicDamageMod(owner);

            // Detach from carrier immediately during flight
            OriannaKit.ClearBallVisuals(owner);
            OriannaKit.For(owner).Carrier = null;
            OriannaKit.For(owner).GroundPos = targetPos;

            // Fire visual ExtraSpell1 missile if available
            SpellCast(owner, default, targetPos, targetPos, 0, SpellSlotType.ExtraSlots, level, true, true, false, false, false, true, startPos);

            Vector2 a = startPos.ToVector2();
            Vector2 b = targetPos.ToVector2();

            CreateTimer(travelTime, () =>
            {
                if (owner.Stats.IsDead) return;

                OriannaKit.PlaceBallAt(owner, targetPos);
                OriannaKit.FxPos(owner, "Oriana_Izuna_nova.troy", targetPos);

                // Damage all enemies along path + 145 radius at destination, -10% per target min 40%
                Vector3 mid = (startPos + targetPos) * 0.5f;
                float searchRadius = dist * 0.5f + 180f;
                var candidates = GetUnitsInArea(owner, mid, searchRadius, OriannaKit.Enemies, default, true)
                    .Where(u => !u.Stats.IsDead && !OriannaKit.IsBuilding(u) &&
                                (OriannaKit.DistancePointToSegment2D(u.Position, a, b) <= 135f ||
                                 Vector2.Distance(u.Position, b) <= 145f))
                    .OrderBy(u => Vector2.DistanceSquared(u.Position, a))
                    .ToList();

                int hits = 0;
                foreach (AttackableUnit u in candidates)
                {
                    float mult = Math.Max(0.40f, 1f - 0.10f * hits);
                    hits++;
                    BreakSpellShields(u);
                    ApplyDamage(owner, u, rawDamage * mult, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, true, owner);
                    OriannaKit.Fx(owner, "OrianaIzuna_tar.troy", u);
                }
            }, false, false);
        }
    }

    public class OrianaIzuna : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- W: Command: Dissonance ----------------
    public class OrianaDissonanceCommand : SpellScript
    {
        public override bool? BotWantsCast(AttackableUnit target) => OriannaKit.BallReaches(owner, target, 240f);
        // A poke is over before the ball arrives, so follow up whenever it has come to rest on a champion.
        public override bool BotKeepUp => GetGameTime() - OriannaKit.For(owner).LastSent > 0.6f
            && owner.Stats.CurrentMana >= owner.Stats.ManaPoints.Total * 0.3f
            && GetUnitsInArea(owner, OriannaKit.GetBallPos(owner), 240f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true).Any(u => !u.Stats.IsDead);

        private static readonly float[] BaseDamage = { 70f, 115f, 160f, 205f, 250f };
        private static readonly float[] MoveMod = { 0.20f, 0.25f, 0.30f, 0.35f, 0.40f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            Vector3 center = OriannaKit.GetBallPos(owner);
            float damage = BaseDamage[rank - 1] + 0.70f * GetFlatMagicDamageMod(owner);
            float mod = MoveMod[rank - 1];

            OriannaKit.FxPos(owner, "OrianaDissonance_cas.troy", center);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, center, 255f, OriannaKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead || OriannaKit.IsBuilding(unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, owner);
                OriannaKit.Fx(owner, "OrianaDissonance_tar.troy", unit);
            }

            // 3s energy field hasting allies and slowing enemies
            AddBuff(owner, owner, new Buffs.OrianaDissonanceField(center, mod), 1, 1, 3f,
                BuffAddType.STACKS_AND_OVERLAPS, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    public class OrianaDissonanceWave : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- E: Command: Protect ----------------
    public class OrianaRedactCommand : SpellScript
    {
        // Bots: don't call the ball back from an enemy champion while W is ready to use there, unless she is in danger.
        public override bool? BotWantsCast(AttackableUnit target)
        {
            var w = owner.Spells.W;
            bool wReady = w.Level > 0 && w.CurrentCooldown <= 0 && owner.Stats.CurrentMana >= w.ManaCost;
            if (!wReady || GetHealthPercent(owner) < 0.35f) return null;
            if (GetGameTime() - OriannaKit.For(owner).LastSent < 1f) return false; // still on its way
            if (OriannaKit.For(owner).Carrier == owner) return null;
            return GetUnitsInArea(owner, OriannaKit.GetBallPos(owner), 450f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true).Any(u => !u.Stats.IsDead) ? false : null;
        }

        private static readonly float[] ShieldBase = { 80f, 120f, 160f, 200f, 240f };
        private static readonly float[] PathDamageBase = { 60f, 90f, 120f, 150f, 180f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            ObjAIBase ally = target as ObjAIBase ?? owner;
            if (ally.Stats.IsDead) ally = owner;

            int rank = Math.Clamp(level, 1, 5);
            float shieldAmt = ShieldBase[rank - 1] + 0.40f * GetFlatMagicDamageMod(owner);
            float pathDamage = PathDamageBase[rank - 1] + 0.30f * GetFlatMagicDamageMod(owner);

            Vector3 startPos = OriannaKit.GetBallPos(owner);
            Vector3 endPos = GetUnitPosition(ally);
            float dist = Vector2.Distance(startPos.ToVector2(), endPos.ToVector2());
            float travelTime = Math.Clamp(dist / 1850f, 0.02f, 0.65f);

            // Damage enemies along the flight path
            if (dist > 25f)
            {
                Vector2 a = startPos.ToVector2();
                Vector2 b = endPos.ToVector2();
                Vector3 mid = (startPos + endPos) * 0.5f;
                foreach (AttackableUnit u in GetUnitsInArea(owner, mid, dist * 0.5f + 120f, OriannaKit.Enemies, default, true).ToList())
                {
                    if (u.Stats.IsDead || OriannaKit.IsBuilding(u)) continue;
                    if (OriannaKit.DistancePointToSegment2D(u.Position, a, b) <= 115f)
                    {
                        BreakSpellShields(u);
                        ApplyDamage(owner, u, pathDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                            1, 0, 0, false, true, owner);
                        OriannaKit.Fx(owner, "OrianaRedact_tar.troy", u);
                    }
                }
            }

            CreateTimer(travelTime, () =>
            {
                if (owner.Stats.IsDead || ally.Stats.IsDead) return;
                OriannaKit.AttachBallTo(owner, ally);
                AddBuff(owner, ally, new Buffs.OrianaRedactShield(shieldAmt), 1, 1, 4f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }, false, false);
        }
    }

    public class OrianaRedact : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class OrianaReturn : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- R: Command: Shockwave ----------------
    public class OrianaDetonateCommand : SpellScript
    {
        // The pull lands half a second later, so leave a margin.
        public override bool? BotWantsCast(AttackableUnit target) => target is Champion && OriannaKit.BallReaches(owner, target, 330f);

        private static readonly float[] BaseDamage = { 150f, 225f, 300f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            float damage = BaseDamage[rank - 1] + 0.70f * GetFlatMagicDamageMod(owner);
            Vector3 indicatorPos = OriannaKit.GetBallPos(owner);
            OriannaKit.FxPos(owner, "OrianaVacuumIndicator.troy", indicatorPos);

            CreateTimer(0.5f, () =>
            {
                if (owner.Stats.IsDead) return;
                Vector3 center = OriannaKit.GetBallPos(owner);
                OriannaKit.FxPos(owner, "Oriana_Shockwave_nova.troy", center);

                foreach (AttackableUnit unit in GetUnitsInArea(owner, center, 410f, OriannaKit.Enemies, default, true).ToList())
                {
                    if (unit.Stats.IsDead || OriannaKit.IsBuilding(unit)) continue;
                    BreakSpellShields(unit);
                    ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, true, owner);
                    OriannaKit.Fx(owner, "OrianaDetonate_tar.troy", unit);

                    if (!unit.Stats.IsDead)
                    {
                        // Fling enemy toward/past the Ball center (325 units toward Ball)
                        Vector2 uPos = unit.Position;
                        Vector2 cPos = center.ToVector2();
                        Vector2 toCenter = cPos - uPos;
                        Vector2 dir = toCenter.LengthSquared() > 1f ? Vector2.Normalize(toCenter) : new Vector2(1, 0);
                        Vector2 dest = uPos + dir * Math.Min(350f, toCenter.Length() + 175f);

                        if (unit is ObjAIBase ai)
                        {
                            ai.DashToLocation(dest, 1000f, 35f, false, false);
                        }
                        AddBuff(owner, unit, new Buffs.OrianaDetonateKnockup(), 1, 1, 0.75f,
                            BuffAddType.REPLACE_EXISTING, BuffType.KNOCKUP, 0, true, false, false);
                    }
                }
            }, false, false);
        }
    }
}

namespace Buffs
{
    public class OriannaBallTracker : BuffScript
    {
        private float _lastCheck;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "OriannaBallTracker",
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase ori) return;
            var st = Spells.OriannaKit.For(ori);
            if (st.Carrier == ori)
            {
                float resist = Spells.OriannaKit.GetPassiveResist(ori);
                if (resist > 0f)
                {
                    IncFlatArmorMod(ori, resist);
                    IncFlatSpellBlockMod(ori, resist);
                }
            }
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase ori) return;
            if (!ExecutePeriodically(0.25f, ref _lastCheck, true)) return;

            var st = Spells.OriannaKit.For(ori);
            if (ori.Stats.IsDead)
            {
                if (st.Carrier != ori)
                {
                    Spells.OriannaKit.AttachBallTo(ori, ori);
                }
                return;
            }

            if (st.Carrier != null && st.Carrier != ori)
            {
                if (st.Carrier.Stats.IsDead || Vector2.Distance(ori.Position, st.Carrier.Position) > Spells.OriannaKit.LeashRange)
                {
                    Spells.OriannaKit.AttachBallTo(ori, ori);
                }
            }
            else if (st.Carrier == null)
            {
                if (Vector2.Distance(ori.Position, st.GroundPos.ToVector2()) > Spells.OriannaKit.LeashRange)
                {
                    Spells.OriannaKit.AttachBallTo(ori, ori);
                }
            }
        }
    }

    public class OrianaGhost : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Oriana_Ghost_bind.troy" },
            BuffName = "OrianaGhost",
            BuffTextureName = "OriannaCommandProtect.dds",
        };

        public override void OnUpdateStats()
        {
            if (attacker is ObjAIBase ori)
            {
                float resist = Spells.OriannaKit.GetPassiveResist(ori);
                if (resist > 0f)
                {
                    IncFlatArmorMod(owner, resist);
                    IncFlatSpellBlockMod(owner, resist);
                }
            }
        }
    }

    public class OrianaRedactShield : BuffScript
    {
        private readonly float _amount;
        private Shield _shield;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "OrianaProtectShield.troy" },
            BuffName = "OrianaRedactShield",
            BuffTextureName = "OriannaCommandProtect.dds",
        };

        public OrianaRedactShield(float amount = 80f)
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

    public class OrianaDissonanceField : BuffScript
    {
        private readonly Vector3 _center;
        private readonly float _moveMod;
        private float _lastTick;
        private EffectEmitter _fx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "OrianaDissonanceField",
        };

        public OrianaDissonanceField(Vector3 center = default, float moveMod = 0.20f)
        {
            _center = center;
            _moveMod = moveMod;
        }

        public override void OnActivate()
        {
            if (owner is ObjAIBase ori)
            {
                Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(
                    out _fx, out _, "OrianaDissonance_ball_green.troy", default, ori.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, ori,
                    false, default, default, _center, default, default, _center, false, false, false, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (_fx != null)
            {
                SpellEffectRemove(_fx);
            }
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase ori) return;
            if (!ExecutePeriodically(0.25f, ref _lastTick, true)) return;

            foreach (AttackableUnit ally in GetUnitsInArea(ori, _center, 255f, Spells.OriannaKit.Allies, default, true).ToList())
            {
                if (ally.Stats.IsDead) continue;
                AddBuff(ori, ally, new OrianaDissonanceAlly(_moveMod), 1, 1, 2f,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            }

            foreach (AttackableUnit enemy in GetUnitsInArea(ori, _center, 255f, Spells.OriannaKit.Enemies, default, true).ToList())
            {
                if (enemy.Stats.IsDead || Spells.OriannaKit.IsBuilding(enemy)) continue;
                AddBuff(ori, enemy, new OrianaDissonanceEnemy(_moveMod), 1, 1, 2f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }

    public class OrianaDissonanceAlly : BuffScript
    {
        private readonly float _bonus;
        private float _startTime;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "OrianaDissonance_ally_green.troy" },
            BuffName = "OrianaDissonanceAlly",
            BuffTextureName = "OriannaCommandDissonance.dds",
        };

        public OrianaDissonanceAlly(float bonus = 0.20f)
        {
            _bonus = bonus;
        }

        public override void OnActivate() => _startTime = GetTime();

        public override void OnUpdateStats()
        {
            float factor = 1f - Math.Clamp((GetTime() - _startTime) / 2f, 0f, 1f);
            IncPercentMovementSpeedMod(owner, _bonus * factor);
        }
    }

    public class OrianaDissonanceEnemy : BuffScript
    {
        private readonly float _slow;
        private float _startTime;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "OrianaDissonanceEnemy",
            BuffTextureName = "OriannaCommandDissonance.dds",
        };

        public OrianaDissonanceEnemy(float slow = 0.20f)
        {
            _slow = slow;
        }

        public override void OnActivate() => _startTime = GetTime();

        public override void OnUpdateStats()
        {
            float factor = 1f - Math.Clamp((GetTime() - _startTime) / 2f, 0f, 1f);
            IncPercentMultiplicativeMovementSpeedMod(owner, -_slow * factor);
        }
    }

    public class OrianaDetonateKnockup : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "OrianaDetonateKnockup",
            BuffTextureName = "OriannaCommandDetonate.dds",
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
    public class CharScriptOrianna : CharScript
    {
        // Patch 4.20 Clockwork Windup: 10/18/26/34/42/50 at levels 1/4/7/10/13/16
        private static readonly float[] PassiveBase = { 10f, 18f, 26f, 34f, 42f, 50f };

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            Spells.OriannaKit.AttachBallTo(owner, owner);
            AddBuff(owner, owner, new Buffs.OriannaBallTracker(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || Spells.OriannaKit.IsBuilding(target)) return;
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;

            var st = Spells.OriannaKit.For(owner);
            float now = GetTime();
            if (st.LastAttackTargetId == target.NetId && now - st.LastAttackTime <= 4f)
            {
                st.WindupStacks = Math.Min(2, st.WindupStacks + 1);
            }
            else
            {
                st.LastAttackTargetId = target.NetId;
                st.WindupStacks = 0;
            }
            st.LastAttackTime = now;

            int tier = Math.Clamp((GetLevel(owner) - 1) / 3, 0, 5);
            float baseBonus = PassiveBase[tier] + 0.15f * GetFlatMagicDamageMod(owner);
            float totalMagic = baseBonus * (1f + 0.20f * st.WindupStacks);

            ApplyDamage(owner, target, totalMagic, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                1, 0, 0, false, true, owner);
        }
    }
}
