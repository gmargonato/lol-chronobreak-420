using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using GameServerCore.Enums;
using GameServerCore.Packets.Enums;
using GameServerLib.Services;
using LeaguePackets;
using LeaguePackets.Game;
using LeaguePackets.Game.Common;
using PacketDefinitions420;
using static Check;

/// <summary>Regression tests for minion sync, waypoint trimming, channel ordering, NavGrid bounds, and collision guards.</summary>
internal static class MinionSyncAndNavTests
{
    public static void Run()
    {
        var sim = new WireSim([("Garen", "BLUE"), ("Darius", "RED")]);
        var blue = WireSim.Champion("Garen");
        var red = WireSim.Champion("Darius", TeamId.TEAM_CHAOS);
        var spot = new Vector2(6900, 6900);
        WireSim.Place(blue, spot);
        WireSim.Place(red, new(13000, 13000));

        var grid = Game.Map.NavigationGrid;

        // M3: Vector2ToWaypoint rounds instead of truncating.
        var rounded = PacketExtensions.Vector2ToWaypoint(new Vector2(1.9f, -1.9f));
        That(rounded.X == 2 && rounded.Y == -2, $"Vector2ToWaypoint rounds coordinates (got {rounded.X}, {rounded.Y}).");

        // M6: GetCell rejects x == CellCountX and y == CellCountY instead of wrapping.
        That(grid.GetCell((short)grid.CellCountX, 0) is null, "GetCell(CellCountX, 0) returns null.");
        That(grid.GetCell(0, (short)grid.CellCountY) is null, "GetCell(0, CellCountY) returns null.");

        // H3: GetClosestTerrainExit returns walkable input unchanged, and stays tight around an unwalkable origin.
        That(grid.GetClosestTerrainExit(spot, 36f) == spot, "GetClosestTerrainExit returns walkable spot unchanged.");
        Vector2 wall = new(100, 100);
        if (!grid.IsWalkable(wall, 36f))
        {
            var exit = grid.GetClosestTerrainExit(wall, 36f);
            float dist = Vector2.Distance(wall, exit);
            That(exit != wall && grid.IsWalkable(exit, 36f) && dist < 2000f,
                $"GetClosestTerrainExit escapes wall near origin (dist={dist:0.0}, walkable={grid.IsWalkable(exit, 36f)}).");
        }

        // Set up a lane minion with an already-ended multi-point path.
        var mine = new LaneMinion("SyncTestMine", "SRU_OrderMinionMelee", spot, Barrack.Manager[TeamId.TEAM_ORDER][0], new MinionData(), 0, 1);
        var foe = new LaneMinion("SyncTestFoe", "SRU_ChaosMinionMelee", spot + new Vector2(10, 0), Barrack.Manager[TeamId.TEAM_CHAOS][0], new MinionData(), 0, 1);
        Game.ObjectManager.AddObject(mine);
        Game.ObjectManager.AddObject(foe);
        sim.Step();

        // H2: Ended path with Waypoints.Count > 1 must not replay old waypoints.
        var oldPath = new List<Vector2> { spot - new Vector2(400, 0), spot - new Vector2(200, 0), spot };
        Set(mine, "Waypoints", oldPath);
        Set(mine, "CurrentWaypointKey", oldPath.Count);
        That(mine.IsPathEnded() && mine.Waypoints.Count == 3, "Fixture minion has ended multi-point path.");

        var normal = PacketExtensions.CreateMovementDataNormal(mine, grid);
        That(normal.Waypoints.Count == 1, $"CreateMovementDataNormal trims ended path to 1 waypoint (got {normal.Waypoints.Count}).");

        var enterVis = VisionService.ConstructEnterVisibilityClientPacket(mine);
        That(enterVis.MovementData is MovementDataStop,
            $"ConstructEnterVisibilityClientPacket sends MovementDataStop for ended path (got {enterVis.MovementData.GetType().Name}).");

        // H4: Batched NotifyWaypointGroup sends on CHL_S2C (same channel as immediate movement/stop packets).
        var channels = new List<(BasePacket Packet, Channel Channel)>();
        var phm = Game.PacketServer.PacketHandlerManager;
        var prevSink = phm.PacketSink;
        phm.PacketSink = (uid, pkt, ch) =>
        {
            prevSink?.Invoke(uid, pkt, ch);
            channels.Add((pkt, ch));
        };
        try
        {
            Game.PacketNotifier.HoldMovementDataUntilWaypointGroupNotification(mine, 0, false);
            Game.PacketNotifier.NotifyWaypointGroup();
        }
        finally
        {
            phm.PacketSink = prevSink;
        }
        That(channels.Any(c => c.Packet is WaypointGroup && c.Channel == Channel.CHL_S2C),
            "Batched NotifyWaypointGroup sends on Channel.CHL_S2C.");

        // M4: Exact-overlap minion pair push uses normalized Vector2.One * combined PathfindingRadius / 2.
        WireSim.Place(mine, spot);
        WireSim.Place(foe, spot);
        Set(mine, "_moveOut", Vector2.Zero);
        Set(mine, "_moveCollisionsCount", 0);
        mine.OnCollision(foe, false);
        var moveOut = Get<Vector2>(mine, "_moveOut");
        float expected = (mine.PathfindingRadius + foe.PathfindingRadius) * 0.5f;
        That(MathF.Abs(moveOut.Length() - expected) < 0.05f,
            $"Exact-overlap push magnitude is normalized to PathfindingRadius ({moveOut.Length():0.00} vs {expected:0.00}).");

        // Slight graze pushes proportionally to actual overlap (not full radius).
        float combinedPath = mine.PathfindingRadius + foe.PathfindingRadius;
        WireSim.Place(foe, spot + new Vector2(combinedPath - 2f, 0));
        Set(mine, "_moveOut", Vector2.Zero);
        Set(mine, "_moveCollisionsCount", 0);
        mine.OnCollision(foe, false);
        float grazeLen = Get<Vector2>(mine, "_moveOut").Length();
        That(MathF.Abs(grazeLen - 1f) < 0.05f,
            $"2-unit graze produces ~1-unit half-overlap push (got {grazeLen:0.00}).");

        // LeaveCollision caps per-tick push even on a large frame spike.
        var capStart = mine.Position;
        Set(mine, "_moveCollisionsCount", 1);
        Set(mine, "_moveOut", new Vector2(500f, 0));
        Invoke(mine, "LeaveCollision", 200f);
        float pushed = Vector2.Distance(capStart, mine.Position);
        That(pushed <= 3.01f, $"LeaveCollision caps per-tick push to <= 3 units (got {pushed:0.00}).");
        WireSim.Place(mine, spot);

        // Warwick NRE guard: Functions_CS.IsDead handles null safely.
        That(Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS.IsDead(null),
            "Functions_CS.IsDead(null) returns true without throwing.");

        // FoW: NotifyLeaveVisibilityClient also sends S2C_OnLeaveTeamVisibility.
        var leavePkts = new List<BasePacket>();
        var prevLeaveSink = phm.PacketSink;
        phm.PacketSink = (uid, pkt, ch) =>
        {
            prevLeaveSink?.Invoke(uid, pkt, ch);
            leavePkts.Add(pkt);
        };
        try
        {
            Game.PacketNotifier.NotifyLeaveVisibilityClient(foe, TeamId.TEAM_ORDER, 0);
        }
        finally
        {
            phm.PacketSink = prevLeaveSink;
        }
        That(leavePkts.Any(p => p is OnLeaveVisibilityClient)
            && leavePkts.Any(p => p is OnLeaveLocalVisibilityClient)
            && leavePkts.Any(p => p is S2C_OnLeaveTeamVisibility),
            "NotifyLeaveVisibilityClient sends OnLeaveVisibilityClient, OnLeaveLocalVisibilityClient, and S2C_OnLeaveTeamVisibility.");

        // M2: OnCollisionEnemy ignores untargetable enemy units.
        foe.SetStatus(StatusFlags.Targetable, false);
        mine.SetTargetUnit(null, false);
        mine.AIScript.OnCollision(foe);
        That(mine.TargetUnit != foe, "OnCollisionEnemy ignores untargetable enemy unit.");

        // Hardening: opposing _moveOut pushes cancel out instead of triggering immediate sync on a walking minion.
        var walkPath = new List<Vector2> { spot, spot + new Vector2(500, 0) };
        WireSim.Place(mine, spot);
        Set(mine, "Waypoints", walkPath);
        Set(mine, "CurrentWaypointKey", 1);
        Set(mine, "_movementUpdated", false);
        Set(mine, "_pendingMoveOut", Vector2.Zero);
        Set(mine, "_moveOutTimer", 0f);
        // Simulate +2.5 then -2.5 (below 3f cap per tick, opposing vectors cancel to 0).
        float scale = 16f / 1000f * 3f;
        Set(mine, "_moveCollisionsCount", 1);
        Set(mine, "_moveOut", new Vector2(2.5f / scale, 0));
        Invoke(mine, "LeaveCollision", 16f);
        Set(mine, "_moveCollisionsCount", 1);
        Set(mine, "_moveOut", new Vector2(-2.5f / scale, 0));
        Invoke(mine, "LeaveCollision", 16f);
        That(!Get<bool>(mine, "_movementUpdated"),
            "Opposing collision pushes cancel out instead of forcing an immediate movement sync.");

        // Hardening: SetPosition resets _pendingMoveOut and clears _moveOutTimer.
        mine.SetPosition(spot, repath: false);
        That(Get<Vector2>(mine, "_pendingMoveOut") == Vector2.Zero && Get<float>(mine, "_moveOutTimer") == 0f,
            "SetPosition clears pending collision drift and timer.");

        mine.SetToRemove();
        foe.SetToRemove();
        sim.Run(0.1f);
    }
}
