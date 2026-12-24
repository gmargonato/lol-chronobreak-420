using System;
using System.Collections.Generic;

namespace Chronobreak.GameServer.Scripting.CSharp;

internal enum CombatStyle { Generic, Fighter, Marksman, Assassin, Tank, Enchanter }

/// <summary>Slot numbers follow the local 4.20 data (Q/W/E/R = 0/1/2/3).
/// Omitted offensive slots remain available to the ally and reactive defense paths.</summary>
internal sealed record ChampionKit(CombatStyle Style, int[] Offense, int[] Training,
    float Reserve, int SpikeLevel, float EscapeHealth)
{
    private static readonly ChampionKit Fallback = new(CombatStyle.Generic, [3, 0, 2, 1], [0, 2, 1], 0, 0, 0);
    private static readonly Dictionary<string, ChampionKit> Kits = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Garen"] = new(CombatStyle.Fighter, [3, 0, 2], [0, 2, 1], 0, 6, .30f),
        ["Ashe"] = new(CombatStyle.Marksman, [1, 3, 0], [1, 0, 2], .18f, 6, .38f),
        ["Katarina"] = new(CombatStyle.Assassin, [0, 2, 1, 3], [0, 1, 2], 0, 6, .35f),
        ["Malphite"] = new(CombatStyle.Tank, [3, 2, 0, 1], [0, 2, 1], .22f, 6, .28f),
        ["Janna"] = new(CombatStyle.Enchanter, [1, 0], [2, 1, 0], .30f, 3, .43f)
    };

    internal static ChampionKit For(string model) => Kits.GetValueOrDefault(model ?? "", Fallback);

    internal float OpeningBonus(int level, bool ultimateReady) =>
        SpikeLevel > 0 && level >= SpikeLevel && (SpikeLevel < 6 || ultimateReady)
            ? Style switch { CombatStyle.Tank => .14f, CombatStyle.Assassin => .12f,
                CombatStyle.Enchanter => .03f, _ => .07f } : 0;

    internal bool CanSpend(float current, float max, float cost, bool finishing) =>
        max <= 0 || (current - cost) / max >= (finishing ? 0 : Reserve);

    internal bool Escape(float hp, int enemies, int nearbyAllies, bool ultimateReady) =>
        enemies > 0 && hp < EscapeHealth && (enemies > nearbyAllies + 1 || Style switch
        {
            CombatStyle.Marksman or CombatStyle.Enchanter => nearbyAllies == 0,
            CombatStyle.Assassin or CombatStyle.Fighter => !ultimateReady,
            CombatStyle.Tank => nearbyAllies == 0 && !ultimateReady,
            _ => false
        });

    internal bool CanInitiate(int slot, float enemyHp, int backup, bool underTurret) => Style switch
    {
        CombatStyle.Fighter when slot == 3 => enemyHp <= .35f,
        CombatStyle.Assassin when slot == 2 => !underTurret && (enemyHp <= .5f || backup > 0),
        CombatStyle.Tank when slot == 3 => !underTurret && (enemyHp <= .4f || backup > 0),
        _ => true
    };
}
