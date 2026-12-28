using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace GameLauncher;

public sealed class GameConfigValues
{
    // gameInfo
    public bool CheatsEnabled { get; set; } = true;
    public bool ManaCostsEnabled { get; set; } = true;
    public bool CooldownsEnabled { get; set; } = true;
    public bool MinionSpawnsEnabled { get; set; } = true;
    public bool LogInPackets { get; set; }
    public bool LogOutPackets { get; set; }
    public int TickRate { get; set; } = 60;
    public int ForceStartTimer { get; set; } = 60;

    // pacing
    public double? FirstMinionsSeconds { get; set; } = 20;
    public double? FirstBuffsSeconds { get; set; } = 55;
    public double? FirstSmallCampsSeconds { get; set; } = 60;
    public double? FirstDragonSeconds { get; set; } = 150;
    public double? FirstBaronSeconds { get; set; } = 600;
    public double? PassiveGoldStartSeconds { get; set; } = 30;
    public double GoldBonusPercent { get; set; }
    public double XpBonusPercent { get; set; } = 25;
    public double XpSharedMinionPercent { get; set; } = 130;

    // aiBuffs
    public bool AiBuffsEnabled { get; set; } = true;
    public double DamageDealtPercent { get; set; }
    public double DamageTakenPercent { get; set; } = -5;
    public double JungleDamageDealtPercent { get; set; } = 25;
    public double JungleDamageTakenPercent { get; set; } = -25;
    public double HealthRegenPercent { get; set; }
    public double ManaRegenPercent { get; set; }
    public double CooldownReductionPercent { get; set; }
    public double GoldPer10Seconds { get; set; } = 5;
    public double ExperiencePercent { get; set; } = 5;
    public double RespawnTimePercent { get; set; } = -25;
}

/// <summary>
/// Reads and updates gameInfo, pacing, and aiBuffs inside GameInfo.json while keeping comments,
/// formatting, players, and every other property untouched.
/// </summary>
public sealed class GameConfigFile
{
    private static readonly JsonReaderOptions ReaderOptions =
        new() { CommentHandling = JsonCommentHandling.Allow, AllowTrailingCommas = true };
    private static readonly JsonDocumentOptions DocumentOptions =
        new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private readonly string _path;
    private readonly byte[] _original;
    private readonly string _newLine;

    public GameConfigValues Values { get; } = new();

    private GameConfigFile(string path, byte[] bytes)
    {
        _path = path;
        _original = bytes;
        _newLine = bytes.AsSpan().IndexOf("\r\n"u8) >= 0 ? "\r\n" : "\n";
    }

    public static GameConfigFile Load(string path)
    {
        var file = new GameConfigFile(path, File.ReadAllBytes(path));
        file.Parse();
        return file;
    }

    public bool ChangedOnDisk() => !File.Exists(_path) || !File.ReadAllBytes(_path).AsSpan().SequenceEqual(_original);

    private void Parse()
    {
        using var doc = JsonDocument.Parse(_original, DocumentOptions);
        var root = doc.RootElement;

        if (root.TryGetProperty("gameInfo", out var gi) && gi.ValueKind == JsonValueKind.Object)
        {
            Values.CheatsEnabled = GetBool(gi, "CHEATS_ENABLED", Values.CheatsEnabled);
            Values.ManaCostsEnabled = GetBool(gi, "MANACOSTS_ENABLED", Values.ManaCostsEnabled);
            Values.CooldownsEnabled = GetBool(gi, "COOLDOWNS_ENABLED", Values.CooldownsEnabled);
            Values.MinionSpawnsEnabled = GetBool(gi, "MINION_SPAWNS_ENABLED", Values.MinionSpawnsEnabled);
            Values.LogInPackets = GetBool(gi, "LOG_IN_PACKETS", Values.LogInPackets);
            Values.LogOutPackets = GetBool(gi, "LOG_OUT_PACKETS", Values.LogOutPackets);
            Values.TickRate = GetInt(gi, "TICK_RATE", Values.TickRate);
            Values.ForceStartTimer = GetInt(gi, "FORCE_START_TIMER", Values.ForceStartTimer);
        }

        if (root.TryGetProperty("pacing", out var pacing) && pacing.ValueKind == JsonValueKind.Object)
        {
            Values.FirstMinionsSeconds = GetOptionalDouble(pacing, "firstMinionsSeconds");
            Values.FirstBuffsSeconds = GetOptionalDouble(pacing, "firstBuffsSeconds");
            Values.FirstSmallCampsSeconds = GetOptionalDouble(pacing, "firstSmallCampsSeconds");
            Values.FirstDragonSeconds = GetOptionalDouble(pacing, "firstDragonSeconds");
            Values.FirstBaronSeconds = GetOptionalDouble(pacing, "firstBaronSeconds");
            Values.PassiveGoldStartSeconds = GetOptionalDouble(pacing, "passiveGoldStartSeconds");
            if (pacing.TryGetProperty("gold", out var gold) && gold.ValueKind == JsonValueKind.Object)
            {
                Values.GoldBonusPercent = GetDouble(gold, "bonusPercent", Values.GoldBonusPercent);
            }
            if (pacing.TryGetProperty("xp", out var xp) && xp.ValueKind == JsonValueKind.Object)
            {
                Values.XpBonusPercent = GetDouble(xp, "bonusPercent", Values.XpBonusPercent);
                Values.XpSharedMinionPercent = GetDouble(xp, "sharedMinionPercent", Values.XpSharedMinionPercent);
            }
        }

        if (root.TryGetProperty("aiBuffs", out var ai) && ai.ValueKind == JsonValueKind.Object)
        {
            Values.AiBuffsEnabled = GetBool(ai, "enabled", Values.AiBuffsEnabled);
            Values.DamageDealtPercent = GetDouble(ai, "damageDealtPercent", Values.DamageDealtPercent);
            Values.DamageTakenPercent = GetDouble(ai, "damageTakenPercent", Values.DamageTakenPercent);
            Values.JungleDamageDealtPercent = GetDouble(ai, "jungleDamageDealtPercent", Values.JungleDamageDealtPercent);
            Values.JungleDamageTakenPercent = GetDouble(ai, "jungleDamageTakenPercent", Values.JungleDamageTakenPercent);
            Values.HealthRegenPercent = GetDouble(ai, "healthRegenPercent", Values.HealthRegenPercent);
            Values.ManaRegenPercent = GetDouble(ai, "manaRegenPercent", Values.ManaRegenPercent);
            Values.CooldownReductionPercent = GetDouble(ai, "cooldownReductionPercent", Values.CooldownReductionPercent);
            Values.GoldPer10Seconds = GetDouble(ai, "goldPer10Seconds", Values.GoldPer10Seconds);
            Values.ExperiencePercent = GetDouble(ai, "experiencePercent", Values.ExperiencePercent);
            Values.RespawnTimePercent = GetDouble(ai, "respawnTimePercent", Values.RespawnTimePercent);
        }
    }

    public void Save()
    {
        byte[] bytes = _original;

        bytes = PatchSection(bytes, ["gameInfo"],
            ("CHEATS_ENABLED", Values.CheatsEnabled),
            ("MANACOSTS_ENABLED", Values.ManaCostsEnabled),
            ("COOLDOWNS_ENABLED", Values.CooldownsEnabled),
            ("MINION_SPAWNS_ENABLED", Values.MinionSpawnsEnabled),
            ("LOG_IN_PACKETS", Values.LogInPackets),
            ("LOG_OUT_PACKETS", Values.LogOutPackets),
            ("TICK_RATE", Values.TickRate),
            ("FORCE_START_TIMER", Values.ForceStartTimer));

        bytes = PatchSection(bytes, ["pacing"],
            ("firstMinionsSeconds", Values.FirstMinionsSeconds),
            ("firstBuffsSeconds", Values.FirstBuffsSeconds),
            ("firstSmallCampsSeconds", Values.FirstSmallCampsSeconds),
            ("firstDragonSeconds", Values.FirstDragonSeconds),
            ("firstBaronSeconds", Values.FirstBaronSeconds),
            ("passiveGoldStartSeconds", Values.PassiveGoldStartSeconds));

        bytes = PatchSection(bytes, ["pacing", "gold"],
            ("bonusPercent", Values.GoldBonusPercent));

        bytes = PatchSection(bytes, ["pacing", "xp"],
            ("bonusPercent", Values.XpBonusPercent),
            ("sharedMinionPercent", Values.XpSharedMinionPercent));

        bytes = PatchSection(bytes, ["aiBuffs"],
            ("enabled", Values.AiBuffsEnabled),
            ("damageDealtPercent", Values.DamageDealtPercent),
            ("damageTakenPercent", Values.DamageTakenPercent),
            ("jungleDamageDealtPercent", Values.JungleDamageDealtPercent),
            ("jungleDamageTakenPercent", Values.JungleDamageTakenPercent),
            ("healthRegenPercent", Values.HealthRegenPercent),
            ("manaRegenPercent", Values.ManaRegenPercent),
            ("cooldownReductionPercent", Values.CooldownReductionPercent),
            ("goldPer10Seconds", Values.GoldPer10Seconds),
            ("experiencePercent", Values.ExperiencePercent),
            ("respawnTimePercent", Values.RespawnTimePercent));

        if (bytes.AsSpan().SequenceEqual(_original) && !ChangedOnDisk()) return;

        string temp = _path + ".tmp";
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
                Thread.Sleep(50);
            }
        }
    }

    private byte[] PatchSection(byte[] source, string[] objectPath, params (string Name, object? Value)[] updates)
    {
        int bom = source.AsSpan().StartsWith("\uFEFF"u8) ? 3 : 0;
        var span = source.AsSpan(bom);

        if (!TryFindObjectRange(span, objectPath, out int objStart, out int objEnd))
            return source;

        objStart += bom;
        objEnd += bom;

        var edits = new List<(int Start, int End, string Text)>();
        var remaining = updates.Where(u => u.Value != null).ToList();
        int lastPropEnd = -1;
        int prevPropEnd = -1;
        int removeUntilNext = -1;

        var objSpan = source.AsSpan(objStart, objEnd - objStart);
        var reader = new Utf8JsonReader(objSpan, ReaderOptions);
        reader.Read(); // StartObject

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1)
            {
                if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                    reader.Skip();
                continue;
            }

            string name = reader.GetString()!;
            int nameStart = objStart + (int)reader.TokenStartIndex;
            if (removeUntilNext >= 0)
            {
                edits.Add((removeUntilNext, nameStart, ""));
                removeUntilNext = -1;
            }

            ReadValueToken(ref reader);
            int valStart = objStart + (int)reader.TokenStartIndex;
            string currentRaw = Encoding.UTF8.GetString(source, valStart, objStart + (int)reader.BytesConsumed - valStart);
            bool isComplex = reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray;
            if (isComplex) reader.Skip();
            int valEnd = objStart + (int)reader.BytesConsumed;
            lastPropEnd = valEnd;

            int idx = Array.FindIndex(updates, u => u.Name == name);
            if (idx < 0)
            {
                prevPropEnd = valEnd;
                continue;
            }

            var target = updates[idx].Value;
            if (target == null)
            {
                if (prevPropEnd >= 0) edits.Add((prevPropEnd, valEnd, ""));
                else removeUntilNext = nameStart;
                continue;
            }

            remaining.RemoveAll(u => u.Name == name);
            string newRaw = FormatValue(target);
            if (!ValuesEqual(currentRaw, newRaw))
                edits.Add((valStart, valEnd, newRaw));
            prevPropEnd = valEnd;
        }

        if (remaining.Count > 0)
        {
            string indent = _newLine + new string('\t', objectPath.Length + 1);
            int insertAt = lastPropEnd >= 0 ? lastPropEnd : objStart + 1;
            var sb = new StringBuilder();
            bool hasPrevious = lastPropEnd >= 0;
            foreach (var (name, value) in remaining)
            {
                if (hasPrevious) sb.Append(',');
                sb.Append(indent).Append('"').Append(name).Append("\": ").Append(FormatValue(value!));
                hasPrevious = true;
            }
            if (lastPropEnd < 0) sb.Append(_newLine).Append(new string('\t', objectPath.Length));
            edits.Add((insertAt, insertAt, sb.ToString()));
        }

        if (edits.Count == 0) return source;

        byte[] result = source;
        foreach (var (start, end, text) in edits.OrderByDescending(e => e.Start).ThenByDescending(e => e.End))
            result = [.. result[..start], .. Encoding.UTF8.GetBytes(text), .. result[end..]];
        return result;
    }

    private static bool TryFindObjectRange(ReadOnlySpan<byte> utf8, string[] path, out int start, out int end)
    {
        start = end = -1;
        int depth = 0;
        var reader = new Utf8JsonReader(utf8, ReaderOptions);
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == depth + 1
                && reader.ValueTextEquals(path[depth]))
            {
                ReadValueToken(ref reader);
                if (reader.TokenType != JsonTokenType.StartObject) return false;
                if (depth == path.Length - 1)
                {
                    start = (int)reader.TokenStartIndex;
                    reader.Skip();
                    end = (int)reader.BytesConsumed;
                    return true;
                }
                depth++;
                continue;
            }

            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray && reader.CurrentDepth > depth)
                reader.Skip();
            else if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth < depth)
                return false;
        }
        return false;
    }

    private static void ReadValueToken(ref Utf8JsonReader reader)
    {
        while (reader.Read() && reader.TokenType == JsonTokenType.Comment) { }
    }

    private static string FormatValue(object value) => value switch
    {
        bool b => b ? "true" : "false",
        int i => i.ToString(CultureInfo.InvariantCulture),
        double d => d.ToString("0.####", CultureInfo.InvariantCulture),
        _ => JsonSerializer.Serialize(value)
    };

    private static bool ValuesEqual(string rawCurrent, string rawNew)
    {
        string a = rawCurrent.Trim();
        if (a == rawNew) return true;
        if (double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out double da)
            && double.TryParse(rawNew, NumberStyles.Float, CultureInfo.InvariantCulture, out double db))
            return da == db;
        return false;
    }

    private static bool GetBool(JsonElement e, string name, bool fallback) =>
        e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : fallback;

    private static int GetInt(JsonElement e, string name, int fallback) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : fallback;

    private static double GetDouble(JsonElement e, string name, double fallback) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) ? d : fallback;

    private static double? GetOptionalDouble(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) ? d : null;
}
