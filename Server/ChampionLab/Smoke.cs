using System.Diagnostics;
using System.Numerics;
using System.Text.RegularExpressions;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using GameServerCore.Enums;

namespace ChampionLab;

/// <summary>Casts everything a champion has at sensible targets, to see what breaks.</summary>
internal static class Smoke
{
    public static Scenario Scenario(string champion) => ChampionLab.Scenario.Parse(
    [
        $"champion {champion}",
        "enemy e1 Garen at=450,0 hp=20000",
        "ally a1 Ashe at=-250,150 hp=20000",
        "minion m1 enemy at=350,-200 hp=20000",
        "ward w1 enemy at=200,250"
    ]);

    public static string Run(World world)
    {
        var me = world.Me;
        var results = new List<string>();
        var names = Enumerable.Range(0, 4).Select(i => me.Spells[i]?.SpellName).ToArray();

        void Do(string action) => world.Run(Line.Parse(action, 0));
        void Reposition(int slot)
        {
            Do("teleport me 0,0");
            Do("teleport e1 450,0");
            Do("teleport a1 -250,150");
            Do("stop");
            me.Stats.CurrentMana = me.Stats.ManaPoints.Total;
            me.Stats.CurrentHealth = me.Stats.HealthPoints.Total;
            if (me.Spells[slot]?.State == SpellState.COOLDOWN) me.Spells[slot].SetCooldown(0);
        }
        World.CastResult Press(int slot, string verb)
        {
            var spell = me.Spells[slot];
            var e1 = world.Unit("e1");
            var type = spell.SpellData.TargetingType;
            Vector2 at = e1.Position;
            if (type.IsSelf()) return world.Cast(me, slot, null, null, null, false, verb);
            if (type.ShouldOnlyHaveTargetUnit())
            {
                var candidates = new[] { e1, world.Unit("a1"), me, world.Unit("m1") };
                AttackableUnit target = candidates.FirstOrDefault(t => World.ClientRefusal(me, spell, slot, t) is null) ?? e1;
                return world.Cast(me, slot, target, target.Position, null, false, verb);
            }
            return world.Cast(me, slot, type == TargetingType.TargetOrLocation ? e1 : null, at,
                type == TargetingType.DragDirection ? at + new Vector2(200, 0) : null, false, verb);
        }
        void Exercise(int slot, string label)
        {
            if (me.Spells[slot] is null) return;
            Reposition(slot);
            Log.Plain("");
            string name = me.Spells[slot].SpellName;
            var result = Press(slot, "cast");
            if (result == World.CastResult.Queued)
            {
                // Walking into range: it counts as cast once the spell leaves READY or changes.
                for (int i = 0; i < 20 && me.Spells[slot].State == SpellState.READY && me.Spells[slot].SpellName == name; i++)
                    world.Advance(0.1f);
                if (me.Spells[slot].State != SpellState.READY || me.Spells[slot].SpellName != name) result = World.CastResult.Accepted;
            }
            world.Advance(0.6f);
            // A second press, if the slot offers one (recast, toggle off, second dash...).
            var after = me.Spells[slot];
            if (result != World.CastResult.Refused && after.State == SpellState.READY) Press(slot, "recast");
            world.WaitIdle(me, 6);
            world.Advance(3);
            results.Add($"{label}:{(result == World.CastResult.Accepted ? "ok" : result == World.CastResult.Queued ? "queued" : "REFUSED")}");
        }

        for (int slot = 0; slot < 4; slot++) Exercise(slot, Observer.SlotNames[slot]);
        // Form changes: cast the other set too.
        for (int slot = 0; slot < 3; slot++)
            if (me.Spells[slot] != null && me.Spells[slot].SpellName != names[slot]) Exercise(slot, Observer.SlotNames[slot] + "2");

        Log.Plain("");
        Reposition(0);
        Do("attack e1");
        world.Advance(4);
        Do("kill me");
        world.Advance(1);
        Do("respawn me");
        world.Advance(1);
        Reposition(0);
        Do("attack e1");
        world.Advance(3);
        Do("stop");
        world.Advance(12);
        return string.Join(" ", results);
    }

    /// <summary>The one line "--smoke-all" reads back from each process.</summary>
    public static string ResultLine(string champion, string casts, World world)
    {
        var me = world.Me;
        float dealt = world.Observer.Hits.Where(h => h.Attacker == me || h.Attacker is Chronobreak.GameServer.GameObjects.AttackableUnits.AI.Minion m && m.Owner == me)
            .Where(h => h.Target.Team != me.Team).Sum(h => h.Mitigated);
        static string Join(IEnumerable<string> list) => string.Join("; ", list) is { Length: > 0 } s ? s : "-";
        return string.Join('|', "SMOKE", champion, casts, $"{dealt:0}", Log.Exceptions.Count, Log.Problems.Keys.Count(k => k.StartsWith("ERROR")),
            Join(world.Stuck), Join(world.SlotIssues.Where(s => s.StartsWith("me "))), Join(world.Observer.MissingParticles),
            Join(Log.Exceptions.Keys.Concat(Log.Problems.Keys.Where(k => k.StartsWith("ERROR")).Select(k => k.Replace(" StackTrace:", "")))
                .Take(2).Select(k => k.Length > 110 ? k[..110] : k)).Replace('|', '/'));
    }

    public static IEnumerable<string> Champions(string root)
    {
        // The sandbox worktree leaves the Launcher out: its catalog lives in Game-Main.
        var catalog = File.ReadAllText(new[] { "Launcher/ChampionCatalog.cs", "../Game-Main/Launcher/ChampionCatalog.cs" }
            .Select(p => Path.Combine(root, p)).First(File.Exists));
        var block = Regex.Match(catalog, @"DisabledChampions\s*=\s*new\((.*?)\);", RegexOptions.Singleline).Groups[1].Value;
        var disabled = Regex.Matches(block, "\"(\\w+)\"").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Directory.GetDirectories(Path.Combine(root, "Server/Content/Chronobreak-Scripts/Characters"))
            .Select(Path.GetFileName)
            .Where(n => !n.StartsWith("Asc", StringComparison.Ordinal) && !disabled.Contains(n)
                && Directory.Exists(Path.Combine(root, "Server/Content/GameClient/DATA/Characters", n)))
            .Where(name => !name.StartsWith("Sru_", StringComparison.OrdinalIgnoreCase)) // Jungle monsters.
            .Order(StringComparer.Ordinal);
    }

    public static int All(string root, int parallel, string outDir, string[] passThrough)
    {
        var champions = Champions(root).ToList();
        Directory.CreateDirectory(outDir);
        var rows = new Dictionary<string, string[]>();
        var clock = Stopwatch.StartNew();
        Parallel.ForEach(champions, new ParallelOptions { MaxDegreeOfParallelism = parallel }, champion =>
        {
            var row = RunOne(champion, Path.Combine(outDir, champion + ".log"), passThrough);
            lock (rows)
            {
                rows[champion] = row;
                Console.Error.WriteLine($"{rows.Count}/{champions.Count} {champion}");
            }
        });

        var text = new List<string>
        {
            "champion      | casts                              |  dmg | exc | err | stuck / slots / missing particles / first errors"
        };
        foreach (var champion in champions)
        {
            var r = rows[champion];
            var notes = new[] { r[6] == "-" ? null : $"STUCK {r[6]}", r[7] == "-" ? null : $"SLOTS {r[7]}", r[8] == "-" ? null : $"NO-TROY {r[8]}", r[9] == "-" ? null : $"LOG {r[9]}" };
            text.Add($"{champion,-13} | {r[2],-34} | {r[3],4} | {r[4],3} | {r[5],3} | {string.Join(" / ", notes.Where(n => n != null))}");
        }
        int failed = rows.Values.Count(r => r[4] != "0"), stuck = rows.Values.Count(r => r[6] != "-");
        text.Add($"{champions.Count} champions in {clock.Elapsed.TotalSeconds:0}s ({parallel} at a time): {failed} with exceptions or no result, {stuck} with something stuck. Logs: {Path.GetFullPath(outDir)}");
        File.WriteAllLines(Path.Combine(outDir, "smoke-all.txt"), text);
        text.ForEach(Console.WriteLine);
        return failed > 0 ? 2 : 0;
    }

    private static string[] RunOne(string champion, string logPath, string[] passThrough)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
        };
        // Started through "dotnet ChampionLab.dll": the host needs the dll again.
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet") start.ArgumentList.Add(typeof(Smoke).Assembly.Location);
        foreach (var arg in new[] { "--smoke", champion }.Concat(passThrough)) start.ArgumentList.Add(arg);

        using var process = Process.Start(start);
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        bool finished = process.WaitForExit(240_000);
        if (!finished) process.Kill(true);
        process.WaitForExit();
        File.WriteAllText(logPath, output.Result + errors.Result);
        var line = output.Result.Split('\n').LastOrDefault(l => l.StartsWith("SMOKE|"));
        if (line != null) return line.TrimEnd().Split('|');
        string why = finished ? $"crashed, exit code {process.ExitCode}" : "timed out";
        return ["SMOKE", champion, "NO RESULT", "-", "1", "-", "-", "-", "-", why];
    }
}
