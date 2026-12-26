using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.Content.Navigation;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Handlers;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using static Check;

internal static class RecallTests
{
    private const TeamId Ally = TeamId.TEAM_ORDER;
    private const TeamId Enemy = TeamId.TEAM_CHAOS;
    private static readonly Vector2 Spawn = new(500, 500);
    private static readonly Vector2 Turret2Pos = new(3500, 5000);
    private static readonly Vector2 Turret1Pos = new(6500, 5000);
    private static readonly Vector2 BrushPos = new(9600, 5600);
    private static readonly Vector2 JungleBrushPos = new(5200, 6200);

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
            LowHpOpenLaneWalksBehindTurret();
            PushedLanerPrefersSafeBrush();
            DiveableOuterTurretEscalatesToTier2();
            FlankedBotAbortsAndEscapesAway();
            IncomingMissileDodgesOrHoldsByEta();
            BrushRecallHoldsPasserbyAbortsFacecheck();
            JunglerPrefersOwnSideBrush();
            AllSkillLevelsSameRecallSafety();
        }
        finally
        {
            wardCells.Clear();
            foreach (var (center, cells) in originalWardCells)
                wardCells.Add(center, cells);
            Set(typeof(JungleCamps), "_brushes", brushes);
            Set(typeof(Game), "Map", originalMap);
            Set(typeof(Game), "ObjectManager", originalObjects);
            Game.Time.GameTime = originalTime;
        }
    }

    /// <summary>Alistar scenario: low HP in open lane ~1050u from enemies must NOT press B; must walk behind turret.</summary>
    private static void LowHpOpenLaneWalksBehindTurret()
    {
        SetUpMap(brushCenters: []);
        var owner = CreateChampion(new Vector2(7300, 5000), Ally, BotRole.Support, hpRatio: 0.20f);
        var enemy = CreateChampion(new Vector2(8350, 5000), Enemy, BotRole.Adc);
        var t1 = CreateTurret(Turret1Pos, Ally, Lane.LANE_R, 3);
        var t2 = CreateTurret(Turret2Pos, Ally, Lane.LANE_R, 2);
        Champions.Add(1, owner);
        Champions.Add(2, enemy);
        Objects.Add(10, t1);
        Objects.Add(11, t2);

        var bot = CreateBot(owner);
        CreateLane(bot, t1, myProgress: 6800f);
        var recall = Get<GenericBot.Recall>(bot, "_recall");
        recall.Tick(20f, GenericBot.RecallUrgency.Emergency);

        var order = (OrderRecorder)owner.AIScript;
        That(recall.State != GenericBot.RecallState.Channeling,
            "Low-HP bot in open lane 1050u from enemy must not channel in place");
        That(recall.TargetTier == GenericBot.RecallTier.Turret1,
            $"Low-HP bot should target behind Tier 1 turret, got {recall.TargetTier}");
        That(order.LastOrder == OrderType.MoveTo && order.Destination.X < Turret1Pos.X,
            "Low-HP bot must move behind its turret");
        Console.WriteLine($"  [OK] LowHpOpenLaneWalksBehindTurret -> {recall.TargetTier} dest={order.Destination}");
    }

    /// <summary>Pushed laner with no enemy laner visible prefers ducking into a nearby safe brush over walking to outer turret.</summary>
    private static void PushedLanerPrefersSafeBrush()
    {
        SetUpMap(brushCenters: [BrushPos]);
        var owner = CreateChampion(new Vector2(9300, 5000), Ally, BotRole.Mid, hpRatio: 0.8f);
        var t1 = CreateTurret(Turret1Pos, Ally, Lane.LANE_C, 3);
        var t2 = CreateTurret(Turret2Pos, Ally, Lane.LANE_C, 2);
        Champions.Add(1, owner);
        Objects.Add(10, t1);
        Objects.Add(11, t2);

        var bot = CreateBot(owner);
        CreateLane(bot, t1, myProgress: 8800f);
        var recall = Get<GenericBot.Recall>(bot, "_recall");
        recall.Tick(20f, GenericBot.RecallUrgency.Voluntary);

        That(recall.TargetTier == GenericBot.RecallTier.Brush,
            $"Pushed laner with enemy gone should prefer safe brush, got {recall.TargetTier}");
        Console.WriteLine($"  [OK] PushedLanerPrefersSafeBrush -> {recall.TargetTier} dest={recall.TargetSpot}");
    }

    /// <summary>When Tier 1 is diveable (enemy wave + enemy champions) and bot is low HP, escalate to Tier 2 turret.</summary>
    private static void DiveableOuterTurretEscalatesToTier2()
    {
        SetUpMap(brushCenters: []);
        var owner = CreateChampion(Turret1Pos + new Vector2(-450, 0), Ally, BotRole.Adc, hpRatio: 0.22f);
        var e1 = CreateChampion(Turret1Pos + new Vector2(550, 0), Enemy, BotRole.Adc);
        var e2 = CreateChampion(Turret1Pos + new Vector2(650, 150), Enemy, BotRole.Support);
        var t1 = CreateTurret(Turret1Pos, Ally, Lane.LANE_R, 3);
        var t2 = CreateTurret(Turret2Pos, Ally, Lane.LANE_R, 2);
        var m1 = CreateMinion(Turret1Pos + new Vector2(300, 0), Enemy);
        var m2 = CreateMinion(Turret1Pos + new Vector2(350, 80), Enemy);
        Champions.Add(1, owner);
        Champions.Add(2, e1);
        Champions.Add(3, e2);
        Objects.Add(10, t1);
        Objects.Add(11, t2);
        Objects.Add(20, m1);
        Objects.Add(21, m2);

        var bot = CreateBot(owner);
        CreateLane(bot, t1, myProgress: 5500f);
        var recall = Get<GenericBot.Recall>(bot, "_recall");
        recall.Tick(20f, GenericBot.RecallUrgency.Emergency);

        That(recall.TargetTier == GenericBot.RecallTier.Turret2,
            $"Diveable Tier 1 with wave and 2 enemies should select Tier 2, got {recall.TargetTier}");
        Console.WriteLine($"  [OK] DiveableOuterTurretEscalatesToTier2 -> {recall.TargetTier} dest={recall.TargetSpot}");
    }

    /// <summary>Channeling behind outer turret when an enemy flanks between bot and base aborts and escapes away from flanker.</summary>
    private static void FlankedBotAbortsAndEscapesAway()
    {
        SetUpMap(brushCenters: []);
        var owner = CreateChampion(Turret1Pos + new Vector2(-500, 0), Ally, BotRole.Mid, hpRatio: 0.3f);
        var flanker = CreateChampion(Turret1Pos + new Vector2(-1100, 0), Enemy, BotRole.Jungle);
        var t1 = CreateTurret(Turret1Pos, Ally, Lane.LANE_C, 3);
        var t2 = CreateTurret(Turret2Pos, Ally, Lane.LANE_C, 2);
        SetRecalling(owner, elapsed: 2.0f, total: 8.0f);
        Champions.Add(1, owner);
        Champions.Add(2, flanker);
        Objects.Add(10, t1);
        Objects.Add(11, t2);

        var bot = CreateBot(owner);
        CreateLane(bot, t1, myProgress: 5500f);
        var recall = Get<GenericBot.Recall>(bot, "_recall");
        recall.Tick(20f, GenericBot.RecallUrgency.Emergency);

        var order = (OrderRecorder)owner.AIScript;
        That(recall.State == GenericBot.RecallState.Evading && recall.EscalationLevel >= 1,
            "Flanked bot must abort and enter Evading state");
        That(order.LastOrder == OrderType.MoveTo && order.Destination.X > owner.Position.X,
            "Flanked bot must move away from the flanker behind it, not into them");
        Console.WriteLine($"  [OK] FlankedBotAbortsAndEscapesAway -> {recall.State} esc={recall.EscalationLevel} dest={order.Destination}");
    }

    /// <summary>Fast-tick monitor holds channel when recall finishes before missile impact, dodges when missile hits first.</summary>
    private static void IncomingMissileDodgesOrHoldsByEta()
    {
        SetUpMap(brushCenters: []);
        var owner = CreateChampion(new Vector2(6000, 5000), Ally, BotRole.Mid, hpRatio: 0.5f);
        var caster = CreateChampion(new Vector2(4000, 5000), Enemy, BotRole.Mid);
        var missile = CreateLineMissile(caster, start: new Vector2(4500, 5000), end: new Vector2(7500, 5000), speed: 1500f);
        Champions.Add(1, owner);
        Champions.Add(2, caster);
        Objects.Add(30, missile);

        var bot = CreateBot(owner);
        var recall = Get<GenericBot.Recall>(bot, "_recall");

        // Case A: Recall finishes in 0.4s, missile arrives in ~1.0s -> HOLD!
        SetRecalling(owner, elapsed: 7.6f, total: 8.0f);
        That(!recall.FastTickMonitor(20f),
            "Recall completing before incoming missile impact must hold channel");

        // Case B: Recall has 4.0s left, missile arrives in ~1.0s -> CANCEL & DODGE!
        SetRecalling(owner, elapsed: 4.0f, total: 8.0f);
        That(recall.FastTickMonitor(20.1f) && recall.State == GenericBot.RecallState.Evading,
            "Incoming missile hitting before recall completes must cancel and dodge");
        Console.WriteLine($"  [OK] IncomingMissileDodgesOrHoldsByEta -> held when rem<impact, dodged when impact<=rem");
    }

    /// <summary>In an unseen brush, bot holds when an enemy walks past outside, aborts when enemy heads straight into it.</summary>
    private static void BrushRecallHoldsPasserbyAbortsFacecheck()
    {
        SetUpMap(brushCenters: [BrushPos]);
        var owner = CreateChampion(BrushPos, Ally, BotRole.Mid, hpRatio: 0.6f);
        var enemy = CreateChampion(BrushPos + new Vector2(900, 0), Enemy, BotRole.Mid);
        Set(enemy, "Waypoints", new List<Vector2> { BrushPos + new Vector2(900, -1500) }); // walking away/past
        SetRecalling(owner, elapsed: 3.0f, total: 8.0f);
        Champions.Add(1, owner);
        Champions.Add(2, enemy);

        var bot = CreateBot(owner);
        var recall = Get<GenericBot.Recall>(bot, "_recall");
        recall.Tick(20f, GenericBot.RecallUrgency.Voluntary);
        That(recall.State == GenericBot.RecallState.Channeling,
            "Bot in unseen brush should hold channel when enemy walks past outside");

        // Now enemy turns and walks straight into the brush.
        Set(enemy, "Waypoints", new List<Vector2> { BrushPos });
        recall.Tick(20.2f, GenericBot.RecallUrgency.Voluntary);
        That(recall.State == GenericBot.RecallState.Evading,
            "Bot in brush must abort when enemy heads straight toward the brush");
        Console.WriteLine($"  [OK] BrushRecallHoldsPasserbyAbortsFacecheck -> held passerby, aborted facecheck");
    }

    /// <summary>Jungler recalling near an own-side brush selects the brush rather than standing in open ground.</summary>
    private static void JunglerPrefersOwnSideBrush()
    {
        SetUpMap(brushCenters: [JungleBrushPos]);
        var owner = CreateChampion(JungleBrushPos + new Vector2(300, -200), Ally, BotRole.Jungle, hpRatio: 0.5f);
        Champions.Add(1, owner);

        var bot = CreateBot(owner);
        var recall = Get<GenericBot.Recall>(bot, "_recall");
        recall.Tick(20f, GenericBot.RecallUrgency.Emergency);

        That(recall.TargetTier == GenericBot.RecallTier.Brush,
            $"Jungler near own-side brush should pick Brush, got {recall.TargetTier}");
        Console.WriteLine($"  [OK] JunglerPrefersOwnSideBrush -> {recall.TargetTier} dest={recall.TargetSpot}");
    }

    /// <summary>All BotSkill levels (0, 1, 2) cancel and dodge incoming missiles during recall identically.</summary>
    private static void AllSkillLevelsSameRecallSafety()
    {
        foreach (int level in new[] { 0, 1, 2 })
        {
            SetUpMap(brushCenters: []);
            var owner = CreateChampion(new Vector2(6000, 5000), Ally, BotRole.Adc, hpRatio: 0.4f);
            var caster = CreateChampion(new Vector2(4000, 5000), Enemy, BotRole.Mid);
            var missile = CreateLineMissile(caster, start: new Vector2(4800, 5000), end: new Vector2(7500, 5000), speed: 1200f);
            SetRecalling(owner, elapsed: 2.0f, total: 8.0f);
            Champions.Add(1, owner);
            Champions.Add(2, caster);
            Objects.Add(30, missile);

            var bot = CreateBot(owner);
            Set(bot, "_skill", BotSkill.For(level));
            var recall = Get<GenericBot.Recall>(bot, "_recall");
            That(recall.FastTickMonitor(20f) && recall.State == GenericBot.RecallState.Evading,
                $"Skill level {level} must reliably cancel and dodge lethal missile during recall");
        }
        Console.WriteLine($"  [OK] AllSkillLevelsSameRecallSafety -> levels 0, 1, 2 all dodged");
    }

    private static SortedDictionary<uint, GameObject> Objects =>
        Get<SortedDictionary<uint, GameObject>>(Game.ObjectManager, "_objects");

    private static SortedDictionary<uint, Champion> Champions =>
        Get<SortedDictionary<uint, Champion>>(Game.ObjectManager, "_champions");

    private static GenericBot CreateBot(Champion owner)
    {
        var bot = new GenericBot();
        Set(bot, "Owner", owner);
        Set(bot, "_personality", new Personality(.5f, .5f, .5f, .5f, .5f, .5f, 1));
        return bot;
    }

    private static void CreateLane(GenericBot bot, LaneTurret allyTurret, float myProgress)
    {
        var laneType = typeof(GenericBot).GetNestedType("LaneView", System.Reflection.BindingFlags.NonPublic)!;
        var lane = Activator.CreateInstance(laneType, nonPublic: true)!;
        Set(lane, "Path", new List<Vector2> { new(500, 5000), new(12000, 5000) });
        Set(lane, "PathLength", new float[] { 0, 11500 });
        Set(lane, "AllyTurret", allyTurret);
        Set(lane, "AllyTurretProgress", 6000f);
        Set(lane, "MyProgress", myProgress);
        Set(lane, "Enemies", new List<Champion>());
        Set(lane, "Allies", new List<Champion>());
        Set(bot, "_lane", lane);
    }

    private static Champion CreateChampion(Vector2 position, TeamId team, BotRole role, float hpRatio = 1f)
    {
        var champion = Blank<Champion>();
        Set(champion, "Position", position);
        Set(champion, "Team", team);
        Set(champion, "CollisionRadius", 45f);
        Set(champion, "PathfindingRadius", 35f);
        var stats = new Stats(new CharData { BaseHp = 1000, BaseMoveSpeed = 350, AttackRange = 500f, ParType = PrimaryAbilityResourceType.None });
        stats.CurrentHealth = 1000f * hpRatio;
        Set(champion, "Stats", stats);
        Set(champion, "Status", StatusFlags.Targetable | StatusFlags.CanCast | StatusFlags.CanMove);
        Set(champion, "BotRole", role);
        Set(champion, "BotTuning", BotTuning.DefaultsFor(role));
        Set(champion, "BotLane", role == BotRole.Mid ? Lane.LANE_C : Lane.LANE_R);
        Set(champion, "Spells", new SpellInventory(champion));
        Set(champion, "Waypoints", new List<Vector2> { position });
        Set(champion, "AIScript", new OrderRecorder());
        Set(champion, "_visibleByTeam", new Dictionary<TeamId, bool> { [Ally] = true, [Enemy] = true });
        Set(champion, "Model", "FixtureChampion");
        return champion;
    }

    private static LaneTurret CreateTurret(Vector2 position, TeamId team, Lane lane, int index)
    {
        var turret = Blank<LaneTurret>();
        Set(turret, "Position", position);
        Set(turret, "Team", team);
        Set(turret, "Lane", lane);
        Set(turret, "TurretIndex", index);
        Set(turret, "CollisionRadius", 88f);
        var stats = new Stats(new CharData { BaseHp = 2000, ParType = PrimaryAbilityResourceType.None });
        stats.CurrentHealth = 2000f;
        stats.Range.BaseValue = 775f;
        Set(turret, "Stats", stats);
        Set(turret, "Status", StatusFlags.Targetable);
        return turret;
    }

    private static LaneMinion CreateMinion(Vector2 position, TeamId team)
    {
        var minion = Blank<LaneMinion>();
        Set(minion, "Position", position);
        Set(minion, "Team", team);
        Set(minion, "CollisionRadius", 30f);
        var stats = new Stats(new CharData { BaseHp = 400, ParType = PrimaryAbilityResourceType.None });
        stats.CurrentHealth = 400f;
        Set(minion, "Stats", stats);
        Set(minion, "Status", StatusFlags.Targetable);
        Set(minion, "_visibleByTeam", new Dictionary<TeamId, bool> { [Ally] = true, [Enemy] = true });
        return minion;
    }

    private static void SetRecalling(Champion owner, float elapsed, float total)
    {
        var recall = Blank<Spell>();
        var data = new SpellData();
        data.ChannelDuration = [total, total, total, total, total, total];
        Set(recall, "Data", data);
        var script = new RecallStubScript(total);
        Set(recall, "Script", script);
        recall.State = SpellState.CHANNELING;
        Set(recall, "StateStartTime", Game.Time.GameTime - elapsed * 1000f);
        owner.Spells[(int)SpellSlotType.BluePillSlot] = recall;
    }

    private static SpellLineMissile CreateLineMissile(Champion caster, Vector2 start, Vector2 end, float speed)
    {
        var spell = Blank<Spell>();
        var data = new SpellData();
        data.Flags = SpellDataFlags.AffectEnemies;
        data.LineWidth = 100f;
        Set(spell, "Data", data);
        Set(spell, "Caster", caster);
        Set(spell, "Name", "GlobalUlt");

        var missile = Blank<SpellLineMissile>();
        Set(missile, "SpellOrigin", spell);
        Set(missile, "Position", start);
        Set(missile, "TargetPosition", end);
        missile.Speed = speed;
        return missile;
    }

    private static NavigationGrid SetUpMap(Vector2[] brushCenters)
    {
        const int width = 120;
        const int size = 100;
        var grid = Blank<NavigationGrid>();
        var cells = new NavigationGridCell[width * width];
        for (int y = 0; y < width; y++)
        for (int x = 0; x < width; x++)
        {
            var center = new Vector2((x + 0.5f) * size, (y + 0.5f) * size);
            var cell = Blank<NavigationGridCell>();
            Set(cell, "Locator", new NavigationGridLocator((short)x, (short)y));
            if (brushCenters.Any(p => Math.Abs(p.X - center.X) <= size * 1.5f && Math.Abs(p.Y - center.Y) <= size * 1.5f))
                cell.SetFlags(NavigationGridCellFlags.HAS_GRASS);
            cells[y * width + x] = cell;
        }
        Set(grid, "CellSize", (float)size);
        Set(grid, "CellCountX", (uint)width);
        Set(grid, "CellCountY", (uint)width);
        Set(grid, "Cells", cells);
        Set(grid, "MiddleOfMap", new Vector2(6000, 6000));
        Set(grid, "MaxGridPosition", new Vector3(12000, 0, 12000));

        var map = Blank<MapHandler>();
        Set(map, "NavigationGrid", grid);
        var spawnPoint = Blank<SpawnPoint>();
        Set(spawnPoint, "Position", Spawn);
        Set(spawnPoint, "Team", Ally);
        Set(map, "SpawnPoints", new Dictionary<TeamId, SpawnPoint> { [Ally] = spawnPoint });
        Set(typeof(Game), "Map", map);
        Set(typeof(Game), "ObjectManager", new ObjectManager());
        Game.Time.GameTime = 20000f;
        JungleCamps.ResetGeometry();
        return grid;
    }

    private sealed class RecallStubScript(float duration) : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { ChannelDuration = duration };
    }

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
