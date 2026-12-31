using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using GameServerLib.Extensions;
using Chronobreak.GameServer.GameObjects;

namespace Chronobreak.GameServer.Content.Navigation
{
    public class NavigationGrid
    {
        /// <summary>
        /// The minimum position on the NavigationGrid in normal coordinate space (bottom left in 2D).
        /// NavigationGridCells are undefined below these minimums.
        /// </summary>
        public Vector3 MinGridPosition { get; private set; }
        /// <summary>
        /// The maximum position on the NavigationGrid in normal coordinate space (top right in 2D).
        /// NavigationGridCells are undefined beyond these maximums.
        /// </summary>
        public Vector3 MaxGridPosition { get; private set; }
        /// <summary>
        /// Calculated resolution of the Navigation Grid (percentage of a cell 1 normal unit takes up, not to be confused with 1/CellSize).
        /// Multiple used to convert cell-based coordinates back into normal coordinates (CellCountX/Z / TranslationMaxGridPosition).
        /// </summary>
        public Vector3 TranslationMaxGridPosition { get; private set; }
        /// <summary>
        /// Ideal number of normal units a cell takes up (not fully accurate, but mostly, refer to TranslationMaxGridPosition for true size).
        /// </summary>
        public float CellSize { get; private set; }
        /// <summary>
        /// Width of the Navigation Grid in cells.
        /// </summary>
        public uint CellCountX { get; private set; }
        /// <summary>
        /// Height of the Navigation Grid in cells.
        /// </summary>
        public uint CellCountY { get; private set; }
        /// <summary>
        /// Array of all cells contained in this Navigation Grid.
        /// </summary>
        public NavigationGridCell[] Cells { get; private set; }
        /// <summary>
        /// Array of region tags where each index represents a cell's index.
        /// </summary>
        public uint[] RegionTags { get; private set; }
        /// <summary>
        /// Table of regions possible in the current Navigation Grid.
        /// Regions are the areas representing key points on a map. In the case of OldSR, this could be lanes top, middle, or bot, and the last region being jungle.
        /// *NOTE*: Regions only exist in Navigation Grids with a version of 5 or higher. OldSR is version 3.
        /// </summary>
        public NavigationRegionTagTable RegionTagTable { get; private set; }
        /// <summary>
        /// Number of sampled heights in the X coordinate plane.
        /// </summary>
        public uint SampledHeightsCountX { get; private set; }
        /// <summary>
        /// Number of sampled heights in the Y coordinate plane (Z coordinate in 3D space).
        /// </summary>
        public uint SampledHeightsCountY { get; private set; }
        /// <summary>
        /// Multiple used to convert from normal coordinates to an index format used to get sampled heights from the Navigation Grid.
        /// </summary>
        /// TODO: Seems to be volatile. If there ever comes a time when Navigation Grid editing becomes easy, that'd be the perfect time to rework the methods for getting sampled heights.
        public Vector2 SampledHeightsDistance { get; private set; }
        /// <summary>
        /// Array of sampled heights where each index represents a cell's index (depends on SampledHeightsCountX/Y).
        /// </summary>
        public float[] SampledHeights { get; private set; }
        /// <summary>
        /// Grid of hints.
        /// Function likely related to pathfinding.
        /// Currently Unused.
        /// </summary>
        public NavigationHintGrid HintGrid { get; private set; }
        /// <summary>
        /// Width of the map in normal coordinate space, where the origin is at (0, 0).
        /// *NOTE*: Not to be confused with MaxGridPosition.X, whos origin is at MinGridPosition.
        /// </summary>
        public float MapWidth { get; private set; }
        /// <summary>
        /// Height of the map in normal coordinate space, where the origin is at (0, 0).
        /// *NOTE*: Not to be confused with MaxGridPosition.Z, whos origin is at MinGridPosition.
        /// </summary>
        public float MapHeight { get; private set; }
        /// <summary>
        /// Center of the map in normal coordinate space.
        /// </summary>
        public Vector2 MiddleOfMap { get; private set; }

        public NavigationGrid(string fileLocation) : this(File.OpenRead(fileLocation)) { }
        public NavigationGrid(byte[] buffer) : this(new MemoryStream(buffer)) { }
        public NavigationGrid(Stream stream)
        {
            using (BinaryReader br = new BinaryReader(stream))
            {
                byte major = br.ReadByte();
                ushort minor = major != 2 ? br.ReadUInt16() : (ushort)0;
                if (major != 2 && major != 3 && major != 5 && major != 7)
                {
                    throw new Exception(string.Format("Unsupported Navigation Grid Version: {0}.{1}", major, minor));
                }

                MinGridPosition = br.ReadVector3();
                MaxGridPosition = br.ReadVector3();

                CellSize = br.ReadSingle();
                CellCountX = br.ReadUInt32();
                CellCountY = br.ReadUInt32();

                Cells = new NavigationGridCell[CellCountX * CellCountY];
                RegionTags = new uint[CellCountX * CellCountY];

                if (major == 2 || major == 3 || major == 5)
                {
                    for (int i = 0; i < Cells.Length; i++)
                    {
                        Cells[i] = NavigationGridCell.ReadVersion5(br, i);
                    }

                    if (major == 5)
                    {
                        for (int i = 0; i < RegionTags.Length; i++)
                        {
                            RegionTags[i] = br.ReadUInt16();
                        }
                    }
                }
                else if (major == 7)
                {
                    for (int i = 0; i < Cells.Length; i++)
                    {
                        Cells[i] = NavigationGridCell.ReadVersion7(br, i);
                    }
                    for (int i = 0; i < Cells.Length; i++)
                    {
                        Cells[i].SetFlags((NavigationGridCellFlags)br.ReadUInt16());
                    }

                    for (int i = 0; i < RegionTags.Length; i++)
                    {
                        RegionTags[i] = br.ReadUInt32();
                    }
                }

                if (major >= 5)
                {
                    uint groupCount = major == 5 ? 4u : 8u;
                    RegionTagTable = new NavigationRegionTagTable(br, groupCount);
                }

                SampledHeightsCountX = br.ReadUInt32();
                SampledHeightsCountY = br.ReadUInt32();
                SampledHeightsDistance = br.ReadVector2();
                SampledHeights = new float[SampledHeightsCountX * SampledHeightsCountY];
                for (int i = 0; i < SampledHeights.Length; i++)
                {
                    SampledHeights[i] = br.ReadSingle();
                }

                HintGrid = new NavigationHintGrid(br);

                MapWidth = MaxGridPosition.X + MinGridPosition.X;
                MapHeight = MaxGridPosition.Z + MinGridPosition.Z;
                MiddleOfMap = new Vector2(MapWidth / 2, MapHeight / 2);
            }
        }

        /// <summary>
        /// Finds a path of waypoints, which are aligned by the cells of the navgrid (A* method), that lead to a set destination.
        /// </summary>
        /// <param name="from">Point that the path starts at.</param>
        /// <param name="to">Point that the path ends at.</param>
        /// <param name="distanceThreshold">Amount of distance away from terrain that the path should be.</param>
        /// <returns>List of points forming a path in order: from -> to</returns>
        public List<Vector2> GetPath(Vector2 from, Vector2 to, float distanceThreshold = 0)
        {
            return GetPath(from, to, distanceThreshold, true);
        }

        private List<Vector2> GetPath(Vector2 from, Vector2 to, float distanceThreshold, bool canEscapePocket)
        {
            if (from == to)
            {
                return null;
            }

            // A unit standing where it doesn't fit (e.g. a fountain spawn slot hugging a wall) can't leave by
            // the clearance-checked search, so every path from there failed and the unit never moved. Path from
            // the nearest spot where it fits instead, and step there first.
            if (distanceThreshold > 0 && !IsWalkable(from, distanceThreshold))
            {
                Vector2 exit = GetClosestTerrainExit(from, distanceThreshold + 1.0f);
                if (exit != from && Vector2.DistanceSquared(exit, from) < 400f * 400f && IsWalkable(exit, distanceThreshold))
                {
                    var fromExit = GetPath(exit, to, distanceThreshold);
                    if (fromExit is { Count: > 0 })
                    {
                        fromExit.Insert(0, from);
                        return fromExit;
                    }
                }
            }

            var fromNav = TranslateToNavGrid(from);
            var cellFrom = GetCell(fromNav, false);
            //var goal = GetClosestWalkableCell(to, distanceThreshold, true);
            to = GetClosestTerrainExit(to, distanceThreshold);
            var toNav = TranslateToNavGrid(to);
            var cellTo = GetCell(toNav, false);

            if (cellFrom == null || cellTo == null)
            {
                return null;
            }
            if (cellFrom.ID == cellTo.ID)
            {
                return new List<Vector2>(2) { from, to };
            }

            // A size large enough not to relocate the array while playing Summoner's Rift.
            // Each queue entry is a cell and its path cost; the path itself is rebuilt from parent links at the end
            // (copying the whole path for every explored cell made long searches very expensive).
            // A cell is closed as soon as it is first queued, so its parent never changes: same paths as before.
            var priorityQueue = new PriorityQueue<(NavigationGridCell Cell, float Cost), float>(1024);
            var parents = new Dictionary<int, NavigationGridCell>();
            priorityQueue.Enqueue((cellFrom, 0), Vector2.Distance(fromNav, toNav));

            var closedList = new HashSet<int>
            {
                cellFrom.ID
            };

            NavigationGridCell cell;

            // while there are still paths to explore
            while (true)
            {
                if (!priorityQueue.TryDequeue(out var element, out _))
                {
                    // No solution. If the search barely left the start, the unit isn't far from a way out: it stands
                    // where it fits, but from where no neighbouring cell center can be reached (e.g. between a turret
                    // and a wall). Step to the nearest open spot first, otherwise it could never move again.
                    if (canEscapePocket && parents.Count <= POCKET_MAX_CELLS
                        && FindOpenSpot(from, distanceThreshold, CellSize * 3.5f, true) is Vector2 open)
                    {
                        var fromOpen = GetPath(open, to, distanceThreshold, false);
                        if (fromOpen is { Count: > 0 })
                        {
                            fromOpen.Insert(0, from);
                            return fromOpen;
                        }
                    }
                    return null;
                }

                float currentCost = element.Cost;
                cell = element.Cell;

                // found the min solution
                if (cell.ID == cellTo.ID)
                {
                    break;
                }

                foreach (NavigationGridCell neighborCell in GetCellNeighbors(cell))
                {
                    // if the neighbor is in the closed list - skip
                    if (closedList.Contains(neighborCell.ID))
                    {
                        continue;
                    }

                    Vector2 neighborCellCoord = toNav;
                    // The target point is always walkable,
                    // we made sure of this at the beginning of the function
                    if (neighborCell.ID != cellTo.ID)
                    {
                        neighborCellCoord = neighborCell.GetCenter();

                        Vector2 cellCoord = fromNav;
                        if (cell.ID != cellFrom.ID)
                        {
                            cellCoord = cell.GetCenter();
                        }

                        // close cell if not walkable or circle LOS check fails (start cell skipped as it always fails)
                        bool blocked = cell.ID != cellFrom.ID
                            ? AdjacentBlocked(cell, neighborCell, distanceThreshold)
                            : CastCircle(cellCoord, neighborCellCoord, distanceThreshold, false);
                        if (blocked)
                        {
                            closedList.Add(neighborCell.ID);
                            continue;
                        }
                    }

                    parents[neighborCell.ID] = cell;

                    // Add 1 for every cell used. The cell's own ArrivalCost, Heuristic and AdditionalCost must stay out:
                    // they are what the original engine's last search left behind when the file was saved. They are zero
                    // on the old maps, but up to 65000 on Map 11, where they flooded the map and bent the paths.
                    float cost = currentCost + 1;

                    priorityQueue.Enqueue(
                        (neighborCell, cost), cost
                        + Vector2.Distance(neighborCellCoord, toNav)
                    );

                    closedList.Add(neighborCell.ID);
                }
            }

            // Rebuild the path from the goal back to the start.
            var path = new List<NavigationGridCell>();
            for (var step = cell; ; step = parents[step.ID])
            {
                path.Add(step);
                if (step.ID == cellFrom.ID)
                {
                    break;
                }
            }
            path.Reverse();

            SmoothPath(path, distanceThreshold);

            var returnList = new List<Vector2>(path.Count)
            {
                from
            };
            for (int i = 1; i < path.Count - 1; i++)
            {
                var navGridCell = path[i];
                returnList.Add(TranslateFromNavGrid(navGridCell.Locator));
            }
            returnList.Add(to);

            return returnList;
        }

        // A failed search that reached no more cells than this started in a pocket.
        private const int POCKET_MAX_CELLS = 8;
        // An area with at least this many reachable cells is open ground. Pockets have one or two cells;
        // the smallest real area is a base platform on the Ascension map (under 190 cells).
        private const int OPEN_AREA_CELLS = 64;

        /// <summary>
        /// Whether a unit standing at the given position can walk away from it, by the same rules as GetPath.
        /// Being walkable is not enough: the unit may fit there without being able to reach any neighbouring cell.
        /// </summary>
        public bool CanLeave(Vector2 position, float radius)
        {
            return CanLeave(position, radius, null);
        }

        /// <param name="deadEnds">Cells known to belong to closed areas. Extended when this returns false.</param>
        private bool CanLeave(Vector2 position, float radius, HashSet<int>? deadEnds)
        {
            var start = TranslateToNavGrid(position);
            var startCell = GetCell(start, false);
            if (startCell == null)
            {
                return false;
            }

            var reached = new HashSet<int> { startCell.ID };
            var queue = new Queue<NavigationGridCell>();
            queue.Enqueue(startCell);
            while (queue.TryDequeue(out var cell))
            {
                foreach (var neighbor in GetCellNeighbors(cell))
                {
                    if (reached.Contains(neighbor.ID))
                    {
                        continue;
                    }
                    bool blocked = cell.ID == startCell.ID
                        ? CastCircle(start, neighbor.GetCenter(), radius, false)
                        : AdjacentBlocked(cell, neighbor, radius);
                    if (blocked)
                    {
                        continue;
                    }
                    reached.Add(neighbor.ID);
                    if (reached.Count >= OPEN_AREA_CELLS)
                    {
                        return true;
                    }
                    queue.Enqueue(neighbor);
                }
            }
            deadEnds?.UnionWith(reached);
            return false;
        }

        /// <summary>
        /// Finds the cell center closest to the given position from which a unit can walk away.
        /// </summary>
        /// <param name="requireClearLine">Whether the straight line to it must not cross terrain.</param>
        /// <returns>Null if there is none within the given distance.</returns>
        public Vector2? FindOpenSpot(Vector2 position, float radius, float maxDistance, bool requireClearLine)
        {
            var origin = TranslateToNavGrid(position);
            var candidates = new List<NavigationGridCell>(GetAllCellsInRange(position, maxDistance));
            candidates.Sort((a, b) => Vector2.DistanceSquared(a.GetCenter(), origin)
                .CompareTo(Vector2.DistanceSquared(b.GetCenter(), origin)));

            var deadEnds = new HashSet<int>();
            foreach (var cell in candidates)
            {
                if (deadEnds.Contains(cell.ID) || !IsWalkable(cell, radius))
                {
                    continue;
                }
                if (requireClearLine && GetAllCellsInLine(origin, cell.GetCenter()).Any(c => !IsWalkable(c)))
                {
                    continue;
                }
                Vector2 center = TranslateFromNavGrid(cell.Locator);
                if (CanLeave(center, radius, deadEnds))
                {
                    return center;
                }
            }
            return null;
        }

        /// <summary>
        /// Remove waypoints (cells) that have LOS from one to the other from path.
        /// </summary>
        /// <param name="path"></param>
        private void SmoothPath(List<NavigationGridCell> path, float checkDistance = 0f)
        {
            if (path.Count < 3)
            {
                return;
            }
            int j = 0;
            // The first point remains untouched.
            for (int i = 2; i < path.Count; i++)
            {
                // If there is something between the last added point and the current one
                if (CastCircle(path[j].GetCenter(), path[i].GetCenter(), checkDistance, false))
                {
                    // add previous.
                    path[++j] = path[i - 1];
                }
            }
            // Add last.
            path[++j] = path[path.Count - 1];
            j++; // Remove everything after.
            path.RemoveRange(j, path.Count - j);
        }

        /// <summary>
        /// Translates the given Vector2 into cell format where each unit is a cell.
        /// This is to simplify the calculations required to get cells.
        /// </summary>
        /// <param name="vector">Vector2 to translate.</param>
        /// <returns>Cell formatted Vector2.</returns>
        public Vector2 TranslateToNavGrid(Vector2 vector)
        {
            return new Vector2
            (
                (vector.X - MinGridPosition.X) / CellSize,
                (vector.Y - MinGridPosition.Z) / CellSize
            );
        }

        /// <summary>
        /// Translates the given cell locator position back into normal coordinate space as a Vector2.
        /// *NOTE*: Returns the coordinates of the center of the cell.
        /// </summary>
        /// <param name="locator">Cell locator.</param>
        /// <returns>Normal coordinate space Vector2.</returns>
        public Vector2 TranslateFromNavGrid(NavigationGridLocator locator)
        {
            return TranslateFromNavGrid(new Vector2(locator.X, locator.Y)) + Vector2.One * 0.5f * CellSize;
        }

        /// <summary>
        /// Translates the given cell formatted Vector2 back into normal coordinate space.
        /// </summary>
        /// <param name="vector">Vector2 to translate.</param>
        /// <returns>Normal coordinate space Vector2.</returns>
        public Vector2 TranslateFromNavGrid(Vector2 vector)
        {
            return new Vector2
            (
                vector.X * CellSize + MinGridPosition.X,
                vector.Y * CellSize + MinGridPosition.Z
            );
        }

        public NavigationGridCell GetCell(Vector2 coords, bool translate = true)
        {
            if (translate)
            {
                coords = TranslateToNavGrid(coords);
            }
            return GetCell((short)coords.X, (short)coords.Y);
        }

        /// <summary>
        /// Gets the cell at the given cell based coordinates.
        /// </summary>
        /// <param name="x">cell based X coordinate</param>
        /// <param name="y">cell based Y coordinate.</param>
        /// <returns>Cell instance.</returns>
        public NavigationGridCell GetCell(short x, short y)
        {
            long index = y * CellCountX + x;
            if (x < 0 || x >= CellCountX || y < 0 || y >= CellCountY || index >= Cells.Length)
            {
                return null;
            }
            return Cells[index];
        }

        /// <summary>
        /// Gets a list of all cells within 8 cardinal directions of the given cell.
        /// </summary>
        /// <param name="cell">Cell to start the check at.</param>
        /// <returns>List of neighboring cells.</returns>
        // Cache of CastCircle between the centers of two neighbouring cells, per clearance radius: the answer only
        // depends on the terrain flags, which are loaded once from the map and never change. Pathfinding asks this for
        // every explored cell, so caching it makes repeated searches much cheaper.
        // Index: cell.ID * 9 + direction (3x3 offsets); value: 0 = unknown, 1 = clear, 2 = blocked.
        private readonly Dictionary<float, byte[]> _adjacentClearance = [];
        private readonly object _adjacentClearanceLock = new();
        private int _adjacentClearanceVersion = -1;

        private bool AdjacentBlocked(NavigationGridCell from, NavigationGridCell to, float radius)
        {
            int dx = to.Locator.X - from.Locator.X;
            int dy = to.Locator.Y - from.Locator.Y;
            if (dx is < -1 or > 1 || dy is < -1 or > 1 || from.ID < 0 || from.ID >= Cells.Length)
            {
                return CastCircle(from.GetCenter(), to.GetCenter(), radius, false);
            }
            byte[] states;
            lock (_adjacentClearanceLock)
            {
                // Terrain changed since the cache was filled (a turret spawned or died): start over.
                int version = NavigationGridCell.FlagsVersion;
                if (version != _adjacentClearanceVersion)
                {
                    _adjacentClearance.Clear();
                    _adjacentClearanceVersion = version;
                }
                if (!_adjacentClearance.TryGetValue(radius, out states!))
                {
                    states = new byte[Cells.Length * 9];
                    _adjacentClearance[radius] = states;
                }
            }
            int index = from.ID * 9 + (dx + 1) * 3 + (dy + 1);
            byte state = states[index];
            if (state == 0)
            {
                state = CastCircle(from.GetCenter(), to.GetCenter(), radius, false) ? (byte)2 : (byte)1;
                states[index] = state;
            }
            return state == 2;
        }

        private List<NavigationGridCell> GetCellNeighbors(NavigationGridCell cell)
        {
            List<NavigationGridCell> neighbors = new List<NavigationGridCell>(9);
            for (short dirY = -1; dirY <= 1; dirY++)
            {
                for (short dirX = -1; dirX <= 1; dirX++)
                {
                    short nx = (short)(cell.Locator.X + dirX);
                    short ny = (short)(cell.Locator.Y + dirY);
                    NavigationGridCell neighborCell = GetCell(nx, ny);
                    if (neighborCell != null)
                    {
                        neighbors.Add(neighborCell);
                    }
                }
            }
            return neighbors;
        }

        /// <summary>
        /// Gets the index of a cell that is closest to the given 2D point.
        /// Usually used when the given point is outside the boundaries of the Navigation Grid.
        /// </summary>
        /// <param name="x">X coordinate to check.</param>
        /// <param name="y">Y coordinate to check.</param>
        /// <param name="translate">Whether or not the given coordinates are in CB form.</param>
        /// <returns>Index of a valid cell.</returns>
        public NavigationGridCell GetClosestValidCell(Vector2 coords, bool translate = true)
        {
            Vector2 minGridPos = Vector2.Zero;
            Vector2 maxGridPos = TranslateToNavGrid(
                MaxGridPosition.ToVector2()
            );

            if (translate)
            {
                coords = TranslateToNavGrid(coords);
            }

            return GetCell(
                new Vector2(
                    Math.Clamp(coords.X, minGridPos.X, maxGridPos.X),
                    Math.Clamp(coords.Y, minGridPos.Y, maxGridPos.Y)
                ),
                false
            );
        }

        /// <summary>
        /// Gets a list of cells within the specified range of a specified point.
        /// </summary>
        /// <param name="origin">Vector2 with normal coordinates to start the check.</param>
        /// <param name="radius">Range to check around the origin.</param>
        /// <returns>List of all cells in range. Null if range extends outside of NavigationGrid boundaries.</returns>
        public IEnumerable<NavigationGridCell> GetAllCellsInRange(Vector2 origin, float radius, bool translate = true)
        {
            radius /= CellSize;
            if (translate)
            {
                origin = TranslateToNavGrid(origin);
            }

            short fx = (short)(origin.X - radius);
            short lx = (short)(origin.X + radius);
            short fy = (short)(origin.Y - radius);
            short ly = (short)(origin.Y + radius);

            for (short x = fx; x <= lx; x++)
            {
                for (short y = fy; y <= ly; y++)
                {
                    float distSquared = Extensions.DistanceSquaredToRectangle(
                        new Vector2(x + 0.5f, y + 0.5f), 1f, 1f, origin
                    );
                    if (distSquared <= radius * radius)
                    {
                        var cell = GetCell(x, y);
                        if (cell != null)
                        {
                            yield return cell;
                        }
                    }
                }
            }
        }

        bool IsWalkable(NavigationGridCell? cell)
        {
            return cell != null
                && !cell.HasFlag(NavigationGridCellFlags.NOT_PASSABLE)
                && !cell.HasFlag(NavigationGridCellFlags.SEE_THROUGH);
        }

        bool IsWalkable(NavigationGridCell cell, float checkRadius)
        {
            return IsWalkable(cell.GetCenter(), checkRadius, false);
        }

        /// <summary>
        /// Whether or not the cell at the given position can be pathed on.
        /// </summary>
        /// <param name="coords">Vector2 position to check.</param>
        /// <param name="checkRadius">Radius around the given point to check for walkability.</param>
        /// <param name="translate">Whether or not to translate the given position to cell-based format.</param>
        /// <returns>True/False.</returns>
        public bool IsWalkable(Vector2 coords, float checkRadius = 0, bool translate = true)
        {
            if (checkRadius == 0)
            {
                return IsWalkable(GetCell(coords, translate));
            }

            var cells = GetAllCellsInRange(coords, checkRadius, translate);
            foreach (NavigationGridCell c in cells)
            {
                if (!IsWalkable(c))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Whether or not the given position is see-through. In other words, if it does not block vision.
        /// </summary>
        /// <param name="coords">Vector2 position to check.</param>
        /// <param name="translate">Whether or not to translate the given position to cell-based format.</param>
        /// <returns>True/False.</returns>
        public bool IsVisible(Vector2 coords, bool translate = true)
        {
            return IsVisible(GetCell(coords, translate)); //TODO: implement bush logic here
        }

        static bool IsVisible(NavigationGridCell? cell)
        {
            return cell != null
                && (!cell.HasFlag(NavigationGridCellFlags.NOT_PASSABLE)
                || cell.HasFlag(NavigationGridCellFlags.SEE_THROUGH)
                || cell.HasFlag(NavigationGridCellFlags.HAS_GLOBAL_VISION));
        }

        public bool IsBush(Vector2 coords, bool translate = true)
        {
            return GetCell(coords, translate)?.HasFlag(NavigationGridCellFlags.HAS_GRASS) ?? false;
        }

        /// <summary>
        /// Whether or not the given position has the specified flags.
        /// </summary>
        /// <param name="coords">Vector2 position to check.</param>
        /// <param name="translate">Whether or not to translate the given position to cell-based format.</param>
        /// <returns>True/False.</returns>
        public bool HasFlag(Vector2 coords, NavigationGridCellFlags flag, bool translate = true)
        {
            return GetCell(coords, translate)?.HasFlag(flag) ?? false;
        }

        /// <summary>
        /// Gets the height of the ground at the given position. Used purely for packets.
        /// </summary>
        /// <param name="location">Vector2 position to check.</param>
        /// <returns>Height (3D Y coordinate) at the given position.</returns>
        public float GetHeightAtLocation(Vector2 location)
        {
            // Uses SampledHeights to get the height of a given location on the Navigation Grid
            // This is the method the game uses to get height data

            if (location.X >= MinGridPosition.X && location.Y >= MinGridPosition.Z &&
                location.X <= MaxGridPosition.X && location.Y <= MaxGridPosition.Z)
            {
                float reguestedHeightX = (location.X - MinGridPosition.X) / SampledHeightsDistance.X;
                float requestedHeightY = (location.Y - MinGridPosition.Z) / SampledHeightsDistance.Y;

                int sampledHeight1IndexX = (int)reguestedHeightX;
                int sampledHeight1IndexY = (int)requestedHeightY;
                int sampledHeight2IndexX;
                int sampledHeight2IndexY;

                float v13;
                float v15;

                if (reguestedHeightX >= SampledHeightsCountX - 1)
                {
                    v13 = 1.0f;
                    sampledHeight2IndexX = sampledHeight1IndexX--;
                }
                else
                {
                    v13 = 0.0f;
                    sampledHeight2IndexX = sampledHeight1IndexX + 1;
                }
                if (requestedHeightY >= SampledHeightsCountY - 1)
                {
                    v15 = 1.0f;
                    sampledHeight2IndexY = sampledHeight1IndexY--;
                }
                else
                {
                    v15 = 0.0f;
                    sampledHeight2IndexY = sampledHeight1IndexY + 1;
                }

                uint sampledHeightsCount = SampledHeightsCountX * SampledHeightsCountY;
                int v1 = (int)SampledHeightsCountX * sampledHeight1IndexY;
                int x0y0 = v1 + sampledHeight1IndexX;

                if (v1 + sampledHeight1IndexX < sampledHeightsCount)
                {
                    int v19 = sampledHeight2IndexX + v1;
                    if (v19 < sampledHeightsCount)
                    {
                        int v20 = sampledHeight2IndexY * (int)SampledHeightsCountX;
                        int v21 = v20 + sampledHeight1IndexX;

                        if (v21 < sampledHeightsCount)
                        {
                            int v22 = sampledHeight2IndexX + v20;
                            if (v22 < sampledHeightsCount)
                            {
                                float height = ((1.0f - v13) * SampledHeights[x0y0])
                                          + (v13 * SampledHeights[v19])
                                          + (((SampledHeights[v21] * (1.0f - v13))
                                          + (SampledHeights[v22] * v13)) * v15);

                                return (1.0f - v15) * height;
                            }
                        }
                    }
                }

            }

            return 0.0f;
        }

        /// <summary>
        /// Casts a ray and returns false when failed, with a stopping position, or true on success with the given destination.
        /// </summary>
        /// <param name="origin">Vector position to start the ray cast from.</param>
        /// <param name="destination">Vector2 position to end the ray cast at.</param>
        /// <param name="checkWalkable">Whether or not the ray stops when hitting a position which blocks pathing.</param>
        /// <param name="checkVisible">Whether or not the ray stops when hitting a position which blocks vision.</param>
        /// <returns>True = Reached destination. True = Failed.</returns>
        public bool CastRay(Vector2 origin, Vector2 destination, bool checkWalkable = false, bool checkVisible = false, bool translate = true)
        {
            // Out of bounds
            if (origin.X < MinGridPosition.X || origin.X >= MaxGridPosition.X || origin.Y < MinGridPosition.Z || origin.Y >= MaxGridPosition.Z)
            {
                return true;
            }

            if (translate)
            {
                origin = TranslateToNavGrid(origin);
                destination = TranslateToNavGrid(destination);
            }

            var cells = (checkVisible
                ? GetAllCellsInLine(origin, destination)
                : GetAllCellsInLineInt(origin, destination)).GetEnumerator();

            bool originHasBush = HasFlag(origin, NavigationGridCellFlags.HAS_GRASS, false);
            bool destinationHasGrass = HasFlag(destination, NavigationGridCellFlags.HAS_GRASS, false);
            bool exitedInitialBush = false;

            bool hasNext;
            while (hasNext = cells.MoveNext())
            {
                var cell = cells.Current;

                //TODO: Implement methods for maps whose NavGrids don't use SEE_THROUGH flags for buildings
                if (checkWalkable)
                {
                    if (!IsWalkable(cell))
                    {
                        break;
                    }
                }

                if (checkVisible)
                {
                    if (!IsVisible(cell))
                    {
                        break;
                    }

                    bool isGrass = cell.HasFlag(NavigationGridCellFlags.HAS_GRASS);

                    // If you are outside of a bush, or exited your starting bush and hit a second bush
                    if ((!originHasBush || exitedInitialBush) && isGrass)
                    {
                        break;
                    }

                    if (originHasBush && !isGrass)
                    {
                        exitedInitialBush = true;

                        // If you are in a different bush
                        if (destinationHasGrass)
                        {
                            break;
                        }
                    }
                }
            }

            return hasNext;
        }

        private IEnumerable<NavigationGridCell> GetAllCellsInLineInt(Vector2 v0, Vector2 v1)
        {
            int x1 = (int)v0.X, y1 = (int)v0.Y;
            int x2 = (int)v1.X, y2 = (int)v1.Y;
            int dx, dy;
            int incx, incy;
            int balance;

            if (x2 >= x1)
            {
                dx = x2 - x1;
                incx = 1;
            }
            else
            {
                dx = x1 - x2;
                incx = -1;
            }

            if (y2 >= y1)
            {
                dy = y2 - y1;
                incy = 1;
            }
            else
            {
                dy = y1 - y2;
                incy = -1;
            }

            int x = x1;
            int y = y1;

            if (dx >= dy)
            {
                dy <<= 1;
                balance = dy - dx;
                dx <<= 1;

                while (x != x2)
                {
                    yield return GetCell((short)x, (short)y);
                    if (balance >= 0)
                    {
                        y += incy;
                        balance -= dx;
                    }
                    balance += dy;
                    x += incx;
                }
                yield return GetCell((short)x, (short)y);
            }
            else
            {
                dx <<= 1;
                balance = dx - dy;
                dy <<= 1;

                while (y != y2)
                {
                    yield return GetCell((short)x, (short)y);
                    if (balance >= 0)
                    {
                        x += incx;
                        balance -= dy;
                    }
                    balance += dx;
                    y += incy;
                }
                yield return GetCell((short)x, (short)y);
            }
        }

        // https://playtechs.blogspot.com/2007/03/raytracing-on-grid.html
        private IEnumerable<NavigationGridCell> GetAllCellsInLine(Vector2 v0, Vector2 v1)
        {
            double dx = Math.Abs(v1.X - v0.X);
            double dy = Math.Abs(v1.Y - v0.Y);

            short x = (short)(Math.Floor(v0.X));
            short y = (short)(Math.Floor(v0.Y));

            int n = 1;
            short x_inc, y_inc;
            double error;

            if (dx == 0)
            {
                x_inc = 0;
                error = float.PositiveInfinity;
            }
            else if (v1.X > v0.X)
            {
                x_inc = 1;
                n += (int)(Math.Floor(v1.X)) - x;
                error = (Math.Floor(v0.X) + 1 - v0.X) * dy;
            }
            else
            {
                x_inc = -1;
                n += x - (int)(Math.Floor(v1.X));
                error = (v0.X - Math.Floor(v0.X)) * dy;
            }

            if (dy == 0)
            {
                y_inc = 0;
                error = float.NegativeInfinity;
            }
            else if (v1.Y > v0.Y)
            {
                y_inc = 1;
                n += (int)(Math.Floor(v1.Y)) - y;
                error -= (Math.Floor(v0.Y) + 1 - v0.Y) * dx;
            }
            else
            {
                y_inc = -1;
                n += y - (int)(Math.Floor(v1.Y));
                error -= (v0.Y - Math.Floor(v0.Y)) * dx;
            }

            for (; n > 0; --n)
            {
                yield return GetCell(x, y);

                if (error > 0)
                {
                    y += y_inc;
                    error -= dx;
                }
                else if (error < 0)
                {
                    x += x_inc;
                    error += dy;
                }
                else if (n > 1) //if (error == 0)
                {
                    yield return GetCell((short)(x + x_inc), y);
                    yield return GetCell(x, (short)(y + y_inc));

                    x += x_inc;
                    y += y_inc;
                    error += dy - dx;
                    n--;
                }
            }
        }

        public bool CastCircle(Vector2 orig, Vector2 dest, float radius, bool translate = true)
        {
            if (translate)
            {
                orig = TranslateToNavGrid(orig);
                dest = TranslateToNavGrid(dest);
            }

            float tradius = radius / CellSize;
            Vector2 p = (dest - orig).Normalized().Perpendicular() * tradius;

            var cells = GetAllCellsInRange(orig, radius, false)
            .Concat(GetAllCellsInRange(dest, radius, false))
            .Concat(GetAllCellsInLine(orig + p, dest + p))
            .Concat(GetAllCellsInLine(orig - p, dest - p));

            int minY = (int)(Math.Min(orig.Y, dest.Y) - tradius) - 1;
            int maxY = (int)(Math.Max(orig.Y, dest.Y) + tradius) + 1;

            int countY = maxY - minY + 1;
            var xRanges = new short[countY, 3];
            foreach (var cell in cells)
            {
                if (!IsWalkable(cell))
                {
                    return true;
                }
                int y = cell.Locator.Y - minY;
                if (y < 0 || y >= countY)
                {
                    continue;
                }
                if (xRanges[y, 2] == 0)
                {
                    xRanges[y, 0] = cell.Locator.X;
                    xRanges[y, 1] = cell.Locator.X;
                    xRanges[y, 2] = 1;
                }
                else
                {
                    xRanges[y, 0] = Math.Min(xRanges[y, 0], cell.Locator.X);
                    xRanges[y, 1] = Math.Max(xRanges[y, 1], cell.Locator.X);
                }
            }

            for (int y = 0; y < countY; y++)
            {
                for (int x = xRanges[y, 0] + 1; x < xRanges[y, 1]; x++)
                {
                    if (!IsWalkable(GetCell((short)x, (short)(minY + y))))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Casts a ray in the given direction and returns false when failed, with a stopping position, or true on success with the given destination.
        /// *NOTE*: Is not actually infinite, just travels (direction * 1024) units ahead of the given origin.
        /// </summary>
        /// <param name="origin">Vector position to start the ray cast from.</param>
        /// <param name="direction">Ray cast direction.</param>
        /// <param name="checkWalkable">Whether or not the ray stops when hitting a position which blocks pathing.</param>
        /// <param name="checkVisible">Whether or not the ray stops when hitting a position which blocks vision. *NOTE*: Does not apply if checkWalkable is also true.</param>
        /// <returns>False = Reached destination. True = Failed.</returns>
        public bool CastInfiniteRay(Vector2 origin, Vector2 direction, bool checkWalkable = true, bool checkVisible = false)
        {
            return CastRay(origin, origin + direction * 1024, checkWalkable, checkVisible);
        }

        /// <summary>
        /// Whether or not there is anything blocking the two given GameObjects from either seeing eachother or pathing straight towards eachother (depending on checkVision).
        /// </summary>
        /// <param name="a">GameObject to start the check from.</param>
        /// <param name="b">GameObject to end the check at.</param>
        /// <param name="checkVision">True = Check for positions that block vision. False = Check for positions that block pathing.</param>
        /// <returns>True/False.</returns>
        public bool IsAnythingBetween(GameObject a, GameObject b, bool checkVision = false)
        {
            if (!CastRay(a.Position, b.Position, !checkVision, checkVision))
            {
                return false;
            }

            // Only smooth bush borders when the observer is actually inside a bush; otherwise an observer
            // standing just outside a brush could see into or through it.
            if (checkVision && IsBush(a.Position))
            {
                NavigationGridCell[] cellInRadius = GetAllCellsInRange(a.Position, 25).ToArray();
                foreach (var cell in cellInRadius)
                {
                    if (cell.HasFlag(NavigationGridCellFlags.HAS_GRASS)
                        && !CastRay(TranslateFromNavGrid(cell.GetCenter()), b.Position, false, true))
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// Gets the closest pathable position to the given position. *NOTE*: Computationally heavy, use sparingly.
        /// </summary>
        /// <param name="location">Vector2 position to start the check at.</param>
        /// <param name="distanceThreshold">Amount of distance away from terrain the exit should be.</param>
        /// <returns>Vector2 position which can be pathed on.</returns>
        public Vector2 GetClosestTerrainExit(Vector2 location, float distanceThreshold = 0)
        {
            if (IsWalkable(location, distanceThreshold))
            {
                return location;
            }

            Vector2 origin = location;
            const double angleStep = Math.PI / 4;

            // Fine rings near edges (10..200 units), then coarser rings (250..2000 units) to cap checks.
            for (float r = 10f; r <= 2000f; r += r < 200f ? 10f : 50f)
            {
                for (int i = 0; i < 8; i++)
                {
                    double angle = i * angleStep;
                    Vector2 candidate = new(
                        origin.X + r * (float)Math.Cos(angle),
                        origin.Y + r * (float)Math.Sin(angle)
                    );
                    if (IsWalkable(candidate, distanceThreshold))
                    {
                        return candidate;
                    }
                }
            }

            return origin;
        }

        /// <summary>
        /// Gets the closest pathable position to <paramref name="location"/>, searching first in the direction
        /// of <paramref name="from"/> so attackers approach unwalkable targets (such as turrets) from their current side.
        /// </summary>
        public Vector2 GetClosestTerrainExit(Vector2 location, Vector2 from, float distanceThreshold = 0)
        {
            if (IsWalkable(location, distanceThreshold))
            {
                return location;
            }

            Vector2 dir = from - location;
            double baseAngle = dir.LengthSquared() > 0.001f ? Math.Atan2(dir.Y, dir.X) : Math.PI / 4;

            const float step = 25f;
            const int maxSteps = 40;
            int[] angleOffsets = [0, 1, -1, 2, -2, 3, -3, 4];

            for (int i = 1; i <= maxSteps; i++)
            {
                float r = i * step;
                foreach (int offset in angleOffsets)
                {
                    double angle = baseAngle + offset * (Math.PI / 4);
                    Vector2 candidate = new(
                        location.X + r * (float)Math.Cos(angle),
                        location.Y + r * (float)Math.Sin(angle)
                    );
                    if (IsWalkable(candidate, distanceThreshold))
                    {
                        return candidate;
                    }
                }
            }

            return GetClosestTerrainExit(location, distanceThreshold);
        }

        public NavigationGridCell GetClosestWalkableCell(Vector2 coords, float distanceThreshold = 0, bool translate = true)
        {
            if (translate)
            {
                coords = TranslateToNavGrid(coords);
            }
            float closestDist = 0;
            NavigationGridCell closestCell = null!;
            foreach (var cell in Cells)
            {
                if (IsWalkable(cell, distanceThreshold))
                {
                    float dist = Vector2.DistanceSquared(cell.GetCenter(), coords);
                    if (closestCell == null || dist < closestDist)
                    {
                        closestCell = cell;
                        closestDist = dist;
                    }
                }
            }
            return closestCell;
        }
    }
}
