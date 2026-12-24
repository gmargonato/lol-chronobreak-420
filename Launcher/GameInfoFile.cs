using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GameLauncher;

/// <summary>One of the ten positions. Spell and skin are for bots; the human's are on <see cref="GameInfoFile"/>.</summary>
public sealed class Slot
{
    public string? Champion;
    /// <summary>Roll a new champion (and skin) on every Play. <see cref="Champion"/> is then the last one rolled.</summary>
    public bool RandomChampion;
    /// <summary>The bot entry's original text, if it came from the file.</summary>
    public string? Source;
    /// <summary>The bot's second spell (the first is always Flash), or null for random.</summary>
    public string? Spell;
    /// <summary>The skin number in the file. With <see cref="RandomSkin"/>, the last one rolled.</summary>
    public int? Skin;
    public bool RandomSkin = true;
}

/// <summary>
/// The lineup in GameInfo.json. Only the "players" array is ever rewritten; everything around it, comments
/// included, is kept byte for byte.
/// </summary>
public sealed class GameInfoFile
{
    public static readonly string[] Lanes = ["TOP", "JUNGLE", "MID", "ADC", "SUP"];

    private const string DefaultHuman =
        """{ "playerId": 1, "blowfishKey": "17BLOhi6KZsTtldTsizvHg==", "rank": "DIAMOND", "name": "Player", "champion": "", "team": "BLUE", "skin": 0, "summoner1": "SummonerHeal", "summoner2": "SummonerFlash", "ribbon": 2, "icon": 0 }""";

    private static readonly JsonReaderOptions ReaderOptions =
        new() { CommentHandling = JsonCommentHandling.Allow, AllowTrailingCommas = true };
    private static readonly JsonDocumentOptions DocumentOptions =
        new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private static readonly JsonSerializerOptions StringOptions =
        new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly string _path;
    private readonly byte[] _original;
    private readonly string _newLine;
    private int _arrayStart = -1, _arrayEnd = -1;
    private string _human = DefaultHuman;
    private string _botHelp = "";
    private readonly List<string> _arrayComments = [];

    /// <summary>Blue is 0-4 and Red is 5-9, each in <see cref="Lanes"/> order.</summary>
    public Slot[] Slots { get; } = Enumerable.Range(0, 10).Select(_ => new Slot()).ToArray();
    /// <summary>Position of the human player, or -1 when the file has none.</summary>
    public int You { get; private set; } = -1;
    public int Skin { get; set; }
    /// <summary>Roll a new skin on every Play. Kept in the file as "randomSkin", which the server ignores.</summary>
    public bool RandomSkin { get; set; }
    public string Spell1 { get; set; } = "SummonerHeal";
    public string Spell2 { get; set; } = "SummonerFlash";
    /// <summary>Entries that do not fit the ten positions and would be lost on save.</summary>
    public List<string> Dropped { get; } = [];

    public bool HasHuman => You >= 0 && Slots[You].Champion != null;

    private GameInfoFile(string path, byte[] bytes)
    {
        _path = path;
        _original = bytes;
        _newLine = bytes.AsSpan().IndexOf("\r\n"u8) >= 0 ? "\r\n" : "\n";
    }

    public static GameInfoFile Load(string path)
    {
        var file = new GameInfoFile(path, File.ReadAllBytes(path));
        file.Parse();
        return file;
    }

    // ---- Editing ----

    public void Assign(int slot, string champion) => Edit(() =>
    {
        if (Slots[slot].RandomChampion || !string.Equals(Slots[slot].Champion, champion, StringComparison.OrdinalIgnoreCase))
            Slots[slot] = new Slot { Champion = champion };
    });

    public void Clear(int slot) => Edit(() => Slots[slot] = new Slot());

    /// <summary>
    /// Makes a seat random. It is kept in the file as "randomChampion", which the server ignores, next to a real
    /// champion, so that run.bat can still start the saved lineup.
    /// </summary>
    public void SetRandom(int slot, string firstPick) =>
        Edit(() => Slots[slot] = new Slot { Champion = firstPick, RandomChampion = true });

    public void Swap(int a, int b) => Edit(() => (Slots[a], Slots[b]) = (Slots[b], Slots[a]));

    public void SetYou(int slot) => Edit(() => You = slot);

    /// <summary>Skin numbers belong to a champion, so the skin resets when the human's champion changes.</summary>
    private void Edit(Action change)
    {
        var before = Human();
        change();
        if (before != Human()) Skin = 0;

        (string?, bool) Human() => You >= 0 ? (Slots[You].Champion?.ToUpperInvariant(), Slots[You].RandomChampion) : default;
    }

    // ---- Reading ----

    private void Parse()
    {
        int bom = _original.AsSpan().StartsWith("\uFEFF"u8) ? 3 : 0;
        var reader = new Utf8JsonReader(_original.AsSpan(bom), ReaderOptions);
        var entries = new List<string>();

        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1 || !reader.ValueTextEquals("players"))
                continue;
            ReadToken(ref reader);
            if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("\"players\" is not a list.");
            _arrayStart = bom + (int)reader.TokenStartIndex;
            entries.Clear();
            _arrayComments.Clear();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                int start = bom + (int)reader.TokenStartIndex;
                bool comment = reader.TokenType == JsonTokenType.Comment;
                if (!comment) reader.Skip();
                string text = Encoding.UTF8.GetString(_original, start, bom + (int)reader.BytesConsumed - start).Trim();
                (comment ? _arrayComments : entries).Add(text);
            }
            _arrayEnd = bom + (int)reader.BytesConsumed;
        }
        if (_arrayStart < 0) throw new JsonException("No \"players\" list was found.");
        PlaceEntries(entries);
    }

    private void PlaceEntries(List<string> entries)
    {
        var bots = new List<(string Text, JsonElement Data)>();
        JsonElement? human = null;
        foreach (string text in entries)
        {
            using var doc = JsonDocument.Parse(text, DocumentOptions);
            var data = doc.RootElement.Clone();
            if (data.ValueKind != JsonValueKind.Object) { Dropped.Add($"Unrecognized entry: {text}"); continue; }
            if (IsBot(data)) bots.Add((text, data));
            else if (human == null) { human = data; _human = text; }
            else Dropped.Add($"{Text(data, "champion")} (a second human player)");
        }

        int humanTeam = -1;
        if (human is { } h)
        {
            Skin = Number(h, "skin") ?? 0;
            RandomSkin = IsTrue(h, "randomSkin");
            Spell1 = Text(h, "summoner1") ?? "SummonerFlash";
            Spell2 = Text(h, "summoner2") ?? "SummonerHeal";
            humanTeam = Math.Max(0, TeamIndex(Text(h, "team")));
            int lane = LaneIndex(Text(h, "lane"));
            if (lane >= 0) PlaceHuman(humanTeam * 5 + lane);
        }

        foreach (var (text, data) in bots)
        {
            string champion = Text(data, "champion") ?? "";
            int team = TeamIndex(Text(data, "team"));
            int lane = LaneIndex(Text(data, "lane"));
            if (lane < 0) lane = 2; // The server plays unknown lanes as MID.
            if (_botHelp == "") _botHelp = LeadingComments(text);
            if (team < 0 || champion == "")
                Dropped.Add($"{(champion == "" ? "A bot without a champion" : champion)} (bot, team \"{Text(data, "team")}\")");
            else if (Slots[team * 5 + lane].Champion != null)
                Dropped.Add($"{champion} (bot, {(team == 0 ? "BLUE" : "RED")} {Lanes[lane]} is already taken)");
            else
                Slots[team * 5 + lane] = new Slot
                {
                    Champion = champion,
                    RandomChampion = IsTrue(data, "randomChampion"),
                    Source = text,
                    Spell = BotSpell(data),
                    Skin = Number(data, "skin"),
                    RandomSkin = IsTrue(data, "randomSkin") || Number(data, "skin") == null
                };
        }

        if (human != null && You < 0)
        {
            int free = Enumerable.Range(humanTeam * 5, 5).FirstOrDefault(i => Slots[i].Champion == null, -1);
            if (free < 0)
            {
                free = humanTeam * 5 + 3;
                Dropped.Add($"{Slots[free].Champion} (bot, its team already has five players)");
            }
            PlaceHuman(free);
        }

        void PlaceHuman(int slot)
        {
            You = slot;
            string? champion = Text(human!.Value, "champion");
            Slots[slot] = string.IsNullOrEmpty(champion) ? new Slot()
                : new Slot { Champion = champion, RandomChampion = IsTrue(human!.Value, "randomChampion") };
        }
    }

    private static bool IsBot(JsonElement e) =>
        e.TryGetProperty("bot", out var bot) && bot.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? bot.GetBoolean()
            : e.TryGetProperty("playerId", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out long n) && n == -1;

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : null;

    private static bool IsTrue(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>Same rule as the server: the first of summoner2 and summoner1 that is not Flash.</summary>
    private static string? BotSpell(JsonElement e) =>
        new[] { Text(e, "summoner2"), Text(e, "summoner1") }
            .FirstOrDefault(s => !string.IsNullOrEmpty(s) && !s.Equals("SummonerFlash", StringComparison.OrdinalIgnoreCase));

    private static int LaneIndex(string? lane) => Array.IndexOf(Lanes, lane?.Trim().ToUpperInvariant());

    private static int TeamIndex(string? team) => team?.ToUpperInvariant() switch
    {
        "BLUE" or "ORDER" => 0,
        "RED" or "PURPLE" or "CHAOS" => 1,
        _ => -1
    };

    /// <summary>The comment block between an entry's opening brace and its first property.</summary>
    private static string LeadingComments(string entry)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(entry), ReaderOptions);
        reader.Read();
        int end = 1;
        while (reader.Read() && reader.TokenType == JsonTokenType.Comment) end = (int)reader.BytesConsumed;
        return Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(entry), 1, end - 1).Trim();
    }

    private static void ReadToken(ref Utf8JsonReader reader)
    {
        while (reader.Read() && reader.TokenType == JsonTokenType.Comment) { }
    }

    // ---- Writing ----

    /// <summary>The full new file content. The human comes first: the server starts the client as the first player.</summary>
    public byte[] Build()
    {
        if (!HasHuman) throw new InvalidOperationException("The YOU position has no champion.");

        string inner = _newLine + "\t\t";
        var entries = new List<string>
        {
            SetProperties(_human,
                ("champion", Slots[You].Champion!), ("randomChampion", Slots[You].RandomChampion ? true : null), ("team", TeamName(You)), ("lane", Lanes[You % 5]),
                ("skin", Skin), ("randomSkin", RandomSkin ? true : null), ("summoner1", Spell1), ("summoner2", Spell2))
        };
        for (int i = 0; i < Slots.Length; i++)
        {
            if (i == You || Slots[i].Champion is not { } champion) continue;
            string text = Slots[i].Source ??
                $"{{{inner}\t\"bot\": true,{inner}\t\"champion\": \"\",{inner}\t\"team\": \"\",{inner}\t\"lane\": \"\"{inner}}}";
            var values = new List<(string, object?)>
            {
                ("champion", champion), ("randomChampion", Slots[i].RandomChampion ? true : null), ("team", TeamName(i)), ("lane", Lanes[i % 5]),
                ("skin", Slots[i].Skin), ("randomSkin", Slots[i].RandomSkin && Slots[i].Skin != null ? true : null)
            };
            using (var doc = JsonDocument.Parse(text, DocumentOptions))
            {
                if (BotSpell(doc.RootElement) != Slots[i].Spell)
                    values.AddRange([("summoner1", null), ("summoner2", Slots[i].Spell)]);
            }
            entries.Add(SetProperties(text, [.. values]));
        }

        var comments = new List<string>(_arrayComments);
        if (_botHelp != "" && !entries.Skip(1).Any(e => e.Contains(_botHelp)) && !comments.Contains(_botHelp))
        {
            if (entries.Count > 1) entries[1] = "{" + inner + "\t" + _botHelp + entries[1][1..];
            else comments.Add(_botHelp);
        }

        var array = new StringBuilder("[");
        array.Append(inner).AppendJoin("," + inner, entries);
        foreach (string comment in comments) array.Append(inner).Append(comment);
        array.Append(_newLine).Append("\t]");
        return [.. _original[.._arrayStart], .. Encoding.UTF8.GetBytes(array.ToString()), .. _original[_arrayEnd..]];
    }

    public bool ChangedOnDisk() => !File.Exists(_path) || !File.ReadAllBytes(_path).AsSpan().SequenceEqual(_original);

    /// <summary>Picks a new champion for every random seat. Call before <see cref="RollSkins"/>.</summary>
    public void RollChampions(Func<int, string> pick)
    {
        for (int i = 0; i < Slots.Length; i++)
        {
            int seat = i;
            if (Slots[seat].RandomChampion) Edit(() => Slots[seat].Champion = pick(seat));
        }
    }

    /// <summary>Picks a new skin for everyone set to random. A random champion always gets a random skin.</summary>
    public void RollSkins(Func<string, int> pick)
    {
        if (HasHuman && (RandomSkin || Slots[You].RandomChampion)) Skin = pick(Slots[You].Champion!);
        foreach (var slot in Slots)
            if (slot != Slots[Math.Max(You, 0)] && slot.Champion is { } champion && (slot.RandomSkin || slot.RandomChampion)) slot.Skin = pick(champion);
    }

    /// <summary>Writes the file, keeping the very first version as GameInfo.json.bak. Reload afterwards.</summary>
    public void Save()
    {
        byte[] bytes = Build();
        if (bytes.AsSpan().SequenceEqual(_original) && !ChangedOnDisk()) return;
        string backup = _path + ".bak", temp = _path + ".tmp";
        if (File.Exists(_path) && !File.Exists(backup)) File.Copy(_path, backup);
        File.WriteAllBytes(temp, bytes);
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, _path, overwrite: true);
                return;
            }
            catch (Exception e) when (attempt < 4 && (e is IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(50); // OneDrive or an editor can hold the file for a moment.
            }
        }
    }

    private static string TeamName(int slot) => slot < 5 ? "BLUE" : "RED";

    /// <summary>
    /// Sets top-level properties in an entry's text (null removes one), leaving everything else and equal values untouched.
    /// </summary>
    private static string SetProperties(string entry, params (string Name, object? Value)[] values)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(entry);
        var edits = new List<(int Start, int End, string Text)>();
        var missing = values.Where(v => v.Value != null).ToList();
        int anchor = -1, previousEnd = -1, removeUntilNext = -1;

        var reader = new Utf8JsonReader(bytes, ReaderOptions);
        reader.Read();
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            string name = reader.GetString()!;
            int nameStart = (int)reader.TokenStartIndex;
            if (removeUntilNext >= 0)
            {
                edits.Add((removeUntilNext, nameStart, ""));
                removeUntilNext = -1;
            }
            ReadToken(ref reader);
            int start = (int)reader.TokenStartIndex;
            string? current = reader.TokenType == JsonTokenType.String ? reader.GetString()
                : reader.TokenType is JsonTokenType.Number or JsonTokenType.True or JsonTokenType.False
                    ? Encoding.UTF8.GetString(reader.ValueSpan) : null;
            reader.Skip();
            int end = (int)reader.BytesConsumed;
            if (name == "champion") anchor = end;

            int index = Array.FindIndex(values, v => v.Name == name);
            if (index >= 0 && values[index].Value == null)
            {
                // Take the comma before it along; the first property takes the one after it instead.
                if (previousEnd >= 0) edits.Add((previousEnd, end, ""));
                else removeUntilNext = nameStart;
                if (previousEnd >= 0) previousEnd = end;
                continue;
            }
            previousEnd = end;
            if (index < 0) continue;
            missing.RemoveAll(v => v.Name == name);
            if (!string.Equals(current?.Trim(), values[index].Value!.ToString(), StringComparison.OrdinalIgnoreCase))
                edits.Add((start, end, JsonSerializer.Serialize(values[index].Value, StringOptions)));
        }

        // New properties go right after "champion" (or first), on their own line when the entry is multi-line.
        string newLine = !entry.Contains('\n') ? " " : (entry.Contains("\r\n") ? "\r\n" : "\n") + "\t\t\t";
        foreach (var (name, value) in missing)
        {
            string pair = $"\"{name}\": {JsonSerializer.Serialize(value, StringOptions)}";
            edits.Add(anchor >= 0 ? (anchor, anchor, "," + newLine + pair) : (1, 1, newLine + pair + ","));
        }

        foreach (var (start, end, text) in edits.OrderByDescending(e => e.Start).ThenByDescending(e => e.End))
            bytes = [.. bytes[..start], .. Encoding.UTF8.GetBytes(text), .. bytes[end..]];
        return Encoding.UTF8.GetString(bytes);
    }
}
