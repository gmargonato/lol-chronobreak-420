using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.Logging;
using log4net;
using Newtonsoft.Json.Linq;

namespace Chronobreak.GameServer.Scripting.CSharp;

public partial class GenericBot
{
    internal sealed partial class Navigation(GenericBot bot)
    {
        // MoveVia state: the waypoints planned for the current destination (river crossing, turret detours), and
        // progress tracking so a bot that stops moving (unreachable waypoint, blocked by a unit) recovers.
        private Vector2 _viaDest = new(float.NaN, float.NaN);
        private readonly List<(Vector2 Pos, bool River)> _viaPoints = [];
        private Vector2 _progressPos;
        private float _progressTime;
        private float _lastMoveVia = -10f;

        /// <summary>
        /// Moves toward a point the way a jungler walks: crossing the river away from mid lane, and around enemy
        /// turrets instead of through their range.
        /// </summary>
        internal void MoveVia(Vector2 destination)
        {
            float now = Game.Time.GameTime / 1000f;
            var grid = Game.Map.NavigationGrid;
            if (now - _lastMoveVia > 1f)
            {
                _progressPos = bot.Owner.Position;
                _progressTime = now;
            }
            _lastMoveVia = now;

            if (float.IsNaN(_viaDest.X) || Vector2.Distance(destination, _viaDest) > 300)
            {
                _viaDest = destination;
                PlanRoute(destination);
            }

            Vector2 mid = grid.MiddleOfMap;
            while (_viaPoints.Count > 0)
            {
                var (via, river) = _viaPoints[0];
                bool reached = Vector2.Distance(bot.Owner.Position, via) < 350;
                bool alreadyAcross = river && Math.Sign(bot.Owner.Position.X + bot.Owner.Position.Y - (mid.X + mid.Y)) == Math.Sign(destination.X + destination.Y - (mid.X + mid.Y));
                if (!reached && !alreadyAcross)
                {
                    break;
                }
                _viaPoints.RemoveAt(0);
            }

            // Progress check: no real movement for 2.5 s while walking means the order isn't working.
            if (Vector2.Distance(bot.Owner.Position, _progressPos) > 60)
            {
                _progressPos = bot.Owner.Position;
                _progressTime = now;
            }
            else if (now - _progressTime > 2.5f)
            {
                _progressTime = now;
                if (_viaPoints.Count > 0)
                {
                    bot.TraceEvent($"waypoint ({_viaPoints[0].Pos.X:0},{_viaPoints[0].Pos.Y:0}) not working, skipping it");
                    _viaPoints.RemoveAt(0);
                }
                else
                {
                    // Step aside to a nearby walkable spot (blocked by a unit or a bad cell), then carry on.
                    var rng = bot._jungleRng;
                    for (int i = 0; i < 8; i++)
                    {
                        float angle = (float)(rng.NextDouble() * Math.PI * 2);
                        Vector2 side = bot.Owner.Position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 250f;
                        if (grid.IsWalkable(side, 35))
                        {
                            bot.TraceEvent($"no progress toward ({destination.X:0},{destination.Y:0}), stepping aside");
                            bot.IssueMoveToPositionOrder(side);
                            return;
                        }
                    }
                }
            }

            bot.IssueMoveToPositionOrder(_viaPoints.Count > 0 ? _viaPoints[0].Pos : destination);
        }

        /// <summary>Plans the waypoints to a destination: a river crossing if needed, then a detour around every enemy
        /// turret whose range a leg would cross.</summary>
        private void PlanRoute(Vector2 destination)
        {
            _viaPoints.Clear();
            var turrets = Game.ObjectManager.GetObjects().Values.OfType<BaseTurret>()
                .Where(t => t.Team != bot.Owner.Team && !t.Stats.IsDead).ToList();
            if (RiverWaypoint(destination, turrets) is { } river)
            {
                _viaPoints.Add((river, true));
            }
            // Detours, leg by leg (at most a few, so a bad map can't loop).
            var legs = new List<(Vector2 Pos, bool River)>();
            Vector2 from = bot.Owner.Position;
            foreach (var point in _viaPoints.Append((destination, false)))
            {
                for (int guard = 0; guard < 3; guard++)
                {
                    var detour = TurretDetour(from, point.Item1, destination, turrets);
                    if (detour is null)
                    {
                        break;
                    }
                    legs.Add((detour.Value, false));
                    from = detour.Value;
                }
                if (point.Item1 != destination)
                {
                    legs.Add(point);
                }
                from = point.Item1;
            }
            _viaPoints.Clear();
            _viaPoints.AddRange(legs);
            if (_viaPoints.Count > 0)
            {
                bot.TraceEvent($"route to ({destination.X:0},{destination.Y:0}) via " + string.Join(", ", _viaPoints.Select(p => $"({p.Pos.X:0},{p.Pos.Y:0}){(p.River ? " river" : " detour")}")));
            }
        }

        /// <summary>Danger radius of an enemy turret for walking past it.</summary>
        private static float TurretDanger(BaseTurret t) => t.GetTotalAttackRange() + 250f;

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len2 = ab.LengthSquared();
            float t = len2 < 1f ? 0f : Math.Clamp(Vector2.Dot(p - a, ab) / len2, 0f, 1f);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>The first enemy turret whose range the straight leg a->b crosses (ignoring a turret we are already
        /// inside, or one at the final destination: going there is the point).</summary>
        private static BaseTurret? TurretOnLeg(Vector2 a, Vector2 b, Vector2 finalDest, List<BaseTurret> turrets) =>
            turrets
                .Where(t => Vector2.Distance(t.Position, a) > TurretDanger(t) && Vector2.Distance(t.Position, finalDest) > TurretDanger(t) + 200)
                .Where(t => SegmentDistance(t.Position, a, b) < TurretDanger(t))
                .OrderBy(t => Vector2.Distance(t.Position, a))
                .FirstOrDefault();

        /// <summary>A walkable point beside the turret on leg a->b, outside its range, on whichever side is shorter.</summary>
        private static Vector2? TurretDetour(Vector2 a, Vector2 b, Vector2 finalDest, List<BaseTurret> turrets)
        {
            var turret = TurretOnLeg(a, b, finalDest, turrets);
            if (turret is null)
            {
                return null;
            }
            var grid = Game.Map.NavigationGrid;
            Vector2 dir = b - a;
            dir = dir.LengthSquared() < 1f ? new Vector2(1, 0) : Vector2.Normalize(dir);
            Vector2 perp = new(-dir.Y, dir.X);
            Vector2? best = null;
            float bestLen = float.MaxValue;
            foreach (float k in new[] { TurretDanger(turret) + 300f, TurretDanger(turret) + 700f })
            {
                foreach (int sign in new[] { 1, -1 })
                {
                    Vector2 c = turret.Position + perp * sign * k;
                    if (!grid.IsWalkable(c, 35))
                    {
                        continue;
                    }
                    float len = Vector2.Distance(a, c) + Vector2.Distance(c, b);
                    if (len < bestLen)
                    {
                        bestLen = len;
                        best = c;
                    }
                }
                if (best is not null)
                {
                    break;
                }
            }
            return best;
        }

        /// <summary>
        /// A reachable point on the river (the anti-diagonal through the middle of the map), at least 1800 units from
        /// the middle so the crossing avoids mid lane; null when no crossing is needed. Both river halves are tried;
        /// the shorter walk wins, with a heavy cost for legs that cross an enemy turret's range.
        /// </summary>
        private Vector2? RiverWaypoint(Vector2 destination, List<BaseTurret> turrets)
        {
            var grid = Game.Map.NavigationGrid;
            Vector2 mid = grid.MiddleOfMap;
            float mySide = bot.Owner.Position.X + bot.Owner.Position.Y - (mid.X + mid.Y);
            float destSide = destination.X + destination.Y - (mid.X + mid.Y);
            if (Math.Sign(mySide) == Math.Sign(destSide) || Math.Abs(mySide) < 900 || Math.Abs(destSide) < 900)
            {
                return null;
            }
            Vector2 riverDir = Vector2.Normalize(new Vector2(1, -1));
            // The detour only exists to stay clear of mid lane. Where the straight walk already crosses the river well away
            // from it (e.g. between the two halves of bot lane), going round by mid would be the mistake.
            float cross = Math.Abs(mySide) / (Math.Abs(mySide) + Math.Abs(destSide));
            if (Vector2.Distance(Vector2.Lerp(bot.Owner.Position, destination, cross), mid) >= 1800f)
            {
                return null;
            }
            float t = Vector2.Dot(destination - mid, riverDir);
            float tMe = Vector2.Dot(bot.Owner.Position - mid, riverDir);
            var candidates = new List<(Vector2 Pos, float Cost)>();
            foreach (int side in new[] { 1, -1 })
            {
                foreach (float dist in new[] { Math.Clamp(Math.Abs((t + tMe) / 2f), 1800f, 3500f), 2400f, 3000f })
                {
                    Vector2 river = mid + riverDir * side * dist;
                    if (!grid.IsWalkable(river, 35))
                    {
                        continue;
                    }
                    float cost = Vector2.Distance(bot.Owner.Position, river) + Vector2.Distance(river, destination);
                    if (TurretOnLeg(bot.Owner.Position, river, destination, turrets) is not null) cost += 3000f;
                    if (TurretOnLeg(river, destination, destination, turrets) is not null) cost += 3000f;
                    candidates.Add((river, cost));
                }
            }
            foreach (var (river, _) in candidates.OrderBy(c => c.Cost))
            {
                var path = grid.GetPath(bot.Owner.Position, river);
                if (path is { Count: > 0 } && Vector2.Distance(path[^1], river) < 200)
                {
                    return river;
                }
            }
            return null;
        }
    }
}
