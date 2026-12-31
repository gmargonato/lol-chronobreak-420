using System;

namespace Chronobreak.GameServer.Scripting.CSharp;

internal enum CombatStyle { Generic, Fighter, Marksman, Assassin, Tank, Enchanter, Mage }

/// <summary>Slot numbers follow the local 4.20 data (Q/W/E/R = 0/1/2/3).
/// Omitted offensive slots remain available to the ally and reactive defense paths.
/// Per-champion values live in each champion's CharScript via <see cref="IBotChampionGuide"/>.</summary>
internal sealed record ChampionKit(CombatStyle Style, int[] Offense, int[] Training,
    float Reserve, int SpikeLevel, float EscapeHealth)
{
    internal static readonly ChampionKit Fallback = new(CombatStyle.Generic, [3, 0, 2, 1], [0, 2, 1], 0, 0, 0);

    internal static ChampionKit For(string? model) => Fallback;

    internal float OpeningBonus(int level, bool ultimateReady) =>
        SpikeLevel > 0 && level >= SpikeLevel && (SpikeLevel < 6 || ultimateReady)
            ? Style switch { CombatStyle.Tank => .14f, CombatStyle.Assassin => .12f,
                CombatStyle.Enchanter => .03f, _ => .07f } : 0;

    internal bool CanSpend(float current, float max, float cost, bool finishing) =>
        max <= 0 || (current - cost) / max >= (finishing ? 0 : Reserve);

    internal bool Escape(float hp, int enemies, int nearbyAllies, bool ultimateReady) =>
        enemies > 0 && hp < EscapeHealth && (enemies > nearbyAllies + 1 || Style switch
        {
            CombatStyle.Marksman or CombatStyle.Enchanter or CombatStyle.Mage => nearbyAllies == 0,
            CombatStyle.Assassin or CombatStyle.Fighter => !ultimateReady,
            CombatStyle.Tank => nearbyAllies == 0 && !ultimateReady,
            _ => false
        });

    internal bool CanInitiate(int slot, BotIntent intent, float enemyHp, int backup, bool underTurret)
    {
        if (intent.HasFlag(BotIntent.Finisher)
            && !intent.HasFlag(BotIntent.Engage)
            && !intent.HasFlag(BotIntent.HardCC)
            && !intent.HasFlag(BotIntent.Poke)
            && !intent.HasFlag(BotIntent.WaveClear))
        {
            return enemyHp <= (Style == CombatStyle.Assassin ? .45f : .35f);
        }

        return Style switch
        {
            CombatStyle.Assassin when intent.HasFlag(BotIntent.GapClose) => !underTurret && (enemyHp <= .5f || backup > 0),
            CombatStyle.Tank when slot == 3 && (intent.HasFlag(BotIntent.Engage) || intent.HasFlag(BotIntent.GapClose)) => !underTurret && (enemyHp <= .4f || backup > 0),
            _ => true
        };
    }
}
