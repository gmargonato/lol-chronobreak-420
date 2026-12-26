using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Enums;
using static Check;

/// <summary>The game's own rule: no ability of any champion has a cooldown above 60 seconds.</summary>
internal static class WireCooldownTests
{
    // Not playable yet, but the rules cover them too.
    private static readonly string[] Disabled =
    [
        "Braum", "Darius", "Elise", "Gnar", "Hecarim", "Jayce", "Kalista", "Khazix", "Lissandra", "Lucian", "Lulu",
        "Nautilus", "Quinn", "Rengar", "Thresh", "Varus", "Vi", "Yasuo", "Zac", "Ziggs", "Zyra"
    ];

    public static void Run()
    {
        string root = Directory.GetCurrentDirectory();
        while (!Directory.Exists(Path.Combine(root, "Server", "Content", "GameClient"))) root = Path.GetDirectoryName(root)!;
        var names = Directory.GetDirectories(Path.Combine(root, "Server", "Content", "Chronobreak-Scripts", "Characters"))
            .Select(d => Path.GetFileName(d)!)
            .Where(n => !n.StartsWith("Sru_", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("Asc"))
            .Union(Disabled).ToList();
        That(names.Count >= 122, $"The cooldown check covers the whole roster ({names.Count})");

        _ = new WireSim(names.Select(n => (n, "BLUE")).ToArray());
        NoAbilityAboveSixtySeconds();
    }

    private static void NoAbilityAboveSixtySeconds()
    {
        foreach (var champion in WireSim.Champions)
        {
            for (int slot = 0; slot < (int)SpellSlotType.BasicAttackNormalSlots; slot++)
            {
                if (champion.Spells[slot] is not { IsChampionAbility: true } spell) continue;
                for (int level = 0; level <= 5; level++)
                {
                    That(spell.GetCooldown(level) <= 60, $"{champion.Model} {spell.SpellName} rank {level} has a {spell.GetCooldown(level)} s cooldown");
                }
            }
            champion.Spells[3].SetCooldown(200);
            That(champion.Spells[3].CurrentCooldown <= 60, $"A script cannot give {champion.Model}'s R more than 60 s");
        }
        var flash = WireSim.Champion("Annie").Spells[(int)SpellSlotType.SummonerSpellSlots + 1];
        That(flash.Cooldown > 60, "Summoner spells keep their own cooldown");
    }
}
