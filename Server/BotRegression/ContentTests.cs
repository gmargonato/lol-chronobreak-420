using System.Runtime.CompilerServices;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.StatsNS;
using GameServerCore.Enums;
using static Check;

/// <summary>Characters that share their file name with a spell must still load their own data.</summary>
internal static class ContentTests
{
    public static void Run()
    {
        var library = typeof(Minion).Assembly;
        var manager = library.GetType("Chronobreak.GameServer.Content.ContentManager", true)!;
        var loader = library.GetType("GameServerLib.Content.ContentLoader", true)!;
        var originalPath = Get<string>(manager, "CharactersPath");
        var paths = Get<Dictionary<string, string>>(Get<object>(loader, "Cache"), "INIData");
        var originalPaths = paths.ToArray();
        string data = Path.GetFullPath(Path.Combine(SourceFolder(), "../Content/GameClient/DATA"));
        try
        {
            Set(manager, "CharactersPath", Path.Combine(data, "Characters"));
            // What the real path cache holds: the spell replaced the character of the same name.
            foreach (var name in new[] { "VisionWard", "SightWard" })
                paths[$"{name.ToLowerInvariant()}.ini"] = Path.Combine(data, "Spells", $"{name}.ini");

            CheckWard(manager, "visionward", 5, PrimaryAbilityResourceType.None);
            CheckWard(manager, "sightward", 3, PrimaryAbilityResourceType.Shield);
            CheckWard(manager, "yellowtrinket", 3, PrimaryAbilityResourceType.Shield);
            CheckWard(manager, "yellowtrinketupgrade", 3, PrimaryAbilityResourceType.Shield);

            var spellFile = (string)loader.GetMethod("GetDataPath")!.Invoke(null, ["VisionWard.ini"])!;
            That(new SpellData(new INIContentFile(spellFile)).CastRange[0] == 600,
                "The Vision Ward spell still loads the spell file");

            // The engine asks with a lowercase name. The first basic attack is named after the file and its script is looked
            // up case-sensitively: as "dravenBasicAttack" it became a generic attack that never threw a spinning axe.
            foreach (var name in new[] { "Draven", "LeeSin" })
            {
                var file = Call<string?>(manager, "FindCharacterFile", name.ToLowerInvariant());
                That(new CharData(new INIContentFile(file!)).BasicAttacks[0].Name == $"{name}BasicAttack",
                    $"{name}'s first basic attack keeps the case of its script");
            }

            paths["onlyincache.ini"] = "somewhere.ini";
            That(Call<string?>(manager, "FindCharacterFile", "onlyincache") == "somewhere.ini",
                "A character without its own folder still uses the path cache");
        }
        finally
        {
            Set(manager, "CharactersPath", originalPath);
            paths.Clear();
            foreach (var (name, path) in originalPaths) paths.Add(name, path);
        }
    }

    private static void CheckWard(Type manager, string model, float health, PrimaryAbilityResourceType resource)
    {
        var file = Call<string?>(manager, "FindCharacterFile", model);
        That(file is not null, $"{model} has a data file");
        var stats = new Stats(new CharData(new INIContentFile(file!)));
        Invoke(stats, "LevelUp", 0, 1); // every minion receives its first level when it spawns
        That(stats.HealthPoints.Total == health && stats.CurrentHealth == health, $"{model} spawns with {health} health");
        That(stats.HealthRegeneration.Total == 0, $"{model} does not regenerate health");
        That(stats.PrimaryAbilityResourceType == resource, $"{model} uses the {resource} resource bar");
    }

    private static string SourceFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
