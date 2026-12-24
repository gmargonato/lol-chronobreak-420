using System.IO;
using System.Text.Json;

namespace GameLauncher;

/// <summary>
/// The human's summoner spells for each lane, kept in Settings/LauncherSpells.json. A lane that was never set, or that
/// is not valid in the file, uses its default pair. The spells of the next match are still the ones in GameInfo.json.
/// </summary>
public sealed class LaneSpells
{
    private static readonly JsonSerializerOptions Options =
        new() { WriteIndented = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip };

    private readonly string _path;
    private readonly Dictionary<string, string[]> _byLane = new()
    {
        ["TOP"] = ["SummonerTeleport", "SummonerFlash"],
        ["JUNGLE"] = ["SummonerSmite", "SummonerFlash"],
        ["MID"] = ["SummonerDot", "SummonerFlash"],
        ["ADC"] = ["SummonerHeal", "SummonerFlash"],
        ["SUP"] = ["SummonerExhaust", "SummonerFlash"],
    };

    public LaneSpells(string path, IEnumerable<string> knownSpells)
    {
        _path = path;
        if (!File.Exists(path)) return;
        var known = knownSpells.ToHashSet();
        try
        {
            var saved = JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(path), Options) ?? [];
            foreach (var (lane, pair) in saved)
                if (_byLane.ContainsKey(lane) && pair is [var d, var f] && d != f && known.Contains(d) && known.Contains(f))
                    _byLane[lane] = pair;
        }
        catch (JsonException)
        {
            // Only preferences: start again from the defaults.
        }
    }

    public (string D, string F) this[string lane] => (_byLane[lane][0], _byLane[lane][1]);

    public void Remember(string lane, string d, string f)
    {
        if (this[lane] == (d, f)) return;
        _byLane[lane] = [d, f];
        File.WriteAllText(_path, JsonSerializer.Serialize(_byLane, Options));
    }
}
