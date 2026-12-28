#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using Chronobreak.GameServer;

namespace Chronobreak.GameServerConsole.Logic
{
    /// <summary>
    /// Small client data changes the champion scripts rely on: Lux's E recast gets its own icon and tooltip and its
    /// range ring is lifted out of the ground, Amumu's Q shows a charge count, and Katarina's W daggers fly inside its
    /// real range. Running it again changes nothing.
    /// </summary>
    public static class ChampionClientFiles
    {
        private const int Vec3TenthsSection = 6;
        private const int Vec3FloatSection = 7;
        private const string LuxTooltip = "game_spell_tooltip_LuxLightstrikeToggle";
        private const string LuxTooltipSource = "game_spell_tooltip_LuxLightStrikeKugel";

        public static void Sync(string client)
        {
            string data = Path.Combine(client, "DATA");
            Update(Path.Combine(data, "Spells", "BandageToss.inibin"), BandageCharges);
            Update(Path.Combine(data, "Spells", "LuxLightstrikeToggle.inibin"), LuxRecast);
            Update(Path.Combine(data, "Particles", "LuxLightstrike_tar_green.troybin"), LuxRing);
            Update(Path.Combine(data, "Particles", "LuxLightstrike_tar_red.troybin"), LuxRing);
            Update(Path.Combine(data, "Particles", "katarina_W_cas.troybin"), KatarinaDaggers);
            Update(ClientText.MenuFile(client), LuxText);
        }

        private static void Update(string path, Func<byte[], byte[]> change)
        {
            if (!File.Exists(path))
            {
                return;
            }
            byte[] current = File.ReadAllBytes(path);
            byte[] updated = change(current);
            if (!current.SequenceEqual(updated))
            {
                File.WriteAllBytes(path, updated);
            }
        }

        /// <summary>The client only draws a charge count on a spell that has a maximum.</summary>
        public static byte[] BandageCharges(byte[] spell)
        {
            var file = InibinFile.Read(spell);
            file.Set(InibinFile.Hash("SpellData", "MaxAmmo"), "2");
            return file.Write();
        }

        /// <summary>The recast has the same icon and tooltip as the throw. The light mark it leaves is a clear second icon.</summary>
        public static byte[] LuxRecast(byte[] spell)
        {
            var file = InibinFile.Read(spell);
            foreach (string key in new[] { "InventoryIcon", "InventoryIcon1", "InventoryIcon2" })
            {
                file.Set(InibinFile.Hash("SpellData", key), "LuxIlluminatingFraulein.dds");
            }
            file.Set(InibinFile.Hash("SpellData", "DynamicTooltip"), LuxTooltip);
            return file.Write();
        }

        /// <summary>
        /// The ring lies 100 units below its effect, made for an orb in the air. The server places effects on the
        /// ground, which buries it. It also becomes as wide as the zone (350, not 300).
        /// </summary>
        public static byte[] LuxRing(byte[] effect)
        {
            var file = InibinFile.Read(effect);
            file.SetRaw(Vec3FloatSection, InibinFile.Hash("teamring", "p-postoffset"), Vec3(0f, 10f, 0f));
            file.SetRaw(Vec3FloatSection, InibinFile.Hash("teamring", "p-scale"), Vec3(350f, 0f, 0f));
            return file.Write();
        }

        /// <summary>
        /// The dagger ring is 217 wide, 65 off centre and was drawn 1.6 times as large, past the 375 the spell hits.
        /// </summary>
        public static byte[] KatarinaDaggers(byte[] effect)
        {
            var file = InibinFile.Read(effect);
            foreach (string mesh in new[] { "Dagger_Mesh", "DaggerMesh_Pirate", "DaggerMesh_Sand", "Dagger_Cyber", "Dagger_Mesh_XMas" })
            {
                uint scale = InibinFile.Hash(mesh, "p-scale");
                if (file.GetRaw(Vec3TenthsSection, scale) != null)
                {
                    file.SetRaw(Vec3TenthsSection, scale, new byte[] { 12, 15, 12 }); // 1.2, 1.5, 1.2
                }
            }
            return file.Write();
        }

        private static byte[] Vec3(float x, float y, float z) =>
            new[] { x, y, z }.SelectMany(BitConverter.GetBytes).ToArray();

        /// <summary>Adds the recast's tooltip after the throw's. Every other byte is kept.</summary>
        public static byte[] LuxText(byte[] menu)
        {
            string text = Encoding.Latin1.GetString(menu);
            int source = text.IndexOf($"tr \"{LuxTooltipSource}\"", StringComparison.Ordinal);
            int end = source < 0 ? -1 : text.IndexOf('\n', source);
            if (end < 0 || text.Contains($"tr \"{LuxTooltip}\"", StringComparison.Ordinal))
            {
                return menu;
            }
            string newLine = text[end - 1] == '\r' ? "\r\n" : "\n";
            return Encoding.Latin1.GetBytes(text.Insert(end + 1,
                $"tr \"{LuxTooltip}\" = \"<titleLeft>Lucent Singularity</titleLeft><titleRight>[@Hotkey@]</titleRight>" +
                $"<mainText>Activate again to detonate the zone.</mainText>\"{newLine}"));
        }
    }
}
