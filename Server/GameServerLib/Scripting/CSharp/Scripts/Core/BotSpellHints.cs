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
}
