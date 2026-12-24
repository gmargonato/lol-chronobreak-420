using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Chronobreak.GameServer.Scripting.CSharp;
using static Check;

/// <summary>The engine creates scripts, and the buff that marks a pet, from their name alone.</summary>
internal static class PetTests
{
    private class NoArguments;
    private class OptionalArguments(float damage = 70f, int[]? list = null, float other = default)
    {
        public readonly float Damage = damage;
        public readonly bool Rest = list is null && other == 0;
    }

    public static void Run()
    {
        That(Create(typeof(NoArguments)) is NoArguments, "A script without arguments is created");
        That(Create(typeof(OptionalArguments)) is OptionalArguments { Damage: 70f, Rest: true },
            "A script with only optional arguments is created with their defaults");

        // A marker with arguments would be the buff that does the work, started once with the wrong values.
        string scripts = Path.GetFullPath(Path.Combine(SourceFolder(), "../Content/Chronobreak-Scripts/Characters"));
        var sources = Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllText);
        int pets = 0;
        foreach (var (file, source) in sources)
        {
            foreach (Match pet in Regex.Matches(source, @"(?:SpawnPet|CloneUnitPet)\([^;]*?nameof\((?:Buffs\.)?(\w+)\)"))
            {
                string name = pet.Groups[1].Value;
                That(Regex.IsMatch(source, $@"class {name}\s*:\s*BuffScript"), $"{Path.GetFileName(file)}: {name} is defined next to its pet");
                That(!Regex.IsMatch(source, $@"public {name}\s*\(\s*\w"), $"{Path.GetFileName(file)}: {name} takes no arguments");
                pets++;
            }
        }
        That(pets >= 7, "The pets were found");
    }

    private static object Create(Type type) => Call<object>(typeof(CSharpScriptEngine), "CreateWithDefaults", type);

    private static string SourceFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
