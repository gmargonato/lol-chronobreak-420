using System;
using System.IO;
using System.Linq;
using System.Text;
using Chronobreak.GameServer;

namespace Chronobreak.GameServerConsole.Logic
{
    /// <summary>
    /// Makes the game client able to show the bot handicap buff ("aiBuffs" in GameInfo.json). The client only draws a
    /// buff icon and tooltip for buffs it has data for, so this installs, in the unpacked client:
    ///  - DATA/Spells/BotAdvantage.luaobj: a copy of the client's own ARAMPassiveBonuses buff definition with its icon
    ///    and name swapped (the Lua bytecode strings are rewritten with correct length prefixes);
    ///  - a "game_buff_tooltip_BotAdvantage" line in the client's text file (<see cref="ClientText"/>) listing the active bonuses.
    /// Both are refreshed on every launch, so the tooltip always matches the current GameInfo.json numbers.
    /// The original text file is backed up once as *.txt.botbuff.original.
    /// </summary>
    public static class BotBuffHud
    {
        private const string Template = "ARAMPassiveBonuses.luaobj";
        private const string TemplateIcon = "MurderBridgeAura.dds";
        private const string TemplateName = "MurderBridgeBuff";
        private const string Icon = "Blitzcrank_Overdrive.dds";

        public static void Sync(string client, BotBuffConfig buffs)
        {
            string data = Path.Combine(client, "DATA");
            string spells = Path.Combine(data, "Spells");

            // 1. Buff definition (icon + name), built from the client's own template.
            byte[] template = File.ReadAllBytes(Path.Combine(spells, Template));
            byte[] luaobj = ReplaceLuaString(template, TemplateIcon, Icon);
            luaobj = ReplaceLuaString(luaobj, TemplateName, BotBuffConfig.IconBuffName);
            string target = Path.Combine(spells, BotBuffConfig.IconBuffName + ".luaobj");
            if (!File.Exists(target) || !File.ReadAllBytes(target).SequenceEqual(luaobj))
            {
                File.WriteAllBytes(target, luaobj);
            }

            // 2. Tooltip text with the current numbers.
            string menu = ClientText.MenuFile(client);
            string backup = menu + ".botbuff.original";
            if (!File.Exists(backup))
            {
                File.Copy(menu, backup);
            }
            var encoding = Encoding.GetEncoding(28591); // keep unrelated localization bytes untouched
            string text = encoding.GetString(File.ReadAllBytes(menu));
            string key = $"game_buff_tooltip_{BotBuffConfig.IconBuffName}";
            string value = "<titleLeft>Bot Advantage</titleLeft><mainText>This bot plays with a handicap bonus:<br>" +
                           buffs.DescribeForTooltip().Replace("\"", "'") +
                           "</mainText><postScriptLeft>Set in GameInfo.json (aiBuffs)</postScriptLeft>";
            string newLine = $"tr \"{key}\" = \"{value}\"";
            string updated = SetLine(text, key, newLine);
            if (updated != text)
            {
                File.WriteAllBytes(menu, encoding.GetBytes(updated));
            }
        }

        /// <summary>Replaces or appends the fontconfig line for <paramref name="key"/>.</summary>
        internal static string SetLine(string text, string key, string line)
        {
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            var lines = text.Split(newline).ToList();
            int index = lines.FindIndex(l => l.StartsWith($"tr \"{key}\" "));
            if (index >= 0)
            {
                lines[index] = line;
            }
            else
            {
                // Insert before a trailing empty line, if any, so the file keeps its ending.
                int at = lines.Count > 0 && lines[^1].Length == 0 ? lines.Count - 1 : lines.Count;
                lines.Insert(at, line);
            }
            return string.Join(newline, lines);
        }

        /// <summary>
        /// Replaces a string constant in Lua 5.1 bytecode. Strings are stored as a size_t length (including the
        /// terminating zero) followed by the bytes; nothing else in the chunk points at byte offsets, so the length
        /// may change.
        /// </summary>
        private static byte[] ReplaceLuaString(byte[] chunk, string from, string to)
        {
            if (chunk.Length < 12 || chunk[0] != 0x1B || chunk[1] != (byte)'L' || chunk[4] != 0x51)
            {
                throw new InvalidDataException("Unexpected Lua bytecode header in the client's buff template.");
            }
            int sizeT = chunk[8];
            bool little = chunk[6] == 1;
            byte[] Encode(string s)
            {
                byte[] str = Encoding.ASCII.GetBytes(s);
                byte[] len = new byte[sizeT];
                long n = str.Length + 1;
                for (int i = 0; i < sizeT; i++)
                {
                    len[little ? i : sizeT - 1 - i] = (byte)(n >> (8 * i));
                }
                return len.Concat(str).Concat(new byte[] { 0 }).ToArray();
            }
            byte[] old = Encode(from);
            int at = IndexOf(chunk, old);
            if (at < 0 || IndexOf(chunk, old, at + 1) >= 0)
            {
                throw new InvalidDataException($"String \"{from}\" not found exactly once in the client's buff template.");
            }
            return chunk.Take(at).Concat(Encode(to)).Concat(chunk.Skip(at + old.Length)).ToArray();
        }

        private static int IndexOf(byte[] haystack, byte[] needle, int start = 0)
        {
            for (int i = start; i <= haystack.Length - needle.Length; i++)
            {
                if (haystack.AsSpan(i, needle.Length).SequenceEqual(needle))
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
