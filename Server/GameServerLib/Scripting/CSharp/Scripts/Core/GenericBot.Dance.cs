using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerCore.Enums;

namespace Chronobreak.GameServer.Scripting.CSharp;

public partial class GenericBot
{
    /// <summary>
    /// Continuous, purposeful lane movement ("dancing"): replaces static idle holds around a tactical anchor with
    /// human-like short strides (lateral weaving, forward-back spacing/tethering, and last-hit range orbiting).
    /// Includes a small, controlled chance of deliberate spacing missteps so opponents have real windows to punish.
    /// </summary>
    internal sealed class LaneDance(GenericBot bot, Random rng)
    {
        private Vector2 _waypoint;
        private bool _hasWaypoint;
        private float _retargetAt;
        private int _lateralSign = rng.Next(2) * 2 - 1;
        private int _tetherSign = rng.Next(2) * 2 - 1;
        private bool _isMisstep;
        private float _lastMisstepAt = -30f;

        /// <summary>True while the bot is currently executing a deliberate spacing misstep.</summary>
        internal bool IsMisstepping => _hasWaypoint && _isMisstep;
        internal int Strides { get; private set; }
        internal int Missteps { get; private set; }

        internal void OnDeath()
        {
            _hasWaypoint = false;
            _isMisstep = false;
            _retargetAt = 0f;
        }

        /// <summary>
        /// Returns a continuously refreshed walkable waypoint around <paramref name="anchor"/> for a laner.
        /// When <paramref name="upcomingMinion"/> is set, orbits on the safe side at attack range so the bot stays
        /// moving without losing last-hit readiness.
        /// </summary>
        internal Vector2 NextLaneSpot(LaneView lane, Vector2 anchor, float now, bool allowMisstep = true,
            LaneMinion? upcomingMinion = null)
        {
            Vector2 pos = bot.Owner.Position;
            float maxDrift = upcomingMinion is not null ? 240f : 360f;

            if (_hasWaypoint && now < _retargetAt
                && Vector2.Distance(pos, _waypoint) > 70f
                && Vector2.Distance(_waypoint, anchor) <= maxDrift
                && StillValidLaneSpot(lane, _waypoint, upcomingMinion, _isMisstep))
            {
                return _waypoint;
            }

            Vector2? picked = upcomingMinion is not null
                ? PickOrbitSpot(lane, upcomingMinion, anchor)
                : PickWeaveSpot(lane, anchor, now, allowMisstep, out _isMisstep);

            if (picked is not { } spot)
            {
                _hasWaypoint = false;
                _isMisstep = false;
                return anchor;
            }

            if (upcomingMinion is not null)
            {
                _isMisstep = false;
            }

            CommitWaypoint(spot, now, upcomingMinion is not null ? 0.42f : 0.50f,
                upcomingMinion is not null ? 0.30f : 0.45f);
            return spot;
        }

        /// <summary>
        /// Continuous weaving for a support around <paramref name="anchor"/> while keeping safe distance to the ADC.
        /// </summary>
        internal Vector2 NextSupportSpot(LaneView lane, Champion adc, Vector2 anchor, Vector2 forward,
            bool cautious, float now)
        {
            Vector2 pos = bot.Owner.Position;
            if (_hasWaypoint && now < _retargetAt
                && Vector2.Distance(pos, _waypoint) > 70f
                && Vector2.Distance(_waypoint, anchor) <= 320f
                && IsSafeSupportSpot(lane, adc, _waypoint, _isMisstep))
            {
                return _waypoint;
            }

            Vector2 left = new(-forward.Y, forward.X);
            if (rng.NextSingle() < 0.78f) _lateralSign = -_lateralSign;
            if (rng.NextSingle() < 0.70f) _tetherSign = -_tetherSign;

            bool misstep = !cautious && lane.Enemies.Count > 0 && now - _lastMisstepAt > 9f
                && rng.NextSingle() < MisstepChance();

            float baseLat = 125f + rng.NextSingle() * 95f;
            float baseFwd = misstep
                ? 110f + rng.NextSingle() * 75f
                : cautious
                    ? -45f + _tetherSign * (25f + rng.NextSingle() * 45f)
                    : _tetherSign * (45f + rng.NextSingle() * 65f);

            var offsets = new (float Fwd, float Lat)[]
            {
                (baseFwd, _lateralSign * baseLat),
                (baseFwd * 0.5f, _lateralSign * (baseLat + 45f)),
                (-baseFwd * 0.4f, -_lateralSign * baseLat),
                (0f, -_lateralSign * (baseLat + 35f)),
                (-85f, _lateralSign * 135f),
                (-85f, -_lateralSign * 135f),
                (-140f, _lateralSign * 90f),
                (-140f, -_lateralSign * 90f)
            };

            foreach (var (fwd, lat) in offsets)
            {
                Vector2 cand = anchor + forward * fwd + left * lat;
                if (Vector2.Distance(pos, cand) < 115f) continue;
                if (!HasClearLine(pos, cand)) continue;
                if (!IsSafeSupportSpot(lane, adc, cand, misstep)) continue;

                _isMisstep = misstep;
                if (misstep)
                {
                    _lastMisstepAt = now;
                    Missteps++;
                }
                CommitWaypoint(cand, now, 0.50f, 0.45f);
                return cand;
            }

            _hasWaypoint = false;
            _isMisstep = false;
            return anchor;
        }

        /// <summary>Gentle pacing around a waiting point (e.g. before the first minion wave meets).</summary>
        internal Vector2 NextWaitSpot(LaneView lane, Vector2 anchor, float now)
        {
            Vector2 pos = bot.Owner.Position;
            if (_hasWaypoint && now < _retargetAt
                && Vector2.Distance(pos, _waypoint) > 65f
                && Vector2.Distance(_waypoint, anchor) <= 280f
                && IsWalkableWithMargin(_waypoint) && !bot.InEnemyTurretRange(_waypoint, 100))
            {
                return _waypoint;
            }

            Vector2 forward = DirectionAt(lane, ProgressOn(lane, anchor));
            Vector2 left = new(-forward.Y, forward.X);
            if (rng.NextSingle() < 0.80f) _lateralSign = -_lateralSign;
            if (rng.NextSingle() < 0.65f) _tetherSign = -_tetherSign;

            float lat = 130f + rng.NextSingle() * 90f;
            float fwd = _tetherSign * (45f + rng.NextSingle() * 65f);

            foreach (var (f, l) in new[] { (fwd, _lateralSign * lat), (-fwd, -_lateralSign * lat), (0f, _lateralSign * 150f), (0f, -_lateralSign * 150f) })
            {
                Vector2 cand = anchor + forward * f + left * l;
                if (Vector2.Distance(pos, cand) < 110f) continue;
                if (!IsWalkableWithMargin(cand) || !HasClearLine(pos, cand)) continue;
                if (bot.InEnemyTurretRange(cand, 100) || OffLane(lane, cand) > 500f) continue;

                _isMisstep = false;
                CommitWaypoint(cand, now, 0.55f, 0.45f);
                return cand;
            }

            _hasWaypoint = false;
            _isMisstep = false;
            return anchor;
        }

        private Vector2? PickOrbitSpot(LaneView lane, LaneMinion minion, Vector2 anchor)
        {
            Vector2 pos = bot.Owner.Position;
            Vector2 back = anchor - minion.Position;
            if (back.LengthSquared() < 1f) back = pos - minion.Position;
            if (back.LengthSquared() < 1f) return null;
            back = Vector2.Normalize(back);

            if (rng.NextSingle() < 0.80f) _lateralSign = -_lateralSign;
            float radius = Math.Max(65f, bot._navigation.MyAttackReach(minion) - 35f);
            float baseAngle = MathF.Atan2(back.Y, back.X);
            float sweep = (35f + rng.NextSingle() * 32f) * MathF.PI / 180f;

            foreach (float delta in new[] { _lateralSign * sweep, -_lateralSign * sweep, _lateralSign * sweep * 0.55f, -_lateralSign * sweep * 0.55f })
            {
                float a = baseAngle + delta;
                Vector2 cand = minion.Position + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius;
                if (Vector2.Distance(pos, cand) < 105f) continue;
                if (!HasClearLine(pos, cand)) continue;
                if (!StillValidLaneSpot(lane, cand, minion, misstep: false)) continue;
                return cand;
            }
            return null;
        }

        private Vector2? PickWeaveSpot(LaneView lane, Vector2 anchor, float now, bool allowMisstep, out bool misstep)
        {
            Vector2 pos = bot.Owner.Position;
            Vector2 forward = DirectionAt(lane, ProgressOn(lane, anchor));
            Vector2 left = new(-forward.Y, forward.X);

            if (rng.NextSingle() < 0.78f) _lateralSign = -_lateralSign;
            if (rng.NextSingle() < 0.70f) _tetherSign = -_tetherSign;

            var stance = bot._trading.Stance;
            bool passive = stance == LaneStance.Passive || bot._trading.Danger > 0.45f;
            bool enemyPresent = lane.Enemies.Count > 0;

            misstep = allowMisstep && !passive && enemyPresent && now - _lastMisstepAt > 8f
                && rng.NextSingle() < MisstepChance();

            float caution = bot._personality.Caution;
            float aggression = bot._personality.Aggression;
            float latMag = (bot.Owner.IsMelee ? 150f : 130f) + rng.NextSingle() * 105f + (caution - 0.5f) * 35f;

            float fwdMag;
            if (misstep)
            {
                // Deliberate spacing gap: step slightly forward into enemy poke/engage range.
                fwdMag = 115f + rng.NextSingle() * 70f;
            }
            else if (passive)
            {
                fwdMag = -55f + _tetherSign * (25f + rng.NextSingle() * 40f);
            }
            else if (enemyPresent)
            {
                // Active tethering: step forward and back around the spacing line.
                float tetherScale = 55f + aggression * 45f + rng.NextSingle() * 45f;
                fwdMag = _tetherSign * tetherScale;
            }
            else
            {
                fwdMag = _tetherSign * (35f + rng.NextSingle() * 55f);
            }

            var offsets = new (float Fwd, float Lat)[]
            {
                (fwdMag, _lateralSign * latMag),
                (fwdMag * 0.5f, _lateralSign * (latMag + 45f)),
                (-fwdMag * 0.4f, -_lateralSign * latMag),
                (0f, -_lateralSign * (latMag + 35f)),
                (-70f, _lateralSign * 145f),
                (-70f, -_lateralSign * 145f)
            };

            foreach (var (fwd, lat) in offsets)
            {
                Vector2 cand = anchor + forward * fwd + left * lat;
                if (Vector2.Distance(pos, cand) < 120f) continue;
                if (!HasClearLine(pos, cand)) continue;
                if (!StillValidLaneSpot(lane, cand, upcomingMinion: null, misstep)) continue;

                if (misstep)
                {
                    _lastMisstepAt = now;
                    Missteps++;
                }
                return cand;
            }

            misstep = false;
            return null;
        }

        private float MisstepChance()
        {
            // ~5% for cautious expert bots up to ~14% for greedy/novice bots (per stride, gated by cooldown).
            return Math.Clamp(0.04f + (1f - bot._personality.Caution) * 0.055f + (1f - bot._skill.Accuracy) * 0.05f, 0.04f, 0.15f);
        }

        private bool StillValidLaneSpot(LaneView lane, Vector2 p, LaneMinion? upcomingMinion, bool misstep)
        {
            if (!IsWalkableWithMargin(p)) return false;
            if (bot.InEnemyTurretRange(p, 100)) return false;
            if (OffLane(lane, p) > 500f) return false;

            // Allow stepping up past AllyFront when zoning aggressively (no minion-aggro lock on zonePos) or misstepping.
            bool aggressive = bot._trading.Stance == LaneStance.Aggressive;
            if (!aggressive && lane.AllyFront >= 0 && lane.EnemyFront >= 0)
            {
                float maxProg = lane.AllyFront - (misstep ? 25f : 75f);
                if (ProgressOn(lane, p) > maxProg) return false;
            }

            if (upcomingMinion is not null)
            {
                if (upcomingMinion.Stats.IsDead) return false;
                if (Vector2.Distance(p, upcomingMinion.Position) > bot._navigation.MyAttackReach(upcomingMinion) + 40f)
                    return false;
            }

            // Enemy champion spacing: relaxed slightly during a deliberate misstep to create a real punish window.
            float enemyBuffer = misstep ? -110f : 70f;
            if (!aggressive)
            {
                foreach (var e in lane.Enemies)
                {
                    if (e.Stats.IsDead) continue;
                    float curDist = Vector2.Distance(e.Position, bot.Owner.Position);
                    float safeFloor = Math.Max(180f, Math.Min(curDist, e.GetTotalAttackRange() + enemyBuffer));
                    if (Vector2.Distance(e.Position, p) + 25f < safeFloor)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private bool IsSafeSupportSpot(LaneView lane, Champion adc, Vector2 p, bool misstep)
        {
            if (!IsWalkableWithMargin(p)) return false;
            if (bot.InEnemyTurretRange(p, 70)) return false;
            if (OffLane(lane, p) > 600f) return false;
            float adcDist = Vector2.Distance(p, adc.Position);
            if (adcDist < 220f || adcDist > 660f) return false;

            float adcProg = ProgressOn(lane, adc.Position);
            float limit = lane.AllyFront < 0 ? adcProg : Math.Max(lane.AllyFront - (misstep ? 20f : 50f), adcProg);
            if (ProgressOn(lane, p) > limit) return false;

            float minEnemyGap = misstep ? 220f : 325f;
            if (lane.Enemies.Any(e => !e.Stats.IsDead && Vector2.Distance(e.Position, p) < minEnemyGap))
                return false;

            return true;
        }

        private bool IsWalkableWithMargin(Vector2 p) =>
            Game.Map.NavigationGrid.IsWalkable(p, bot.Owner.PathfindingRadius + 25f);

        private bool HasClearLine(Vector2 from, Vector2 to)
        {
            var grid = Game.Map.NavigationGrid;
            float r = bot.Owner.PathfindingRadius + 15f;
            return grid.IsWalkable(Vector2.Lerp(from, to, 0.5f), r);
        }

        private void CommitWaypoint(Vector2 spot, float now, float minSeconds, float extraSeconds)
        {
            _waypoint = spot;
            _hasWaypoint = true;
            _retargetAt = now + minSeconds + rng.NextSingle() * extraSeconds;
            Strides++;
        }
    }
}
