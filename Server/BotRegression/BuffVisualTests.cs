using System.Runtime.CompilerServices;
using Chronobreak.GameServerConsole.Logic;
using static Check;

/// <summary>
/// Verifies Blue and Red buff .troybin patching, cross-section key deduplication, and Sync() backup/idempotency
/// using self-contained synthetic files (plus real client files when present).
/// </summary>
internal static class BuffVisualTests
{
    public static void Run()
    {
        byte[] syntheticBlue = MakeSyntheticBuff(isBlue: true);
        byte[] syntheticRed = MakeSyntheticBuff(isBlue: false);

        VerifyBlueAndRed(syntheticBlue, syntheticRed, "synthetic");
        VerifySyncBackupAndIdempotency(syntheticBlue, syntheticRed);

        string particles = Path.Combine(ClientDeploy(), "DATA", "Particles");
        string bluePath = Path.Combine(particles, BuffVisualClientFiles.BlueBuffFile);
        string redPath = Path.Combine(particles, BuffVisualClientFiles.RedBuffFile);
        if (File.Exists(bluePath) && File.Exists(redPath))
        {
            VerifyBlueAndRed(ReadOriginal(bluePath), ReadOriginal(redPath), "client");
        }
    }

    private static void VerifyBlueAndRed(byte[] blueOrig, byte[] redOrig, string label)
    {
        byte[] bluePatched = BuffVisualClientFiles.PatchBlue(blueOrig);
        byte[] redPatched = BuffVisualClientFiles.PatchRed(redOrig);

        That(BuffVisualClientFiles.PatchBlue(bluePatched).SequenceEqual(bluePatched),
            $"[{label}] PatchBlue is idempotent.");
        That(BuffVisualClientFiles.PatchRed(redPatched).SequenceEqual(redPatched),
            $"[{label}] PatchRed is idempotent.");

        // Blue checks.
        var blue = InibinFile.Read(bluePatched);
        CheckZeroFloat(blue, "card-ground", "p-flexscale", $"[{label}] Blue card-ground*p-flexscale is 0.");
        CheckZeroFloat(blue, "stone-buff", "p-flexscale", $"[{label}] Blue stone-buff*p-flexscale is 0.");
        CheckZeroFloat(blue, "stone-buff", "p-flexoffset", $"[{label}] Blue stone-buff*p-flexoffset is 0.");
        That(blue.GetString(InibinFile.Hash("card-ground", "pass")) is null,
            $"[{label}] Blue card-ground*pass ('200') is removed.");
        CheckVec3(blue, "card-ground", "p-scale", BuffVisualClientFiles.BlueGroundScale, BuffVisualClientFiles.BlueGroundScale, 0f,
            $"[{label}] Blue floor ring is resized to (75, 75, 0).");
        CheckVec3(blue, "stone-buff", "p-scale", BuffVisualClientFiles.StoneScale, BuffVisualClientFiles.StoneScale, BuffVisualClientFiles.StoneScale,
            $"[{label}] Blue stone-buff*p-scale is calibrated to (4, 4, 4).");
        That(blue.GetRaw(6, InibinFile.Hash("stone-buff", "p-scale")) is null,
            $"[{label}] Blue stone-buff*p-scale is removed from section 6 (no duplicate across sections).");
        CheckVec3(blue, "stone-buff", "p-offset", 0f, BuffVisualClientFiles.BlueStoneHeight, 0f,
            $"[{label}] Blue stone height is lowered to (0, 10, 0).");

        // Red checks.
        var red = InibinFile.Read(redPatched);
        CheckZeroFloat(red, "card-ground", "p-flexscale", $"[{label}] Red card-ground*p-flexscale is 0.");
        CheckZeroFloat(red, "stone-buff", "p-flexscale", $"[{label}] Red stone-buff*p-flexscale is 0.");
        CheckZeroFloat(red, "stone-buff", "p-flexoffset", $"[{label}] Red stone-buff*p-flexoffset is 0.");
        CheckVec3(red, "card-ground", "p-scale", 80f, 80f, 0f,
            $"[{label}] Red floor ring keeps its (80, 80, 0) scale.");
        CheckVec3(red, "stone-buff", "p-scale", BuffVisualClientFiles.StoneScale, BuffVisualClientFiles.StoneScale, BuffVisualClientFiles.StoneScale,
            $"[{label}] Red stone-buff*p-scale is calibrated to (4, 4, 4).");
        That(red.GetRaw(6, InibinFile.Hash("stone-buff", "p-scale")) is null,
            $"[{label}] Red stone-buff*p-scale is removed from section 6 (no duplicate across sections).");
        // Red's stone-buff*p-offset remains (0, 10, 0) in section 6 (bytes [0, 100, 0] * 0.1).
        byte[]? redOffset = red.GetRaw(6, InibinFile.Hash("stone-buff", "p-offset"));
        That(redOffset is { Length: 3 } && redOffset[0] == 0 && redOffset[1] == 100 && redOffset[2] == 0,
            $"[{label}] Red stone-buff*p-offset remains (0, 10, 0).");
    }

    private static void VerifySyncBackupAndIdempotency(byte[] blueOrig, byte[] redOrig)
    {
        string tempClient = Path.Combine(Path.GetTempPath(), $"BuffVisualTests_{Guid.NewGuid():N}");
        try
        {
            string particles = Path.Combine(tempClient, "DATA", "Particles");
            Directory.CreateDirectory(particles);
            string bluePath = Path.Combine(particles, BuffVisualClientFiles.BlueBuffFile);
            string redPath = Path.Combine(particles, BuffVisualClientFiles.RedBuffFile);
            File.WriteAllBytes(bluePath, blueOrig);
            File.WriteAllBytes(redPath, redOrig);

            BuffVisualClientFiles.Sync(tempClient);

            That(File.Exists(bluePath + ".original") && File.ReadAllBytes(bluePath + ".original").SequenceEqual(blueOrig),
                "Sync creates untouched .original backup for Blue.");
            That(File.Exists(redPath + ".original") && File.ReadAllBytes(redPath + ".original").SequenceEqual(redOrig),
                "Sync creates untouched .original backup for Red.");
            byte[] expectedBlue = BuffVisualClientFiles.PatchBlue(blueOrig);
            byte[] expectedRed = BuffVisualClientFiles.PatchRed(redOrig);
            That(File.ReadAllBytes(bluePath).SequenceEqual(expectedBlue), "Sync writes patched Blue file.");
            That(File.ReadAllBytes(redPath).SequenceEqual(expectedRed), "Sync writes patched Red file.");

            // Second Sync is a no-op (timestamps untouched).
            DateTime blueWriteTime = File.GetLastWriteTimeUtc(bluePath);
            DateTime redWriteTime = File.GetLastWriteTimeUtc(redPath);
            BuffVisualClientFiles.Sync(tempClient);
            That(File.GetLastWriteTimeUtc(bluePath) == blueWriteTime && File.GetLastWriteTimeUtc(redPath) == redWriteTime,
                "Second Sync is a no-op when files already match.");

            // If target file is stale/modified, Sync re-patches cleanly from .original rather than overwriting .original.
            File.WriteAllBytes(bluePath, blueOrig);
            BuffVisualClientFiles.Sync(tempClient);
            That(File.ReadAllBytes(bluePath).SequenceEqual(expectedBlue), "Sync re-patches from .original when stale.");
            That(File.ReadAllBytes(bluePath + ".original").SequenceEqual(blueOrig), ".original backup stays intact.");
        }
        finally
        {
            if (Directory.Exists(tempClient))
            {
                Directory.Delete(tempClient, recursive: true);
            }
        }
    }

    private static byte[] MakeSyntheticBuff(bool isBlue)
    {
        var f = new InibinFile();
        f.Set(InibinFile.Hash("System", "GroupPart1"), "stone-buff");
        f.Set(InibinFile.Hash("System", "GroupPart2"), "card-ground");
        f.SetRaw(1, InibinFile.Hash("card-ground", "p-flexscale"), BitConverter.GetBytes(0.005f));
        f.SetRaw(1, InibinFile.Hash("stone-buff", "p-flexscale"), BitConverter.GetBytes(0.004f));
        f.SetRaw(1, InibinFile.Hash("stone-buff", "p-flexoffset"), BitConverter.GetBytes(0.005f));
        // Real client files store stone-buff*p-scale in section 6 (Vec3Byte * 0.1 = (5, 5, 5)).
        f.SetRaw(6, InibinFile.Hash("stone-buff", "p-scale"), [50, 50, 50]);
        if (isBlue)
        {
            f.Set(InibinFile.Hash("card-ground", "pass"), "200");
            f.SetRaw(7, InibinFile.Hash("card-ground", "p-scale"), Vec3(55f, 55f, 0f));
            f.SetRaw(7, InibinFile.Hash("stone-buff", "p-offset"), Vec3(0f, 40f, 0f));
        }
        else
        {
            f.SetRaw(7, InibinFile.Hash("card-ground", "p-scale"), Vec3(80f, 80f, 0f));
            f.SetRaw(6, InibinFile.Hash("stone-buff", "p-offset"), [0, 100, 0]);
        }
        return f.Write();
    }

    private static byte[] Vec3(float x, float y, float z)
    {
        byte[] bytes = new byte[12];
        BitConverter.TryWriteBytes(bytes.AsSpan(0, 4), x);
        BitConverter.TryWriteBytes(bytes.AsSpan(4, 4), y);
        BitConverter.TryWriteBytes(bytes.AsSpan(8, 4), z);
        return bytes;
    }

    private static byte[] ReadOriginal(string path)
    {
        string backup = path + ".original";
        return File.ReadAllBytes(File.Exists(backup) ? backup : path);
    }

    private static void CheckZeroFloat(InibinFile file, string section, string key, string message)
    {
        byte[]? raw = file.GetRaw(1, InibinFile.Hash(section, key));
        That(raw is { Length: 4 } && BitConverter.ToSingle(raw) == 0f, message);
    }

    private static void CheckVec3(InibinFile file, string section, string key, float x, float y, float z, string message)
    {
        byte[]? raw = file.GetRaw(7, InibinFile.Hash(section, key));
        That(raw is { Length: 12 }
            && BitConverter.ToSingle(raw, 0) == x
            && BitConverter.ToSingle(raw, 4) == y
            && BitConverter.ToSingle(raw, 8) == z, message);
    }

    private static string ClientDeploy([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!,
            "../../../Game-Main/Client/RADS/solutions/lol_game_client_sln/releases/0.0.1.68/deploy"));
}
