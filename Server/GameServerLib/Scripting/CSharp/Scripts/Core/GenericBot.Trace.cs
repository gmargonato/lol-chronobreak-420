using System;
using System.Linq;
using GameServerCore.Enums;
using System.Numerics;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using log4net;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// Activity trace for bot junglers, written to the main server log under the "Chronobreak.GameServer.BotTrace"
/// logger (INFO in App.config). Every few seconds: position, what the bot is doing, its camp and target, health,
/// gold and items; plus one line per notable event (route chosen, camp cleared, Smite, invade, mode change).
/// Used to check from the log alone where a jungler went and where it got stuck.
/// </summary>
public partial class GenericBot
{
    private static readonly ILog _trace = LogManager.GetLogger("Chronobreak.GameServer.BotTrace");
    private const float TraceInterval = 1.5f;
    private const float LaneTraceInterval = 3f;

    private bool _profileLogged;
    private float _nextTrace;
    private string _activity = "";
    private Vector2 _lastTracePos;
    private float _stuckSince = -1f;

    /// <summary>Champion, team letter and role (NunuB_Top), so bots playing the same champion stay apart in the log.</summary>
    private string TraceName => $"{Owner.Model}{(Owner.Team == TeamId.TEAM_ORDER ? "B" : "R")}_{Owner.BotRole}";

    private bool Tracing => _trace.IsInfoEnabled;

    private TeamId EnemyTeam => Owner.Team == TeamId.TEAM_ORDER ? TeamId.TEAM_CHAOS : TeamId.TEAM_ORDER;

    /// <summary>Rough map area for the trace (Summoner's Rift, 0..~14800 on both axes): base, lane, river or jungle quadrant.</summary>
    private static string AreaName(Vector2 p)
    {
        if (p.X < 2400 && p.Y < 2400) return "blue base";
        if (p.X > 12400 && p.Y > 12400) return "red base";
        if (p.X < 1900 || p.Y > 12900) return "top lane";
        if (p.Y < 1900 || p.X > 12900) return "bot lane";
        float d = p.Y - p.X; // distance from the mid diagonal
        float s = p.X + p.Y; // position along the mid diagonal
        if (MathF.Abs(d) < 700) return "mid lane";
        if (MathF.Abs(s - 14800) < 1300) return d > 0 ? "top river" : "bot river";
        string side = s < 14800 ? "blue" : "red";
        return d > 0 ? $"{side} top jungle" : $"{side} bot jungle";
    }

    /// <summary>Records what the bot is doing this tick (shown in the next periodic trace line).</summary>
    private void Doing(string activity) => _activity = activity;

    /// <summary>Logs a one-off event for this bot.</summary>
    private void TraceEvent(string message)
    {
        if (Tracing)
        {
            _trace.Info($"[{Game.Time.GameTime / 1000f,7:0.0}s] {TraceName} EVENT {message}");
        }
    }

    /// <summary>Optional test-harness listener for live spell cast telemetry (null in production).</summary>
    internal static event Action<Champion, int, string, string, string>? OnTraceCast;

    /// <summary>Trace-only record of why a bot cast a spell (offense, recast, defence, ally, macro).</summary>
    private void TraceCast(int slot, string? spellName, string reason, string target = "")
    {
        LastCastReason = reason;
        LastCastSlot = slot;
        LastCastSpell = spellName ?? "";
        OnTraceCast?.Invoke(Owner, slot, LastCastSpell, reason, target);
        if (Tracing)
        {
            string suffix = string.IsNullOrEmpty(target) ? "" : $" target {target}";
            _trace.Info($"[{Game.Time.GameTime / 1000f,7:0.0}s] {TraceName} CAST reason={reason} slot={slot} spell={spellName ?? "-"}{suffix}");
        }
    }

    internal string LastCastReason { get; private set; } = "";
    internal int LastCastSlot { get; private set; } = -1;
    internal string LastCastSpell { get; private set; } = "";
    internal int ModeFlips { get; private set; }
    internal int DecisionTicks { get; private set; }
    internal double TotalDecisionMs { get; private set; }

    private Mode _lastCountedMode = Mode.Idle;

    internal void RecordDecisionCost(double elapsedMs)
    {
        DecisionTicks++;
        TotalDecisionMs += elapsedMs;
        BotDecisions.DecisionTicks++;
        BotDecisions.DecisionMs += elapsedMs;
        if (_mode != _lastCountedMode)
        {
            ModeFlips++;
            _lastCountedMode = _mode;
        }
    }

    /// <summary>Called once per decision tick (after the decision), logs mode changes and a periodic status line.</summary>
    private void TraceTick(float now)
    {
        if (!Tracing)
        {
            return;
        }
        if (!_profileLogged)
        {
            TraceEvent($"id {Owner.NetId} role {Owner.BotRole} profile {_profile} skill {_skill} kit {Kit.Style}");
            _profileLogged = true;
        }
        // Purchases, casts and decisions are logged when they happen; the old status line is for debugging only.
        if (!BotDecisions.StatusLines || now < _nextTrace)
        {
            return;
        }
        _nextTrace = now + (IsLaner ? LaneTraceInterval : TraceInterval);
        if (IsLaner)
        {
            TraceLaner();
            return;
        }

        // Not moving for 15 s while not fighting/shopping is the classic "stuck" failure: flag it in the log.
        float moved = Vector2.Distance(Owner.Position, _lastTracePos);
        _lastTracePos = Owner.Position;
        bool busy = _mode is Mode.Shop or Mode.Fight || Owner.TargetUnit is not null || _activity.Contains("wait") || _jungle.Stage == Jungle.GankStage.Ambush;
        if (moved < 30 && !busy)
        {
            if (_stuckSince < 0) _stuckSince = now;
        }
        else
        {
            _stuckSince = -1f;
        }
        string stuck = _stuckSince >= 0 && now - _stuckSince >= 15f ? $" STUCK {now - _stuckSince:0}s" : "";

        var camp = _jungle.InvadeCamp ?? _jungle.CurrentCamp ?? _jungle.ChoiceCamp ?? (!_jungle.FirstClearDone && _jungle.ClearIndex < _jungle.Route.Count ? _jungle.Route[_jungle.ClearIndex] : null);
        string campText = camp is null
            ? "none"
            : $"{JungleCamps.Name(camp)} #{camp.CampIndex} side {JungleCamps.Side(camp)} at ({camp.Position.X:0},{camp.Position.Y:0}) " +
              (JungleCamps.IsUp(camp) ? $"up {JungleCamps.AliveMinions(camp).Count} alive" : $"down, back in {_jungle.SecondsUntilUp(camp, now):0}s") +
              $" dist {Vector2.Distance(Owner.Position, camp.Position):0}";
        string target = Owner.TargetUnit is { } t
            ? $"{t.Model} {t.Stats.CurrentHealth:0}/{t.Stats.HealthPoints.Total:0}"
            : "-";
        string items = string.Join(",", Owner.ItemInventory.GetItems().Select(i => i.ItemData.Id));

        _trace.Info(
            $"[{Game.Time.GameTime / 1000f,7:0.0}s] {TraceName} pos ({Owner.Position.X:0},{Owner.Position.Y:0}) mode {_mode} doing \"{_activity}\" " +
            $"hp {Owner.Stats.CurrentHealth:0}/{Owner.Stats.HealthPoints.Total:0} mana {Owner.Stats.CurrentMana:0} lvl {Owner.Experience.Level} " +
            $"gold {Owner.GoldOwner.Gold:0} items [{items}] camp {campText} target {target} " +
            $"invading {_jungle.Invading} gank {(_jungle.GankTarget is null ? "-" : $"{_jungle.GankTarget.Model}/{_jungle.Stage}")} cleared {_jungle.CampsCleared} phase {(_jungle.FirstClearDone ? $"eval/{(_jungle.ChoiceKey == "" ? "-" : _jungle.ChoiceKey)}" : $"clear {_jungle.ClearIndex + 1}/{_jungle.Route.Count}")} " +
            $"seen {(Owner.IsVisibleByTeam(EnemyTeam) ? "Y" : "N")} brush {(Game.Map.NavigationGrid.IsBush(Owner.Position) ? "Y" : "N")} " +
            $"area {AreaName(Owner.Position)}{stuck}");
    }

    /// <summary>Laner status line: stance and why, wave intent, the lane picture, target, economy.</summary>
    private void TraceLaner()
    {
        string target = Owner.TargetUnit is { } t ? $"{t.Model} {t.Stats.CurrentHealth:0}/{t.Stats.HealthPoints.Total:0}" : "-";
        string laneText = _lane is null
            ? "no lane"
            : $"me {_lane.MyProgress:0} clash {_lane.Clash:0} ({_lane.ClashRatio:0.00}) minions {_lane.AllyMinions.Count}v{_lane.EnemyMinions.Count} " +
              $"balance {_lane.WaveBalance:0.0} enemies [{string.Join(",", _lane.Enemies.Select(e => $"{e.Model} {HealthRatio(e):P0}"))}]";
        string items = string.Join(",", Owner.ItemInventory.GetItems().Select(i => i.ItemData.Id));
        _trace.Info(
            $"[{Game.Time.GameTime / 1000f,7:0.0}s] {TraceName} {Owner.BotRole} mode {_mode} doing \"{_activity}\" stance {_trading.Stance} ({_trading.StanceReason}) " +
            $"aggr {_trading.Aggression:0.00} danger {_trading.Danger:0.00} wave {_farming.Wave} {laneText} target {target} laneTarget {_trading.LaneTarget?.Model ?? "-"} " +
            $"hp {Owner.Stats.CurrentHealth:0}/{Owner.Stats.HealthPoints.Total:0} mana {Owner.Stats.CurrentMana:0} lvl {Owner.Experience.Level} " +
            $"gold {Owner.GoldOwner.Gold:0} cs {Owner.ChampionStatistics.MinionsKilled} lasthits {_farming.LastHitsGot}/{_farming.LastHitsFired} items [{items}] pos ({Owner.Position.X:0},{Owner.Position.Y:0})");
    }
}
