using System;
using Chronobreak.GameServer.Logging;
using log4net;
using Newtonsoft.Json.Linq;

namespace Chronobreak.GameServer;

/// <summary>
/// How fast a match develops, for every player (bots and humans). Read from the "pacing" section of GameInfo.json.
/// The timers apply to Summoner's Rift (maps 1 and 11); a missing timer (null here) keeps the map script's own value.
/// Scuttle Crabs on map 11 (camp indices 15 and 16) keep their native river spawn timer.
/// Only first spawns are covered: wave interval, minion speed and camp respawn times stay with the map script.
/// </summary>
public sealed class PacingConfig
{
    private static readonly ILog _logger = LoggerProvider.GetLogger();

    /// <summary>Seconds the first wave walks before meeting the enemy wave in the side lanes (about 24.5 in mid).</summary>
    private const float SideLaneCollisionDelay = 34f;

    private bool _hasScuttle { get; init; }

    public float? FirstMinionsSeconds { get; private init; }
    public float? FirstBuffsSeconds { get; private init; }
    public float? FirstSmallCampsSeconds { get; private init; }
    public float? FirstDragonSeconds { get; private init; }
    public float? FirstBaronSeconds { get; private init; }
    public float? PassiveGoldStartSeconds { get; private init; }

    /// <summary>Extra earned gold from every source (50 = +50%). Excludes starting gold, item undo, and item sell.</summary>
    public float GoldBonusPercent { get; private init; }
    /// <summary>Extra experience from every source (25 = +25%).</summary>
    public float XpBonusPercent { get; private init; }
    /// <summary>Total lane minion experience when 2 or more champions share it (130 = two champions get 65% each).</summary>
    public float SharedMinionPercent { get; private init; } = 100f;

    internal float GoldMultiplier => 1f + GoldBonusPercent / 100f;
    internal float XpMultiplier => 1f + XpBonusPercent / 100f;

    /// <summary>Map script timers, no experience bonus.</summary>
    public static PacingConfig Default { get; } = new();

    /// <summary>Parses the "pacing" section of GameInfo.json (null or missing: <see cref="Default"/>).</summary>
    public static PacingConfig Parse(JToken? section, int map)
    {
        if (section is not JObject s)
        {
            return Default;
        }
        // Map 1 (old Summoner's Rift) is disabled; only Map 11 uses Summoner's Rift pacing timers.
        float? Timer(string key) => map == 11 && s.Value<float?>(key) is { } v ? Math.Max(0f, v) : null;
        var gold = s["gold"] as JObject;
        var xp = s["xp"] as JObject;
        var config = new PacingConfig
        {
            _hasScuttle = map == 11,
            FirstMinionsSeconds = Timer("firstMinionsSeconds"),
            FirstBuffsSeconds = Timer("firstBuffsSeconds"),
            FirstSmallCampsSeconds = Timer("firstSmallCampsSeconds"),
            FirstDragonSeconds = Timer("firstDragonSeconds"),
            FirstBaronSeconds = Timer("firstBaronSeconds"),
            PassiveGoldStartSeconds = Timer("passiveGoldStartSeconds"),
            GoldBonusPercent = Math.Max(-100f, gold?.Value<float?>("bonusPercent") ?? 0f),
            XpBonusPercent = Math.Max(-100f, xp?.Value<float?>("bonusPercent") ?? 0f),
            SharedMinionPercent = Math.Max(0f, xp?.Value<float?>("sharedMinionPercent") ?? 100f),
        };
        _logger.Info($"Pacing: {config}");
        float collision = config.FirstMinionsSeconds + SideLaneCollisionDelay ?? 0f;
        if (config.FirstBuffsSeconds < collision || config.FirstSmallCampsSeconds < collision)
        {
            _logger.Warn($"Pacing: some jungle camps spawn before the side lane waves meet (about {collision:0}s).");
        }
        return config;
    }

    /// <summary>First spawn of a camp, by the minimap icon its map script gives it; null keeps the script's time.
    /// Scuttle Crabs on map 11 (indices 15 and 16) inherit "LesserCamp" but keep their native river timer.</summary>
    internal float? FirstCampSpawn(string minimapIcon, int campIndex = 0) =>
        _hasScuttle && campIndex is 15 or 16 ? null : minimapIcon switch
        {
            "Camp" => FirstBuffsSeconds,
            "LesserCamp" => FirstSmallCampsSeconds,
            "Dragon" => FirstDragonSeconds,
            "Baron" => FirstBaronSeconds,
            _ => null
        };

    public override string ToString()
    {
        static string T(float? v) => v is { } s ? $"{s:0.#}s" : "map default";
        return $"minions {T(FirstMinionsSeconds)}, buffs {T(FirstBuffsSeconds)}, small camps {T(FirstSmallCampsSeconds)}, " +
               $"dragon {T(FirstDragonSeconds)}, baron {T(FirstBaronSeconds)}, passive gold {T(PassiveGoldStartSeconds)}, " +
               $"gold {GoldBonusPercent:+0.#;-0.#;0}%, XP {XpBonusPercent:+0.#;-0.#;0}%, shared minion XP {SharedMinionPercent:0.#}%";
    }
}
