#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chronobreak.GameServer;

namespace Chronobreak.GameServerConsole.Logic
{
    /// <summary>
    /// Olaf's Q holds a second spell, OlafAxeRecall, while his axe lies on the ground (see his spell scripts). The
    /// client needs that spell's data: it is made here from the player's own OlafAxeThrowCast, as a free self cast.
    /// No original file is changed.
    /// </summary>
    public static class OlafClientFiles
    {
        public static void Sync(string client, IEnumerable<PlayerConfig> players)
        {
            if (!players.Any(p => p.Champion.Equals("Olaf", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }
            string spells = Path.Combine(client, "DATA", "Characters", "Olaf", "Spells");
            string source = Path.Combine(spells, "OlafAxeThrowCast.inibin");
            if (!File.Exists(source))
            {
                return;
            }
            byte[] content = SelfRecall(File.ReadAllBytes(source));
            string target = Path.Combine(spells, "OlafAxeRecall.inibin");
            if (!File.Exists(target) || !File.ReadAllBytes(target).SequenceEqual(content))
            {
                File.WriteAllBytes(target, content);
            }
        }

        /// <summary>The throw's data turned into the recall's: cast on oneself, free, no cooldown, nothing to aim.</summary>
        public static byte[] SelfRecall(byte[] throwCast)
        {
            var file = InibinFile.Read(throwCast);
            void Set(string key, string value, string section = "SpellData") => file.Set(InibinFile.Hash(section, key), value);

            Set("TargettingType", "0");
            Set("AlternateName", "OlafAxeRecall");
            for (int level = 1; level <= 6; level++)
            {
                Set($"ManaCost{level}", "0");
                Set($"Cooldown{level}", "0");
            }
            Set("Cooldown", "0");
            Set("LineWidth", "0");
            Set("LineMissileEndsAtTargetPoint", "0");
            Set("CastRadius", "0");
            Set("MissileEffect", "");
            Set("OT_DisplaysLineIndicator", "0", "OffsetTargeting");
            Set("OT_DisplaysAreaIndicator", "0", "OffsetTargeting");
            return file.Write();
        }
    }
}
