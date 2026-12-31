using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using GameServerCore.Enums;
using log4net;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// The decision log: one JSON line per real decision of a bot ("DECISION {...}"), and the match totals made from
/// them. It only records; nothing here may influence a bot.
/// </summary>
internal static class BotDecisions
{
    private static readonly ILog _log = LogManager.GetLogger("Chronobreak.GameServer.BotTrace");

    /// <summary>BOT_STATUS_LOG=1 brings back the old periodic status line of every bot.</summary>
    internal static readonly bool StatusLines = Environment.GetEnvironmentVariable("BOT_STATUS_LOG") == "1";

    /// <summary>For the lab.</summary>
    internal static event Action<string, Champion?, JObject>? Written;

    internal static readonly Dictionary<string, int> Counts = [];
    internal static readonly Dictionary<string, int> DeathCauses = [];
    internal static readonly Dictionary<BotRole, Dictionary<string, int>> DeathCausesByRole = [];
    internal static int FightsJudgedWinning, JudgedWinningDecided, JudgedWinningLost, BadDives;
    internal static double DecisionMs;
    internal static long DecisionTicks;
    private static readonly object _owner = new();
    private static bool _watching;
    private static string _phase = "";

    internal static void Reset()
    {
        Counts.Clear();
        DeathCauses.Clear();
        DeathCausesByRole.Clear();
        FightsJudgedWinning = JudgedWinningDecided = JudgedWinningLost = BadDives = 0;
        DecisionMs = 0;
        DecisionTicks = 0;
        _watching = false;
        _phase = "";
    }

    internal static void Write(string kind, Champion? who, params (string Key, object? Value)[] fields)
    {
        Counts[kind] = Counts.GetValueOrDefault(kind) + 1;
        if (!_log.IsInfoEnabled && Written is null) return;
        var line = new JObject { ["k"] = kind, ["t"] = Math.Round(Game.Time.GameTime / 1000f, 1) };
        if (who is not null) line["who"] = Name(who);
        foreach (var (key, value) in fields)
            if (value is not null) line[key] = value is float f ? Math.Round(f, 2) : JToken.FromObject(value);
        _log.Info($"DECISION {line.ToString(Formatting.None)}");
        Written?.Invoke(kind, who, line);
    }

    internal static string Name(Champion c) => $"{c.Model}{(c.Team == TeamId.TEAM_ORDER ? "B" : "R")}_{c.BotRole}";

    /// <summary>Lanes opening and the end of the match belong to no bot: the first one to tick each second reports them.</summary>
    internal static void Watch()
    {
        if (!_watching)
        {
            _watching = true;
            foreach (var team in new[] { TeamId.TEAM_ORDER, TeamId.TEAM_CHAOS })
                if (Nexus.GetNexus(team) is { } nexus)
                    ApiEventManager.OnDeath.AddListener(_owner, nexus, _ => Summary(team == TeamId.TEAM_ORDER ? "RED" : "BLUE"));
        }
        string phase = MapPhase.Describe();
        if (phase == _phase) return;
        _phase = phase;
        Write("PHASE", null, ("lanes", phase));
    }

    internal static void Death(BotRole role, string cause)
    {
        DeathCauses[cause] = DeathCauses.GetValueOrDefault(cause) + 1;
        if (!DeathCausesByRole.TryGetValue(role, out var causes)) DeathCausesByRole[role] = causes = [];
        causes[cause] = causes.GetValueOrDefault(cause) + 1;
        if (cause == "bad dive") BadDives++;
    }

    internal static void Summary(string winner) => Write("MATCH", null, ("winner", winner),
        ("fightsJudgedWinning", FightsJudgedWinning), ("judgedWinningDecided", JudgedWinningDecided), ("judgedWinningLost", JudgedWinningLost), ("badDives", BadDives),
        ("deathCauses", DeathCauses), ("counts", Counts), ("decisionUs", DecisionTicks > 0 ? (float)(DecisionMs * 1000 / DecisionTicks) : 0f));
}

/// <summary>Which part of the match each lane is in, read from the standing turrets only (public information).</summary>
internal static class MapPhase
{
    internal static readonly Lane[] Lanes = [Lane.LANE_L, Lane.LANE_C, Lane.LANE_R];
    private static readonly TeamId[] Teams = [TeamId.TEAM_ORDER, TeamId.TEAM_CHAOS];

    internal static bool Down(TeamId team, Lane lane, int index) => LaneTurret.GetTurret(team, lane, index) is not { Stats.IsDead: false };

    /// <summary>Either outer turret of this lane has fallen: its laners are free to move.</summary>
    internal static bool LaneOpen(Lane lane) => Teams.Any(t => Down(t, lane, 3));

    /// <summary>Two lanes are open, or an inner turret has fallen: the team shares the map.</summary>
    internal static bool Map => Lanes.Count(LaneOpen) >= 2 || Lanes.Any(l => Teams.Any(t => Down(t, l, 2)));

    internal static string Describe() => $"{(Map ? "map" : "lane")} open "
        + string.Join("", Lanes.Where(LaneOpen).Select(l => l switch { Lane.LANE_L => "T", Lane.LANE_C => "M", _ => "B" }));
}

public partial class GenericBot
{
    private DeathWatch? _lastDeath;
    private FightRecord? _fight;
    private DiveRecord? _dive;
    private readonly List<(float Due, Action Check)> _followUps = [];
    private readonly HashSet<Champion> _hitBy = [];
    private float _nextMatchWatch;

    private sealed record DeathWatch(float At, Vector2 Pos, string Cause, float? Margin, string Killers, string Area, float Gold, string Unused, bool JudgedWinning);

    private sealed class FightRecord
    {
        internal required Champion Target;
        internal float Start, Last, Margin, MyHp;
        internal bool JudgedWinning;
        internal HashSet<Champion> Enemies = [];
    }

    private sealed class DiveRecord
    {
        internal required BaseTurret Turret;
        internal required Champion Target;
        internal float Start;
        internal int Expected, Shots;
        internal float LastShot;
        internal string Tank = "-";
    }

    /// <summary>Called whenever the bot spends its tick on an enemy champion.</summary>
    private void NoteFight(Champion target, float now)
    {
        if (_fight is null)
        {
            var (margin, confidence, reasons) = JudgeFight(target, now);
            _fight = new() { Target = target, Start = now, Last = now, Margin = margin, MyHp = HealthRatio(Owner), JudgedWinning = margin >= 0.15f };
            BotDecisions.Write("FIGHT", Owner, ("phase", "start"), ("vs", target.Model), ("margin", margin), ("conf", confidence),
                ("why", reasons), ("hp", HealthRatio(Owner)), ("theirHp", HealthRatio(target)));
        }
        _fight.Last = now;
        _fight.Enemies.Add(target);
        if (_dive is null && _view.Turrets.FirstOrDefault(t => !t.Stats.IsDead
                && Vector2.Distance(t.Position, Owner.Position) <= t.GetTotalAttackRange() + Owner.CollisionRadius) is { } turret)
        {
            _dive = new() { Turret = turret, Target = target, Start = now, Expected = _expectedShots };
        }
    }

    /// <summary>How many turret shots the bot thought its dive would cost (0: it did not plan one).</summary>
    private int _expectedShots;

    /// <summary>Every tick while alive.</summary>
    private void WatchDecisions(float now)
    {
        if (now >= _nextMatchWatch)
        {
            _nextMatchWatch = now + 1f;
            BotDecisions.Watch();
        }
        for (int i = _followUps.Count - 1; i >= 0; i--)
        {
            if (now < _followUps[i].Due) continue;
            var check = _followUps[i].Check;
            _followUps.RemoveAt(i);
            check();
        }
        if (_dive is { } dive)
        {
            if (dive.Turret.TargetUnit is Champion tank && dive.Turret.AutoAttackSpell is { State: SpellState.CASTING } shot)
            {
                float started = now - shot.CurrentCastTime;
                if (started - dive.LastShot > 0.3f)
                {
                    dive.LastShot = started;
                    dive.Shots++;
                    dive.Tank = tank.Model;
                }
            }
            if (Owner.Stats.IsDead || dive.Turret.Stats.IsDead
                || Vector2.Distance(dive.Turret.Position, Owner.Position) > dive.Turret.GetTotalAttackRange() + Owner.CollisionRadius + 60f)
            {
                BotDecisions.Write("DIVE", Owner, ("vs", dive.Target.Model), ("expected", dive.Expected), ("shots", dive.Shots), ("tank", dive.Tank),
                    ("result", (dive.Target.Stats.IsDead ? "kill" : "no kill") + (Owner.Stats.IsDead ? ", died" : ", out")), ("secs", now - dive.Start));
                _dive = null;
            }
        }
        if (_fight is { } fight && (now - fight.Last > 3f || Owner.Stats.IsDead)) EndFight(fight, now);
    }

    private void EndFight(FightRecord fight, float now)
    {
        _fight = null;
        bool killed = fight.Enemies.Any(e => e.Stats.IsDead);
        bool died = Owner.Stats.IsDead;
        string result = died ? killed ? "traded" : "lost" : killed ? "won" : "broke off";
        if (fight.JudgedWinning)
        {
            BotDecisions.FightsJudgedWinning++;
            // Most fights break off with nobody dead: only the others say whether the estimate was right.
            if (result != "broke off") BotDecisions.JudgedWinningDecided++;
            if (result == "lost") BotDecisions.JudgedWinningLost++;
        }
        BotDecisions.Write("FIGHT", Owner, ("phase", "end"), ("vs", fight.Target.Model), ("margin", fight.Margin), ("predicted", fight.JudgedWinning ? "win" : fight.Margin <= -0.1f ? "loss" : "even"),
            ("result", result), ("secs", fight.Last - fight.Start), ("hp", fight.MyHp), ("endHp", HealthRatio(Owner)));
    }

    /// <summary>First tick of a death: work out what went wrong. A kill in the next seconds can still make it a trade.</summary>
    private void NoteDeath(float now)
    {
        WatchDecisions(now);
        var champions = Game.ObjectManager.GetAllChampions();
        var enemies = champions.Where(c => c.Team != Owner.Team && !c.Stats.IsDead && Vector2.Distance(c.Position, Owner.Position) < 1400f).ToList();
        int allies = champions.Count(c => c.Team == Owner.Team && c != Owner && !c.Stats.IsDead && Vector2.Distance(c.Position, Owner.Position) < 1400f);
        bool alone = !champions.Any(c => c.Team == Owner.Team && c != Owner && !c.Stats.IsDead && Vector2.Distance(c.Position, Owner.Position) < 2000f);
        int surprise = enemies.Count(e => _memory.VisibleFor(e, now) < 4f);
        var turret = Game.ObjectManager.GetUnitsInRange(Owner.Position, 1100f, true).OfType<BaseTurret>()
            .FirstOrDefault(t => t.Team != Owner.Team && Vector2.Distance(t.Position, Owner.Position) < t.GetTotalAttackRange() + 150f && t.TargetUnit == Owner || t.TargetUnit is null && t.Team != Owner.Team && Vector2.Distance(t.Position, Owner.Position) < t.GetTotalAttackRange());
        bool flash = SummonerReady("SummonerFlash");
        string cause = turret is not null ? "bad dive"
            : enemies.Count > allies + 1 && surprise > 0 ? "ignored missing enemies"
            : enemies.Count > allies + 1 ? alone ? "caught alone" : "outnumbered"
            : _lastFightHp is > 0 and < 0.35f || Owner.GoldOwner.Gold >= 2000f ? "overstayed"
            : flash && HealthBefore(now, 1.5f) > 0.25f ? "escape not used" : "outplayed";
        string unused = string.Join(",", Enumerable.Range((int)SpellSlotType.SummonerSpellSlots, 2)
            .Select(i => Owner.Spells[i]).Where(s => s is { State: SpellState.READY }).Select(s => s!.SpellName));
        _lastDeath = new(now, Owner.Position, cause, _lastMargin, string.Join(",", enemies.Select(e => e.Model)), AreaName(Owner.Position),
            Owner.GoldOwner.Gold, unused, false);
        foreach (var e in enemies) _hitBy.Add(e);
        if (_hitBy.Count == 0) foreach (var e in champions.Where(c => c.Team != Owner.Team)) if (e.TargetUnit == Owner) _hitBy.Add(e);
    }

    private float _lastFightHp;
    private float? _lastMargin;

    private float HealthBefore(float now, float window) => HealthRatio(Owner) + _memory.Damage(now, window, Owner.Stats.CurrentHealth, Owner.Stats.HealthPoints.Total);

    /// <summary>While dead: write the death once we know whether it was worth it.</summary>
    private void ReportDeath(float now)
    {
        if (_lastDeath is not { } death || now - death.At < 5f) return;
        bool traded = _hitBy.Any(e => e.Stats.IsDead);
        string cause = traded ? "worthwhile trade" : death.Cause;
        _lastDeath = null;
        _hitBy.Clear();
        BotDecisions.Death(Owner.BotRole, cause);
        BotDecisions.Write("DEATH", Owner, ("cause", cause), ("by", death.Killers), ("margin", death.Margin), ("area", death.Area),
            ("gold", (int)death.Gold), ("unused", death.Unused));
    }

    internal bool SummonerReady(string name)
    {
        for (int i = 0; i < 2; i++)
            if (Owner.Spells[(int)SpellSlotType.SummonerSpellSlots + i] is { State: SpellState.READY } s && s.SpellName == name) return true;
        return false;
    }

    /// <summary>Teleport and Flash: what for, and how it looked ten seconds later.</summary>
    private void NoteSummoner(string kind, string reason)
    {
        float now = GameSeconds;
        int kills = TeamKills(Owner.Team), cs = Owner.ChampionStatistics.MinionsKilled, deaths = Owner.ChampionStatistics.Deaths;
        int turrets = StandingEnemyTurrets();
        BotDecisions.Write(kind, Owner, ("reason", reason), ("hp", HealthRatio(Owner)));
        _followUps.Add((now + (kind == "TELEPORT" ? 14f : 10f), () => BotDecisions.Write(kind, Owner, ("phase", "result"), ("reason", reason),
            ("alive", Owner.ChampionStatistics.Deaths == deaths), ("teamKills", TeamKills(Owner.Team) - kills),
            ("cs", Owner.ChampionStatistics.MinionsKilled - cs), ("turrets", turrets - StandingEnemyTurrets()))));
    }

    private static int TeamKills(TeamId team) => Game.ObjectManager.GetAllChampions().Where(c => c.Team == team).Sum(c => c.ChampionStatistics.Kills);
    private int StandingEnemyTurrets() => MapPhase.Lanes.Sum(l => Enumerable.Range(1, 3).Count(i => !MapPhase.Down(EnemyTeam, l, i)));

    private string _macroJob = "";

    /// <summary>The bot changed what it does on the map.</summary>
    private void NoteMacro(string job, string? runnerUp = null, float? gap = null)
    {
        if (job == _macroJob) return;
        _macroJob = job;
        BotDecisions.Write("MACRO", Owner, ("job", job), ("next", runnerUp), ("gap", gap), ("roll", false));
    }

    /// <summary>What the bot thinks of fighting this champion: -1 (we die first) to +1 (they die first).</summary>
    private (float Margin, float Confidence, string[] Reasons) JudgeFight(Champion target, float now)
    {
        var fight = Estimate(target);
        _lastMargin = fight.Margin;
        _lastFightHp = HealthRatio(Owner);
        return (fight.Margin, fight.Confidence, fight.Why);
    }
}
