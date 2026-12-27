#nullable enable
using System;
using System.IO;
using System.Linq;

namespace Chronobreak.GameServerConsole.Logic
{
    /// <summary>
    /// Patches the client's Blue and Red buff floor particles so they render at a fixed world-space size instead of
    /// scaling with champion model size, and brings Blue's ring size, ground height, and render pass in line with Red.
    /// Original files are backed up once as *.troybin.original before being modified.
    /// </summary>
    public static class BuffVisualClientFiles
    {
        private const int FloatSection = 1;
        private const int Vec3FloatSection = 7;

        public const string BlueBuffFile = "NeutralMonster_buf_blue_defense.troybin";
        public const string RedBuffFile = "NeutralMonster_buf_red_offense.troybin";

        // Blue sits slightly inside Red's (80, 80, 0) ring when a champion holds both buffs.
        public const float BlueGroundScale = 75f;
        // Match Red's stone-buff vertical offset (0, 10, 0) instead of floating at (0, 40, 0).
        public const float BlueStoneHeight = 10f;
        // When p-flexscale is 0 the client falls back to flexScale = 1.0 (equivalent to flex0 = 200 for
        // card-ground's original 0.005, vs flex0 = 250 for stone-buff's original 0.004). Rescale stone-buff
        // from 5 -> 4 (5 * 0.004 / 0.005) so the orbiting stones stay aligned on the floor ring.
        public const float StoneScale = 4f;

        public static void Sync(string client)
        {
            string particles = Path.Combine(client, "DATA", "Particles");
            PatchFile(Path.Combine(particles, BlueBuffFile), PatchBlue);
            PatchFile(Path.Combine(particles, RedBuffFile), PatchRed);
        }

        private static void PatchFile(string path, Func<byte[], byte[]> patch)
        {
            if (!File.Exists(path))
            {
                return;
            }
            string backup = path + ".original";
            byte[] current = File.ReadAllBytes(path);
            byte[] source = File.Exists(backup) ? File.ReadAllBytes(backup) : current;
            byte[] patched = patch(source);
            if (current.SequenceEqual(patched))
            {
                return;
            }
            if (!File.Exists(backup))
            {
                File.WriteAllBytes(backup, current);
            }
            File.WriteAllBytes(path, patched);
        }

        /// <summary>
        /// Disables per-champion scaling on Blue buff, calibrates stone-buff scale to (4, 4, 4), removes
        /// card-ground*pass ('200'), resizes the floor ring to (75, 75, 0), and lowers the orbiting stone height
        /// to (0, 10, 0).
        /// </summary>
        public static byte[] PatchBlue(byte[] data)
        {
            var file = InibinFile.Read(data);
            DisableChampionScaling(file);
            file.Remove(InibinFile.Hash("card-ground", "pass"));
            SetVec3Float(file, "card-ground", "p-scale", BlueGroundScale, BlueGroundScale, 0f);
            SetVec3Float(file, "stone-buff", "p-offset", 0f, BlueStoneHeight, 0f);
            return file.Write();
        }

        /// <summary>
        /// Disables per-champion scaling on Red buff and calibrates stone-buff scale to (4, 4, 4) while keeping
        /// Red's existing (80, 80, 0) ring size and (0, 10, 0) stone height.
        /// </summary>
        public static byte[] PatchRed(byte[] data)
        {
            var file = InibinFile.Read(data);
            DisableChampionScaling(file);
            return file.Write();
        }

        private static void DisableChampionScaling(InibinFile file)
        {
            SetFloat(file, "card-ground", "p-flexscale", 0f);
            SetFloat(file, "stone-buff", "p-flexscale", 0f);
            SetFloat(file, "stone-buff", "p-flexoffset", 0f);
            SetVec3Float(file, "stone-buff", "p-scale", StoneScale, StoneScale, StoneScale);
        }

        private static void SetFloat(InibinFile file, string section, string key, float value)
        {
            file.SetRaw(FloatSection, InibinFile.Hash(section, key), BitConverter.GetBytes(value));
        }

        private static void SetVec3Float(InibinFile file, string section, string key, float x, float y, float z)
        {
            byte[] bytes = new byte[12];
            BitConverter.TryWriteBytes(bytes.AsSpan(0, 4), x);
            BitConverter.TryWriteBytes(bytes.AsSpan(4, 4), y);
            BitConverter.TryWriteBytes(bytes.AsSpan(8, 4), z);
            file.SetRaw(Vec3FloatSection, InibinFile.Hash(section, key), bytes);
        }
    }
}
