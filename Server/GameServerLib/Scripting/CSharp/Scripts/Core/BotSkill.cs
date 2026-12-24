namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>Execution tuning that is independent of a bot's personality and role.</summary>
internal sealed record BotSkill(float ReactionSeconds, float Accuracy, float LastHitPrecision, float Dodge, float Combo)
{
    internal static BotSkill Expert { get; } = new(0f, 1f, 1f, 0.88f, 1f);

    internal static BotSkill For(int level) => level switch
    {
        0 => new(0.18f, 0.84f, 0.88f, 0.65f, 0.40f),
        1 => new(0.08f, 0.94f, 0.94f, 0.78f, 0.73f),
        _ => Expert,
    };

    internal float LastHitMargin => 0.98f * LastHitPrecision;
}
