using Chronobreak.GameServerConsole.Logic;
using static Check;

/// <summary>The client data made for Olaf's recall spell, checked on an invented file.</summary>
internal static class InibinTests
{
    public static void Run()
    {
        static uint Key(string name) => InibinFile.Hash("SpellData", name);
        var source = new InibinFile();
        source.SetRaw(4, Key("TargettingType"), [7]);
        source.SetRaw(5, Key("LineMissileEndsAtTargetPoint"), [1]);
        source.SetRaw(5, Key("IsDisabledWhileDead"), [1]);
        source.SetRaw(5, Key("LineWidth"), [0]);
        source.SetRaw(1, Key("OverrideCastTime"), BitConverter.GetBytes(0.25f));
        source.Set(Key("ManaCost1"), "60.0000");
        source.Set(Key("ManaCost2"), "60.0000");
        source.Set(Key("Cooldown1"), "7.0000");
        source.Set(Key("Cooldown2"), "7.0000");
        source.Set(Key("CastRange"), "7.0000"); // shares its text with the cooldowns
        source.Set(Key("InventoryIcon"), "Icon.dds");
        byte[] original = source.Write();
        That(InibinFile.Read(original).Write().SequenceEqual(original), "An inibin is rewritten unchanged");
        That(original[0] == 2 && BitConverter.ToUInt16(original, 3) == (1 << 1 | 1 << 4 | 1 << 5 | 1 << 12),
            "Only the used sections are flagged");

        byte[] made = OlafClientFiles.SelfRecall(original);
        var recall = InibinFile.Read(made);
        That(recall.GetString(Key("TargettingType")) == "0" && recall.GetRaw(4, Key("TargettingType")) is null,
            "The recall is a self cast");
        That(Enumerable.Range(1, 6).All(level => recall.GetString(Key($"ManaCost{level}")) == "0"
            && recall.GetString(Key($"Cooldown{level}")) == "0"), "The recall is free and has no cooldown");
        That(recall.GetString(Key("LineWidth")) == "0" && recall.GetRaw(5, Key("LineWidth")) is null
            && recall.GetString(Key("LineMissileEndsAtTargetPoint")) == "0", "No line indicator");
        That(recall.GetString(Key("CastRange")) == "7.0000" && recall.GetString(Key("InventoryIcon")) == "Icon.dds",
            "Other values survive, even when their text was shared");
        That(recall.GetRaw(5, Key("IsDisabledWhileDead"))![0] == 1
            && BitConverter.ToSingle(recall.GetRaw(1, Key("OverrideCastTime"))) == 0.25f, "Numbers and flags survive");
        That(OlafClientFiles.SelfRecall(original).SequenceEqual(made), "The same input gives the same file");
        That(Throws(original[..^1]) && Throws([1, 0, 0, 0, 0]) && Throws([]), "A damaged file is refused");

        static bool Throws(byte[] data)
        {
            try
            {
                InibinFile.Read(data);
                return false;
            }
            catch (InvalidDataException)
            {
                return true;
            }
        }
    }
}
