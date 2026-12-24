#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Chronobreak.GameServer;

namespace Chronobreak.GameServerConsole.Logic
{
    /// <summary>
    /// The game client takes a bot's loading screen name and summoner spells from its own files instead of the server,
    /// and only has them for the champions Riot released as bots. This installs them, in the unpacked client:
    ///  - DATA/Characters/X/Scripts/XBotSummonerSpellsCLASSIC.inibin with the spells the bot really has this match.
    ///    An original file is backed up once as *.inibin.original;
    ///  - a "game_bot_X" = "X Bot" line in the client's text file (<see cref="ClientText"/>) for champions without one.
    /// The bots also take that name on the server, so the loading screen, which shows the server's, matches the game.
    /// </summary>
    public static class BotClientFiles
    {
        // Hashed names of the SummonerSpell1 / SummonerSpell2 keys, one pair per bot difficulty section, in the
        // ascending order the format uses. They were read from the client's own files.
        private static readonly uint[] SpellKeys =
        {
            0x3E87325D, 0x3E87325E, 0x4B3F23BF, 0x4B3F23C0, 0x74E165E0, 0x74E165E1,
            0xA2334157, 0xA2334158, 0xD017B7DB, 0xD017B7DC, 0xE5F543FB, 0xE5F543FC
        };

        public static void Sync(string client, IEnumerable<PlayerConfig> players)
        {
            string data = Path.Combine(client, "DATA");
            var all = players.Where(p => p.IsBot).ToList();
            var bots = all.DistinctBy(p => p.Champion.ToLowerInvariant()).ToList();
            foreach (var bot in bots)
            {
                WriteSpells(data, bot);
            }
            string text = AddNames(client, bots);
            // The loading screen looks players up by name: with two "Lux Bot", both show the first one's skin and spells.
            // Trailing spaces keep the names different without showing.
            var used = players.Where(p => !p.IsBot).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var bot in all)
            {
                string name = ReadValue(text, $"game_bot_{bot.Champion}") ?? $"{bot.Champion} Bot";
                while (!used.Add(name))
                {
                    name += " ";
                }
                bot.Name = name;
            }
        }

        private static void WriteSpells(string data, PlayerConfig bot)
        {
            string character = Path.Combine(data, "Characters", bot.Champion);
            if (!Directory.Exists(character))
            {
                return;
            }
            string file = Path.Combine(character, "Scripts", $"{bot.Champion}BotSummonerSpellsCLASSIC.inibin");
            byte[] content = SpellFile(bot.Summoner1, bot.Summoner2);
            if (File.Exists(file))
            {
                byte[] current = File.ReadAllBytes(file);
                if (current.SequenceEqual(content))
                {
                    return;
                }
                // A file made here holds only two strings; Riot's repeat them, so they never look like ours.
                string backup = file + ".original";
                if (!File.Exists(backup) && !IsOurs(current))
                {
                    File.WriteAllBytes(backup, current);
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, content);
        }

        /// <summary>
        /// Builds a version 2 .inibin that only has strings: version, string block size, section flags (bit 12 = strings),
        /// key count, key hashes, string offsets, zero-terminated strings. All values are little endian.
        /// </summary>
        private static byte[] SpellFile(string spell1, string spell2)
        {
            byte[] first = Encoding.ASCII.GetBytes(spell1 + "\0");
            byte[] second = Encoding.ASCII.GetBytes(spell2 + "\0");
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write((byte)2);
            writer.Write((ushort)(first.Length + second.Length));
            writer.Write((ushort)(1 << 12));
            writer.Write((ushort)SpellKeys.Length);
            foreach (uint key in SpellKeys)
            {
                writer.Write(key);
            }
            for (int i = 0; i < SpellKeys.Length; i++)
            {
                writer.Write((ushort)(i % 2 == 0 ? 0 : first.Length));
            }
            writer.Write(first);
            writer.Write(second);
            writer.Flush();
            return stream.ToArray();
        }

        private static bool IsOurs(byte[] file)
        {
            int strings = 7 + SpellKeys.Length * 6;
            return file.Length > strings && BitConverter.ToUInt16(file, 5) == SpellKeys.Length && file.Skip(strings).Count(b => b == 0) == 2;
        }

        private static string AddNames(string client, List<PlayerConfig> bots)
        {
            string menu = ClientText.MenuFile(client);
            var encoding = Encoding.GetEncoding(28591); // keep unrelated localization bytes untouched
            string original = encoding.GetString(File.ReadAllBytes(menu));
            string text = original;
            foreach (var bot in bots)
            {
                string key = $"game_bot_{bot.Champion}";
                if (text.Contains($"tr \"{key}\" ", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                string name = ReadValue(text, $"game_character_displayname_{bot.Champion}") ?? bot.Champion;
                text = BotBuffHud.SetLine(text, key, $"tr \"{key}\" = \"{name} Bot\"");
            }
            if (text == original)
            {
                return text;
            }
            string backup = menu + ".botbuff.original";
            if (!File.Exists(backup))
            {
                File.Copy(menu, backup);
            }
            File.WriteAllBytes(menu, encoding.GetBytes(text));
            return text;
        }

        private static string? ReadValue(string text, string key)
        {
            string start = $"tr \"{key}\" = \"";
            int at = text.IndexOf(start, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                return null;
            }
            at += start.Length;
            int end = text.IndexOf('"', at);
            return end < 0 ? null : text[at..end];
        }
    }
}
