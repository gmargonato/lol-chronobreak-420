using System;
using System.Collections.Generic;
using System.Linq;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using log4net;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>BOT_CS_LOG=1: match-wide totals of what laners got and missed (the per-bot part is GenericBot.CsTrace.cs).</summary>
internal static class BotCsTrace
{
    internal sealed class Laner
    {
        public required Champion Champion;
        public required string Name;
        public int Got;
        public readonly SortedDictionary<string, int> Missed = [];
        public int? At5, At10;
    }

    private static readonly ILog _trace = LogManager.GetLogger("Chronobreak.GameServer.BotTrace");
    private static readonly List<Laner> _laners = [];

    internal static bool Enabled { get; private set; }

    internal static void Begin()
    {
        Enabled = Environment.GetEnvironmentVariable("BOT_CS_LOG") == "1";
        _laners.Clear();
    }

    internal static Laner Register(Champion champion, string name)
    {
        var laner = new Laner { Champion = champion, Name = name };
        _laners.Add(laner);
        return laner;
    }

    internal static void Tick()
    {
        float time = Game.Time.GameTime;
        foreach (var laner in _laners)
        {
            int cs = laner.Champion.ChampionStatistics.MinionsKilled;
            if (laner.At5 is null && time >= 300_000f) Log($"CS5 {laner.Name} {laner.At5 = cs}");
            if (laner.At10 is null && time >= 600_000f) Log($"CS10 {laner.Name} {laner.At10 = cs}");
        }
    }

    internal static void Log(string message) => _trace.Info($"[{Game.Time.GameTime / 1000f,7:0.0}s] {message}");

    internal static void PrintSummary()
    {
        foreach (var l in _laners.OrderBy(l => l.Name))
        {
            int missed = l.Missed.Values.Sum();
            int died = l.Got + missed;
            Log($"SUMMARY CS {l.Name} cs {l.Champion.ChampionStatistics.MinionsKilled} cs5 {l.At5?.ToString() ?? "-"} cs10 {l.At10?.ToString() ?? "-"} "
                + $"diedinreach {died} got {l.Got} missed {missed} "
                + string.Join(" ", l.Missed.Select(m => $"{m.Key}={m.Value}({100f * m.Value / Math.Max(1, missed):0}%)")));
        }
    }
}
