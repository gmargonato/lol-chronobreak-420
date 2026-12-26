using System.Numerics;
using System.Reflection;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.Content.Navigation;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Handlers;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using GameServerLib.GameObjects;
using static Check;

internal static class JungleTests
{
    private const TeamId AllyTeam = TeamId.TEAM_ORDER;
    private const TeamId EnemyTeam = TeamId.TEAM_CHAOS;
    private static readonly Vector2 Start = new(3000, 3000);

    public static void Run()
    {
        var oldMap = Game.Map;
        var oldManager = Game.ObjectManager;
        float oldTime = Game.Time.GameTime;
        var brushes = typeof(JungleCamps).GetField("_brushes", BindingFlags.Static | BindingFlags.NonPublic)!;
        var oldBrushes = brushes.GetValue(null);
        try
        {
            OpeningRoutesAndDeath();
            GankChoicesAndOrders();
            ProfileAndSkillSafety();
            ObservedIgnite();
            Objectives();
            ObjectiveChanges();
            Rotations();
            SmiteBonus();
        }
        finally
        {
            SetGameProperty("Map", oldMap);
            SetGameProperty("ObjectManager", oldManager);
            Game.Time.GameTime = oldTime;
            brushes.SetValue(null, oldBrushes);
            BotTeamCoordinator.Reset();
        }
    }

    private static void OpeningRoutesAndDeath()
    {
        NewWorld();
        var blue = Camp(1, "Camp");
        var wolves = Camp(2, "LesserCamp");
        var wraiths = Camp(3, "LesserCamp");
        var red = Camp(4, "Camp");
        var golems = Camp(5, "LesserCamp");
        var greatWraith = Camp(13, "LesserCamp");

        var owner = ChampionAt(AllyTeam, Start, BotRole.Jungle);
        owner.BotJungleStart = "BLUE";
        var blueBot = new GenericBot { Owner = owner };
        Invoke(blueBot, "StartJungle", 90f);
        That(Get<List<NeutralMinionCamp>>(blueBot, "_clearRoute")
            .SequenceEqual(new[] { blue, greatWraith, wolves, wraiths, red, golems }), "Blue first-clear route");

        owner.BotJungleStart = "RED";
        var bot = new GenericBot { Owner = owner };
        Invoke(bot, "StartJungle", 90f);
        var route = Get<List<NeutralMinionCamp>>(bot, "_clearRoute");
        That(route.SequenceEqual(new[] { red, golems, wraiths, wolves, blue, greatWraith }), "Red first-clear route");
        That(Get<NeutralMinionCamp>(bot, "_openerCamp") == red, "Red starts at the first camp of its route");

        var target = ChampionAt(EnemyTeam, Start + new Vector2(1500, 0));
        var invade = Camp(10, "Camp", EnemyTeam);
        var dragon = UnitAt<NeutralMinion>(TeamId.TEAM_NEUTRAL, Start);
        Set(bot, "GankTarget", target);
        Set(bot, "_aiAttackTarget", target);
        Set(bot, "InvadeCamp", invade);
        Set(bot, "CurrentCamp", wolves);
        Set(bot, "CurrentCampEngaged", true);
        Set(bot, "ClearIndex", 3);
        Set(bot, "ChoiceCamp", invade);
        Set(bot, "ChoiceKey", "invade");
        Set(bot, "_nextEvaluate", 999f);
        Set(bot, "_rallyTarget", dragon);
        Set(bot, "_rotation", target);
        Set(bot, "_supportUntil", 110f);
        Set(bot, "_tradeStartedAt", 95f);
        BotTeamCoordinator.Rally(owner, dragon, false, 100f);
        BotTeamCoordinator.ReserveWard(owner, Start, 110f);
        Set(bot, "Destination", Start);

        owner.Stats.IsDead = true;
        Game.Time.GameTime = 100_000f;
        bot.Update();
        Game.Time.GameTime = 101_000f;
        bot.Update();
        That(Get<Champion?>(bot, "GankTarget") is null && Get<AttackableUnit?>(bot, "_aiAttackTarget") is null,
            "Death clears the gank and attack target");
        That(Get<float>(bot, "_gankCooldownUntil") == 120f && Get<float>(bot, "_invadeCooldownUntil") == 160f,
            "Dead ticks do not extend gank or invade cooldowns");
        That(Get<NeutralMinionCamp?>(bot, "InvadeCamp") is null && Get<NeutralMinionCamp?>(bot, "CurrentCamp") is null
            && !Get<bool>(bot, "CurrentCampEngaged"), "Death clears current camp and invade engagement");
        That(Get<NeutralMinionCamp?>(bot, "ChoiceCamp") is null && Get<string>(bot, "ChoiceKey") == ""
            && Get<float>(bot, "_nextEvaluate") == 0f, "Death clears the jungle choice");
        That(Get<List<NeutralMinionCamp>>(bot, "_clearRoute") == route && Get<int>(bot, "ClearIndex") == 3,
            "Death retains the route and next camp for respawn");
        That(Get<NeutralMinion?>(bot, "_rallyTarget") is null && Get<AttackableUnit?>(bot, "_rotation") is null
            && BotTeamCoordinator.GetRally(AllyTeam, 101f) is null, "Dead leader clears local macro work and cannot rally");
        That(Get<float>(bot, "_supportUntil") == 0f && Get<float>(bot, "_tradeStartedAt") == 0f,
            "Death clears support and trade commitments");
        owner.Stats.IsDead = false;
        var wardObserver = ChampionAt(AllyTeam, Start);
        That(Get<Vector2?>(bot, "Destination") is null && !BotTeamCoordinator.WardClaimed(wardObserver, Start, 101f),
            "Death releases the bot's ward reservation");
    }

    private static void GankChoicesAndOrders()
    {
        float[] scores = [1.2f, 1.1f, 0.65f];
        That(GenericBot.Jungle.GankIndex(scores, 0.55f) == 0, "The highest gank score has the largest weight");
        That(GenericBot.Jungle.GankIndex(scores, 0.85f) == 1, "A close gank alternative can be chosen");
        That(GenericBot.Jungle.GankIndex(scores, 0.999f) == 1, "A distant gank alternative has no weight");

        NewWorld();
        var owner = ChampionAt(AllyTeam, Start, BotRole.Jungle);
        var bot = new GenericBot { Owner = owner };
        var ally = ChampionAt(AllyTeam, Start + new Vector2(1400, 0));
        var seenAt = Start + new Vector2(1500, 0);
        var target = ChampionAt(EnemyTeam, seenAt);
        target.TargetUnit = ally;

        Game.Time.GameTime = 10_000f;
        Invoke(bot, "StartGank", target, 1.2f, 10f);
        That(Get<Vector2?>(bot, "_ambushSpot") is null, "Countergank takes a direct approach");
        That(Call<bool>(bot, "GankTick", 10f, new List<Champion>()), "Countergank owns the decision");
        Order(owner, OrderType.MoveTo, seenAt);

        Orders(owner).Clear();
        var memory = Get<BotMemory>(bot, "_memory");
        memory.Observe(owner, target, 10f);
        target.SetVisibleByTeam(AllyTeam, false);
        Set(target, "Position", seenAt + new Vector2(300, 300));
        Set(bot, "_aiAttackTarget", target);
        memory.Observe(owner, target, 11f);
        That(memory.Sightings[target] == (seenAt, 10f), "Hidden movement cannot refresh the sighting");
        memory.RecordHealth(10f, 900);
        That(memory.Damage(11f, 2, 300, 1000) == .6f, "Damage window before death");
        memory.OnDeath();
        That(memory.Damage(11f, 2, 300, 1000) == 0 && memory.Sightings.ContainsKey(target), "Respawn clears burst only");
        That(Get<BotMemory>(new GenericBot(), "_memory").Sightings.Count == 0, "New match has no sightings");
        Game.Time.GameTime = 11_000f;
        That(Call<bool>(bot, "GankTick", 11f, new List<Champion>()), "A brief loss of vision keeps the gank active");
        Order(owner, OrderType.MoveTo, seenAt);
        That(Get<AttackableUnit?>(bot, "_aiAttackTarget") is null, "Gank drops its attack target when vision is lost");

        Orders(owner).Clear();
        Game.Time.GameTime = 15_000f;
        That(!Call<bool>(bot, "GankTick", 15f, new List<Champion>()) && Get<Champion?>(bot, "GankTarget") is null
            && Get<float>(bot, "_gankCooldownUntil") == 45f && Orders(owner).Count == 0, "Fog timeout ends the gank without another order");

        target.SetVisibleByTeam(AllyTeam);
        var safe = Start - new Vector2(600, 0);
        Set(bot, "_aiSafePosition", new Vector3(safe.X, 0, safe.Y));
        Set(bot, "_aiSafePositionValid", true);
        owner.Stats.CurrentHealth = 250f;
        Game.Time.GameTime = 46_000f;
        Invoke(bot, "StartGank", target, 1.2f, 46f);
        That(Call<bool>(bot, "GankTick", 46f, new List<Champion>()), "Unsafe gank owns the withdrawal decision");
        That(Get<Champion?>(bot, "GankTarget") is null && Get<float>(bot, "_retreatUntil") == 47.5f
            && Get<float>(bot, "_gankCooldownUntil") == 91f, "Low-health gank cancels with retreat and retry timers");
        Order(owner, OrderType.MoveTo, safe);
    }

    private static void ProfileAndSkillSafety()
    {
        foreach (var profile in Enum.GetValues<BotProfile>())
        for (int level = 0; level <= 2; level++)
        {
            string scenario = $"{profile}, {level}";
            NewWorld();
            var owner = ChampionAt(AllyTeam, Start, BotRole.Jungle);
            owner.BotTuning = BotTuning.DefaultsFor(BotRole.Jungle);
            var bot = new GenericBot { Owner = owner };
            Set(bot, "_personality", Personality.For(profile, new Random(42)));
            Set(bot, "_skill", BotSkill.For(level));
            Set(bot, "_jungleRng", new Random(42));

            var ally = ChampionAt(AllyTeam, Start + new Vector2(1400, 0));
            var seenAt = Start + new Vector2(1500, 0);
            var target = ChampionAt(EnemyTeam, seenAt);
            target.Stats.CurrentHealth = 100f;
            target.TargetUnit = ally;
            target.SetVisibleByTeam(AllyTeam, false);
            Game.Time.GameTime = 10_000f;
            var memory = Get<BotMemory>(bot, "_memory");
            memory.Observe(owner, target, 10f);

            That(Call<Champion?>(bot, "PickGankTarget", 0f, 0f) is null && !memory.Sightings.ContainsKey(target),
                $"{scenario} cannot select or observe the hidden target");

            target.SetVisibleByTeam(AllyTeam);
            memory.Observe(owner, target, 10f);
            That(Call<Champion?>(bot, "PickGankTarget", 0f, 0f) == target,
                $"{scenario} can select the same target when it is visible");
            Invoke(bot, "StartGank", target, 1.2f, 10f);

            target.SetVisibleByTeam(AllyTeam, false);
            Set(target, "Position", seenAt + new Vector2(300, 300));
            memory.Observe(owner, target, 11f);
            Game.Time.GameTime = 11_000f;
            Invoke(bot, "Decide", 11f);
            That(memory.Sightings[target] == (seenAt, 10f) && Get<AttackableUnit?>(bot, "_aiAttackTarget") is null,
                $"{scenario} keeps the visible sighting and drops the attack target");
            Order(owner, OrderType.MoveTo, seenAt, scenario: scenario);

            Orders(owner).Clear();
            owner.Stats.CurrentHealth = 150f;
            Game.Time.GameTime = 12_000f;
            Invoke(bot, "Decide", 12f);
            That(Get<Champion?>(bot, "GankTarget") is null && Get<float>(bot, "_gankCooldownUntil") == 32f,
                $"{scenario} cancels the active gank for emergency recall");
            var recallOrders = Orders(owner);
            That(recallOrders.Count == 1 && recallOrders[0].Type == OrderType.MoveTo
                && Vector2.Distance(recallOrders[0].Position, owner.GetSpawnPosition()) < Vector2.Distance(owner.Position, owner.GetSpawnPosition()),
                $"{scenario} moves toward a safe recall spot toward base instead of recalling in place. Recorded {string.Join(", ", recallOrders)}");
        }
    }

    private static void ObservedIgnite()
    {
        NewWorld();
        var owner = ChampionAt(AllyTeam, Start);
        var bot = new GenericBot { Owner = owner };
        var enemy = ChampionAt(EnemyTeam, Start + new Vector2(640, 0));
        Set(enemy, "Stats", new Stats(new CharData { BaseHp = 1000, AttackRange = 0 }));
        var ignite = Blank<Spell>();
        Set(ignite, "Name", "SummonerDot");
        ignite.SetSlot((int)SpellSlotType.SummonerSpellSlots);
        enemy.Spells[ignite.Slot] = ignite;
        var memory = Get<BotMemory>(bot, "_memory");
        float Response(float time)
        {
            Game.Time.GameTime = time * 1000;
            memory.Observe(owner, enemy, time);
            return Call<float>(bot, "EstimateBurst", enemy, owner, 3f);
        }

        ignite.State = SpellState.COOLDOWN;
        float unknown = Response(10);
        ignite.State = SpellState.READY;
        That(unknown > 0 && Response(11) == unknown, "an unwitnessed Ignite cooldown gives no opening");
        ignite.State = SpellState.COOLDOWN;
        ignite.CurrentCooldown = 60;
        That(Response(11.1f) == 0 && Response(72) == unknown, "only witnessed Ignite casts reduce estimated burst until expiry");
    }

    private static void Objectives()
    {
        NewWorld();
        var owner = ChampionAt(AllyTeam, Start, BotRole.Jungle);
        var bot = new GenericBot { Owner = owner };
        var ally = ChampionAt(AllyTeam, Start + new Vector2(1500, 0));
        var dragon = UnitAt<NeutralMinion>(TeamId.TEAM_NEUTRAL, Start + new Vector2(100, 0));
        Camp(6, "Dragon").Minions.Add(dragon);
        Set(owner, "Waypoints", new List<Vector2> { Start, ally.Position });

        That(!TickMacro(bot, 1f) && Orders(owner).Count == 0, "Macro work does not interrupt the first clear");
        Set(bot, "FirstClearDone", true);
        dragon.SetVisibleByTeam(AllyTeam, false);
        That(!TickMacro(bot, 2f) && BotTeamCoordinator.GetRally(AllyTeam, 2f) is null, "Unseen objectives do not trigger a rally");
        dragon.SetVisibleByTeam(AllyTeam);
        That(TickMacro(bot, 3f), "Jungler waits for nearby allies after rallying");
        Order(owner, OrderType.Stop, Start);
        That(BotTeamCoordinator.GetRally(AllyTeam, 3f)?.Target == dragon
            && BotTeamCoordinator.GetRally(EnemyTeam, 3f) is null, "Rally is available to the jungler's team");
        var responder = new GenericBot { Owner = ally };
        That(TickMacro(responder, 3.1f), "eligible ally responds to invitation");
        That(BotTeamCoordinator.GetRally(AllyTeam, 3.1f)!.Committed(ally, 3.1f), "ally commits before traveling");

        Orders(owner).Clear();
        Set(ally, "Position", Start + new Vector2(500, 0));
        That(TickMacro(bot, 4f), "Jungler attacks once the ally reaches the pit");
        Order(owner, OrderType.AttackTo, dragon.Position, dragon);

        Orders(owner).Clear();
        var windup = Blank<Spell>();
        windup.State = SpellState.CASTING;
        Set(owner, "AutoAttackSpell", windup);
        SetEnum(bot, "_mode", "Macro");
        That(TickMacro(bot, 4.2f) && Orders(owner).Count == 0, "Macro attack windup keeps the current decision and order");
        Set(owner, "AutoAttackSpell", null);

        var enemy = ChampionAt(EnemyTeam, dragon.Position);
        That(!TickMacro(bot, 5f) && Orders(owner).Count == 0, "Visible contest suppresses the objective attack");
        That(BotTeamCoordinator.GetRally(AllyTeam, 5f) == null && !TickMacro(responder, 5f)
            && Get<object?>(responder, "_participating") == null, "cancelled rally releases the laner to farm");
        enemy.SetVisibleByTeam(AllyTeam, false);
        dragon.SetVisibleByTeam(AllyTeam, false);
        That(!TickMacro(bot, 5.2f) && Orders(owner).Count == 0, "Losing objective vision immediately stops participation");

        // Exercise the next lane decision too. Clearing a commitment alone doesn't guarantee a move order.
        Set(responder, "_lane", new GenericBot.LaneView
        {
            Path = [Start, Start + new Vector2(6000, 0)], PathLength = [0f, 6000f],
            MyProgress = 1500, AllyFront = 3500, EnemyFront = 3500, Clash = 3500, ClashRatio = .5f
        });
        Orders(ally).Clear();
        Game.Time.GameTime = 6000;
        Invoke(responder, "LaneTick", 6f);
        That(Orders(ally) is [{ Type: OrderType.MoveTo, Target: null } move]
            && move.Position.X > ally.Position.X && move.Position.X < Start.X + 3500,
            "laner moves back behind the wave, away from the cancelled objective");

        That(GenericBot.TeamPlay.ReadyForObjective(false, 6, 2, 0) && !GenericBot.TeamPlay.ReadyForObjective(false, 5, 2, 0),
            "Dragon readiness requires the minimum level and two allies");
        That(GenericBot.TeamPlay.ReadyForObjective(true, 12, 4, 0) && !GenericBot.TeamPlay.ReadyForObjective(true, 12, 3, 0)
            && !GenericBot.TeamPlay.ReadyForObjective(true, 12, 4, 1), "Baron readiness requires four allies and a clear pit");
    }

    private static void ObjectiveChanges()
    {
        NewWorld();
        var owner = ChampionAt(AllyTeam, Start, BotRole.Jungle);
        var ally = ChampionAt(AllyTeam, Start + new Vector2(400, 0));
        var dragon = UnitAt<NeutralMinion>(TeamId.TEAM_NEUTRAL, Start + new Vector2(100, 0));
        var camp = Camp(6, "Dragon");
        camp.Minions.Add(dragon);
        Set(dragon, "Camp", camp);
        var leader = new GenericBot { Owner = owner };
        var laner = new GenericBot { Owner = ally };
        Set(leader, "FirstClearDone", true);
        That(TickMacro(leader, 20) && Orders(owner).All(o => o.Type != OrderType.AttackTo),
            "proximity alone never starts Dragon");
        That(TickMacro(laner, 20.1f) && TickMacro(leader, 20.2f), "participation unlocks attack");
        Order(owner, OrderType.AttackTo, dragon.Position, dragon);
        var newTarget = UnitAt<LaneMinion>(EnemyTeam, Start);
        Set(laner, "_aiAttackTarget", newTarget);
        Set(laner, "_voluntaryRecall", true);
        That(!TickMacro(laner, 20.3f) && !TickMacro(leader, 20.4f)
            && BotTeamCoordinator.GetRally(AllyTeam, 20.4f) == null, "withdrawal cancels active rally");
        That(Get<AttackableUnit>(laner, "_aiAttackTarget") == newTarget,
            "releasing an objective preserves the newly selected target");
        ObjectiveSchedule.Reset();
        That(leader.PreparingPit(109) == null && leader.PreparingPit(110) == camp.Position,
            "preparation starts forty seconds before opening");
        dragon.SetVisibleByTeam(EnemyTeam, false);
        ObjectiveSchedule.WitnessDeath(dragon, 300);
        That(ObjectiveSchedule.Due(AllyTeam, 6, 640, PacingConfig.Default)
            && !ObjectiveSchedule.Due(EnemyTeam, 6, 640, PacingConfig.Default), "only a witnessed kill schedules a respawn");
        ObjectiveSchedule.Reset();
        That(!ObjectiveSchedule.Due(AllyTeam, 6, 640, PacingConfig.Default), "reset forgets respawns");
    }

    private static void Rotations()
    {
        NewWorld();
        var owner = ChampionAt(AllyTeam, Start);
        var bot = new GenericBot { Owner = owner };
        var ally = ChampionAt(AllyTeam, Start + new Vector2(400, 0));
        var turret = UnitAt<BaseTurret>(AllyTeam, Start + new Vector2(200, 0));
        UnitAt<LaneMinion>(EnemyTeam, Start + new Vector2(600, 0));
        UnitAt<LaneMinion>(EnemyTeam, Start + new Vector2(700, 0));
        UnitAt<LaneMinion>(EnemyTeam, Start + new Vector2(800, 0));

        That(!TickMacro(bot, 6f) && Orders(owner).Count == 0, "An already-defended turret does not need a rotation");
        Set(ally, "Position", Start + new Vector2(1500, 0));
        That(TickMacro(bot, 7f) && Get<AttackableUnit>(bot, "_rotation") == turret, "Laner's rotation defends the exposed turret");
        Order(owner, OrderType.MoveTo, Start + new Vector2(435, 0));

        Orders(owner).Clear();
        var enemy = ChampionAt(EnemyTeam, ally.Position);
        enemy.TargetUnit = ally;
        That(TickMacro(bot, 8f) && Get<AttackableUnit>(bot, "_rotation") == ally, "An eligible ally fight takes priority over turret defense");
        Order(owner, OrderType.MoveTo, ally.Position);

        Orders(owner).Clear();
        SetEnum(bot, "Stance", "Flee");
        That(!TickMacro(bot, 9f) && Orders(owner).Count == 0, "Retreat takes priority over reinforcement");
        SetEnum(bot, "Stance", "Passive");
        Set(bot, "Destination", Start);
        That(!TickMacro(bot, 10f) && Orders(owner).Count == 0, "An active ward trip takes priority over reinforcement");
        Set(bot, "Destination", null);
        Set(bot, "_voluntaryRecall", true);
        That(!TickMacro(bot, 11f) && Orders(owner).Count == 0, "Recall takes priority over reinforcement");
    }

    private static void SmiteBonus()
    {
        NewWorld();
        var buffs = BotBuffConfig.Parse(Newtonsoft.Json.Linq.JObject.Parse("""
            { "enabled": true, "damageDealtPercent": 10, "damageTakenPercent": -10,
              "jungleDamageDealtPercent": 25, "jungleDamageTakenPercent": -25 }
            """));
        var monster = UnitAt<NeutralMinion>(TeamId.TEAM_NEUTRAL, Start);
        var laner = ChampionAt(EnemyTeam, Start);
        var human = ChampionAt(AllyTeam, Start);
        var pet = UnitAt<Minion>(AllyTeam, Start);
        Set(pet, "Owner", human);
        bool Is(float expected, AttackableUnit attacker, AttackableUnit target,
            DamageType type = DamageType.DAMAGE_TYPE_PHYSICAL) =>
            MathF.Abs(buffs.DamageMultiplier(attacker, target, type) - expected) < 0.0001f;

        That(Is(1f, human, monster) && Is(1f, monster, human) && Is(1f, pet, monster), "No jungle bonus without Smite");

        for (int slot = 0; slot < 2; slot++)
        {
            GiveSmite(human, slot);
            That(Is(1.25f, human, monster) && Is(0.75f, monster, human) && Is(1.25f, pet, monster),
                $"A human with Smite in slot {slot} gets the jungle bonus");
            That(Is(1f, human, monster, DamageType.DAMAGE_TYPE_TRUE), "Smite's true damage is not increased");
            That(Is(1f, human, laner) && Is(1f, laner, human), "The jungle bonus does not affect champion fights");
            human.Spells[(int)SpellSlotType.SummonerSpellSlots + slot] = null!;
        }

        var bot = ChampionAt(EnemyTeam, Start, BotRole.Jungle);
        bot.IsBot = true;
        GiveSmite(bot, 1);
        That(Is(1.1f * 1.25f, bot, monster) && Is(0.9f * 0.75f, monster, bot), "Bot junglers keep both bonuses");
    }

    private static void GiveSmite(Champion champion, int slot)
    {
        var smite = Blank<Spell>();
        Set(smite, "Name", "SummonerSmite");
        champion.Spells[(int)SpellSlotType.SummonerSpellSlots + slot] = smite;
    }

    private static bool TickMacro(GenericBot bot, float now)
    {
        Game.Time.GameTime = now * 1000f;
        return Call<bool>(bot, "MacroTick", now, new List<Champion>());
    }

    private static void NewWorld()
    {
        BotTeamCoordinator.Reset();
        SetGameProperty("ObjectManager", new ObjectManager());
        var map = Blank<MapHandler>();
        Set(map, "Id", 1);
        map.SpawnPoints = [];
        var grid = Blank<NavigationGrid>();
        Set(grid, "MiddleOfMap", new Vector2(7500, 7500));
        Set(grid, "CellCountX", 1u);
        Set(grid, "CellCountY", 1u);
        Set(grid, "CellSize", 15000f);
        Set(grid, "Cells", new[] { Blank<NavigationGridCell>() });
        Set(map, "NavigationGrid", grid);
        SetGameProperty("Map", map);
    }

    private static void SetGameProperty(string name, object? value) =>
        typeof(Game).GetProperty(name, BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, value);

    private static void SetEnum(GenericBot bot, string member, string value) =>
        Set(bot, member, Enum.Parse(Get<object>(bot, member).GetType(), value));

    private static Champion ChampionAt(TeamId team, Vector2 position, BotRole role = BotRole.Mid)
    {
        var champion = UnitAt<Champion>(team, position);
        champion.BotRole = role;
        var experience = Blank<Experience>();
        experience.Level = 8;
        Set(champion, "Experience", experience);
        Set(champion, "<Spells>k__BackingField", new SpellInventory(champion));
        Set(champion, "AIScript", new RecordingOrders());
        Game.ObjectManager.AddChampion(champion);
        return champion;
    }

    private static T UnitAt<T>(TeamId team, Vector2 position) where T : AttackableUnit
    {
        var unit = Blank<T>();
        var stats = new Stats(new CharData { BaseHp = 1000, AttackRange = 125 });
        Set(unit, "Stats", stats);
        Set(unit, "Team", team);
        Set(unit, "Position", position);
        Set(unit, "Model", typeof(T).Name);
        Set(unit, "CollisionRadius", 40f);
        Set(unit, "Status", StatusFlags.Targetable | StatusFlags.CanAttack);
        Set(unit, "Waypoints", new List<Vector2> { position });
        Set(unit, "_visibleByTeam", new Dictionary<TeamId, bool> { [AllyTeam] = true, [EnemyTeam] = true });
        AddObject(unit);
        return unit;
    }

    private static NeutralMinionCamp Camp(int index, string icon, TeamId side = AllyTeam)
    {
        var camp = Blank<NeutralMinionCamp>();
        Set(camp, "CampIndex", index);
        Set(camp, "CampIcon", icon);
        Set(camp, "Position", Start);
        Set(camp, "Minions", new List<Minion>());
        camp.BuffSide = side;
        AddObject(camp);
        return camp;
    }

    private static void AddObject(GameObject obj)
    {
        var objects = Get<SortedDictionary<uint, GameObject>>(Game.ObjectManager, "_objects");
        uint id = (uint)objects.Count + 1;
        Set(obj, "<NetId>k__BackingField", id);
        objects.Add(id, obj);
    }

    private static List<(OrderType Type, AttackableUnit? Target, Vector2 Position)> Orders(Champion owner) =>
        ((RecordingOrders)owner.AIScript).Issued;

    private static void Order(Champion owner, OrderType type, Vector2 position, AttackableUnit? target = null, string? scenario = null)
    {
        var orders = Orders(owner);
        That(orders.SequenceEqual(new[] { (type, target, position) }),
            $"{(scenario is null ? "" : scenario + ". ")}Expected one {type} order to {position}. Recorded {string.Join(", ", orders)}");
    }

    private sealed class RecordingOrders : AiScript
    {
        public List<(OrderType Type, AttackableUnit? Target, Vector2 Position)> Issued { get; } = [];

        public override bool OnOrder(OrderType orderType, AttackableUnit target, Vector2 position)
        {
            Issued.Add((orderType, target, position));
            return true;
        }
    }
}
