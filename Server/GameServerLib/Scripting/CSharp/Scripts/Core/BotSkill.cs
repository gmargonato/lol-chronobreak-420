namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>Execution tuning that is independent of a bot's personality and role.</summary>
internal sealed record BotSkill(float ReactionSeconds, int Level, float Dodge, float Combo)
{
    internal static BotSkill Expert { get; } = new(0f, 2, 0.88f, 1f);

    internal static BotSkill For(int level) => level switch
    {
        0 => new(0.18f, 0, 0.65f, 0.40f),
        1 => new(0.08f, 1, 0.78f, 0.73f),
        _ => Expert,
    };

    /// <summary>How often a minion's last hit is deliberately fumbled.</summary>
    internal float LastHitMistakeChance => BotSettings.Current.LastHitMistakeChance[Level];

    /// <summary>Footwork sloppiness, for the odd misstep in lane.</summary>
    internal float Clumsiness => Level switch { 0 => 0.16f, 1 => 0.06f, _ => 0f };

    /// <summary>How often an aimed attack is deliberately made to miss.</summary>
    internal float MistakeChance => BotSettings.Current.AimMistakeChance[Level];
}
