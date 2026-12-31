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

        static OriannaKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                if (States.Remove(c.NetId, out var s))
                {
                    s.GroundBallFx?.SetToRemove();
                }
            };
        }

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
            if (st.Carrier != null)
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
            // Whatever moves the ball next ends the flight it is on.
            SpellBuffRemove(ori, nameof(Buffs.OriannaBallFlight), ori, 0);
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

        /// <summary>Takes the ball off its carrier or the ground and sends it on its way.</summary>
        public static void LaunchBall(ObjAIBase ori, Buffs.OriannaBallFlight flight)
        {
            Vector3 start = GetBallPos(ori);
            ClearBallVisuals(ori);
            var st = For(ori);
            st.Carrier = null;
            st.GroundPos = start;
            AddBuff(ori, ori, flight, 1, 1, 10f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }

        public static void Protect(ObjAIBase ori, ObjAIBase ally, float shield) =>
            AddBuff(ori, ally, new Buffs.OrianaRedactShield(shield), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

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
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: 1200, Range: 825, Radius: 175);

        public override Vector2? BotAim(AttackableUnit target)
        {
            if (target is not Champion) return null;
            var clustered = GetUnitsInArea(owner, target.Position3D, 320f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true)
                .Where(u => !u.Stats.IsDead && Vector2.Distance(owner.Position, u.Position) <= 825f)
                .ToList();
            if (clustered.Count < 2) return null;

            Vector2 sum = Vector2.Zero;
            foreach (var u in clustered)
            {
                sum += u.Position;
            }
            Vector2 centroid = sum / clustered.Count;
            return Vector2.Distance(owner.Position, centroid) <= 825f ? centroid : null;
        }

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

            float rawDamage = BaseDamage[rank - 1] + 0.50f * GetFlatMagicDamageMod(owner);

            OriannaKit.LaunchBall(owner, new Buffs.OriannaBallFlight(targetPos, rawDamage));

            // Fire visual ExtraSpell1 missile if available
            SpellCast(owner, default, targetPos, targetPos, 0, SpellSlotType.ExtraSlots, level, true, true, false, false, false, true, startPos);
        }
    }

    public class OrianaIzuna : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- W: Command: Dissonance ----------------
    public class OrianaDissonanceCommand : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override bool? BotWantsCast(AttackableUnit target)
        {
            Vector3 ballPos = OriannaKit.GetBallPos(owner);
            if (GetUnitsInArea(owner, ballPos, 245f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true).Any(u => !u.Stats.IsDead))
            {
                return true;
            }
            return target is not Champion && OriannaKit.BallReaches(owner, target, 245f);
        }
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
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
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
            if (Vector2.Distance(startPos.ToVector2(), ally.Position) <= 25f)
            {
                OriannaKit.AttachBallTo(owner, ally);
                OriannaKit.Protect(owner, ally, shieldAmt);
                return;
            }

            OriannaKit.LaunchBall(owner, new Buffs.OriannaBallFlight(ally, shieldAmt, pathDamage));
            // ExtraSpell3 is the ball's visual flight to the ally.
            SpellCast(owner, ally, ally.Position3D, ally.Position3D, 2, SpellSlotType.ExtraSlots, level, true, true, false, false, false, true, startPos);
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
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        // The pull lands half a second later, so check enemies around the Ball's real position with a margin.
        public override bool? BotWantsCast(AttackableUnit target)
        {
            var enemiesInBall = GetUnitsInArea(owner, OriannaKit.GetBallPos(owner), 360f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true)
                .Where(u => !u.Stats.IsDead)
                .ToList();
            if (enemiesInBall.Count >= 2) return true;
            if (enemiesInBall.Count == 1 && GetHealthPercent(enemiesInBall[0]) <= 0.55f) return true;
            return false;
        }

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

                    AddBuff(owner, unit, new Buffs.OrianaDetonateKnockup(), 1, 1, 0.75f,
                        BuffAddType.REPLACE_EXISTING, BuffType.KNOCKUP, 0, true, false, false);
                    // A spell shield or crowd control immunity refuses the knockup, and with it the pull.
                    if (unit is ObjAIBase ai && ai.HasBuff(nameof(Buffs.OrianaDetonateKnockup)))
                    {
                        ai.DashToLocation(dest, 1000f, 35f, false, false);
                    }
                }
            }
        }
    }
}

namespace Buffs
{
    // The ball in flight: moves it, hits what it passes and delivers it. Orianna owns the buff.
    public class OriannaBallFlight : BuffScript
    {
        private readonly ObjAIBase _ally; // E flies to a unit, Q to a point
        private readonly Vector3 _point;
        private readonly float _shield;
        private readonly float _damage;
        private readonly HashSet<uint> _hits = new();
        private float _lastMove;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "OriannaBallFlight",
        };

        public OriannaBallFlight() { }

        public OriannaBallFlight(Vector3 point, float damage)
        {
            _point = point;
            _damage = damage;
        }

        public OriannaBallFlight(ObjAIBase ally, float shield, float damage)
        {
            _ally = ally;
            _shield = shield;
            _damage = damage;
        }

        public override void OnActivate() => _lastMove = GetGameTime();

        public override void OnUpdateActions()
        {
            var ori = (ObjAIBase)owner;
            if (ori.Stats.IsDead || (_ally != null && _ally.Stats.IsDead))
            {
                Spells.OriannaKit.AttachBallTo(ori, ori);
                return;
            }

            float now = GetGameTime();
            float step = (_ally != null ? 1850f : 1200f) * (now - _lastMove);
            _lastMove = now;

            var st = Spells.OriannaKit.For(ori);
            Vector3 from = st.GroundPos;
            Vector3 goal = _ally != null ? GetUnitPosition(_ally) : _point;
            float left = Vector2.Distance(from.ToVector2(), goal.ToVector2());
            bool arrived = left <= step;
            Vector3 to = arrived ? goal : from + (goal - from) * (step / left);
            st.GroundPos = to;

            HitAlong(ori, from, to, _ally != null ? 115f : 135f);
            if (!arrived) return;

            if (_ally != null)
            {
                Spells.OriannaKit.AttachBallTo(ori, _ally);
                Spells.OriannaKit.Protect(ori, _ally, _shield);
            }
            else
            {
                HitAlong(ori, to, to, 145f);
                Spells.OriannaKit.PlaceBallAt(ori, to);
                Spells.OriannaKit.FxPos(ori, "Oriana_Izuna_nova.troy", to);
            }
        }

        private void HitAlong(ObjAIBase ori, Vector3 from, Vector3 to, float halfWidth)
        {
            Vector2 a = from.ToVector2();
            Vector2 b = to.ToVector2();
            var units = GetUnitsInArea(ori, (from + to) * 0.5f, Vector2.Distance(a, b) * 0.5f + halfWidth + 50f, Spells.OriannaKit.Enemies, default, true)
                .Where(u => !u.Stats.IsDead && !Spells.OriannaKit.IsBuilding(u) && !_hits.Contains(u.NetId)
                            && Spells.OriannaKit.DistancePointToSegment2D(u.Position, a, b) <= halfWidth)
                .OrderBy(u => Vector2.DistanceSquared(u.Position, a))
                .ToList();

            foreach (AttackableUnit u in units)
            {
                // Command: Attack loses 10% per unit passed, down to 40%.
                float mult = _ally != null ? 1f : Math.Max(0.40f, 1f - 0.10f * _hits.Count);
                _hits.Add(u.NetId);
                BreakSpellShields(u);
                ApplyDamage(ori, u, _damage * mult, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, ori);
                Spells.OriannaKit.Fx(ori, _ally != null ? "OrianaRedact_tar.troy" : "OrianaIzuna_tar.troy", u);
            }
        }
    }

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

        // Command: Shockwave's wind-up is its half second warning.
        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spell.SpellName != nameof(Spells.OrianaDetonateCommand) || owner is not ObjAIBase ori) return;
            var carrier = Spells.OriannaKit.For(ori).Carrier;
            if (carrier != null)
            {
                Spells.OriannaKit.Fx(ori, "OrianaVacuumIndicator.troy", carrier);
            }
            else
            {
                Spells.OriannaKit.FxPos(ori, "OrianaVacuumIndicator.troy", Spells.OriannaKit.GetBallPos(ori));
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
                if (st.Carrier.Stats.IsDead)
                {
                    // The ball drops where its carrier fell.
                    Spells.OriannaKit.PlaceBallAt(ori, GetUnitPosition(st.Carrier));
                }
                else if (Vector2.Distance(ori.Position, st.Carrier.Position) > Spells.OriannaKit.LeashRange)
                {
                    Spells.OriannaKit.AttachBallTo(ori, ori);
                }
            }
            else if (st.Carrier == null && !ori.HasBuff(nameof(OriannaBallFlight)))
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
                    out _fx, out _, "OrianaDissonance_ball_green.troy", "OrianaDissonance_ball_red.troy", ori.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, ori,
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
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [0, 3, 1]; // Q -> R -> W; E (Command: Protect) omitted from offense
        public override int[]? BotSkillOrder => [0, 1, 2];
        public override float BotManaReserve => 0.22f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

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
