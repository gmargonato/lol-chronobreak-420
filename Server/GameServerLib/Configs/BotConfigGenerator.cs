using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Chronobreak.GameServer.Logging;
using GameServerCore.Enums;
using log4net;

namespace Chronobreak.GameServer;

/// <summary>
/// Role a bot plays. Lane bots (Top/Mid/Adc/Support) walk a lane; Jungle has no lane AI yet.
/// </summary>
public enum BotRole
{
    Top,
    Mid,
    Adc,
    Support,
    Jungle
}

/// <summary>
/// Fills in everything a bot entry in GameInfo.json leaves out (name, icon, rank, skin, summoner spells,
/// runes, masteries, blowfish key) from its champion and role, so a bot only needs champion, team and lane.
/// Values written explicitly in GameInfo.json always win.
/// </summary>
internal static class BotConfigGenerator
{
    private static readonly ILog _logger = LoggerProvider.GetLogger();

    private static readonly string[] Names =
    [
        "Ironclad", "Night Owl", "Sunforge", "Quiet Storm", "Red Lantern", "Paper Tiger", "Glass Cannon",
        "Old Oak", "Swift Heron", "Grey Warden", "Lucky Seven", "Copper Fox", "Wandering Bard", "Frostbite",
        "Ember Heart", "Stone Wall", "Velvet Blade", "High Tide", "Sky Pilot", "Dust Devil", "Lone Wolf",
        "Morning Star", "Black Pepper", "Tin Soldier", "River Rat", "Brass Monkey", "Wild Card", "Iron Lotus",
        "Silver Spoon", "Last Light", "Thunder Bay", "Cold Brew", "Grand Slam", "Blue Moon", "Rusty Nail"
    ];

    private static readonly string[] Ranks = ["BRONZE", "SILVER", "GOLD", "PLATINUM", "DIAMOND", "MASTER", "CHALLENGER"];

    // Every bot always has Flash; the second summoner spell is picked at random from its role's list.
    // SummonerDot is Ignite.
    private static readonly Dictionary<BotRole, string[]> SecondSummoner = new()
    {
        [BotRole.Top] = ["SummonerDot", "SummonerTeleport"],
        [BotRole.Mid] = ["SummonerDot"],
        [BotRole.Adc] = ["SummonerHeal", "SummonerBarrier"],
        [BotRole.Support] = ["SummonerHeal", "SummonerDot", "SummonerExhaust"],
        [BotRole.Jungle] = ["SummonerSmite"],
    };

    private enum Build
    {
        Physical,
        Magic,
        Tank,
        Support,
        Jungle
    }

    // 4.20 tier-3 runes. Slots 1-9 marks (red), 10-18 seals (yellow), 19-27 glyphs (blue), 28-30 quintessences (black).
    // Each slot group picks one option from its list.
    private static readonly Dictionary<Build, int[][]> RunePages = new()
    {
        //                     marks                  seals            glyphs                 quints
        [Build.Physical] = [[5245, 5253], [5317], [5289, 5290], [5335, 5343]],
        [Build.Magic] = [[5273], [5317, 5316], [5297, 5298, 5289], [5357]],
        [Build.Tank] = [[5245, 5253], [5317, 5316], [5289, 5290], [5345, 5347, 5335]],
        [Build.Support] = [[5245, 5273], [5317, 5403], [5289], [5365, 5367]],
        [Build.Jungle] = [[5247, 5245], [5317], [5289], [5365, 5335]],
    };

    // 4.20 mastery pages (id -> rank). Tree rows unlock every 4 points; each page is a legal 30-point page.
    private static readonly Dictionary<int, int> OffensePhysical21 = new()
    {
        [4111] = 1, [4112] = 3, [4114] = 1, [4122] = 3, [4124] = 1, [4132] = 1, [4134] = 3,
        [4142] = 3, [4151] = 1, [4152] = 3, [4162] = 1,
    };
    private static readonly Dictionary<int, int> OffenseMagic21 = new()
    {
        [4111] = 1, [4113] = 4, [4121] = 1, [4123] = 3, [4133] = 1, [4134] = 3,
        [4143] = 3, [4144] = 1, [4152] = 3, [4162] = 1,
    };
    private static readonly Dictionary<int, int> OffenseTank9 = new()
    {
        [4111] = 1, [4112] = 4, [4122] = 3, [4124] = 1,
    };
    private static readonly Dictionary<int, int> DefensePhysical9 = new()
    {
        [4211] = 2, [4213] = 2, [4221] = 1, [4222] = 3, [4232] = 1,
    };
    private static readonly Dictionary<int, int> DefenseMagic9 = new()
    {
        [4212] = 2, [4213] = 2, [4221] = 1, [4222] = 3, [4232] = 1,
    };
    private static readonly Dictionary<int, int> DefenseTank21 = new()
    {
        [4211] = 2, [4213] = 2, [4221] = 1, [4222] = 3, [4231] = 1, [4232] = 3,
        [4241] = 3, [4243] = 1, [4251] = 1, [4252] = 3, [4262] = 1,
    };
    private static readonly Dictionary<int, int> UtilitySupport21 = new()
    {
        [4312] = 4, [4322] = 3, [4324] = 1, [4331] = 3, [4334] = 1,
        [4342] = 1, [4343] = 1, [4344] = 2, [4352] = 1, [4353] = 3, [4362] = 1,
    };

    private static Dictionary<int, int>[] MasteryPage(Build build, Random rng) => build switch
    {
        Build.Physical => [OffensePhysical21, DefensePhysical9],
        Build.Magic => [OffenseMagic21, DefenseMagic9],
        Build.Tank => rng.Next(2) == 0 ? [OffenseTank9, DefenseTank21] : [OffensePhysical21, DefensePhysical9],
        Build.Support => [DefenseMagic9, UtilitySupport21],
        Build.Jungle => rng.Next(2) == 0 ? [OffensePhysical21, DefensePhysical9] : [OffenseTank9, DefenseTank21],
        _ => [OffensePhysical21, DefensePhysical9]
    };

    /// <summary>
    /// Completes every bot in <paramref name="players"/>. <paramref name="seed"/> makes the result reproducible.
    /// </summary>
    internal static void Complete(List<PlayerConfig> players, string contentPath, int? seed)
    {
        var bots = players.Where(p => p.IsBot).ToList();
        if (bots.Count == 0)
        {
            return;
        }

        int usedSeed = seed ?? RandomNumberGenerator.GetInt32(int.MaxValue);
        var rng = new Random(usedSeed);

        var usedNames = new HashSet<string>(players.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var bot in bots)
        {
            var champion = ReadChampionInfo(contentPath, bot.Champion);
            Build build = PickBuild(bot.Role, champion);

            if (!bot.Has("name"))
            {
                var free = Names.Where(n => !usedNames.Contains(n)).ToArray();
                bot.Name = free.Length > 0 ? free[rng.Next(free.Length)] : $"Bot {usedNames.Count + 1}";
            }
            usedNames.Add(bot.Name);

            if (!bot.Has("icon")) bot.Icon = rng.Next(0, 29);
            if (!bot.Has("rank")) bot.Rank = Ranks[rng.Next(Ranks.Length)];
            if (!bot.Has("ribbon")) bot.Ribbon = 2;
            if (!bot.Has("skin")) bot.Skin = (short)champion.Skins[rng.Next(champion.Skins.Count)];
            // Summoner spells: Flash always, plus one from the role's list. Junglers always take Smite.
            // A non-Flash spell written in GameInfo.json (summoner1 or summoner2) is kept as the second spell.
            string? requested = new[] { bot.Has("summoner2") ? bot.Summoner2 : null, bot.Has("summoner1") ? bot.Summoner1 : null }
                .FirstOrDefault(s => !string.IsNullOrEmpty(s) && !s.Equals("SummonerFlash", StringComparison.OrdinalIgnoreCase));
            var options = SecondSummoner[bot.Role];
            bot.Summoner1 = "SummonerFlash";
            bot.Summoner2 = bot.Role == BotRole.Jungle ? "SummonerSmite" : requested ?? options[rng.Next(options.Length)];
            foreach (string warning in bot.ConfigWarnings)
            {
                _logger.Warn($"Bot {bot.Champion}: {warning}.");
            }
            if (!bot.Has("runes")) bot.Runes = MakeRunes(build, rng);
            if (!bot.Has("talents"))
            {
                bot.Talents = MasteryPage(build, rng).SelectMany(t => t).ToDictionary(kv => kv.Key, kv => kv.Value);
            }
            if (!bot.Has("blowfishKey"))
            {
                // Bots never connect, but the server still builds a cipher for every player slot.
                bot.BlowfishKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
            }

            _logger.Debug($"Bot {bot.Name}: {bot.Champion} {bot.Team} {bot.Role} (lane {bot.Lane}), skin {bot.Skin}, " +
                          $"{bot.Summoner1}+{bot.Summoner2}, {build} runes/masteries");
        }

        _logger.Info($"Bots (seed {usedSeed}):");
        LogTeamLine("Blue", bots.Where(b => b.Team == TeamId.TEAM_ORDER));
        LogTeamLine("Red ", bots.Where(b => b.Team == TeamId.TEAM_CHAOS));
    }

    private static void LogTeamLine(string label, IEnumerable<PlayerConfig> teamBots)
    {
        var ordered = teamBots.OrderBy(b => RoleOrder(b.Role)).ToList();
        if (ordered.Count == 0)
        {
            return;
        }
        string summary = string.Join(", ", ordered.Select(b => $"{b.Champion} ({ShortRole(b.Role)}, skin {b.Skin})"));
        _logger.Info($"  {label}: {summary}");
    }

    private static int RoleOrder(BotRole role) => role switch
    {
        BotRole.Top => 0,
        BotRole.Jungle => 1,
        BotRole.Mid => 2,
        BotRole.Adc => 3,
        BotRole.Support => 4,
        _ => 5
    };

    private static string ShortRole(BotRole role) => role switch
    {
        BotRole.Top => "Top",
        BotRole.Jungle => "Jg",
        BotRole.Mid => "Mid",
        BotRole.Adc => "Adc",
        BotRole.Support => "Supp",
        _ => role.ToString()
    };

    private static Dictionary<int, int> MakeRunes(Build build, Random rng)
    {
        var groups = RunePages[build];
        int[] slotsPerGroup = [9, 9, 9, 3];
        var runes = new Dictionary<int, int>();
        int slot = 1;
        for (int g = 0; g < groups.Length; g++)
        {
            int rune = groups[g][rng.Next(groups[g].Length)];
            for (int i = 0; i < slotsPerGroup[g]; i++)
            {
                runes[slot++] = rune;
            }
        }
        return runes;
    }

    private static Build PickBuild(BotRole role, ChampionInfo champion)
    {
        if (role == BotRole.Support) return Build.Support;
        if (role == BotRole.Jungle) return Build.Jungle;
        if (champion.IsMage) return Build.Magic;
        if (champion.IsTank && role == BotRole.Top) return Build.Tank;
        return Build.Physical;
    }

    private sealed class ChampionInfo
    {
        public bool IsMage;
        public bool IsTank;
        public bool IsAssassin;
        public List<int> Skins = [0];
    }

    private static ChampionInfo ReadChampionInfo(string contentPath, string champion)
    {
        string dir = Path.Combine(contentPath, "DATA", "Characters", champion);
        string ini = Path.Combine(dir, champion + ".ini");
        if (!File.Exists(ini))
        {
            throw new FileNotFoundException($"Bot champion \"{champion}\" was not found at {ini}. Check the champion name in GameInfo.json.");
        }

        string text = File.ReadAllText(ini);
        string tags = string.Join(",",
            Regex.Matches(text, @"^(?:Roles|SearchTags)\s*=\s*""?([^""\r\n]*)""?", RegexOptions.Multiline)
                 .Select(m => m.Groups[1].Value)).ToUpperInvariant();

        var info = new ChampionInfo
        {
            IsMage = tags.Contains("MAGE"),
            IsTank = tags.Contains("TANK") || tags.Contains("FIGHTER"),
            IsAssassin = tags.Contains("ASSASSIN"),
        };

        string skinsDir = Path.Combine(dir, "Skins");
        if (Directory.Exists(skinsDir))
        {
            foreach (var skin in Directory.EnumerateDirectories(skinsDir))
            {
                var m = Regex.Match(Path.GetFileName(skin), @"^Skin(\d+)$", RegexOptions.IgnoreCase);
                if (m.Success && int.TryParse(m.Groups[1].Value, out int id) && id > 0 && !info.Skins.Contains(id))
                {
                    info.Skins.Add(id);
                }
            }
        }
        return info;
    }
}
