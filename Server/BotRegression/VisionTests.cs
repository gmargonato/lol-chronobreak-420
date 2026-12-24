using System.Numerics;
using System.Reflection;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.Content.Navigation;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Handlers;
using Chronobreak.GameServer.Inventory;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using static Check;

internal static class VisionTests
{
    private const TeamId Ally = TeamId.TEAM_ORDER;
    private const TeamId Enemy = TeamId.TEAM_CHAOS;
    private static readonly Vector2 LaneCenter = new(5050, 5050);
    private static readonly Vector2 RiverLeft = new(3550, 5050);
    private static readonly Vector2 RiverRight = new(6550, 5050);
    private static readonly Vector2 JungleEntrance = new(5050, 6650);
    private static readonly Vector2 LaneBrush = new(4950, 5450);

    public static void Run()
    {
        var originalMap = Game.Map;
        var originalObjects = Game.ObjectManager;
        var originalTime = Game.Time.GameTime;
        var brushes = Get<List<(Vector2, int)>?>(typeof(JungleCamps), "_brushes");
        var wardCells = Get<Dictionary<Vector2, Vector2[]>>(typeof(JungleCamps), "_wardCells");
        var originalWardCells = wardCells.ToArray();
        try
        {
            Set(typeof(JungleCamps), "_brushes", null);
            wardCells.Clear();
            WardSight();
            WardChoices();
            ObjectiveWardTrip();
            SupportLaneIntent();
            SupportPokeRecovery();
            SupportGuarding();
        }
        finally
        {
            BotTeamCoordinator.Reset();
            wardCells.Clear();
            foreach (var (center, cells) in originalWardCells)
                wardCells.Add(center, cells);
            Set(typeof(JungleCamps), "_brushes", brushes);
            Set(typeof(Game), "Map", originalMap);
            Set(typeof(Game), "ObjectManager", originalObjects);
            Game.Time.GameTime = originalTime;
        }
    }

    private static void WardSight()
    {
        var grid = SetUpMap();
        var ward = Blank<Minion>();
        var enemy = Blank<Minion>();
        // The sight check treats everything outside the map bounds as blocked.
        Set(grid, "MaxGridPosition", new Vector3(10000, 0, 10000));
        // Open ground to the right, a wall to the left.
        var center = new Vector2(8050, 8050);
        Place(ward, center, Ally);
        Set(ward, "AIScript", new OrderRecorder());
        var region = Blank<Region>();
        Set(region, "Team", Ally);
        Set(region, "VisionRadius", 1100f);
        Set(region, "CollisionUnit", ward);
        Set(region, "Position", center);
        for (int y = 7050; y <= 9050; y += 100)
            grid.GetCell(new Vector2(7650, y)).SetFlags(NavigationGridCellFlags.NOT_PASSABLE);

        bool Sees(Vector2 position, bool stealthed = false)
        {
            Place(enemy, position, Enemy);
            if (stealthed) Set(enemy, "Status", StatusFlags.Targetable | StatusFlags.Stealthed);
            return Call<bool>(typeof(GameServerLib.Services.VisionService), "UnitHasVisionOn", region, enemy, false);
        }

        var open = center + new Vector2(800, 0);
        var behindWall = center + new Vector2(-800, 0);
        That(Sees(open) && Sees(behindWall), "Other vision regions still ignore walls");

        region.RequiresLineOfSight = true;
        That(Sees(open), "A ward sees an enemy in the open");
        That(!Sees(behindWall), "A wall blocks the vision of a ward");
        That(!Sees(center + new Vector2(1200, 0)), "A ward does not see past its radius");
        That(!Sees(open, stealthed: true), "A green ward does not reveal a stealthed enemy");

        Set(region, "RevealsStealth", true);
        That(Sees(open, stealthed: true), "A pink ward reveals a stealthed enemy in the open");
        That(!Sees(behindWall, stealthed: true), "A pink ward does not reveal a stealthed enemy behind a wall");

        Set(region, "Position", RiverLeft);
        That(Sees(RiverLeft + new Vector2(100, 0)) && Sees(RiverLeft + new Vector2(0, 600)),
            "A ward inside a brush sees that brush and the open ground around it");
        That(!Sees(RiverLeft + new Vector2(1000, 0) + (LaneBrush - RiverLeft - new Vector2(1000, 0)) * 0.9f),
            "A ward does not see into another brush");
        Set(region, "Position", RiverLeft + new Vector2(0, 600));
        That(!Sees(RiverLeft), "A ward outside a brush does not see into it");

        // A ward thrown onto a wall is moved out of it, and its vision follows.
        var wall = new Vector2(7650, 8050);
        Place(ward, wall, Ally);
        Set(ward, "PathfindingRadius", 5f);
        Set(ward, "Waypoints", new List<Vector2> { wall });
        ward.OnCollision(null!, true);
        Invoke(region, "Update");
        That(grid.IsWalkable(ward.Position) && region.Position == ward.Position,
            "A ward placed on a wall ends on open ground with its vision");
        That(Sees(ward.Position + new Vector2(0, 300)), "A ward pushed out of a wall is not blind");
    }

    private static void WardChoices()
    {
        var grid = SetUpMap();
        var owner = CreateChampion(LaneCenter, Ally, BotRole.Mid);
        var ally = CreateChampion(LaneCenter, Ally, BotRole.Support);
        var enemy = CreateChampion(LaneCenter, Enemy, BotRole.Jungle);
        var bot = CreateBot(owner);
        Set(bot, "_wardPool", new List<(Vector2, bool)>
        {
            (RiverLeft, true), (RiverRight, true), (JungleEntrance, false)
        });
        That(JungleCamps.Brushes.Count == 4, "The navigation grid discovers all four brushes");

        (Vector2 Center, Vector2 Target)? Pick() =>
            Call<(Vector2, Vector2)?>(bot, "PickWardSpot", 15f, 3340);

        double Rate(Vector2 brush, int attempts = 4000)
        {
            int chosen = 0;
            for (int i = 0; i < attempts; i++)
                if (Pick()?.Center == brush)
                    chosen++;
            return (double)chosen / attempts;
        }

        That(Math.Abs(Rate(RiverLeft) - 0.35) < 0.04, "First river brush receives 35% of the uninfluenced placements");
        That(Math.Abs(Rate(RiverRight) - 0.35) < 0.04, "Second river brush receives 35% of the uninfluenced placements");
        That(Math.Abs(Rate(JungleEntrance) - 0.30) < 0.04, "Jungle entrance receives 30% of the uninfluenced placements");
        Set(bot, "_lastWardBrush", RiverLeft);
        That(Math.Abs(Rate(RiverLeft) - 0.042 / 0.692) < 0.04, "A recent placement reduces the weight of that brush");
        Set(bot, "_lastWardBrush", null);

        var smite = Blank<Spell>();
        Set(smite, "Name", "SummonerSmite");
        enemy.Spells[(int)SpellSlotType.SummonerSpellSlots] = smite;
        var sightings = Get<Dictionary<Champion, (Vector2, float)>>(Get<BotMemory>(bot, "_memory"), "Sightings");
        sightings[enemy] = (RiverLeft, 12f);
        That(Math.Abs(Rate(RiverLeft) - 0.7 / 1.65) < 0.04, "A recent Smite carrier sighting weights nearby brush choices");
        sightings[enemy] = (RiverLeft, 1f);
        That(Math.Abs(Rate(RiverLeft) - 0.35) < 0.04, "A stale sighting has expired from ward selection");

        BotTeamCoordinator.ReserveWard(ally, RiverRight, 20f);
        BotTeamCoordinator.ReserveWard(enemy, RiverLeft, 20f);
        That(!BotTeamCoordinator.WardClaimed(owner, RiverLeft, 15f), "An enemy reservation leaves our brush available");
        That(BotTeamCoordinator.WardClaimed(owner, RiverRight, 15f), "An ally's reservation blocks the same brush");
        That(!BotTeamCoordinator.WardClaimed(ally, RiverRight, 15f), "An ally can continue its own ward trip");
        That(!BotTeamCoordinator.WardClaimed(owner, RiverRight, 20f), "A reservation expires at its deadline");
        ally.Stats.IsDead = true;
        That(!BotTeamCoordinator.WardClaimed(owner, RiverRight, 15f), "A dead ally's reservation has no effect");
        ally.Stats.IsDead = false;
        Set(bot, "Destination", RiverLeft);
        BotTeamCoordinator.ReserveWard(owner, RiverLeft, 21f);
        Invoke(bot, "CancelWard");
        That(Get<Vector2?>(bot, "Destination") is null && !BotTeamCoordinator.WardClaimed(ally, RiverLeft, 15f),
            "Canceling a ward trip clears its destination and reservation");

        var ward = Blank<Minion>();
        Place(ward, JungleEntrance, Ally);
        Set(ward, "Model", "SightWard");
        Objects.Add(1, ward);
        var targets = Enumerable.Range(0, 32).Select(_ => Pick()).ToArray();
        That(targets.All(t => t?.Center == RiverLeft), "Existing vision and an ally reservation leave the free brush");
        That(targets.All(t => t is { } choice && choice.Target != RiverLeft
            && grid.IsBush(choice.Target) && grid.IsWalkable(choice.Target))
            && targets.Select(t => t?.Target).Distinct().Count() > 1,
            "A usable brush produces varied walkable grass targets inside it");

        foreach (var cell in JungleCamps.WardCells(RiverLeft).Where(p => p != RiverLeft))
            grid.GetCell(cell).SetFlags(NavigationGridCellFlags.NOT_PASSABLE);
        That(Pick()?.Target == RiverLeft, "The brush center is a fallback when every other grass cell is blocked");
        grid.GetCell(RiverLeft).SetFlags(NavigationGridCellFlags.NOT_PASSABLE);
        That(Pick() is null, "Ward selection stops when no brush is usable");
    }

    private static void ObjectiveWardTrip()
    {
        var grid = SetUpMap();
        var owner = CreateChampion(LaneCenter, Ally, BotRole.Support);
        var other = CreateChampion(LaneCenter, Ally, BotRole.Mid);
        var bot = CreateBot(owner);
        var vision = Get<GenericBot.Vision>(bot, "_vision");
        var order = (OrderRecorder)owner.AIScript;
        var pit = JungleEntrance + new Vector2(0, 300f);

        var items = new ItemInventory(owner);
        var trinket = Blank<ItemData>();
        Set(trinket, "Id", 3340);
        items.Items[6] = new Item(trinket);
        Set(owner, "ItemInventory", items);
        var active = Blank<Spell>();
        Set(active, "Data", new SpellData());
        active.State = SpellState.READY;
        owner.Spells[(int)SpellSlotType.InventorySlots + 6] = active;

        const float start = 901f;
        Game.Time.GameTime = start * 1000f;
        That(vision.PrepareObjective(pit, start) && vision.PreparingObjective,
            "The assigned support can start an objective ward trip after laning.");
        var target = vision.Destination;
        That(target is { } spot && grid.IsBush(spot) && grid.IsWalkable(spot)
            && order.LastOrder == OrderType.MoveTo && order.Destination == spot
            && BotTeamCoordinator.WardClaimed(other, spot, start),
            "The objective ward trip reserves a walkable approach brush and issues the move.");

        var threat = CreateChampion(pit, Enemy, BotRole.Jungle);
        threat.SetVisibleByTeam(Ally, false);
        Objects.Add(1, threat);
        Game.Time.GameTime = (start + 1f) * 1000f;
        vision.Reconsider(start + 1f);
        That(vision.PreparingObjective && vision.PrepareObjective(pit, start + 1f)
            && !vision.WardTick(start + 1f) && vision.Destination == target,
            "A safe objective ward keeps its destination through reevaluation and retains control of the trip.");

        threat.SetVisibleByTeam(Ally);
        vision.Reconsider(start + 1f);
        That(!vision.PreparingObjective && !vision.PrepareObjective(pit, start + 1f)
            && !BotTeamCoordinator.WardClaimed(other, target!.Value, start + 1f),
            "A visible enemy at the pit cancels the trip and releases its claim.");
        Objects.Clear();

        var ward = Blank<Minion>();
        Place(ward, pit, Ally);
        Set(ward, "Model", "SightWard");
        Objects.Add(1, ward);
        That(!vision.PrepareObjective(pit, start + 1f), "Existing allied vision covers the objective.");
        Objects.Clear();

        That(vision.PrepareObjective(pit, start + 1f), "The support can resume objective preparation after danger passes.");
        var timeout = Get<float>(vision, "_wardAttemptUntil");
        Game.Time.GameTime = timeout * 1000f;
        vision.Reconsider(timeout);
        That(!vision.PreparingObjective && vision.Destination is null
            && !BotTeamCoordinator.WardClaimed(other, target!.Value, timeout)
            && !vision.PrepareObjective(pit, timeout),
            "An expired objective trip clears the reservation and waits before retrying.");
    }

    private static void SupportLaneIntent()
    {
        SetUpMap();
        var adc = CreateChampion(LaneCenter, Ally, BotRole.Adc);
        var owner = CreateChampion(LaneCenter + new Vector2(0, 500), Ally, BotRole.Support);
        var bot = CreateBot(owner);
        var lane = CreateLane(bot);
        Set(bot, "_nextSupportWard", 30f);

        bool Tick(float now)
        {
            Game.Time.GameTime = now * 1000;
            return Call<bool>(bot, "SupportLanePhaseTick", adc, now);
        }

        That(Tick(15f), "The support takes a lane action while the ADC stands still");
        var goal = Get<Vector2>(bot, "_supportGoal");
        Set(adc, "Position", adc.Position + new Vector2(30, 0));
        That(Tick(15.5f) && Get<Vector2>(bot, "_supportGoal") == goal,
            "The support keeps its active positioning goal across small ADC movements");

        Set(bot, "Destination", LaneBrush);
        BotTeamCoordinator.ReserveWard(owner, LaneBrush, 20f);
        var threat = CreateChampion(adc.Position + new Vector2(400, 0), Enemy, BotRole.Adc);
        Champions.Add(2, threat);
        That(Tick(16f) && Get<Vector2?>(bot, "Destination") is null
            && Intent(bot) == "Protect" && !BotTeamCoordinator.WardClaimed(adc, LaneBrush, 16f),
            "A visible enemy near the ADC interrupts the ward trip, releases its reservation and triggers protection");
        var protector = (OrderRecorder)owner.AIScript;
        That(protector.LastOrder == OrderType.MoveTo && protector.Destination == Get<Vector2>(bot, "_supportGoal"),
            "Peel issues the move to the protective position");
        Champions.Clear();

        Set(owner, "Position", adc.Position + new Vector2(0, 1050));
        That(Tick(17f) && protector.LastOrder == OrderType.MoveTo && protector.Destination == adc.Position,
            "A distant support issues a regroup move toward the ADC");

        Set(owner, "Position", LaneCenter + new Vector2(0, 400));
        Set(adc, "Position", LaneCenter);
        var enemy = CreateChampion(LaneCenter + new Vector2(740, 0), Enemy, BotRole.Adc);
        Get<List<Champion>>(lane, "Enemies").Add(enemy);
        foreach (string archetype in new[] { "Aggressive", "Poke", "Passive" })
        {
            SetEnum(bot, "_supportArchetype", "SupportArchetype", archetype);
            var intentions = new HashSet<string>();
            bool inBounds = true;
            for (int i = 0; i < 600; i++)
            {
                Invoke(bot, "ChooseSupportGoal", adc, 20f, false, false);
                intentions.Add(Intent(bot));
                var distance = Vector2.Distance(Get<Vector2>(bot, "_supportGoal"), adc.Position);
                inBounds &= distance is >= 250f and <= 650f
                    && Get<float>(bot, "_supportUntil") is >= 21.5f and < 24f;
            }
            That(inBounds && intentions.SetEquals(new[] { "Hold", "Pressure", "Poke", "Brush" }),
                $"{archetype} support uses varied intentions with bounded spacing and commitment");
        }
    }

    private static void SupportPokeRecovery()
    {
        SetUpMap();
        var adc = CreateChampion(LaneCenter, Ally, BotRole.Adc);
        var owner = CreateChampion(LaneCenter + new Vector2(0, 400), Ally, BotRole.Support);
        owner.Stats.Range.BaseValue = 800;
        var bot = CreateBot(owner);
        var lane = CreateLane(bot);
        var target = CreateChampion(LaneCenter + new Vector2(740, 0), Enemy, BotRole.Adc);
        Get<List<Champion>>(lane, "Enemies").Add(target);
        SetEnum(bot, "_supportIntent", "SupportIntent", "Poke");
        Set(bot, "_supportGoal", owner.Position);
        Set(bot, "_supportUntil", 18f);
        Set(bot, "_nextSupportWard", 30f);

        That(Call<bool>(bot, "SupportLanePhaseTick", adc, 15f) && Intent(bot) == "Protect"
            && Get<float>(bot, "_nextSupportPoke") is >= 17.5f and < 19.5f,
            "A successful poke sets a cooldown and repositions for protection");
        var order = (OrderRecorder)owner.AIScript;
        That(order.LastOrder == OrderType.AttackTo && order.Target == target,
            "Support poke targets the enemy champion with an attack order");
    }

    private static void SupportGuarding()
    {
        SetUpMap();
        var turret = Blank<LaneTurret>();
        Place(turret, LaneCenter, Enemy);
        turret.Stats.Range.BaseValue = 730;
        // First verify the normal fallback without any turret threat.

        var adc = CreateChampion(LaneCenter + new Vector2(-420, 0), Ally, BotRole.Adc);
        var owner = CreateChampion(LaneCenter + new Vector2(-1420, 0), Ally, BotRole.Support);
        var bot = CreateBot(owner);
        var order = (OrderRecorder)owner.AIScript;

        That(!Call<bool>(bot, "SupportTick", 901f, new List<Champion>())
            && order.LastOrder == OrderType.OrderNone,
            "The support yields when lane data and an ADC are both unavailable");

        Champions.Add(2, adc);
        That(Call<bool>(bot, "SupportTick", 901f, new List<Champion>())
            && order.LastOrder == OrderType.MoveTo && Vector2.Distance(order.Destination, adc.Position) < 121f,
            "With no lane data, the fallback issues a follow order near the ADC");

        Objects.Add(1, turret);
        order.LastOrder = OrderType.OrderNone;
        Game.Time.GameTime = 900000;
        That(Call<bool>(bot, "SupportTick", 900f, new List<Champion>())
            && order.LastOrder == OrderType.MoveTo && order.Destination == LaneCenter + new Vector2(-970, 0),
            "Missing geometry still guards outside hostile turret range");
        order.LastOrder = OrderType.OrderNone;
        CreateLane(bot);
        Game.Time.GameTime = 901000;
        That(Call<bool>(bot, "SupportTick", 901f, new List<Champion>()), "The post-lane support handles an ADC under an enemy turret");
        That(order.LastOrder == OrderType.MoveTo
            && order.Destination == LaneCenter + new Vector2(-970, 0),
            "The post-lane support issues a move to the guard point outside enemy turret range");
    }

    private static string Intent(GenericBot bot) => Get<object>(bot, "_supportIntent").ToString()!;

    private static void SetEnum(GenericBot bot, string field, string enumType, string value) =>
        Set(bot, field, Enum.Parse(typeof(GenericBot.Support).GetNestedType(enumType, BindingFlags.NonPublic)!, value));

    private static SortedDictionary<uint, GameObject> Objects =>
        Get<SortedDictionary<uint, GameObject>>(Game.ObjectManager, "_objects");

    private static SortedDictionary<uint, Champion> Champions =>
        Get<SortedDictionary<uint, Champion>>(Game.ObjectManager, "_champions");

    private static GenericBot CreateBot(Champion owner)
    {
        var bot = new GenericBot();
        Set(bot, "Owner", owner);
        Set(bot, "_personality", new Personality(.5f, .5f, .5f, .5f, .5f, .5f, 1));
        SetEnum(bot, "_supportArchetype", "SupportArchetype", "Poke");
        return bot;
    }

    private static object CreateLane(GenericBot bot)
    {
        var laneType = typeof(GenericBot).GetNestedType("LaneView", BindingFlags.NonPublic)!;
        var lane = Activator.CreateInstance(laneType, nonPublic: true)!;
        Set(lane, "Path", new List<Vector2> { new(2000, 5050), new(9000, 5050) });
        Set(lane, "PathLength", new float[] { 0, 7000 });
        Set(lane, "AllyFront", 3650f);
        Set(bot, "_lane", lane);
        return lane;
    }

    private static Champion CreateChampion(Vector2 position, TeamId team, BotRole role)
    {
        var champion = Blank<Champion>();
        Place(champion, position, team);
        Set(champion, "BotRole", role);
        Set(champion, "BotLane", Lane.LANE_R);
        Set(champion, "Spells", new SpellInventory(champion));
        Set(champion, "Waypoints", new List<Vector2> { position });
        Set(champion, "AIScript", new OrderRecorder());
        Set(champion, "_visibleByTeam", new Dictionary<TeamId, bool> { [Ally] = true, [Enemy] = true });
        Set(champion, "Model", "FixtureChampion");
        return champion;
    }

    private static void Place(AttackableUnit unit, Vector2 position, TeamId team)
    {
        Set(unit, "Position", position);
        Set(unit, "Team", team);
        Set(unit, "CollisionRadius", 45f);
        Set(unit, "Stats", new Stats(new CharData { BaseHp = 100, ParType = PrimaryAbilityResourceType.None }));
        Set(unit, "Status", StatusFlags.Targetable | StatusFlags.CanCast);
    }

    private static NavigationGrid SetUpMap()
    {
        const int width = 100;
        const int size = 100;
        var grid = Blank<NavigationGrid>();
        var cells = new NavigationGridCell[width * width];
        var brushCenters = new[] { RiverLeft, RiverRight, JungleEntrance, LaneBrush };
        for (int y = 0; y < width; y++)
        for (int x = 0; x < width; x++)
        {
            var center = new Vector2((x + 0.5f) * size, (y + 0.5f) * size);
            var cell = Blank<NavigationGridCell>();
            Set(cell, "Locator", new NavigationGridLocator((short)x, (short)y));
            if (brushCenters.Any(p => Math.Abs(p.X - center.X) <= size && Math.Abs(p.Y - center.Y) <= size))
                cell.SetFlags(NavigationGridCellFlags.HAS_GRASS);
            cells[y * width + x] = cell;
        }
        Set(grid, "CellSize", (float)size);
        Set(grid, "CellCountX", (uint)width);
        Set(grid, "CellCountY", (uint)width);
        Set(grid, "Cells", cells);
        Set(grid, "MiddleOfMap", new Vector2(2000, 2000));

        var map = Blank<MapHandler>();
        Set(map, "NavigationGrid", grid);
        Set(map, "SpawnPoints", new Dictionary<TeamId, SpawnPoint>());
        Set(typeof(Game), "Map", map);
        Set(typeof(Game), "ObjectManager", new ObjectManager());
        Game.Time.GameTime = 15000f;
        return grid;
    }

    // Record the engine-facing order without running a simulated server tick.
    private sealed class OrderRecorder : AiScript
    {
        public OrderType LastOrder { get; set; }
        public Vector2 Destination { get; private set; }
        public AttackableUnit? Target { get; private set; }

        public override bool OnOrder(OrderType orderType, AttackableUnit target, Vector2 position)
        {
            LastOrder = orderType;
            Destination = position;
            Target = target;
            return true;
        }
    }
}
