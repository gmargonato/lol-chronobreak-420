namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>Execution tuning that is independent of a bot's personality and role.</summary>
/// <param name="ReactionSeconds">From seeing something (an enemy, a cast, a missile) to acting on it. Nobody is faster than 0.15 s.</param>
internal sealed record BotSkill(float ReactionSeconds, int Level, float Dodge, float Combo)
{
    internal static BotSkill Expert { get; } = new(0.15f, 2, 0.88f, 1f);

    internal static BotSkill For(int level) => level switch
    {
        0 => new(0.26f, 0, 0.65f, 0.40f),
        1 => new(0.20f, 1, 0.78f, 0.73f),
        _ => Expert,
    };

    /// <summary>How often a minion's last hit is deliberately fumbled.</summary>
    internal float LastHitMistakeChance => BotSettings.Current.LastHitMistakeChance[Level];

    /// <summary>Footwork sloppiness, for the odd misstep in lane.</summary>
    internal float Clumsiness => Level switch { 0 => 0.16f, 1 => 0.06f, _ => 0f };

    /// <summary>How often an aimed attack is deliberately made to miss.</summary>
    internal float MistakeChance => BotSettings.Current.AimMistakeChance[Level];
}
