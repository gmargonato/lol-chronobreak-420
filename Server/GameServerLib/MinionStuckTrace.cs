using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.Scripting.CSharp.Converted;
using log4net;

namespace Chronobreak.GameServer;

/// <summary>
/// MINION_STUCK_LOG=1: samples every lane minion twice a second and logs when one stops doing its job.
/// Read-only: it must not change anything, or a traced match would differ from an untraced one.
/// </summary>
internal static class MinionStuckTrace
{
    private enum Flag { BAD_TARGET, STUCK_NO_ORDER, STUCK_WALKING_NO_PROGRESS, TARGET_BUT_NOT_ATTACKING, BEHIND_WAVE }

    private const float Interval = 500f;
    private const float WaveJoinWindow = 10_000f;
    private static readonly int FlagCount = Enum.GetValues<Flag>().Length;
    private static readonly ILog _trace = LogManager.GetLogger("Chronobreak.GameServer.BotTrace");

    internal static bool Enabled { get; private set; }

    private sealed class Wave { public float FirstSeen; public readonly List<State> Members = []; }

    private sealed class State
    {
        public required LaneMinion Minion;
        public required Wave Wave;
        public float Progress;
        public AttackableUnit? Target;
        public float TargetSince;
        // Position, distance to target and whether a path was active, one and two samples ago.
        public (Vector2 Position, float TargetDistance, bool Walking) Last, Before;
        public int Samples;
        public readonly float[] Since = Enumerable.Repeat(-1f, FlagCount).ToArray();
        public readonly bool[] Open = new bool[FlagCount];
    }

    private static readonly Dictionary<LaneMinion, State> _states = [];
    private static readonly Dictionary<(TeamId, Lane), Wave> _waves = [];
    private static readonly int[] _events = new int[FlagCount];
    private static readonly float[] _seconds = new float[FlagCount];
    private static float _next;

    internal static void Begin()
    {
        Enabled = Environment.GetEnvironmentVariable("MINION_STUCK_LOG") == "1";
        _states.Clear();
        _waves.Clear();
        Array.Clear(_events);
        Array.Clear(_seconds);
        _next = 0;
    }

    internal static void Tick()
    {
        float now = Game.Time.GameTime;
        if (now < _next) return;
        _next = now + Interval;

        foreach (var minion in LaneMinion.Manager)
        {
            if (!_states.ContainsKey(minion)) Add(minion, now);
        }
        foreach (var state in _states.Values.Where(s => s.Minion.Stats.IsDead || s.Minion.IsToRemove()).ToList())
        {
            for (int f = 0; f < FlagCount; f++) Close(state, (Flag)f, now, "died");
            state.Wave.Members.Remove(state);
            _states.Remove(state.Minion);
        }
        foreach (var state in _states.Values) state.Progress = Progress(state.Minion);
        foreach (var state in _states.Values) Check(state, now);
    }

    private static void Add(LaneMinion minion, float now)
    {
        var key = (minion.Team, minion.BarrackSpawn.Lane);
        if (!_waves.TryGetValue(key, out var wave) || now - wave.FirstSeen > WaveJoinWindow)
        {
            _waves[key] = wave = new Wave { FirstSeen = now };
        }
        var state = new State { Minion = minion, Wave = wave };
        wave.Members.Add(state);
        _states[minion] = state;
    }

    /// <summary>Distance walked along the minion's route: the projection of its position onto the closest segment.</summary>
    private static float Progress(LaneMinion m)
    {
        var path = m.PathingWaypoints;
        float walked = 0, best = float.MaxValue, progress = 0;
        for (int i = 0; i + 1 < path.Count; i++)
        {
            Vector2 segment = path[i + 1] - path[i];
            float length = segment.Length();
            float t = length > 0 ? Math.Clamp(Vector2.Dot(m.Position - path[i], segment) / (length * length), 0, 1) : 0;
            float off = Vector2.DistanceSquared(m.Position, path[i] + segment * t);
            if (off < best) { best = off; progress = walked + length * t; }
            walked += length;
        }
        return progress;
    }

    private static void Check(State s, float now)
    {
        var m = s.Minion;
        var target = m.TargetUnit;
        float distance = target is null ? -1 : Vector2.Distance(m.Position, target.Position);
        bool walking = !m.IsPathEnded();
        if (target != s.Target) { s.Target = target; s.TargetSince = now; s.Last.TargetDistance = s.Before.TargetDistance = -1; }
        bool enemyTarget = target is { Stats.IsDead: false } && target.Team != m.Team;
        bool canMove = m.CanMove();

        Set(s, Flag.BAD_TARGET, target is not null && (target == m || target.Team == m.Team), 0, now, now);

        Set(s, Flag.STUCK_NO_ORDER, canMove && !walking && !m.IsAttacking && !EnemyInRange(m), 1500, now, now);

        float expected = m.Stats.MoveSpeed.Total; // one second of walking
        bool noProgress = s.Samples >= 2 && canMove && !m.IsAttacking && walking && s.Last.Walking && s.Before.Walking
            && Vector2.Distance(m.Position, s.Before.Position) < 0.3f * expected;
        Set(s, Flag.STUCK_WALKING_NO_PROGRESS, noProgress, 0, now, now - 2 * Interval);

        float quietSince = Math.Max(s.TargetSince, m.LastAttackLaunchTime);
        float period = 1000f / Math.Max(0.1f, m.Stats.GetTotalAttackSpeed());
        bool notClosing = s.Before.TargetDistance >= 0 && distance >= s.Before.TargetDistance - 10f;
        Set(s, Flag.TARGET_BUT_NOT_ATTACKING, enemyTarget && m.CanAttack() && now - quietSince > period + 1500f && notClosing,
            0, now, quietSince);

        bool behind = false;
        if (s.Wave.Members.Count >= 3)
        {
            var progress = s.Wave.Members.Select(o => o.Progress).OrderBy(p => p).ToList();
            float median = (progress[(progress.Count - 1) / 2] + progress[progress.Count / 2]) / 2;
            behind = median - s.Progress > 800 && !EnemyInRange(m);
        }
        Set(s, Flag.BEHIND_WAVE, behind, 3000, now, now);

        s.Before = s.Last;
        s.Last = (m.Position, distance, walking);
        s.Samples++;
    }

    private static bool EnemyInRange(LaneMinion m)
    {
        float range = m.GetTotalAttackRange();
        foreach (var unit in Game.ObjectManager.GetUnitsInRange(m.Position, range + 500, true))
        {
            if (unit.Team != m.Team && unit.Team != TeamId.TEAM_NEUTRAL && unit.IsTargetable && unit.IsVisibleByTeam(m.Team)
                && Vector2.Distance(m.Position, unit.Position) <= Math.Max(range + unit.CollisionRadius, m.GetTotalAttackRange(unit)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Opens the event once <paramref name="active"/> has held for <paramref name="needed"/> ms, closes it when it stops.</summary>
    private static void Set(State s, Flag flag, bool active, float needed, float now, float startedAt)
    {
        int f = (int)flag;
        if (!active)
        {
            Close(s, flag, now, "resolved");
            return;
        }
        if (s.Since[f] < 0) s.Since[f] = startedAt;
        if (!s.Open[f] && now - s.Since[f] >= needed)
        {
            s.Open[f] = true;
            _events[f]++;
            Log($"MINION {flag} START since {s.Since[f] / 1000f:0.0}s {Describe(s)}");
        }
    }

    private static void Close(State s, Flag flag, float now, string why)
    {
        int f = (int)flag;
        if (s.Open[f])
        {
            float duration = (now - s.Since[f]) / 1000f;
            _seconds[f] += duration;
            Log($"MINION {flag} END duration {duration:0.0}s ({why}) {Describe(s)}");
        }
        s.Open[f] = false;
        s.Since[f] = -1;
    }

    private static string Describe(State s)
    {
        var m = s.Minion;
        var t = m.TargetUnit;
        string target = t is null ? "-"
            : $"{t.Model}/{Side(t.Team)}/{t.NetId}@{Vector2.Distance(m.Position, t.Position):0}";
        var path = m.Waypoints;
        string taunt = (m.AIScript as CAIScript)?.TauntTarget is { } tt ? tt.NetId.ToString() : "-";
        return $"netid {m.NetId} {m.Model} team {Side(m.Team)} lane {m.BarrackSpawn.Lane} pos ({m.Position.X:0},{m.Position.Y:0}) "
            + $"state {m.GetAIState()} order {m.MoveOrder} target {target} range {m.GetTotalAttackRange():0} "
            + $"waypoint {m.CurrentWaypointKey}/{path.Count} toend {(path.Count > 0 ? Vector2.Distance(m.Position, path[^1]) : 0):0} "
            + $"canmove {(m.CanMove() ? 1 : 0)} canattack {(m.CanAttack() ? 1 : 0)} attacking {(m.IsAttacking ? 1 : 0)} "
            + $"aa {m.AutoAttackSpell?.State} taunt {taunt} progress {s.Progress:0}";
    }

    private static char Side(TeamId team) => team == TeamId.TEAM_ORDER ? 'B' : team == TeamId.TEAM_CHAOS ? 'R' : 'N';

    private static void Log(string message) => _trace.Info($"[{Game.Time.GameTime / 1000f,7:0.0}s] {message}");

    internal static void PrintSummary()
    {
        // Events still open count up to now.
        foreach (var state in _states.Values)
        {
            for (int f = 0; f < FlagCount; f++) Close(state, (Flag)f, Game.Time.GameTime, "match end");
        }
        for (int f = 0; f < FlagCount; f++)
        {
            Log($"SUMMARY MINION {(Flag)f} events {_events[f]} seconds {_seconds[f]:0.0}");
        }
    }
}
