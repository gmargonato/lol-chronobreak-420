using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>An ability that stays on until pressed again, and what keeps it worth paying for.</summary>
/// <param name="On">Whether it is on right now.</param>
/// <param name="Reach">How close an enemy must be for it to matter, from the caster or from where it was placed.</param>
/// <param name="Waves">Worth running for a minion wave too.</param>
/// <param name="Free">Costs nothing to leave on, so it is never switched off.</param>
/// <param name="CostsHealth">Paid with health instead of mana.</param>
public sealed record BotToggle(bool On, float Reach, bool Waves = false, bool Free = false, bool CostsHealth = false);

/// <summary>How an aimed ability arrives. Auto reads it from the spell data.</summary>
public enum BotShape
{
    Auto,
    Line,
    Ground,
    /// <summary>Mostly moves the caster, so it is not aimed like a shot.</summary>
    Dash,
}

/// <summary>Which units end a shot before it reaches the target.</summary>
public enum BotStops
{
    Nothing,
    Units,
    Champions,
}

/// <summary>
/// What really flies when an ability is pressed, where the spell's own data does not say: scripts often launch a
/// child spell with its own speed and reach, or apply the damage from a timer. Zero or null leaves it to the data.
/// </summary>
/// <param name="Missile">Child spell whose data describes the projectile.</param>
/// <param name="Range">Reach from the caster.</param>
/// <param name="Radius">Half width of a line, or radius of a ground area.</param>
/// <param name="Speed">Travel speed set by the script; <see cref="Instant"/> for none at all.</param>
/// <param name="Delay">Seconds between the wind-up (or arrival) and the damage, a child spell's own cast time included.</param>
/// <param name="Stops">What the script ends the shot on.</param>
/// <param name="Pierces">Units it passes through before stopping.</param>
/// <param name="Fan">Degrees to each side of the other shots fired with the centre one.</param>
/// <param name="Launch">How far ahead of the caster the shot starts.</param>
public sealed record BotShot(string? Missile = null, BotShape Shape = BotShape.Auto, float Range = 0, float Radius = 0,
    float Speed = 0, float Delay = 0, BotStops Stops = BotStops.Nothing, int Pierces = 0, float Fan = 0, float Launch = 0)
{
    public const float Instant = -1;
}

/// <summary>
/// What a champion script can tell the bot AI about an ability that its data does not say. Only bots read
/// these, so a human playing the champion is never affected.
/// </summary>
public interface IBotSpellHints
{
    /// <summary>
    /// Whether pressing this now on <paramref name="target"/> is worthwhile. Null leaves it to the generic rules,
    /// false refuses, and true also skips the generic "already active", "meant for enemies" and self-cast distance checks.
    /// The target is the caster itself when the bot only wants a defensive button.
    /// </summary>
    bool? BotWantsCast(AttackableUnit target);

    /// <summary>Set for a real on/off ability; null for everything else, whatever the data calls it.</summary>
    BotToggle? BotToggle { get; }

    /// <summary>True to press it as soon as it is ready, even outside a fight.</summary>
    bool BotKeepUp { get; }

    /// <summary>Reach to use instead of the data's range (0 = use the data). Also marks a directed channel the bot can aim.</summary>
    float BotRange { get; }

    /// <summary>Where to aim when "at the target" is wrong, such as a dash.</summary>
    Vector2? BotAim(AttackableUnit target);

    /// <summary>
    /// False for a second spell in a slot that is only cast when <see cref="BotWantsCast"/> says so, instead of
    /// being treated as a recast to set off near enemies.
    /// </summary>
    bool BotUsesRecast => true;

    /// <summary>How this aimed attack really flies. Setting it also marks the ability as one that hurts enemies.</summary>
    BotShot? BotShot => null;

    /// <summary>
    /// Whether casting this on an ally helps them, where the data cannot show it (an area, or a spell that also
    /// hurts enemies). Null leaves it to the data.
    /// </summary>
    bool? BotHelpsAllies => null;
}
