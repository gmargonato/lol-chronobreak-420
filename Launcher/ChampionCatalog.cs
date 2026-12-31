using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameLauncher;

/// <summary>Something with a picture and a name: a champion, a summoner spell or a skin (no picture).</summary>
public sealed record Choice(string Id, string Name, ImageSource? Icon);

public sealed record Champion(string Id, string Name, ImageSource? Icon, IReadOnlyList<Choice> Skins, string Role, string Lane, string Released, bool Enabled = true)
{
    public double TileOpacity => Enabled ? 1.0 : 0.35;
    public string TileToolTip => Enabled ? Name : $"{Name} (Not implemented yet)";
}

/// <summary>Reads champions, skins and spells from the server content and the installed client. Never writes.</summary>
public sealed class ChampionCatalog
{
    // Transformations and pets that carry their own champion id.
    private static readonly HashSet<string> NotChampions =
        new(["OriannaNoBall", "QuinnValor", "ZedShadow", "SyndraOrbs"], StringComparer.OrdinalIgnoreCase);

    // Champions not yet implemented (Group 8).
    private static readonly HashSet<string> DisabledChampions = new(
    [
        // Group 8 (24)
        "Braum", "Darius", "Elise", "Gnar", "Hecarim", "Jayce", "Kalista", "Khazix",
        "Lissandra", "Lucian", "Lulu", "Nautilus", "Quinn", "Rengar", "Sion", "Syndra",
        "Thresh", "Varus", "Velkoz", "Vi", "Yasuo", "Zac", "Ziggs", "Zyra",
    ], StringComparer.OrdinalIgnoreCase);
    private const int MapPropId = 997;

    private static readonly (string Id, string Name, string Icon)[] SpellList =
    [
        ("SummonerFlash", "Flash", "Summoner_flash.dds"),
        ("SummonerDot", "Ignite", "SummonerIgnite.dds"),
        ("SummonerHeal", "Heal", "Summoner_heal.dds"),
        ("SummonerBarrier", "Barrier", "SummonerBarrier.dds"),
        ("SummonerExhaust", "Exhaust", "Summoner_Exhaust.dds"),
        ("SummonerSmite", "Smite", "Summoner_smite.dds"),
        ("SummonerTeleport", "Teleport", "Summoner_teleport.dds"),
        ("SummonerHaste", "Ghost", "Summoner_haste.dds"),
        ("SummonerBoost", "Cleanse", "Summoner_Boost.dds"),
        ("SummonerMana", "Clarity", "SummonerMana.dds"),
        ("SummonerClairvoyance", "Clairvoyance", "Summoner_Clairvoyance.dds"),
        ("SummonerRevive", "Revive", "Summoner_revive.dds"),
    ];

    public IReadOnlyList<Champion> Champions { get; }
    public IReadOnlyList<Choice> Spells { get; }

    private readonly Dictionary<string, Champion> _byId;
    private readonly string _clientChars;
    private readonly Dictionary<(string ChampionId, string SkinId), ImageSource?> _skinArtCache = new();

    public ChampionCatalog(string root)
    {
        string content = Path.Combine(root, "Server", "Content", "GameClient", "DATA", "Characters");
        string client = Path.Combine(ClientLocation(root), "DATA");
        _clientChars = Path.Combine(client, "Characters");
        var strings = ReadStrings(Path.Combine(client, "menu", "fontconfig_en_US.txt"));

        Champions = Directory.EnumerateDirectories(content)
            .Select(dir => (Dir: dir, Id: Path.GetFileName(dir), Ini: Path.Combine(dir, Path.GetFileName(dir) + ".ini")))
            .Where(c => File.Exists(c.Ini) && !NotChampions.Contains(c.Id))
            .Select(c => (c.Dir, c.Id, Ini: File.ReadAllText(c.Ini)))
            .Select(c => (c.Dir, c.Id, c.Ini, Number: int.TryParse(Value(c.Ini, "ChampionId"), out int n) ? n : 0))
            .Where(c => c.Number is > 0 and not MapPropId)
            // Other forms (EliseSpider, UdyrUlt...) share the champion's id and have longer names.
            .GroupBy(c => c.Number)
            .Select(g => g.MinBy(c => c.Id.Length))
            .Select(c => new Champion(c.Id,
                strings.GetValueOrDefault("game_character_displayname_" + c.Id, c.Id),
                FindIcon(Path.Combine(client, "Characters", c.Id), Value(c.Ini, "IconSquare")),
                FindSkins(c.Dir, c.Id, c.Ini, strings),
                FindRole(c.Ini),
                ChampionLanes.ById.GetValueOrDefault(c.Id, ChampionLanes.Other),
                ReleaseDates.ById.GetValueOrDefault(c.Id, ""),
                Enabled: !DisabledChampions.Contains(c.Id)))
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _byId = Champions.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);

        Spells = SpellList
            .Select(s => new Choice(s.Id, s.Name, LoadIcon(Path.Combine(client, "Spells", "Icons2D", s.Icon))))
            .ToList();
    }

    public Champion? Find(string? id) => id == null ? null : _byId.GetValueOrDefault(id);

    /// <summary>Loads and caches the 308x560 loading-screen portrait for a champion skin on demand.</summary>
    public ImageSource? LoadSkinArt(string championId, string skinId)
    {
        var key = (championId.ToLowerInvariant(), skinId.ToLowerInvariant());
        if (_skinArtCache.TryGetValue(key, out var cached)) return cached;

        ImageSource? art = null;
        if (int.TryParse(skinId, out int number))
        {
            string charDir = Path.Combine(_clientChars, championId);
            string[] candidates = number == 0
                ? [
                    Path.Combine(charDir, "Skins", "Base", $"{championId}LoadScreen.dds"),
                    Path.Combine(charDir, $"{championId}LoadScreen.dds")
                  ]
                : [
                    Path.Combine(charDir, "Skins", $"Skin{number:D2}", $"{championId}LoadScreen_{number}.dds"),
                    Path.Combine(charDir, $"{championId}LoadScreen_{number}.dds")
                  ];
            foreach (string path in candidates)
            {
                art = LoadIcon(path);
                if (art != null) break;
            }
        }
        _skinArtCache[key] = art;
        return art;
    }

    public static string ClientLocation(string root)
    {
        string path = Path.Combine(root, "Settings", "GameServerSettings.json");
        if (!File.Exists(path)) return "";
        using var doc = JsonDocument.Parse(File.ReadAllText(path),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        string location = doc.RootElement.TryGetProperty("clientLocation", out var v) ? v.GetString() ?? "" : "";
        return location.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(location)! : location;
    }

    private static string Value(string ini, string key) =>
        Regex.Match(ini, $@"^{key}[ \t]*=[ \t]*""?([^""\r\n]*)", RegexOptions.Multiline | RegexOptions.IgnoreCase).Groups[1].Value.Trim();

    /// <summary>Champion and skin names from the client's English text file.</summary>
    private static Dictionary<string, string> ReadStrings(string path)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return result;
        foreach (string line in File.ReadLines(path))
        {
            if (!line.StartsWith("tr \"game_character_", StringComparison.Ordinal)) continue;
            var m = Regex.Match(line, "^tr \"(game_character_(?:skin_)?displayname_[^\"]+)\" = \"(.+)\"");
            if (m.Success) result[m.Groups[1].Value] = m.Groups[2].Value;
        }
        return result;
    }

    /// <summary>The class in the game data, such as "mage" or "fighter,melee".</summary>
    private static string FindRole(string ini)
    {
        string tag = Value(ini, "SearchTags").Split(',')[0].Trim();
        return tag == "" ? "Other" : char.ToUpperInvariant(tag[0]) + tag[1..].ToLowerInvariant();
    }

    /// <summary>
    /// Newer champions have Skins/SkinNN folders; older ones only have [MeshSkinN] sections in the ini. When the
    /// folder exists it decides alone: the server crashes on a skin that is missing from it.
    /// </summary>
    private static List<Choice> FindSkins(string dir, string id, string ini, Dictionary<string, string> strings)
    {
        string skins = Path.Combine(dir, "Skins");
        var numbers = new SortedSet<int>(Directory.Exists(skins)
            ? Directory.EnumerateDirectories(skins)
                .Select(folder => Regex.Match(Path.GetFileName(folder), @"^Skin(\d\d+)$", RegexOptions.IgnoreCase))
                .Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value))
            : Regex.Matches(ini, @"^\[MeshSkin(\d+)\]", RegexOptions.Multiline).Select(m => int.Parse(m.Groups[1].Value)));
        numbers.Remove(0);
        return
        [
            new Choice("0", "Default", null),
            .. numbers.Select(n => new Choice(n.ToString(),
                strings.GetValueOrDefault($"game_character_skin_displayname_{id}_{n}", $"Skin {n}"), null))
        ];
    }

    private static ImageSource? FindIcon(string dir, string file) =>
        file == "" ? null : LoadIcon(Path.Combine(dir, "HUD", file)) ?? LoadIcon(Path.Combine(dir, "Info", file));

    private static ImageSource? LoadIcon(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            if (path.EndsWith(".dds", StringComparison.OrdinalIgnoreCase) && TryLoadUncompressedDds(path) is { } dds)
                return dds;
            using var stream = File.OpenRead(path);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var opaque = new FormatConvertedBitmap(frame, PixelFormats.Bgr32, null, 0);
            var icon = new WriteableBitmap(opaque);
            icon.Freeze();
            return icon;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException
            or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return null; // Shown as a text tile.
        }
    }

    /// <summary>WIC only decodes DXT-compressed DDS files; this reads uncompressed 24/32-bit BGR DDS portraits directly.</summary>
    private static ImageSource? TryLoadUncompressedDds(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> header = stackalloc byte[128];
        if (stream.Read(header) < 128) return null;
        if (header[0] != 'D' || header[1] != 'D' || header[2] != 'S' || header[3] != ' ') return null;

        uint pfFlags = BitConverter.ToUInt32(header[80..84]);
        if ((pfFlags & 0x40) == 0) return null; // Not uncompressed RGB (e.g. DXT1/DXT5)

        int height = BitConverter.ToInt32(header[12..16]);
        int width = BitConverter.ToInt32(header[16..20]);
        int bpp = BitConverter.ToInt32(header[88..92]);
        uint rMask = BitConverter.ToUInt32(header[92..96]);
        uint gMask = BitConverter.ToUInt32(header[96..100]);
        uint bMask = BitConverter.ToUInt32(header[100..104]);
        if (width <= 0 || height <= 0 || (bpp != 24 && bpp != 32)) return null;
        if (rMask != 0x00FF0000 || gMask != 0x0000FF00 || bMask != 0x000000FF) return null;

        int stride = width * (bpp / 8);
        byte[] pixels = new byte[stride * height];
        stream.ReadExactly(pixels);

        var format = bpp == 32 ? PixelFormats.Bgr32 : PixelFormats.Bgr24;
        var bitmap = BitmapSource.Create(width, height, 96, 96, format, null, pixels, stride);
        bitmap.Freeze();
        return bitmap;
    }
}
