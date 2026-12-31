using System;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// Lane perception for laners, rebuilt every decision tick into <see cref="_lane"/>: the lane as a line from our base to
/// the enemy base ("progress" = distance along it), both minion waves in this lane, where they meet, the standing turrets,
/// and the champions playing the lane. Only what the bot's team can see is used.
/// </summary>
public partial class GenericBot
{
    /// <summary>One decision tick's view of the bot's lane. Progress values are distances along <see cref="Path"/>.</summary>
    internal sealed class LaneView
    {
        public required List<Vector2> Path;
        public required float[] PathLength; // cumulative length at each path point
        public float TotalLength => PathLength[^1];

        /// <summary>Our lane minions in this lane (alive), and the visible enemy ones.</summary>
        public List<LaneMinion> AllyMinions = [];
        public List<LaneMinion> EnemyMinions = [];
        /// <summary>Progress of our most advanced minion (-1: no wave).</summary>
        public float AllyFront = -1;
        /// <summary>Progress of the visible enemy minion nearest our base (-1: none visible).</summary>
        public float EnemyFront = -1;
        /// <summary>Where the waves meet (or will): between the two fronts; with one wave, that wave's front.</summary>
        public float Clash = -1;
        public float AllyWaveHealth, EnemyWaveHealth;
        /// <summary>Our wave's strength minus theirs, in "minion equivalents" (positive: our wave will push).</summary>
        public float WaveBalance;

        /// <summary>Our furthest standing turret in this lane and the nearest standing enemy one (null if all down).</summary>
        public LaneTurret? AllyTurret;
        public LaneTurret? EnemyTurret;
        public float AllyTurretProgress = -1;
        public float EnemyTurretProgress = -1;

        /// <summary>Visible enemy and ally champions (not us) within <see cref="LaneEngageRange"/> of the bot or the clash point.</summary>
        public List<Champion> Enemies = [];
        public List<Champion> Allies = [];

        public float MyProgress;
        /// <summary>0 at our outer turret, 1 at theirs: how far up the lane the wave fight is.</summary>
        public float ClashRatio;
    }

    private const float LaneEngageRange = 1800f;
    private static readonly Dictionary<(TeamId, Lane), (List<Vector2> Path, float[] Lengths)> _lanePaths = [];
    private sealed class DecisionView
    {
        internal LaneView? Lane;
        internal List<BaseTurret> Turrets = [];
        internal List<LaneMinion> Allies = [];
    }

    private DecisionView _view = new();
    private LaneView? _lane { get => _view.Lane; set => _view.Lane = value; }
    internal static void ResetPaths() => _lanePaths.Clear();

    #region Lane geometry

    /// <summary>The lane's waypoints ordered from our base to the enemy base, with cumulative lengths (cached per team and lane).</summary>
    private (List<Vector2> Path, float[] Lengths)? LanePath(Lane lane)
    {
        if (_lanePaths.TryGetValue((Owner.Team, lane), out var cached))
        {
            return cached;
        }
        if (!Game.Map.NavigationPoints.TryGetValue(lane, out var nav) || nav.Count < 2)
        {
            return null;
        }
        Vector2 ownBase = Owner.GetSpawnPosition();
        var path = nav.Select(p => p.Position).ToList();
        if (Vector2.Distance(path[^1], ownBase) < Vector2.Distance(path[0], ownBase))
        {
            path.Reverse();
        }
        var lengths = new float[path.Count];
        for (int i = 1; i < path.Count; i++)
        {
            lengths[i] = lengths[i - 1] + Vector2.Distance(path[i - 1], path[i]);
        }
        _lanePaths[(Owner.Team, lane)] = (path, lengths);
        return (path, lengths);
    }

    /// <summary>Distance along the lane of the point of the lane nearest <paramref name="pos"/>.</summary>
    private static float ProgressOn(LaneView lane, Vector2 pos)
    {
        float best = float.MaxValue, progress = 0;
        for (int i = 0; i < lane.Path.Count - 1; i++)
        {
            Vector2 a = lane.Path[i], b = lane.Path[i + 1];
            Vector2 ab = b - a;
            float len2 = ab.LengthSquared();
            float t = len2 > 0 ? Math.Clamp(Vector2.Dot(pos - a, ab) / len2, 0, 1) : 0;
            Vector2 proj = a + ab * t;
            float d = Vector2.DistanceSquared(pos, proj);
            if (d < best)
            {
                best = d;
                progress = lane.PathLength[i] + t * MathF.Sqrt(len2);
            }
        }
        return progress;
    }

    /// <summary>The lane point at <paramref name="progress"/> (clamped to the lane).</summary>
    private static Vector2 PointAt(LaneView lane, float progress)
    {
        progress = Math.Clamp(progress, 0, lane.TotalLength);
        for (int i = 0; i < lane.Path.Count - 1; i++)
        {
            if (progress <= lane.PathLength[i + 1])
            {
                float seg = lane.PathLength[i + 1] - lane.PathLength[i];
                float t = seg > 0 ? (progress - lane.PathLength[i]) / seg : 0;
                return Vector2.Lerp(lane.Path[i], lane.Path[i + 1], t);
            }
        }
        return lane.Path[^1];
    }

    /// <summary>Unit direction of the lane toward the enemy base at <paramref name="progress"/>.</summary>
    private static Vector2 DirectionAt(LaneView lane, float progress)
    {
        Vector2 a = PointAt(lane, progress - 150), b = PointAt(lane, progress + 150);
        Vector2 d = b - a;
        return d.LengthSquared() > 1 ? Vector2.Normalize(d) : new Vector2(1, 0);
    }

    /// <summary>Distance from <paramref name="pos"/> to the lane line (how far into the side of the lane / a brush it is).</summary>
    private static float OffLane(LaneView lane, Vector2 pos) => Vector2.Distance(pos, PointAt(lane, ProgressOn(lane, pos)));

    #endregion

    #region Building the view

    /// <summary>The lane the bot plays right now: its own, or the one the team gave it (null: none, a jungler).</summary>
    internal Lane? WorkLane => _assignedLane ?? (Owner.BotRole == BotRole.Jungle ? null : Owner.BotLane);
    private Lane? _assignedLane;

    /// <summary>Builds <see cref="_lane"/> for this decision tick (null for junglers or if the lane is unknown).</summary>
    private void BuildLaneView()
    {
        _lane = null;
        if (WorkLane is not { } work || LanePath(work) is not { } lp)
        {
            return;
        }
        var lane = new LaneView { Path = lp.Path, PathLength = lp.Lengths };
        lane.MyProgress = ProgressOn(lane, Owner.Position);

        // Turrets (index 3 outer, 2 inner, 1 inhibitor).
        foreach (int index in new[] { 3, 2, 1 })
        {
            if (lane.AllyTurret is null && LaneTurret.GetTurret(Owner.Team, work, index) is { } t && !t.Stats.IsDead)
            {
                lane.AllyTurret = t;
            }
            if (lane.EnemyTurret is null && LaneTurret.GetTurret(EnemyTeam, work, index) is { } e && !e.Stats.IsDead)
            {
                lane.EnemyTurret = e;
            }
        }
        lane.AllyTurretProgress = lane.AllyTurret is null ? 0 : ProgressOn(lane, lane.AllyTurret.Position);
        lane.EnemyTurretProgress = lane.EnemyTurret is null ? lane.TotalLength : ProgressOn(lane, lane.EnemyTurret.Position);

        // Minions of this lane (both teams), scanned once around the middle of the lane.
        Vector2 mid = PointAt(lane, lane.TotalLength / 2);
        foreach (var m in Game.ObjectManager.GetUnitsInRange(mid, lane.TotalLength * 0.75f, true).OfType<LaneMinion>())
        {
            if (m.Stats.IsDead || m.BarrackSpawn?.Lane != work)
            {
                continue;
            }
            if (m.Team == Owner.Team)
            {
                lane.AllyMinions.Add(m);
            }
            else if (m.IsVisibleByTeam(Owner.Team))
            {
                lane.EnemyMinions.Add(m);
            }
        }

        float MinionWeight(LaneMinion m) => m.Stats.CurrentHealth / Math.Max(1, m.Stats.HealthPoints.Total)
            * (m.Kind is MinionSpawnType.MINION_TYPE_CANNON or MinionSpawnType.MINION_TYPE_SUPER ? 2.5f : 1f);

        if (lane.AllyMinions.Count > 0)
        {
            lane.AllyFront = lane.AllyMinions.Max(m => ProgressOn(lane, m.Position));
            lane.AllyWaveHealth = lane.AllyMinions.Sum(m => m.Stats.CurrentHealth);
        }
        if (lane.EnemyMinions.Count > 0)
        {
            lane.EnemyFront = lane.EnemyMinions.Min(m => ProgressOn(lane, m.Position));
            lane.EnemyWaveHealth = lane.EnemyMinions.Sum(m => m.Stats.CurrentHealth);
        }
        // Only the minions near the fight count for the balance (a wave still walking from base does not push yet).
        float clashGuess = (lane.AllyFront, lane.EnemyFront) switch
        {
            ( >= 0, >= 0) => (lane.AllyFront + lane.EnemyFront) / 2,
            ( >= 0, _) => lane.AllyFront,
            (_, >= 0) => lane.EnemyFront,
            _ => -1
        };
        lane.Clash = clashGuess;
        if (clashGuess >= 0)
        {
            float ours = lane.AllyMinions.Where(m => Math.Abs(ProgressOn(lane, m.Position) - clashGuess) < 1200).Sum(MinionWeight);
            float theirs = lane.EnemyMinions.Where(m => Math.Abs(ProgressOn(lane, m.Position) - clashGuess) < 1200).Sum(MinionWeight);
            lane.WaveBalance = ours - theirs;
        }

        float span = Math.Max(1, lane.EnemyTurretProgress - lane.AllyTurretProgress);
        lane.ClashRatio = lane.Clash < 0 ? 0.5f : Math.Clamp((lane.Clash - lane.AllyTurretProgress) / span, 0, 1);

        // Champions playing the lane: near us or near the wave fight.
        Vector2 clashPoint = lane.Clash >= 0 ? PointAt(lane, lane.Clash) : Owner.Position;
        foreach (var c in Game.ObjectManager.GetAllChampions())
        {
            if (c == Owner || c.Stats.IsDead)
            {
                continue;
            }
            bool near = Vector2.Distance(c.Position, Owner.Position) <= LaneEngageRange
                || Vector2.Distance(c.Position, clashPoint) <= LaneEngageRange;
            if (!near)
            {
                continue;
            }
            if (c.Team == Owner.Team)
            {
                lane.Allies.Add(c);
            }
            else if (c.IsVisibleByTeam(Owner.Team) && c.IsTargetable)
            {
                lane.Enemies.Add(c);
            }
        }
        _lane = lane;
    }

    #endregion

    #region Shared lane helpers

    /// <summary>True if <paramref name="pos"/> is inside the attack range of a standing enemy turret (plus <paramref name="margin"/>).</summary>
    private bool InEnemyTurretRange(Vector2 pos, float margin = 0f) =>
        Game.ObjectManager.GetUnitsInRange(pos, 1200 + Math.Max(0, margin), true).OfType<BaseTurret>()
            .Any(t => t.Team != Owner.Team && !t.Stats.IsDead
                && Vector2.Distance(t.Position, pos) <= t.GetTotalAttackRange() + Owner.CollisionRadius + margin);

    /// <summary>True if <paramref name="pos"/> is inside the attack range of a standing allied turret.</summary>
    private bool HoldingTurret => _order is { Job: TeamJob.Hold };

    private bool InAllyTurretRange(Vector2 pos, float margin = 0f) =>
        Game.ObjectManager.GetUnitsInRange(pos, 1200, true).OfType<BaseTurret>()
            .Any(t => t.Team == Owner.Team && !t.Stats.IsDead && Vector2.Distance(t.Position, pos) <= t.GetTotalAttackRange() + margin);

    /// <summary>Game time in seconds.</summary>
    private static float GameSeconds => Game.Time.GameTime / 1000f;

    /// <summary>True during the laning phase: both outer turrets of the bot's own lane still stand (state-based, no clock).</summary>
    private bool InLaningPhase =>
        LaneTurret.GetTurret(Owner.Team, Owner.BotLane, 3) is { Stats.IsDead: false }
        && LaneTurret.GetTurret(EnemyTeam, Owner.BotLane, 3) is { Stats.IsDead: false }
        && !MapPhase.Map;

    /// <summary>True once any outer turret on either team has fallen (global post-lane macro signal).</summary>
    private static bool AnyOuterTurretDown
    {
        get
        {
            foreach (var team in new[] { TeamId.TEAM_ORDER, TeamId.TEAM_CHAOS })
            {
                foreach (var lane in new[] { Lane.LANE_L, Lane.LANE_C, Lane.LANE_R })
                {
                    if (LaneTurret.GetTurret(team, lane, 3) is { Stats.IsDead: true })
                        return true;
                }
            }
            return false;
        }
    }

    #endregion
}
