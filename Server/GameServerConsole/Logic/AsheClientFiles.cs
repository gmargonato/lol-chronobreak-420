#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chronobreak.GameServer;

namespace Chronobreak.GameServerConsole.Logic
{
    /// <summary>
    /// Ashe's E is a custom global line skillshot. The client draws its minimap/hover range indicator from its own
    /// AsheSpiritOfTheHawk.inibin, so this switches it from a circular area indicator to a global line indicator.
    /// </summary>
    public static class AsheClientFiles
    {
        public static void Sync(string client)
        {
            string path = Path.Combine(client, "DATA", "Characters", "Ashe", "Spells", "AsheSpiritOfTheHawk.inibin");
            if (!File.Exists(path))
            {
                return;
            }
            byte[] current = File.ReadAllBytes(path);
            byte[] updated = GlobalHawk(current);
            if (!current.SequenceEqual(updated))
            {
                File.WriteAllBytes(path, updated);
            }
        }

        /// <summary>Turns Ashe's E indicator into a global line skillshot matching EnchantedCrystalArrow.</summary>
        public static byte[] GlobalHawk(byte[] hawkInibin)
        {
            var file = InibinFile.Read(hawkInibin);
            void Set(string key, string value, string section = "SpellData") => file.Set(InibinFile.Hash(section, key), value);

            Set("CastRange", "25000");
            for (int level = 1; level <= 5; level++)
            {
                Set($"CastRange{level}", "25000");
            }
            Set("CastRangeDisplayOverride", "0");
            Set("TargettingType", "6");
            Set("LineWidth", "130");
            Set("LineMissileEndsAtTargetPoint", "0");
            Set("OT_DisplaysLineIndicator", "1", "OffsetTargeting");
            Set("OT_DisplaysAreaIndicator", "0", "OffsetTargeting");
            return file.Write();
        }
    }
}
