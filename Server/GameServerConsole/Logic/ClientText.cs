#nullable enable
using System;
using System.IO;
using System.Linq;

namespace Chronobreak.GameServerConsole.Logic
{
    /// <summary>
    /// Finds the text file the game client really reads. There is one per language (DATA/menu/fontconfig_en_US.txt,
    /// fontconfig_en_GB.txt...) and DATA/cfg/defaults/locale.cfg picks it, so changes to any other one never show up.
    /// </summary>
    public static class ClientText
    {
        private const string Default = "en_US";

        public static string MenuFile(string client)
        {
            string data = Path.Combine(client, "DATA");
            string menu = Path.Combine(data, "menu", $"fontconfig_{Locale(data)}.txt");
            return File.Exists(menu) ? menu : Path.Combine(data, "menu", $"fontconfig_{Default}.txt");
        }

        private static string Locale(string data)
        {
            const string key = "LanguageLocaleRegion=";
            // A locale.cfg next to the user's settings wins over the default one.
            string? line = new[] { Path.Combine(data, "cfg", "locale.cfg"), Path.Combine(data, "cfg", "defaults", "locale.cfg") }
                .Where(File.Exists)
                .SelectMany(File.ReadLines)
                .Select(l => l.Trim())
                .FirstOrDefault(l => l.StartsWith(key, StringComparison.OrdinalIgnoreCase));
            string locale = line?[key.Length..].Trim() ?? "";
            return locale == "" ? Default : locale;
        }
    }
}
