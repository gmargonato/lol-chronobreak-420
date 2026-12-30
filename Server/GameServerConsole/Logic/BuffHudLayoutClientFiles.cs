#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Chronobreak.GameServerConsole.Logic
{
    /// <summary>
    /// Moves all player buffs, counters, champion tracker passives, and debuffs into compact left-to-right rows
    /// hugging the center HUD (keeping ActiveItems untouched on the right):
    ///  - Row 1 (y=598.40, x=352..582): PositiveBuff0..7, left-to-right alongside ActiveItems (clears up to 3 items).
    ///  - Row 2 (y=566.40, x=352..582): NegativeBuff0..7, left-to-right directly above PositiveBuff0..7.
    ///  - Overflow: PositiveBuff8..11 sit at (y=566.40, x=582..698) and NegativeBuff8..11 at (y=534.40, x=582..698).
    ///  - Clears BuffData*ShowInTrackerUI in client .inibin files so former tracker passives join the same pool,
    ///    and removes CenterHUD_BuffGroupTracker.ini from ElementsListNormal/Flipped.ini.
    /// Original files are backed up once as *.original and Sync() is idempotent.
    /// </summary>
    public static class BuffHudLayoutClientFiles
    {
        private const int BitsSection = 5;
        private const string BackupSuffix = ".original";
        private static readonly uint ShowInTrackerUIHash = InibinFile.Hash("BuffData", "ShowInTrackerUI");
        private static readonly string[] InibinFolders = { "Spells", "Characters", "Items", "Shared" };
        private static readonly string[] PositiveFiles = { "LeftBuffGroupPositive.ini", "RightBuffGroupPositive.ini" };
        private static readonly string[] NegativeFiles = { "LeftBuffGroupNegative.ini", "RightBuffGroupNegative.ini" };
        private static readonly string[] ElementsLists = { "ElementsListNormal.ini", "ElementsListFlipped.ini" };

        // Normalized 1024x768 coordinates matching CenterHUD_BG HUDCenterUnderlay (x = 350.08..704.0).
        // Slots 0..7 share Row 1 with CenterHUD_ActiveItems (x = 595.20..696.32 for up to 3 items) and hug
        // LevelUpBar (top = 631.04). Overflow slots 8..11 step up one row on the right half so nothing overlaps.
        public const int SlotCount = 12;
        public const int PrimaryRowSlots = 8;
        public const float RowStartX = 352.0f;
        public const float SlotPitch = 28.8f;
        public const float RowStepY = 32.0f;
        public const float PositiveRowBorderY = 598.40f;
        public const float NegativeRowBorderY = 566.40f;

        public static float SlotBorderX(int slot) => RowStartX + slot * SlotPitch;
        public static float SlotBorderY(bool isPositive, int slot) =>
            (isPositive ? PositiveRowBorderY : NegativeRowBorderY) - (slot >= PrimaryRowSlots ? RowStepY : 0f);

        // Relative element layout inside each 28.16x28.16 border slot (matching stock LeftBuffGroup*.ini).
        private const float BorderSize = 28.16f;
        private const float IconOffset = 2.56f;
        private const float IconSize = 23.04f;
        private const float StackOffset = 13.44f;
        private const float StackWidth = 12.8f;
        private const float StackHeight = 25.6f;

        private const string CenterAnchor = "0.5,1";
        private const string CenterGroup = "CenterBuffs";
        private const string TrackerListEntry = "CenterHUD_BuffGroupTracker.ini";

        public static void Sync(string client)
        {
            string data = Path.Combine(client, "DATA");
            string hud = Path.Combine(data, "Menu", "HUD");
            string elements = Path.Combine(hud, "Elements");

            // 1. Disable BuffData*ShowInTrackerUI in all client .inibin files that set it to true.
            foreach (string folder in InibinFolders)
            {
                string dir = Path.Combine(data, folder);
                if (!Directory.Exists(dir))
                {
                    continue;
                }
                foreach (string path in Directory.EnumerateFiles(dir, "*.inibin", SearchOption.AllDirectories))
                {
                    if (!HasShowInTrackerTrue(path))
                    {
                        continue;
                    }
                    PatchFile(path, DisableShowInTracker);
                }
            }

            // 2. Relocate positive and negative buff groups to the center, both left-to-right.
            foreach (string name in PositiveFiles)
            {
                PatchFile(Path.Combine(elements, name), bytes => RelocateBuffGroup(bytes, isPositive: true));
            }
            foreach (string name in NegativeFiles)
            {
                PatchFile(Path.Combine(elements, name), bytes => RelocateBuffGroup(bytes, isPositive: false));
            }

            // 3. Remove the tracker UI element from active element lists (ActiveItems stays untouched on the right).
            foreach (string name in ElementsLists)
            {
                PatchFile(Path.Combine(hud, name), RemoveTrackerEntry);
            }
        }

        /// <summary>Restores backups written by Sync() (only files owned by this layout patch).</summary>
        public static void Restore(string client)
        {
            string data = Path.Combine(client, "DATA");
            string hud = Path.Combine(data, "Menu", "HUD");
            string elements = Path.Combine(hud, "Elements");

            foreach (string name in PositiveFiles.Concat(NegativeFiles))
            {
                RestoreIfExists(Path.Combine(elements, name));
            }
            foreach (string name in ElementsLists)
            {
                RestoreIfExists(Path.Combine(hud, name));
            }
            foreach (string folder in InibinFolders)
            {
                string dir = Path.Combine(data, folder);
                if (!Directory.Exists(dir))
                {
                    continue;
                }
                foreach (string backup in Directory.EnumerateFiles(dir, "*.inibin" + BackupSuffix, SearchOption.AllDirectories))
                {
                    if (!HasShowInTrackerTrue(backup))
                    {
                        continue;
                    }
                    string target = backup[..^BackupSuffix.Length];
                    File.WriteAllBytes(target, File.ReadAllBytes(backup));
                    File.Delete(backup);
                }
            }
        }

        /// <summary>Returns true if the version-2 .inibin explicitly stores BuffData*ShowInTrackerUI = true.</summary>
        public static bool HasShowInTrackerTrue(byte[] data)
        {
            if (data.Length < 5 || data[0] != 2)
            {
                return false;
            }
            int flags = BitConverter.ToUInt16(data, 3);
            if ((flags & (1 << BitsSection)) == 0)
            {
                return false;
            }
            try
            {
                byte[]? raw = InibinFile.Read(data).GetRaw(BitsSection, ShowInTrackerUIHash);
                return raw is { Length: > 0 } && (raw[0] & 1) != 0;
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }

        public static byte[] DisableShowInTracker(byte[] data)
        {
            var file = InibinFile.Read(data);
            byte[]? raw = file.GetRaw(BitsSection, ShowInTrackerUIHash);
            if (raw is not { Length: > 0 } || (raw[0] & 1) == 0)
            {
                return data;
            }
            file.SetRaw(BitsSection, ShowInTrackerUIHash, new byte[] { 0 });
            return file.Write();
        }

        public static byte[] RelocateBuffGroup(byte[] data, bool isPositive)
        {
            string text = Encoding.ASCII.GetString(data);
            string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            string prefix = isPositive ? "PositiveBuff" : "NegativeBuff";

            string[] lines = text.Split(newline);
            string? currentName = null;
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.StartsWith("///", StringComparison.Ordinal))
                {
                    currentName = null;
                    continue;
                }
                if (trimmed.StartsWith("Name:", StringComparison.Ordinal))
                {
                    currentName = trimmed["Name:".Length..].Trim();
                    continue;
                }
                if (currentName is null || !TryParseSlot(currentName, prefix, out string kind, out int slot))
                {
                    continue;
                }
                if (trimmed.StartsWith("Group:", StringComparison.Ordinal))
                {
                    lines[i] = $"Group: {CenterGroup}";
                }
                else if (trimmed.StartsWith("Anchor:", StringComparison.Ordinal))
                {
                    lines[i] = $"Anchor: {CenterAnchor}";
                }
                else if (trimmed.StartsWith("Rect:", StringComparison.Ordinal))
                {
                    lines[i] = FormatRect(kind, SlotBorderX(slot), SlotBorderY(isPositive, slot));
                }
            }
            return Encoding.ASCII.GetBytes(string.Join(newline, lines));
        }

        public static byte[] RemoveTrackerEntry(byte[] data)
        {
            string text = Encoding.ASCII.GetString(data);
            string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var kept = text.Split(newline)
                .Where(line => !line.Trim().Equals(TrackerListEntry, StringComparison.OrdinalIgnoreCase));
            return Encoding.ASCII.GetBytes(string.Join(newline, kept));
        }

        private static bool HasShowInTrackerTrue(string path)
        {
            try
            {
                using var fs = File.OpenRead(path);
                byte[] header = new byte[5];
                if (fs.Read(header, 0, 5) < 5 || header[0] != 2)
                {
                    return false;
                }
                int flags = BitConverter.ToUInt16(header, 3);
                if ((flags & (1 << BitsSection)) == 0)
                {
                    return false;
                }
                fs.Position = 0;
                byte[] full = new byte[fs.Length];
                fs.ReadExactly(full);
                return HasShowInTrackerTrue(full);
            }
            catch (IOException)
            {
                return false;
            }
        }

        private static bool TryParseSlot(string name, string prefix, out string kind, out int slot)
        {
            kind = "";
            slot = -1;
            Match m = Regex.Match(name, $@"^{Regex.Escape(prefix)}(Border|CooldownFX|Stack)?(\d+)$");
            if (!m.Success || !int.TryParse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out slot))
            {
                return false;
            }
            if (slot < 0 || slot >= SlotCount)
            {
                return false;
            }
            kind = m.Groups[1].Value;
            return true;
        }

        private static string FormatRect(string kind, float borderX, float borderY)
        {
            static string F(float v) => v.ToString("0.00", CultureInfo.InvariantCulture);
            return kind switch
            {
                "Border" => $"Rect: {F(borderX)},{F(borderY)} - {F(borderX + BorderSize)},{F(borderY + BorderSize)} / 1024x768",
                "Stack" => $"Rect: {F(borderX + StackOffset)},{F(borderY + StackOffset)} - {F(borderX + StackOffset + StackWidth)},{F(borderY + StackOffset + StackHeight)} / 1024x768",
                _ => $"Rect: {F(borderX + IconOffset)},{F(borderY + IconOffset)} - {F(borderX + IconOffset + IconSize)},{F(borderY + IconOffset + IconSize)} / 1024x768",
            };
        }

        private static void PatchFile(string path, Func<byte[], byte[]> patch)
        {
            if (!File.Exists(path))
            {
                return;
            }
            string backup = path + BackupSuffix;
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

        private static void RestoreIfExists(string path)
        {
            string backup = path + BackupSuffix;
            if (!File.Exists(backup))
            {
                return;
            }
            File.WriteAllBytes(path, File.ReadAllBytes(backup));
            File.Delete(backup);
        }
    }
}
