using System.Text.RegularExpressions;
using System.Globalization;
using System.Numerics;

namespace ChampionLab;

/// <summary>One line of a scenario: "[actor:] verb args... key=value...".</summary>
internal sealed class Line
{
    public int Number;
    public string Text = "";
    public string Actor = "me";
    public string Verb = "";
    public List<string> Args = [];
    public Dictionary<string, string> Keys = new(StringComparer.OrdinalIgnoreCase);

    public static Line Parse(string text, int number)
    {
        // Not every '#': units the scripts create are called "AnnieTibbers#1".
        text = Regex.Replace(text, @"(^|\s)#.*", "");
        var tokens = text.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).ToList();
        if (tokens.Count == 0) return null;
        var line = new Line { Number = number, Text = string.Join(' ', tokens) };
        if (tokens[0].EndsWith(':'))
        {
            line.Actor = tokens[0][..^1];
            tokens.RemoveAt(0);
            if (tokens.Count == 0) throw new ScenarioError($"line {number}: actor without an action");
        }
        if (tokens[0] == "spawn" && tokens.Count > 1) tokens.RemoveAt(0);
        line.Verb = tokens[0].ToLowerInvariant();
        foreach (var token in tokens.Skip(1))
        {
            int eq = token.IndexOf('=');
            if (eq > 0 && char.IsLetter(token[0])) line.Keys[token[..eq]] = token[(eq + 1)..];
            else line.Args.Add(token);
        }
        return line;
    }

    public string Arg(int i) => i < Args.Count ? Args[i] : throw new ScenarioError($"line {Number}: \"{Text}\" needs more arguments");
    public string Key(string key, string fallback = null) => Keys.GetValueOrDefault(key, fallback);
    public float Float(string key, float fallback) => Keys.TryGetValue(key, out var v) ? Num(v) : fallback;
    public static float Num(string v) => float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)
        ? f : throw new ScenarioError($"\"{v}\" is not a number");

    public static bool TryPoint(string v, out Vector2 point)
    {
        point = default;
        var p = v.Split(',');
        if (p.Length != 2 || !float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            || !float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)) return false;
        point = new(x, y);
        return true;
    }
}

internal sealed class ScenarioError(string message) : Exception(message);

internal sealed class Scenario
{
    public List<Line> Champions = [];   // "champion" (the one under test, "me"), "enemy" and "ally" champions
    public List<Line> Actions = [];
    public int Seed = 1;
    public int TickRate = 60;
    public bool Cooldowns = true, ManaCosts = true;
    /// <summary>World position that scenario coordinates are relative to: the open middle of the bottom lane.</summary>
    public Vector2 Origin = new(8700, 1350);

    public static Scenario Parse(IEnumerable<string> lines)
    {
        var scenario = new Scenario();
        int number = 0;
        foreach (var text in lines) scenario.Add(Line.Parse(text, ++number));
        if (scenario.Champions.All(c => c.Verb != "champion"))
            throw new ScenarioError("the scenario needs a \"champion <Name>\" line");
        return scenario;
    }

    public void Add(Line line)
    {
        if (line is null) return;
        switch (line.Verb)
        {
            case "champion":
                line.Args.Insert(0, "me");
                Champions.Add(line);
                break;
            case "enemy" or "ally":
                Champions.Add(line);
                break;
            case "seed": Seed = (int)Line.Num(line.Arg(0)); break;
            case "tickrate": TickRate = (int)Line.Num(line.Arg(0)); break;
            case "nocooldowns": Cooldowns = false; break;
            case "nomana": ManaCosts = false; break;
            case "origin":
                Origin = Line.TryPoint(line.Arg(0), out var o) ? o : throw new ScenarioError($"line {line.Number}: origin x,y");
                break;
            default: Actions.Add(line); break;
        }
    }
}
