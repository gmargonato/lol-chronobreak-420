using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Chronobreak.GameServer;

/// <summary>Validated tuning loaded once before constructing the match bots.</summary>
internal sealed record BotSettings
{
    internal static BotSettings Current { get; private set; } = new();

    internal float DecisionInterval { get; private init; } = 0.1f;
    internal float SightRange { get; private init; } = 1200f;
    internal float LastHitWalk { get; private init; } = 160f;
    /// <summary>Chance per minion of a deliberately early or late last hit, by skill level 0, 1 and 2.</summary>
    internal IReadOnlyList<float> LastHitMistakeChance { get; private init; } = [0.12f, 0.07f, 0.03f];
    internal float TradeCooldown { get; private init; } = 3.5f;
    internal float LostTradeCooldown { get; private init; } = 7f;
    internal float WardTripSeconds { get; private init; } = 9f;
    internal float SupportSpacingScale { get; private init; } = 80f;
    internal float RotationRange { get; private init; } = 3300f;
    internal float DangerLimit { get; private init; } = 0.5f;
    internal float CommitmentSeconds { get; private init; } = 0.45f;
    internal float SwitchMargin { get; private init; } = 4f;
    /// <summary>Chance per aimed attack of a deliberate miss, by skill level 0, 1 and 2.</summary>
    internal IReadOnlyList<float> AimMistakeChance { get; private init; } = [0.15f, 0.08f, 0.04f];
    /// <summary>How far past the hit width a deliberate miss goes, before its random spread.</summary>
    internal float AimMistakeMargin { get; private init; } = 60f;

    private IReadOnlyDictionary<BotRole, BotTuning> Roles { get; init; } = new Dictionary<BotRole, BotTuning>();

    private BotSettings()
    {
    }

    internal BotTuning ForRole(BotRole role) =>
        Roles.TryGetValue(role, out var tuning) ? tuning : BotTuning.DefaultsFor(role);

    internal static void Load()
    {
        string? path = Environment.GetEnvironmentVariable("BOT_TUNING_FILE");
        if (string.IsNullOrWhiteSpace(path))
        {
            Current = new BotSettings();
            return;
        }

        try
        {
            Current = Parse(File.ReadAllText(path));
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"Invalid bot tuning in '{path}': {error.Message}", error);
        }
    }

    internal static BotSettings Parse(string json)
    {
        var document = JObject.Parse(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        var settings = new BotSettings();
        foreach (JProperty property in document.Properties())
        {
            JToken value = property.Value;
            settings = property.Name switch
            {
                "decisionInterval" => settings with { DecisionInterval = Number(value, 0.02, 1) },
                "sightRange" => settings with { SightRange = Number(value, 200, 5000) },
                "lastHitWalk" => settings with { LastHitWalk = Number(value, 0, 800) },
                "tradeCooldown" => settings with { TradeCooldown = Number(value, 0, 60) },
                "lostTradeCooldown" => settings with { LostTradeCooldown = Number(value, 0, 60) },
                "wardTripSeconds" => settings with { WardTripSeconds = Number(value, 0.5, 30) },
                "supportSpacingScale" => settings with { SupportSpacingScale = Number(value, 0, 400) },
                "rotationRange" => settings with { RotationRange = Number(value, 0, 6000) },
                "dangerLimit" => settings with { DangerLimit = Number(value, 0, 1) },
                "commitmentSeconds" => settings with { CommitmentSeconds = Number(value, 0, 5) },
                "switchMargin" => settings with { SwitchMargin = Number(value, 0, 100) },
                "lastHitMistakeChance" => settings with { LastHitMistakeChance = Chances(value) },
                "aimMistakeChance" => settings with { AimMistakeChance = Chances(value) },
                "aimMistakeMargin" => settings with { AimMistakeMargin = Number(value, 10, 400) },
                "roles" => settings with { Roles = ReadRoles(value) },
                _ => throw new JsonSerializationException($"Unknown bot tuning setting '{property.Path}'.")
            };
        }

        if (settings.LostTradeCooldown < settings.TradeCooldown)
        {
            throw new JsonSerializationException("'lostTradeCooldown' must be at least 'tradeCooldown'.");
        }
        return settings;
    }

    private static IReadOnlyDictionary<BotRole, BotTuning> ReadRoles(JToken value)
    {
        var roles = new Dictionary<BotRole, BotTuning>();
        foreach (JProperty property in Object(value).Properties())
        {
            if (!Enum.TryParse(property.Name, out BotRole role) || Enum.GetName(role) != property.Name)
            {
                throw new JsonSerializationException($"Unknown bot role '{property.Path}'.");
            }
            roles.Add(role, ReadRole(role, Object(property.Value)));
        }
        return roles;
    }

    private static BotTuning ReadRole(BotRole role, JObject overrides)
    {
        BotTuning tuning = BotTuning.DefaultsFor(role);
        foreach (JProperty property in overrides.Properties())
        {
            JToken value = property.Value;
            tuning = property.Name switch
            {
                "recallHealth" => tuning with { RecallHealth = Number(value, 0, 1) },
                "burstRetreat" => tuning with { BurstRetreat = Number(value, 0, 1) },
                "engageAdvantage" => tuning with { EngageAdvantage = Number(value, -1, 1) },
                "killThreshold" => tuning with { KillThreshold = Number(value, 0, 1) },
                "chaseReach" => tuning with { ChaseReach = Number(value, 0, 1200) },
                "ultimateHoldHealth" => tuning with { UltimateHoldHealth = Number(value, 0, 1) },
                "abilityFarm" when value.Type == JTokenType.Boolean => tuning with { AbilityFarm = value.Value<bool>() },
                "abilityFarm" => throw new JsonSerializationException($"'{value.Path}' must be a boolean."),
                "abilityFarmMana" => tuning with { AbilityFarmMana = Number(value, 0, 1) },
                "invadeChance" => tuning with { InvadeChance = Number(value, 0, 1) },
                _ => throw new JsonSerializationException($"Unknown bot role setting '{property.Path}'.")
            };
        }
        return tuning;
    }

    private static IReadOnlyList<float> Chances(JToken value) => value is JArray { Count: 3 } levels
        ? [Number(levels[0], 0, 1), Number(levels[1], 0, 1), Number(levels[2], 0, 1)]
        : throw new JsonSerializationException($"'{value.Path}' must be an array of 3 numbers, one per skill level.");

    private static JObject Object(JToken value) => value as JObject
        ?? throw new JsonSerializationException($"'{value.Path}' must be an object.");

    private static float Number(JToken value, double minimum, double maximum)
    {
        if (value.Type is not (JTokenType.Float or JTokenType.Integer)
            || !double.TryParse(value.ToString(Formatting.None), NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            || !double.IsFinite(number) || number < minimum || number > maximum)
        {
            throw new JsonSerializationException(FormattableString.Invariant(
                $"'{value.Path}' must be a finite number between {minimum} and {maximum}."));
        }
        return (float)number;
    }
}
