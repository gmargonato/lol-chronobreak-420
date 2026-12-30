using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using ChampionLab;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
Console.SetOut(output);
Log.Out = output;

var options = new Dictionary<string, string>();
var positional = new List<string>();
for (int i = 0; i < args.Length; i++)
{
    if (args[i] is "--smoke" or "--parallel" or "--out" or "--content" or "-e" or "--scenario" or "--match" or "--clear" or "--conditions" or "--settings" or "--lineup" or "--minutes" or "--checkpoint" or "--branch" or "--seeds" or "--seed" && i + 1 < args.Length) options[args[i]] = args[++i];
    else if (args[i].StartsWith('-')) options[args[i]] = "";
    else positional.Add(args[i]);
}

string root = RepositoryRoot();
string content = options.GetValueOrDefault("--content") ?? Path.Combine(root, "Server/Content/GameClient");

MatchConditions.SettingsPath = options.GetValueOrDefault("--settings")
    ?? new[] { Path.Combine(root, "Settings/GameInfo.json"), Path.Combine(root, "../Game-Main/Settings/GameInfo.json") }.FirstOrDefault(File.Exists) ?? "";

try
{
    if (options.TryGetValue("--clear", out var clearing))
    {
        int code = FullMatch.Clear(content, clearing, int.Parse(options.GetValueOrDefault("--seed", "1")), options.GetValueOrDefault("--conditions", "match"));
        Environment.Exit(code);
        return code;
    }

    if (options.TryGetValue("--match", out var matchSeed))
    {
        int code = FullMatch.Run(content, int.Parse(matchSeed), options.GetValueOrDefault("--conditions", "match"),
            options.GetValueOrDefault("--lineup", "base"), float.Parse(options.GetValueOrDefault("--minutes", "25")), options.GetValueOrDefault("--out", ""));
        Environment.Exit(code);
        return code;
    }

    if (options.ContainsKey("--smoke-all"))
        return Smoke.All(root, int.Parse(options.GetValueOrDefault("--parallel", "4")),
            options.GetValueOrDefault("--out", "smoke-logs"), options.ContainsKey("--content") ? ["--content", content] : []);

    if (options.TryGetValue("--checkpoint", out var checkpoint))
    {
        ScenarioRunner.Conditions = options.GetValueOrDefault("--conditions", "match");
        // One process per branch and seed: the engine's state is static.
        int code = options.TryGetValue("--seed", out var one)
            ? Checkpoints.RunOne(content, checkpoint, options.GetValueOrDefault("--branch", ""), int.Parse(one))
            : Checkpoints.RunMany(content, checkpoint, options.GetValueOrDefault("--branch", ""), options.GetValueOrDefault("--seeds", ""),
                ScenarioRunner.Conditions, int.Parse(options.GetValueOrDefault("--parallel", "8")));
        Environment.Exit(code);
        return code;
    }

    if (options.TryGetValue("--scenario", out var scenarioId))
    {
        ScenarioRunner.Conditions = options.GetValueOrDefault("--conditions", "neutral");
        ScenarioRunner.SeedOverride = int.Parse(options.GetValueOrDefault("--seed", "0"));
        int code = ScenarioRunner.Run(scenarioId, content);
        Console.Out.Flush();
        Environment.Exit(code);
        return code;
    }

    if (options.ContainsKey("--tags"))
    {
        int code = Tags.Check(root, content, options.ContainsKey("--all"));
        Environment.Exit(code);
        return code;
    }

    if (options.ContainsKey("--ai-tests"))
    {
        int code = BotAiTests.Run(content);
        Console.Out.Flush();
        Environment.Exit(code);
        return code;
    }

    string champion = options.GetValueOrDefault("--smoke");
    Scenario scenario = champion != null ? Smoke.Scenario(champion)
        : options.TryGetValue("-e", out var inline) ? Scenario.Parse(inline.Split(';'))
        : positional.Count == 1 ? Scenario.Parse(File.ReadAllLines(positional[0]))
        : null;
    if (scenario is null)
    {
        Console.WriteLine("usage: ChampionLab <scenario file> | -e \"champion Annie; cast Q e1; wait 2\" | --smoke <Champion> | --smoke-all [--parallel 4] [--out dir]");
        return 3;
    }

    var world = World.Start(scenario, content);
    world.SeedUnits();
    string casts = null;
    if (champion != null) casts = Smoke.Run(world);
    foreach (var line in scenario.Actions) world.Run(line);
    world.Summary();
    if (champion != null) Console.WriteLine(Smoke.ResultLine(champion, casts, world));
    Console.Out.Flush();
    // The engine keeps non-background threads and sockets; there is nothing to save.
    Environment.Exit(world.ExitCode);
    return world.ExitCode;
}
catch (ScenarioError e)
{
    Console.WriteLine($"SCENARIO ERROR: {e.Message}");
    Environment.Exit(3);
    return 3;
}
catch (Exception e)
{
    Console.WriteLine($"LAB FAILED: {e}");
    Environment.Exit(2);
    return 2;
}

static string RepositoryRoot([CallerFilePath] string source = "") =>
    Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "../.."));
