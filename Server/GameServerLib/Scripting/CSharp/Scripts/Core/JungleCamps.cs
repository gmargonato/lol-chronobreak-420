using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore.Enums;
using Chronobreak.GameServer.Content.Navigation;
using Chronobreak.GameServer.GameObjects;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>Kind of neutral camp, read from <see cref="NeutralMinionCamp.CampIcon"/> (set by the map's
/// NeutralMinionSpawn script): "Camp" is a buff camp (blue/red), "Dragon"/"Baron"/"Epic" is an epic monster,
/// anything else (including the default "LesserCamp") is a small camp (wolves, wraiths, golems).</summary>
public enum JungleCampKind
{
    Small,
    Buff,
    Epic
}

/// <summary>
/// Discovers and classifies neutral jungle camps at runtime, champion-agnostic, and keeps the map's brushes
/// (from the navigation grid's grass cells) so bots can wait and ambush out of sight.
/// </summary>
public static class JungleCamps
{
    public static JungleCampKind Kind(NeutralMinionCamp camp) => camp.CampIcon switch
    {
        "Camp" => JungleCampKind.Buff,
        "Dragon" or "Baron" or "Epic" => JungleCampKind.Epic,
        _ => JungleCampKind.Small
    };

    /// <summary>True for Map 11 Scuttle Crab river camps (indices 15 and 16).</summary>
    public static bool IsScuttle(NeutralMinionCamp camp) =>
        Game.Map.Id == 11 && camp.CampIndex is 15 or 16;

    /// <summary>Readable camp name for logs and opener choice. Map 11 (reworked Summoner's Rift; Map 1 is disabled)
    /// camp indices come from LEVELS/map11/Scripts/NeutralMinionSpawn.lua; map 11 keeps the route names used by the
    /// jungle AI and labels its two river Scuttle Crabs (15/16) "Scuttle". Other maps fall back to the kind.</summary>
    public static string Name(NeutralMinionCamp camp)
    {
        // Map 1 (old Summoner's Rift) is disabled; only Map 11 is active.
        if (Game.Map.Id == 11)
        {
            switch (camp.CampIndex)
            {
                case 1: case 7: return "Blue";
                case 2: case 8: return "Wolves";
                case 3: case 9: return "Wraiths";
                case 4: case 10: return "Red";
                case 5: case 11: return "Golems";
                case 6: return "Dragon";
                case 12: return "Baron";
                case 13: case 14: return "GreatWraith";
                case 15: case 16: return "Scuttle";
            }
        }
        return Kind(camp).ToString();
    }

    /// <summary>Which team's jungle a camp is in. The level script sets this for most camps; the ones it leaves
    /// out (the Great Wraiths on map 1) go to whichever team's fountain is closer.</summary>
    public static TeamId Side(NeutralMinionCamp camp)
    {
        if (camp.BuffSide is TeamId.TEAM_ORDER or TeamId.TEAM_CHAOS)
        {
            return camp.BuffSide;
        }
        if (Kind(camp) == JungleCampKind.Epic || IsScuttle(camp))
        {
            return TeamId.TEAM_UNKNOWN;
        }
        Vector2 mid = Game.Map.NavigationGrid.MiddleOfMap;
        // Summoner's Rift: ORDER's base is at the low corner, CHAOS's at the high corner.
        return camp.Position.X + camp.Position.Y < mid.X + mid.Y ? TeamId.TEAM_ORDER : TeamId.TEAM_CHAOS;
    }

    /// <summary>All camps that currently exist on the map (buff + small + epic).</summary>
    public static List<NeutralMinionCamp> AllCamps() =>
        Game.ObjectManager.GetObjects().Values.OfType<NeutralMinionCamp>().ToList();

    /// <summary>Non-epic camps belonging to <paramref name="team"/>'s jungle.</summary>
    public static List<NeutralMinionCamp> OwnSideCamps(TeamId team) =>
        AllCamps().Where(c => Side(c) == team && Kind(c) != JungleCampKind.Epic).ToList();

    /// <summary>Non-epic camps belonging to the other team's jungle (for invades).</summary>
    public static List<NeutralMinionCamp> EnemySideCamps(TeamId team) =>
        AllCamps().Where(c => Side(c) is TeamId.TEAM_ORDER or TeamId.TEAM_CHAOS && Side(c) != team && Kind(c) != JungleCampKind.Epic).ToList();

    /// <summary>Live (unkilled) monsters currently in the camp.</summary>
    public static List<NeutralMinion> AliveMinions(NeutralMinionCamp camp) =>
        camp.Minions.OfType<NeutralMinion>().Where(m => !m.Stats.IsDead).ToList();

    /// <summary>True if the camp has live monsters to fight right now.</summary>
    public static bool IsUp(NeutralMinionCamp camp) => AliveMinions(camp).Count > 0;

    /// <summary>Respawn time in seconds once cleared (the level script's GroupsRespawnTime), with sane defaults.</summary>
    public static float RespawnSeconds(NeutralMinionCamp camp)
    {
        float r = camp.RespawnTime;
        if (r > 1000) r /= 1000f; // stored in milliseconds on some paths
        if (r > 0) return r;
        return Kind(camp) switch { JungleCampKind.Buff => 300f, JungleCampKind.Epic => 360f, _ => 50f };
    }

    /// <summary>Seconds until the camp's first spawn, from the level script timer (set at game start in seconds).
    /// 0 if already up or unknown.</summary>
    public static float FirstSpawnIn(NeutralMinionCamp camp, float now)
    {
        if (IsUp(camp)) return 0f;
        float t = camp.SpawnEndTime;
        if (t > 10000) t /= 1000f; // milliseconds
        return t > 0 ? Math.Max(0f, t - now) : 0f;
    }

    #region Brushes

    private static List<(Vector2 Center, int Cells)>? _brushes;
    internal static void ResetGeometry()
    {
        lock (_brushLock)
        {
            _brushes = null;
            _wardCells.Clear();
        }
    }

    private static readonly object _brushLock = new();

    /// <summary>Every brush on the map (connected grass cells of the navigation grid), as centre + size.</summary>
    public static IReadOnlyList<(Vector2 Center, int Cells)> Brushes
    {
        get
        {
            lock (_brushLock)
            {
                return _brushes ??= FindBrushes(Game.Map.NavigationGrid);
            }
        }
    }

    private static readonly Dictionary<Vector2, Vector2[]> _wardCells = new();

    // Brushes initializes this lookup during the same flood fill.
    internal static IReadOnlyList<Vector2> WardCells(Vector2 center)
    {
        lock (_brushLock)
        {
            return _wardCells.TryGetValue(center, out var points) ? points : Array.Empty<Vector2>();
        }
    }

    private static List<(Vector2, int)> FindBrushes(NavigationGrid grid)
    {
        var result = new List<(Vector2, int)>();
        int w = (int)grid.CellCountX, h = (int)grid.CellCountY;
        var seen = new bool[grid.Cells.Length];
        var queue = new Queue<int>();
        var points = new List<Vector2>();
        for (int start = 0; start < grid.Cells.Length; start++)
        {
            var cell = grid.Cells[start];
            if (seen[start] || cell is null || !cell.HasFlag(NavigationGridCellFlags.HAS_GRASS) || cell.HasFlag(NavigationGridCellFlags.NOT_PASSABLE))
            {
                continue;
            }
            // Flood fill one brush.
            points.Clear();
            seen[start] = true;
            queue.Enqueue(start);
            Vector2 sum = Vector2.Zero;
            int count = 0;
            while (queue.Count > 0)
            {
                int id = queue.Dequeue();
                int x = id % w, y = id / w;
                var point = grid.TranslateFromNavGrid(new Vector2(x + 0.5f, y + 0.5f));
                sum += point;
                if (grid.IsWalkable(point) && grid.IsBush(point)) points.Add(point);
                count++;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int nid = ny * w + nx;
                    var n = grid.Cells[nid];
                    if (seen[nid] || n is null || !n.HasFlag(NavigationGridCellFlags.HAS_GRASS) || n.HasFlag(NavigationGridCellFlags.NOT_PASSABLE)) continue;
                    seen[nid] = true;
                    queue.Enqueue(nid);
                }
            }
            if (count >= 6)
            {
                // Snap the centre onto a grass cell (an L-shaped brush's average can fall outside it).
                Vector2 center = sum / count;
                if (!grid.IsBush(center) || !grid.IsWalkable(center))
                {
                    center = grid.GetAllCellsInRange(center, 400).Where(c => c.HasFlag(NavigationGridCellFlags.HAS_GRASS) && !c.HasFlag(NavigationGridCellFlags.NOT_PASSABLE))
                        .Select(c => grid.TranslateFromNavGrid(c.Locator))
                        .OrderBy(p => Vector2.DistanceSquared(p, center))
                        .DefaultIfEmpty(center).First();
                }
                result.Add((center, count));
                // Only allow a center fallback if it belongs to this connected component.
                if (grid.IsBush(center) && grid.IsWalkable(center)
                    && points.Contains(grid.TranslateFromNavGrid(grid.GetCell(center).Locator)))
                    points.Add(center);
                _wardCells[center] = points.Distinct().Where(p => Vector2.Distance(p, center) <= 300f)
                    .OrderBy(p => Vector2.DistanceSquared(p, center)).ToArray();
            }
        }
        return result;
    }

    /// <summary>The nearest brush centre within <paramref name="maxDistance"/> of <paramref name="pos"/>, if any.</summary>
    public static Vector2? BrushNear(Vector2 pos, float maxDistance, Func<Vector2, bool>? filter = null) =>
        Brushes.Where(b => Vector2.Distance(b.Center, pos) <= maxDistance && (filter?.Invoke(b.Center) ?? true))
            .OrderBy(b => Vector2.Distance(b.Center, pos))
            .Select(b => (Vector2?)b.Center)
            .FirstOrDefault();

    #endregion
}
