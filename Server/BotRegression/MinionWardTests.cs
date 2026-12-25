using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Handlers;
using Chronobreak.GameServer.Content.Navigation;
using Chronobreak.GameServer.Scripting.CSharp.Converted;
using Chronobreak.GameServer.Scripting.Lua;
using GameServerCore.Enums;
using static Check;

/// <summary>Forced movement of fixed objects, and lane minion aggro.</summary>
internal static class MinionWardTests
{
    private static readonly Vector2 Center = new(1000, 1000);

    public static void Run()
    {
        var oldMap = Game.Map;
        var oldNotifier = Get<object>(typeof(Game), "PacketNotifier");
        var oldClock = Game.Time.GameTime;
        var oldDelta = Game.Time.DeltaTime;
        try
        {
            Set(typeof(Game), "Map", OpenMap());
            Set(typeof(Game), "PacketNotifier", Blank<PacketDefinitions420.PacketNotifier>());
            ForcedMovement();
            FacingIsUnitLength();
            CallForHelp();
            TimerAndTaunt();
            StructureReach();
        }
        finally
        {
            Set(typeof(Game), "Map", oldMap);
            Set(typeof(Game), "PacketNotifier", oldNotifier);
            Set(typeof(Game.Time), "DeltaTime", oldDelta);
            Game.Time.GameTime = oldClock;
        }
    }

    // Aatrox's leap in place adds a multiple of his facing direction to his position.
    private static void FacingIsUnitLength()
    {
        var unit = Unit<Minion>(TeamId.TEAM_ORDER, Center);
        unit.FaceDirection(new Vector3(300, 0, 400));
        That(Math.Abs(unit.Direction.Length() - 1f) < 0.001f, "facing is unit length");
    }

    private static void ForcedMovement()
    {
        Vector3 aside = new(1200, 0, 1000);
        // What Draven's E does, and a knockback away from a point.
        void Aside(AttackableUnit u) => Functions.Move(u, aside, 1000, 0, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
            ForceMovementOrdersType.CANCEL_ORDER, 200, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
        void Knockback(AttackableUnit u) => Functions.MoveAway(u, new Vector3(900, 0, 1000), 1000, 10, 300, 0,
            ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 0);
        bool Moves(AttackableUnit u, Action<AttackableUnit> push)
        {
            Set(u, "MovementParameters", null);
            push(u);
            return u.MovementParameters != null;
        }

        var ward = Unit<Minion>(TeamId.TEAM_ORDER, Center);
        Set(ward, "IsWard", true);
        var placed = Unit<Minion>(TeamId.TEAM_ORDER, Center);
        placed.IsPlacedWard = true;
        var trap = Unit<Minion>(TeamId.TEAM_ORDER, Center);
        trap.IsImmovable = true;
        var turret = Unit<LaneTurret>(TeamId.TEAM_ORDER, Center);
        var nexus = Unit<Nexus>(TeamId.TEAM_ORDER, Center);
        foreach (AttackableUnit fixedUnit in new AttackableUnit[] { ward, placed, trap, turret, nexus })
        {
            That(!Moves(fixedUnit, Aside) && !Moves(fixedUnit, Knockback),
                $"{fixedUnit.GetType().Name} is not displaced by a knockaside or a knockback");
        }
        var champion = Unit<Champion>(TeamId.TEAM_ORDER, Center);
        var minion = Unit<LaneMinion>(TeamId.TEAM_ORDER, Center);
        foreach (AttackableUnit unit in new AttackableUnit[] { champion, minion, Unit<Minion>(TeamId.TEAM_ORDER, Center) })
        {
            That(Moves(unit, Aside) && Moves(unit, Knockback), $"{unit.GetType().Name} is still displaced");
        }
        Set(champion, "MovementParameters", null);
        champion.DashToLocation(new Vector2(1300, 1000), 1200, 0, false, false);
        That(champion.MovementParameters != null, "A champion's own dash still works");
        trap.DashToLocation(new Vector2(1300, 1000), 1000, 50, true, false, ignoreImmovable: true);
        That(trap.MovementParameters != null, "A trap's own script can still move it");
        Set(ward, "MovementParameters", null);
        Invoke(ward, "DashToTarget", champion, 1000f, 0f, true, 0f, 0f, 0f, true);
        That(ward.MovementParameters == null, "A ward is not dragged towards a unit either");
    }

    private static (LaneMinion Minion, CAIScript Script) HelpingMinion()
    {
        var minion = Unit<LaneMinion>(TeamId.TEAM_ORDER, Center, range: 110, collision: 48);
        var script = (CAIScript)Activator.CreateInstance(
            typeof(AIScripts.Minions).Assembly.GetType("AIScripts.MinionAI", true)!, true)!;
        Set(minion, "AIScript", script);
        Set(minion, "Buffs", Activator.CreateInstance(typeof(Buff).Assembly.GetType(
            "Chronobreak.GameServer.GameObjects.BuffManager", true)!, minion));
        var attack = Blank<Spell>();
        attack.State = SpellState.READY;
        Set(minion, "AutoAttackSpell", attack);
        // Orders given during a dash are kept for later, which shows what the script asked for.
        Set(minion, "MovementParameters", new ForceMovementParameters());
        script.Init(minion);
        minion.SetAIState(AIState.AI_ATTACKMOVESTATE);
        return (minion, script);
    }

    private static AttackableUnit? Ordered(LaneMinion minion) => minion.GetDelayedOrder().TargetUnit;

    private static void CallForHelp()
    {
        Game.Time.GameTime = 100_000;
        var ally = Unit<Champion>(TeamId.TEAM_ORDER, Center + new Vector2(100, 0));
        var near = Unit<Champion>(TeamId.TEAM_CHAOS, Center + new Vector2(250, 0));
        var (minion, _) = HelpingMinion();
        minion.CallForHelp(near, ally);
        That(Ordered(minion) == near && minion.ChampionAggro == near,
            "A minion answering a call for help attacks the attacker, not itself");

        var (other, _) = HelpingMinion();
        other.CallForHelp(Unit<Champion>(TeamId.TEAM_CHAOS, Center + new Vector2(900, 0)), ally);
        That(Ordered(other) is null && other.ChampionAggro is null, "A champion beyond the minion's leash is left alone");
        var hidden = Unit<Champion>(TeamId.TEAM_CHAOS, Center + new Vector2(250, 0));
        hidden.SetVisibleByTeam(TeamId.TEAM_ORDER, false);
        other.CallForHelp(hidden, ally);
        That(Ordered(other) is null, "A champion out of sight is not attacked");
    }

    private static void TimerAndTaunt()
    {
        int ticks = 0;
        Set(typeof(Game.Time), "DeltaTime", 60f);
        var type = typeof(CAIScript).GetNestedType("RunningTimer", System.Reflection.BindingFlags.NonPublic)!;
        var timer = Activator.CreateInstance(type, (Action)(() => ticks++), 0.1f, false, true)!;
        void Run() { for (int i = 0; i < 5; i++) Invoke(timer, "Update"); }
        Run();
        That(ticks == 1, "A one-shot timer fires once");
        Invoke(timer, "Reset", true);
        Run();
        That(ticks == 2, "A one-shot timer fires again after being re-armed");

        var (minion, script) = HelpingMinion();
        var taunter = Unit<Champion>(TeamId.TEAM_CHAOS, Center + new Vector2(200, 0));
        var buff = Blank<Buff>();
        Set(buff, "BuffType", BuffType.TAUNT);
        Set(buff, "SourceUnit", taunter);
        Set(script, "_tauntTarget", taunter);
        That(Call<AttackableUnit?>(script, "GetTarget", minion) == taunter, "A taunted unit targets the taunter");
        Invoke(ApiEventManager.OnUnitBuffDeactivated, "Publish", minion, buff);
        That(Ordered(minion) == taunter, "A minion keeps attacking the taunter when the taunt ends");
        That(Call<AttackableUnit?>(script, "GetTarget", minion) is null, "The taunter is forgotten after the taunt");
    }

    private static void StructureReach()
    {
        var (minion, script) = HelpingMinion();
        var nexus = Unit<Nexus>(TeamId.TEAM_CHAOS, Center + new Vector2(289, 0));
        var inhibitor = Unit<Inhibitor>(TeamId.TEAM_CHAOS, Center + new Vector2(207, 0));
        var turret = Unit<LaneTurret>(TeamId.TEAM_CHAOS, Center + new Vector2(230, 0), collision: 88);
        var champion = Unit<Champion>(TeamId.TEAM_CHAOS, Center + new Vector2(207, 0), collision: 65);
        foreach (AttackableUnit building in new AttackableUnit[] { nexus, inhibitor, turret })
        {
            That(Call<bool>(script, "ObjectInAttackRange", building), $"A melee minion reaches a {building.GetType().Name}");
        }
        That(!Call<bool>(script, "ObjectInAttackRange", champion), "A minion's reach against champions is unchanged");
        That(champion.GetTotalAttackRange(nexus) > champion.GetTotalAttackRange(),
            "A champion's reach includes the Nexus radius");
        That(champion.GetTotalAttackRange(inhibitor) > champion.GetTotalAttackRange(),
            "A champion's reach includes the Inhibitor radius");
        That(champion.GetTotalAttackRange(turret) == champion.GetTotalAttackRange() + turret.CollisionRadius,
            "A champion's reach includes a turret's collision radius");
    }

    private static T Unit<T>(TeamId team, Vector2 position, float range = 550, float collision = 0) where T : AttackableUnit
    {
        T unit = Blank<T>();
        Set(unit, "Team", team);
        Set(unit, "Position", position);
        Set(unit, "Model", typeof(T).Name);
        Set(unit, "CharData", new CharData());
        Set(unit, "Stats", new Stats(new CharData { AttackRange = range, AcquisitionRange = 500, BaseHp = 500, BaseMoveSpeed = 325 }));
        Set(unit, "Status", StatusFlags.CanAttack | StatusFlags.CanMove | StatusFlags.Targetable);
        Set(unit, "CollisionRadius", collision);
        Set(unit, "_visibleByTeam", new Dictionary<TeamId, bool> { [TeamId.TEAM_ORDER] = true, [TeamId.TEAM_CHAOS] = true });
        Set(unit, "_visibleForPlayers", new Dictionary<int, bool>());
        Set(unit, "Waypoints", new List<Vector2> { position });
        unit.Stats.CurrentHealth = 500;
        return unit;
    }

    private static MapHandler OpenMap()
    {
        const uint side = 32;
        var openCell = Blank<NavigationGridCell>();
        var grid = Blank<NavigationGrid>();
        Set(grid, "CellSize", 100f);
        Set(grid, "CellCountX", side);
        Set(grid, "CellCountY", side);
        Set(grid, "Cells", Enumerable.Repeat(openCell, (int)(side * side)).ToArray());
        var map = Blank<MapHandler>();
        Set(map, "NavigationGrid", grid);
        return map;
    }
}
