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
    if (args[i] is "--smoke" or "--parallel" or "--out" or "--content" or "-e" && i + 1 < args.Length) options[args[i]] = args[++i];
    else if (args[i].StartsWith('-')) options[args[i]] = "";
    else positional.Add(args[i]);
}

string root = RepositoryRoot();
string content = options.GetValueOrDefault("--content") ?? Path.Combine(root, "Server/Content/GameClient");

try
{
    if (options.ContainsKey("--smoke-all"))
        return Smoke.All(root, int.Parse(options.GetValueOrDefault("--parallel", "4")),
            options.GetValueOrDefault("--out", "smoke-logs"), options.ContainsKey("--content") ? ["--content", content] : []);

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
