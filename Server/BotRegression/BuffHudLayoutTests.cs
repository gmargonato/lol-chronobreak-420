using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Chronobreak.GameServerConsole.Logic;
using static Check;

/// <summary>
/// Verifies unified center buff HUD layout patching: ShowInTrackerUI disabling, left-to-right relocation of both
/// positive and negative buff groups above ActiveItems, removal of CenterHUD_BuffGroupTracker.ini from element
/// lists (keeping CenterHUD_ActiveItems.ini), and Sync()/Restore() idempotency.
/// </summary>
internal static class BuffHudLayoutTests
{
    private static readonly uint ShowInTrackerHash = InibinFile.Hash("BuffData", "ShowInTrackerUI");
    private static readonly uint TooltipHash = InibinFile.Hash("BuffData", "DisplayName");

    public static void Run()
    {
        VerifyInibinPatching();
        VerifyHudIniRelocation();
        VerifyElementsListPatching();
        VerifySyncAndRestoreLifecycle();

        string client = ClientDeploy();
        string cardmaster = Path.Combine(client, "DATA", "Spells", "CardmasterStack.inibin");
        if (File.Exists(cardmaster))
        {
            byte[] orig = ReadOriginal(cardmaster);
            That(BuffHudLayoutClientFiles.HasShowInTrackerTrue(orig),
                "[client] Original CardmasterStack.inibin has ShowInTrackerUI = true.");
            byte[] patched = BuffHudLayoutClientFiles.DisableShowInTracker(orig);
            That(!BuffHudLayoutClientFiles.HasShowInTrackerTrue(patched),
                "[client] Patched CardmasterStack.inibin disables ShowInTrackerUI.");
            That(BuffHudLayoutClientFiles.DisableShowInTracker(patched).SequenceEqual(patched),
                "[client] DisableShowInTracker is idempotent on CardmasterStack.inibin.");
        }
    }

    private static void VerifyInibinPatching()
    {
        byte[] trackerTrue = MakeInibin(showInTracker: true);
        That(BuffHudLayoutClientFiles.HasShowInTrackerTrue(trackerTrue), "Detects ShowInTrackerUI = true.");

        byte[] patched = BuffHudLayoutClientFiles.DisableShowInTracker(trackerTrue);
        That(!BuffHudLayoutClientFiles.HasShowInTrackerTrue(patched), "Clears ShowInTrackerUI to false.");
        That(InibinFile.Read(patched).GetString(TooltipHash) == "TestTooltip", "Preserves unrelated string keys.");
        That(BuffHudLayoutClientFiles.DisableShowInTracker(patched).SequenceEqual(patched), "DisableShowInTracker is idempotent.");

        byte[] trackerFalse = MakeInibin(showInTracker: false);
        That(!BuffHudLayoutClientFiles.HasShowInTrackerTrue(trackerFalse), "Reports false when ShowInTrackerUI is false.");
        That(BuffHudLayoutClientFiles.DisableShowInTracker(trackerFalse).SequenceEqual(trackerFalse),
            "Leaves already-false .inibin untouched.");
    }

    private static void VerifyHudIniRelocation()
    {
        byte[] posOrig = Encoding.ASCII.GetBytes(MakeHudIni(isPositive: true, anchor: "0,1"));
        byte[] negOrig = Encoding.ASCII.GetBytes(MakeHudIni(isPositive: false, anchor: "1,1"));

        byte[] posPatched = BuffHudLayoutClientFiles.RelocateBuffGroup(posOrig, isPositive: true);
        byte[] negPatched = BuffHudLayoutClientFiles.RelocateBuffGroup(negOrig, isPositive: false);

        CheckGroupLayout(posPatched, "PositiveBuff", isPositive: true, "positive");
        CheckGroupLayout(negPatched, "NegativeBuff", isPositive: false, "negative");

        That(BuffHudLayoutClientFiles.RelocateBuffGroup(posPatched, isPositive: true).SequenceEqual(posPatched),
            "Positive relocation is idempotent.");
        That(BuffHudLayoutClientFiles.RelocateBuffGroup(negPatched, isPositive: false).SequenceEqual(negPatched),
            "Negative relocation is idempotent.");

        // Row 1 (Positive 0..7) hugs LevelUpBar (top = 631.04) and clears up to 3 ActiveItems (left = 595.20).
        That(BuffHudLayoutClientFiles.PositiveRowBorderY + 28.16f < 631.04f,
            "Positive row 1 clears CenterHUD_LevelUpBar top edge (631.04).");
        That(BuffHudLayoutClientFiles.SlotBorderX(7) + 28.16f < 595.20f,
            "Positive slots 0..7 clear up to 3 ActiveItems (595.20).");
        // Overflow Positive 8..11 clears ActiveItems top (596.48) and sits right of Negative 0..7.
        That(BuffHudLayoutClientFiles.SlotBorderY(true, 8) + 28.16f < 596.48f,
            "Positive overflow slots 8..11 clear CenterHUD_ActiveItems top edge (596.48).");
        That(BuffHudLayoutClientFiles.SlotBorderX(8) > BuffHudLayoutClientFiles.SlotBorderX(7) + 28.16f,
            "Overflow slots 8..11 do not overlap slots 0..7 on row 2.");
        // Negative 0..7 sits cleanly above Positive 0..7; Negative 8..11 sits cleanly above Positive 8..11.
        That(BuffHudLayoutClientFiles.NegativeRowBorderY + 28.16f < BuffHudLayoutClientFiles.PositiveRowBorderY,
            "Negative row sits above positive row with no overlap.");
        That(BuffHudLayoutClientFiles.SlotBorderY(false, 8) + 28.16f < BuffHudLayoutClientFiles.SlotBorderY(true, 8),
            "Negative overflow sits above positive overflow with no overlap.");
    }

    private static void CheckGroupLayout(byte[] data, string prefix, bool isPositive, string label)
    {
        var entries = ParseIni(Encoding.ASCII.GetString(data));
        float prevX = float.NegativeInfinity;
        for (int i = 0; i < BuffHudLayoutClientFiles.SlotCount; i++)
        {
            var icon = entries[$"{prefix}{i}"];
            var border = entries[$"{prefix}Border{i}"];
            var cd = entries[$"{prefix}CooldownFX{i}"];
            var stack = entries[$"{prefix}Stack{i}"];

            foreach (var e in new[] { icon, border, cd, stack })
            {
                That(e.Group == "CenterBuffs", $"[{label}] slot {i} assigned to CenterBuffs group (shifts with LevelUpBar).");
                That(e.Anchor == "0.5,1", $"[{label}] slot {i} anchored at center (0.5,1).");
            }

            float expectedY = BuffHudLayoutClientFiles.SlotBorderY(isPositive, i);
            That(border.X0 > prevX, $"[{label}] slot {i} is strictly right of slot {i - 1} (left-to-right).");
            prevX = border.X0;
            That(Math.Abs(border.Y0 - expectedY) < 0.02f, $"[{label}] slot {i} border Y matches expected row.");
            That(border.X0 >= 350.0f && border.X1 <= 704.0f, $"[{label}] slot {i} fits within center underlay.");
            That(Math.Abs((icon.X0 - border.X0) - 2.56f) < 0.02f && Math.Abs((icon.Y0 - border.Y0) - 2.56f) < 0.02f,
                $"[{label}] slot {i} icon stays centered inside border.");
            That(Math.Abs(cd.X0 - icon.X0) < 0.02f && Math.Abs(cd.Y0 - icon.Y0) < 0.02f,
                $"[{label}] slot {i} cooldown FX aligns with icon.");
            That(Math.Abs((stack.X0 - border.X0) - 13.44f) < 0.02f && Math.Abs((stack.Y0 - border.Y0) - 13.44f) < 0.02f,
                $"[{label}] slot {i} stack text stays aligned inside border.");
        }
    }

    private static void VerifyElementsListPatching()
    {
        string list = string.Join("\r\n",
            "CenterHUD_ActiveItems.ini",
            "CenterHUD_BuffGroupTracker.ini",
            "LeftBuffGroupNegative.ini",
            "LeftBuffGroupPositive.ini",
            "ChampionLeft.ini");
        byte[] patched = BuffHudLayoutClientFiles.RemoveTrackerEntry(Encoding.ASCII.GetBytes(list));
        string result = Encoding.ASCII.GetString(patched);

        That(!result.Contains("CenterHUD_BuffGroupTracker.ini", StringComparison.OrdinalIgnoreCase),
            "Removes CenterHUD_BuffGroupTracker.ini from ElementsList.");
        That(result.Contains("CenterHUD_ActiveItems.ini", StringComparison.OrdinalIgnoreCase),
            "Keeps CenterHUD_ActiveItems.ini on the right as requested.");
        That(result.Contains("LeftBuffGroupPositive.ini") && result.Contains("LeftBuffGroupNegative.ini"),
            "Keeps LeftBuffGroupPositive/Negative entries.");
        That(BuffHudLayoutClientFiles.RemoveTrackerEntry(patched).SequenceEqual(patched),
            "RemoveTrackerEntry is idempotent.");
    }

    private static void VerifySyncAndRestoreLifecycle()
    {
        string temp = Path.Combine(Path.GetTempPath(), $"BuffHudLayoutTests_{Guid.NewGuid():N}");
        try
        {
            string spells = Path.Combine(temp, "DATA", "Spells");
            string chars = Path.Combine(temp, "DATA", "Characters", "TestChamp", "Spells");
            string hud = Path.Combine(temp, "DATA", "Menu", "HUD");
            string elems = Path.Combine(hud, "Elements");
            Directory.CreateDirectory(spells);
            Directory.CreateDirectory(chars);
            Directory.CreateDirectory(elems);

            string spellPath = Path.Combine(spells, "TrackerSpell.inibin");
            string charSpellPath = Path.Combine(chars, "TrackerPassive.inibin");
            string normalSpellPath = Path.Combine(spells, "NormalBuff.inibin");
            string posPath = Path.Combine(elems, "LeftBuffGroupPositive.ini");
            string negPath = Path.Combine(elems, "LeftBuffGroupNegative.ini");
            string listPath = Path.Combine(hud, "ElementsListNormal.ini");

            byte[] trackerOrig = MakeInibin(true);
            byte[] normalOrig = MakeInibin(false);
            byte[] posOrig = Encoding.ASCII.GetBytes(MakeHudIni(true, "0,1"));
            byte[] negOrig = Encoding.ASCII.GetBytes(MakeHudIni(false, "0,1"));
            byte[] listOrig = Encoding.ASCII.GetBytes("CenterHUD_ActiveItems.ini\r\nCenterHUD_BuffGroupTracker.ini\r\nLeftBuffGroupPositive.ini\r\n");

            File.WriteAllBytes(spellPath, trackerOrig);
            File.WriteAllBytes(charSpellPath, trackerOrig);
            File.WriteAllBytes(normalSpellPath, normalOrig);
            File.WriteAllBytes(posPath, posOrig);
            File.WriteAllBytes(negPath, negOrig);
            File.WriteAllBytes(listPath, listOrig);

            BuffHudLayoutClientFiles.Sync(temp);

            That(!BuffHudLayoutClientFiles.HasShowInTrackerTrue(File.ReadAllBytes(spellPath)),
                "Sync disables ShowInTrackerUI in DATA/Spells.");
            That(!BuffHudLayoutClientFiles.HasShowInTrackerTrue(File.ReadAllBytes(charSpellPath)),
                "Sync disables ShowInTrackerUI in DATA/Characters.");
            That(!File.Exists(normalSpellPath + ".original"),
                "Sync does not touch or back up .inibin files that already have ShowInTrackerUI = false.");
            That(File.Exists(spellPath + ".original") && File.ReadAllBytes(spellPath + ".original").SequenceEqual(trackerOrig),
                "Sync keeps untouched .original backup for patched .inibin.");
            That(File.Exists(posPath + ".original") && File.Exists(negPath + ".original") && File.Exists(listPath + ".original"),
                "Sync creates .original backups for modified HUD files.");

            // Second Sync is a no-op.
            DateTime spellTime = File.GetLastWriteTimeUtc(spellPath);
            DateTime posTime = File.GetLastWriteTimeUtc(posPath);
            BuffHudLayoutClientFiles.Sync(temp);
            That(File.GetLastWriteTimeUtc(spellPath) == spellTime && File.GetLastWriteTimeUtc(posPath) == posTime,
                "Second Sync is a no-op when already patched.");

            // Stale file is re-patched from .original without overwriting .original.
            File.WriteAllBytes(posPath, posOrig);
            BuffHudLayoutClientFiles.Sync(temp);
            That(File.ReadAllBytes(posPath).SequenceEqual(BuffHudLayoutClientFiles.RelocateBuffGroup(posOrig, true)),
                "Sync re-patches stale file from .original.");
            That(File.ReadAllBytes(posPath + ".original").SequenceEqual(posOrig),
                ".original backup remains intact.");

            // Restore reverts every managed file to its original bytes and removes its backup.
            BuffHudLayoutClientFiles.Restore(temp);
            That(File.ReadAllBytes(spellPath).SequenceEqual(trackerOrig) && !File.Exists(spellPath + ".original"),
                "Restore reverts DATA/Spells .inibin and deletes backup.");
            That(File.ReadAllBytes(charSpellPath).SequenceEqual(trackerOrig) && !File.Exists(charSpellPath + ".original"),
                "Restore reverts DATA/Characters .inibin and deletes backup.");
            That(File.ReadAllBytes(posPath).SequenceEqual(posOrig) && File.ReadAllBytes(negPath).SequenceEqual(negOrig),
                "Restore reverts HUD buff group .ini files.");
            That(File.ReadAllBytes(listPath).SequenceEqual(listOrig),
                "Restore reverts ElementsListNormal.ini.");
        }
        finally
        {
            if (Directory.Exists(temp))
            {
                Directory.Delete(temp, recursive: true);
            }
        }
    }

    private static byte[] MakeInibin(bool showInTracker)
    {
        var f = new InibinFile();
        f.Set(TooltipHash, "TestTooltip");
        f.SetRaw(5, ShowInTrackerHash, new byte[] { showInTracker ? (byte)1 : (byte)0 });
        return f.Write();
    }

    private static string MakeHudIni(bool isPositive, string anchor)
    {
        string prefix = isPositive ? "PositiveBuff" : "NegativeBuff";
        var sb = new StringBuilder();
        sb.AppendLine("BaseOffset: 0,0");
        for (int i = 0; i < BuffHudLayoutClientFiles.SlotCount; i++)
        {
            // Negative stock fills right-to-left (descending X).
            float bx = isPositive ? 4.48f + i * 28.8f : 992.0f - i * 28.8f;
            float by = 638.72f;
            foreach (var (name, x0, y0, x1, y1) in new[]
            {
                ($"{prefix}{i}", bx + 2.56f, by + 2.56f, bx + 25.6f, by + 25.6f),
                ($"{prefix}Border{i}", bx, by, bx + 28.16f, by + 28.16f),
                ($"{prefix}CooldownFX{i}", bx + 2.56f, by + 2.56f, bx + 25.6f, by + 25.6f),
                ($"{prefix}Stack{i}", bx + 13.44f, by + 13.44f, bx + 26.24f, by + 39.04f),
            })
            {
                sb.AppendLine("//////////////////////////////////////////");
                sb.AppendLine($"Name: {name}");
                sb.AppendLine("Group: LeftBuffs");
                sb.AppendLine($"Anchor: {anchor}");
                sb.AppendLine($"Rect: {x0:0.00},{y0:0.00} - {x1:0.00},{y1:0.00} / 1024x768");
            }
        }
        return sb.ToString();
    }

    private static Dictionary<string, (string Group, string Anchor, float X0, float Y0, float X1, float Y1)> ParseIni(string text)
    {
        var map = new Dictionary<string, (string, string, float, float, float, float)>();
        string? name = null, group = null, anchor = null;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("Name:", StringComparison.Ordinal)) name = line[5..].Trim();
            else if (line.StartsWith("Group:", StringComparison.Ordinal)) group = line[6..].Trim();
            else if (line.StartsWith("Anchor:", StringComparison.Ordinal)) anchor = line[7..].Trim();
            else if (line.StartsWith("Rect:", StringComparison.Ordinal) && name != null && group != null && anchor != null)
            {
                var m = Regex.Match(line, @"Rect:\s*([\d.]+),([\d.]+)\s*-\s*([\d.]+),([\d.]+)");
                map[name] = (
                    group,
                    anchor,
                    float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                    float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                    float.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture),
                    float.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture));
            }
        }
        return map;
    }

    private static byte[] ReadOriginal(string path)
    {
        string backup = path + ".original";
        return File.ReadAllBytes(File.Exists(backup) ? backup : path);
    }

    private static string ClientDeploy([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!,
            "../../../Game-Main/Client/RADS/solutions/lol_game_client_sln/releases/0.0.1.68/deploy"));
}
