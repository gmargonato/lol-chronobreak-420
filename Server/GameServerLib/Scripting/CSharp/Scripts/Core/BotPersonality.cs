using System;

namespace Chronobreak.GameServer.Scripting.CSharp;

internal enum TradeAction { Wait, Feint, Poke, Short, Extended }

internal enum BotProfile
{
    Farmer,
    Bully,
    Opportunist,
    Playmaker,
    Conservative,
    Gambler
}

// Stable for this bot. Rolls are made once per opportunity, never per movement tick.
internal sealed record Personality(float Aggression, float Confidence, float Patience,
    float Greed, float Caution, float Initiative, int Side)
{
    public static Personality Create(Random rng) => new(rng.NextSingle(), rng.NextSingle(),
        rng.NextSingle(), rng.NextSingle(), rng.NextSingle(), rng.NextSingle(), rng.Next(2) * 2 - 1);

    public static Personality For(BotProfile profile, Random rng)
    {
        // Profile centers describe what the bot favors. Individual rolls vary each trait around that center.
        (float Aggression, float Confidence, float Patience, float Greed, float Caution, float Initiative) center = profile switch
        {
            BotProfile.Farmer       => (0.30f, 0.36f, 0.75f, 0.87f, 0.62f, 0.32f),
            BotProfile.Bully        => (0.84f, 0.80f, 0.30f, 0.37f, 0.37f, 0.70f),
            BotProfile.Opportunist  => (0.47f, 0.54f, 0.67f, 0.47f, 0.53f, 0.74f),
            BotProfile.Playmaker    => (0.65f, 0.61f, 0.46f, 0.32f, 0.45f, 0.89f),
            BotProfile.Conservative => (0.23f, 0.29f, 0.80f, 0.41f, 0.87f, 0.27f),
            BotProfile.Gambler      => (0.73f, 0.90f, 0.27f, 0.66f, 0.16f, 0.67f),
            _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, null)
        };

        float Vary(float trait) => Math.Clamp(trait + (rng.NextSingle() - 0.5f) * 0.24f, 0f, 1f);
        return new Personality(Vary(center.Aggression), Vary(center.Confidence), Vary(center.Patience),
            Vary(center.Greed), Vary(center.Caution), Vary(center.Initiative), rng.Next(2) * 2 - 1);
    }

    public TradeAction Choose(float advantage, float losses, bool top, bool melee, bool canCast, Random rng)
    {
        float chance = Math.Clamp(0.62f + (Aggression - Patience) * 0.3f
            + (Initiative - 0.5f) * 0.3f + advantage * 0.4f - losses * 0.3f, 0.15f, 0.97f);
        if (rng.NextSingle() >= chance) return TradeAction.Wait;
        float roll = rng.NextSingle();
        if (roll < 0.1f) return TradeAction.Feint;
        if (canCast && roll < (melee ? 0.35f : 0.46f)) return TradeAction.Poke;
        float commitment = Confidence + advantage - losses + (melee ? 0.18f : 0) + (top ? 0.1f : 0);
        return commitment > 0.7f && roll > 0.65f ? TradeAction.Extended : TradeAction.Short;
    }

    public float Duration(TradeAction action, bool top, Random rng) => action switch
    {
        TradeAction.Feint => 0.3f + rng.NextSingle() * 0.2f,
        TradeAction.Poke => 0.85f,
        TradeAction.Extended => 2.2f + Confidence * 0.5f + (top ? 0.4f : 0f),
        _ => 1.1f + rng.NextSingle() * 0.5f + (top ? 0.35f : 0f)
    };
}


/// <summary>One logged seed per game. The engine allocates a unique network ID per champion.</summary>
internal static class BotMatch
{
    internal static int Seed { get; private set; }

    /// <summary>BOT_CHAOS=0: every bot plays the same even-tempered, expert game. For logic tests.</summary>
    internal static bool Chaos { get; private set; } = true;

    internal static void Begin()
    {
        ObjectiveSchedule.Reset();
        BotDecisions.Reset();
        BotSettings.Load();
        Chaos = Environment.GetEnvironmentVariable("BOT_CHAOS") != "0";
        var value = Environment.GetEnvironmentVariable("BOT_MATCH_SEED");
        Seed = value == null ? Random.Shared.Next() : int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        Chronobreak.GameServer.Logging.LoggerProvider.GetLogger().Info($"Bot match seed {Seed}");
    }

    internal static Random Stream(int seed, uint id, uint channel)
    {
        // Mix IDs before constructing Random so adjacent champions do not share a sequence.
        uint x = unchecked((uint)seed ^ (id * 0x9E3779B9u) ^ (channel * 0x85EBCA6Bu));
        x = unchecked((x ^ (x >> 16)) * 0x7FEB352Du);
        x = unchecked((x ^ (x >> 15)) * 0x846CA68Bu);
        return new Random((int)((x ^ (x >> 16)) & 0x7FFFFFFF));
    }
}
