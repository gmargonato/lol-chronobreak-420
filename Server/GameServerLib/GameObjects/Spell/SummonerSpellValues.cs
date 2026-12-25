using System;

namespace Chronobreak.GameServer.GameObjects.SpellNS;

/// <summary>Patch 4.20 summoner spell numbers shared by the spell scripts and the bots.</summary>
public static class SummonerSpellValues
{
    /// <summary>Smite, or one of the spells a jungle item turns it into.</summary>
    public static bool IsSmite(string? spellName) => spellName?.ToLowerInvariant() is "summonersmite"
        or "s5_summonersmiteplayerganker" or "s5_summonersmiteduel" or "s5_summonersmitequick" or "itemsmiteaoe";

    private static readonly float[] _smiteDamage =
        [390, 410, 430, 450, 480, 510, 540, 570, 600, 640, 680, 720, 760, 800, 850, 900, 950, 1000];

    public static float SmiteDamage(int level) => _smiteDamage[Math.Clamp(level, 1, _smiteDamage.Length) - 1];
}
