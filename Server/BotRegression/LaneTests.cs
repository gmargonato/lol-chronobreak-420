using System.Numerics;
using System.Reflection;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.Content.Navigation;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Handlers;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using GameServerLib.GameObjects;
using static Check;

internal static partial class LaneTests
{
    private static readonly Vector2 LaneCenter = new(1000, 1000);
    private static Type PersonalityType => typeof(Personality);

    public static void Run()
    {
        TradePreferences();

        var oldClock = Game.Time.GameTime;
        var oldConfig = Game.Config;
        var oldMap = Game.Map;
        var oldObjects = Game.ObjectManager;
        var turrets = Get<List<LaneTurret>>(typeof(LaneTurret), "Manager");
        var oldTurrets = turrets.ToArray();
        try
        {
            Game.Time.GameTime = 120_000;
            var config = Blank<Config>();
            Set(config, "BotBuffs", BotBuffConfig.Disabled);
            Set(typeof(Game), "Config", config);
            Set(typeof(Game), "Map", OpenMap());
            Set(typeof(Game), "ObjectManager", new ObjectManager());
            turrets.Clear();
            turrets.Add(OuterTurret(TeamId.TEAM_ORDER));
            turrets.Add(OuterTurret(TeamId.TEAM_CHAOS));

            TradeLossMemory();
            AdcWithAndWithoutSupport();
            LastHitOrders();
            LastHitPrediction();
            LastHitReservation();
            MovementOrders();
            TurretSiegeAndOrbwalk();
            CombatAndKills();
            LaneDancingAndMissteps();
        }
        finally
        {
            turrets.Clear();
            turrets.AddRange(oldTurrets);
            Set(typeof(Game), "Map", oldMap);
            Set(typeof(Game), "Config", oldConfig);
            Set(typeof(Game), "ObjectManager", oldObjects);
            Game.Time.GameTime = oldClock;
        }
    }

    private static void TradePreferences()
    {
        object balanced = Personality(0.5f, 0.65f, 0.5f, 0.5f);
        object proactive = Personality(0.95f, 0.65f, 0.5f, 0.95f);

        string[] Actions(object personality, float advantage, float losses, bool canCast = true)
        {
            var rng = new Random(734);
            return Enumerable.Range(0, 1000)
                .Select(_ => Choose(personality, advantage, losses, canCast, rng))
                .ToArray();
        }

        int even = Actions(balanced, 0, 0).Count(action => action != "Wait");
        int ahead = Actions(balanced, 0.7f, 0).Count(action => action != "Wait");
        int afterLoss = Actions(balanced, 0, 0.9f).Count(action => action != "Wait");
        int initiative = Actions(proactive, 0, 0).Count(action => action != "Wait");
        That(afterLoss < even && even < ahead && even < initiative, "Trade preferences respond to advantage, losses and initiative.");
        That(!Actions(balanced, 0, 0, canCast: false).Contains("Poke"), "Bypass poke when spells are unavailable.");

        var mirrorRng = new Random(972);
        var seen = new HashSet<string>();
        int matches = 0;
        for (int i = 0; i < 1000; i++)
        {
            object first = Call<object>(PersonalityType, "Create", mirrorRng);
            object second = Call<object>(PersonalityType, "Create", mirrorRng);
            string firstAction = Choose(first, 0.25f, 0, true, mirrorRng);
            string secondAction = Choose(second, 0.25f, 0, true, mirrorRng);
            seen.Add(firstAction);
            if (firstAction == secondAction) matches++;
        }
        That(seen.SetEquals(["Wait", "Feint", "Poke", "Short", "Extended"]) && matches < 500,
            "Mirror laners cover all five actions and choose different actions in most paired opportunities.");

        object shortTrade = Enum.Parse(typeof(TradeAction), "Short");
        float midDuration = Call<float>(balanced, "Duration", shortTrade, false, new Random(17));
        float topDuration = Call<float>(balanced, "Duration", shortTrade, true, new Random(17));
        That(MathF.Abs(topDuration - midDuration - 0.35f) < 0.001f, "Top commits to short trades a little longer than mid.");
    }

    private static void TradeLossMemory()
    {
        var bot = MakeBot(BotRole.Mid);
        var enemy = MakeUnit<Champion>(TeamId.TEAM_CHAOS, LaneCenter + new Vector2(300, 0), 100);
        bot.Owner.Stats.CurrentHealth = 75;
        Set(bot, "_tradeHpAtStart", (1f, 1f));
        Set(bot, "_tradeStartedAt", 119f);

        enemy.SetVisibleByTeam(TeamId.TEAM_ORDER, false);
        enemy.Stats.CurrentHealth = 30;
        Invoke(bot, "EndTrade", enemy, 120f);
        That(Get<float>(bot, "_tradeStartedAt") == 0 && Get<float>(bot, "_nextTradeAllowed") >= 126.5f,
            "A lost trade clears the commitment and schedules a longer pause.");
        That(MathF.Abs(Call<float>(bot, "RecentLosses", 120f) - 0.45f) < 0.001f,
            "A vanished opponent's live health cannot turn a recorded loss into a win.");
        That(MathF.Abs(Call<float>(bot, "RecentLosses", 132f) - 0.25f) < 0.001f
            && Call<float>(bot, "RecentLosses", 160f) == 0f, "Trade losses decay to zero.");

        enemy.SetVisibleByTeam(TeamId.TEAM_ORDER);
        bot.Owner.Stats.CurrentHealth = 100;
        Invoke(bot, "EndTrade", enemy, 132f);
        That(Call<float>(bot, "RecentLosses", 132f) == 0f, "A visible winning trade restores confidence.");
    }

    private static void AdcWithAndWithoutSupport()
    {
        var bot = MakeBot(BotRole.Adc);
        Set(bot, "_personality", Personality(0.9f, 0.96f, 0.2f, 0.9f));
        Set(bot, "Aggression", 0.1f);
        var lane = Get<object>(bot, "_lane");
        var allies = Get<List<Champion>>(lane, "Allies");
        var support = MakeUnit<Champion>(TeamId.TEAM_ORDER, LaneCenter + new Vector2(400, 0), 100);
        support.BotRole = BotRole.Support;
        var enemy = MakeUnit<Champion>(TeamId.TEAM_CHAOS, LaneCenter + new Vector2(300, 0), 100);

        int CountExtended()
        {
            int extended = 0;
            for (int i = 0; i < 256; i++)
            {
                if (Call<bool>(bot, "BeginIndividualTrade", enemy, 120f)
                    && Get<object>(bot, "_tradeAction").ToString() == "Extended")
                {
                    extended++;
                }
            }
            return extended;
        }

        That(CountExtended() == 0, "An isolated ADC caps a trade at a short commitment.");
        allies.Add(support);
        That(CountExtended() > 0, "The same ADC takes extended openings with a nearby support.");
        Set(support, "Position", LaneCenter + new Vector2(1100, 0));
        That(CountExtended() == 0, "A distant support leaves the ADC isolated.");

        object personality = Get<object>(bot, "_personality");
        bot.Owner.Stats.IsDead = true;
        bot.Update();
        bot.Owner.Stats.IsDead = false;
        That(ReferenceEquals(personality, Get<object>(bot, "_personality")), "An ADC keeps its personality through a death tick.");
    }

    private static void LastHitOrders()
    {
        var bot = MakeBot(BotRole.Adc);
        var recorder = (OrderRecorder)bot.Owner.AIScript;
        var minions = Get<List<LaneMinion>>(Get<object>(bot, "_lane"), "EnemyMinions");
        var melee = Minion(MinionSpawnType.MINION_TYPE_MELEE, 200, 10);
        var cannon = Minion(MinionSpawnType.MINION_TYPE_CANNON, 400, 45);
        minions.AddRange([melee, cannon]);
        Invoke(bot, "LaneFastTick", 120f);
        That(recorder.Orders.SequenceEqual(new[] { (OrderType.AttackTo, (AttackableUnit?)cannon, cannon.Position) }),
            "A cannon that one auto can kill takes priority over a nearer melee minion.");

        recorder.Orders.Clear();
        foreach (var m in minions) m.SetVisibleByTeam(bot.Owner.Team, false);
        Invoke(bot, "LaneFastTick", 120.5f);
        That(recorder.Orders.Count == 0, "A cached lane view cannot target minions newly hidden in fog.");
        foreach (var m in minions) m.SetVisibleByTeam(bot.Owner.Team);
        bot.Owner.BotRole = BotRole.Support;
        Invoke(bot, "LaneFastTick", 120f);
        That(recorder.Orders.Count == 0, "Support issues no last-hit order for the same wave.");

        bot.Owner.BotRole = BotRole.Adc;
        Set(bot, "Danger", 0.8f);
        Invoke(bot, "LaneFastTick", 120f);
        That(recorder.Orders.Count == 0, "A dangerous lane suppresses last-hit orders.");
    }

    private static void MovementOrders()
    {
        var bot = MakeBot(BotRole.Mid);
        var recorder = (OrderRecorder)bot.Owner.AIScript;
        var lane = Get<object>(bot, "_lane");
        Set(bot, "_shiftAt", 124f);
        Set(bot, "_laneOffset", 100f);
        Vector2 expected = LaneCenter + new Vector2(0, 100);
        That(Call<Vector2>(bot, "IndividualPosition", lane, LaneCenter, 120f) == expected
            && Call<Vector2>(bot, "IndividualPosition", lane, LaneCenter, 121f) == expected,
            "A laner preserves a safe lateral goal for the current interval.");
        Get<List<Champion>>(lane, "Enemies").Add(MakeUnit<Champion>(TeamId.TEAM_CHAOS, expected, 100));
        That(Call<Vector2>(bot, "IndividualPosition", lane, LaneCenter, 122f) == LaneCenter,
            "A lateral goal that closes into enemy reach yields to the lane center.");

        var auto = Blank<Spell>();
        auto.State = SpellState.CASTING;
        Set(bot.Owner, "AutoAttackSpell", auto);
        That(Call<bool>(bot, "WithdrawFromTrade", 120f) && recorder.Orders.Count == 0,
            "Trade withdrawal respects the current basic attack wind-up.");

        Set(bot.Owner, "AutoAttackSpell", null);
        That(Call<bool>(bot, "WithdrawFromTrade", 120f), "Trade withdrawal is handled after the wind-up.");
        var order = recorder.Orders.Single();
        That(order.Kind == OrderType.MoveTo && order.Target is null
            && Vector2.Distance(order.Position, new Vector2(770, 1000)) < 0.01f,
            "Trade withdrawal issues a move 230 units toward the allied side of the lane.");
        That(Call<bool>(bot, "WithdrawFromTrade", 120f) && recorder.Orders.Count == 1,
            "An immediate duplicate fine move is throttled.");
    }

    private static void TurretSiegeAndOrbwalk()
    {
        // 1. Orbwalk never stops dead just outside attack range when reaching a standoff movePos for a live target.
        var bot = MakeBot(BotRole.Adc);
        var recorder = (OrderRecorder)bot.Owner.AIScript;
        var nav = Get<object>(bot, "_navigation");
        var turret = MakeUnit<LaneTurret>(TeamId.TEAM_CHAOS, LaneCenter + new Vector2(560, 0), 2550);
        Set(turret, "Stats", new Stats(new CharData { Armor = 0, AttackRange = 750, BaseDamage = 150, BaseHp = 2550 }));
        turret.Stats.CurrentHealth = 2550;
        // Bot attack range is 550; turret is 560 away (10 outside range), movePos is at distance 10 (< 30 stop zone).
        That(Call<bool>(nav, "Orbwalk", turret, (Vector2?)(LaneCenter + new Vector2(10, 0)))
            && recorder.Orders.Count == 1 && recorder.Orders[0].Kind == OrderType.AttackTo && recorder.Orders[0].Target == turret,
            "Orbwalk issues AttackTo instead of Stop when a standoff point leaves a live target just outside attack range.");

        // 2. Both melee and ranged laners issue AttackTo (never Stop) when sieging a tanked enemy turret.
        foreach (bool melee in new[] { false, true })
        {
            var sieger = MakeBot(melee ? BotRole.Top : BotRole.Adc);
            if (melee)
            {
                Set(sieger.Owner, "Stats", new Stats(new CharData { Armor = 0, AttackRange = 125, BaseDamage = 70, BaseMoveSpeed = 340, BaseHp = 700 }));
                sieger.Owner.Stats.CurrentHealth = 700;
                Set(sieger.Owner, "CollisionRadius", 65f);
            }
            var rec = (OrderRecorder)sieger.Owner.AIScript;
            var lane = Get<object>(sieger, "_lane");
            var enemyTurret = MakeUnit<LaneTurret>(TeamId.TEAM_CHAOS, LaneCenter + new Vector2(300, 0), 2550);
            Set(enemyTurret, "Stats", new Stats(new CharData { Armor = 0, AttackRange = 750, BaseDamage = 150, BaseHp = 2550 }));
            enemyTurret.Stats.CurrentHealth = 2550;
            Set(lane, "EnemyTurret", enemyTurret);
            Set(lane, "EnemyTurretProgress", 1300f);
            Set(lane, "AllyFront", 1250f);

            var m1 = MakeUnit<LaneMinion>(TeamId.TEAM_ORDER, enemyTurret.Position + new Vector2(-120, 0), 400);
            var m2 = MakeUnit<LaneMinion>(TeamId.TEAM_ORDER, enemyTurret.Position + new Vector2(-180, 0), 400);
            var view = Get<object>(sieger, "_view");
            Get<List<LaneMinion>>(view, "Allies").AddRange([m1, m2]);
            Get<List<LaneMinion>>(lane, "AllyMinions").AddRange([m1, m2]);

            // Turret TargetUnit is null (1-tick gap between minions): DecideWaveIntent still selects Siege and TrySiegeTurret attacks.
            var intent = Call<object>(sieger, "DecideWaveIntent", 120f);
            That(intent.ToString() == "Siege",
                $"{(melee ? "Melee" : "Ranged")} laner keeps Siege intent while two allied minions are inside turret range even if turret TargetUnit is null.");
            That(Call<bool>(sieger, "TrySiegeTurret")
                && rec.Orders.Count == 1 && rec.Orders[0].Kind == OrderType.AttackTo && rec.Orders[0].Target == enemyTurret,
                $"{(melee ? "Melee" : "Ranged")} laner issues AttackTo on a tanked enemy turret instead of stopping.");
        }

        // 3. When all lane turrets are down, TrySiegeTurret targets a standing enemy Inhibitor.
        var pusher = MakeBot(BotRole.Mid);
        var pushRec = (OrderRecorder)pusher.Owner.AIScript;
        var pushLane = Get<object>(pusher, "_lane");
        Set(pushLane, "EnemyTurret", null);
        Set(pushLane, "AllyFront", 1100f);
        var inhib = MakeUnit<Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings.Inhibitor>(
            TeamId.TEAM_CHAOS, LaneCenter + new Vector2(350, 0), 4000);
        var objects = Get<SortedDictionary<uint, Chronobreak.GameServer.GameObjects.GameObject>>(Game.ObjectManager, "_objects");
        objects.Add(9001, inhib);
        try
        {
            That(Call<object>(pusher, "DecideWaveIntent", 600f).ToString() == "Siege"
                && Call<bool>(pusher, "TrySiegeTurret")
                && pushRec.Orders.Count == 1 && pushRec.Orders[0].Kind == OrderType.AttackTo && pushRec.Orders[0].Target == inhib,
                "Laner sieges an enemy Inhibitor once lane turrets are destroyed.");
        }
        finally
        {
            objects.Remove(9001);
        }
    }

    private static void CombatAndKills()
    {
        // 1. KillCheck scales enemy response to time-to-kill rather than assuming a dying/fleeing target deals 4s of damage.
        var killer = MakeBot(BotRole.Mid);
        Set(killer.Owner, "Stats", new Stats(new CharData { Armor = 0, AttackRange = 550, BaseDamage = 90, BaseMoveSpeed = 340, BaseHp = 800 }));
        killer.Owner.Stats.CurrentHealth = 420; // 52.5% HP
        var killerExp = Blank<Experience>();
        killerExp.Level = 5;
        Set(killer.Owner, "Experience", killerExp);
        var victim = MakeUnit<Champion>(TeamId.TEAM_CHAOS, LaneCenter + new Vector2(350, 0), 150);
        Set(victim, "Stats", new Stats(new CharData { Armor = 0, AttackRange = 550, BaseDamage = 90, BaseMoveSpeed = 340, BaseHp = 800 }));
        victim.Stats.CurrentHealth = 150; // 18.75% HP, fleeing (TargetUnit == null)
        var victimExp = Blank<Experience>();
        victimExp.Level = 5;
        Set(victim, "Experience", victimExp);
        Set(victim, "Spells", new SpellInventory(victim));
        var killMethod = typeof(GenericBot.Trading).GetMethod("KillCheck", BindingFlags.Instance | BindingFlags.NonPublic)!;
        object?[] args = [victim, 120f, null];
        bool canKill = (bool)killMethod.Invoke(Get<object>(killer, "_trading"), args)!;
        That(canKill, "A 52% HP champion commits to AllIn on a 19% HP fleeing opponent instead of overestimating 4s enemy response.");

        // 2. Retaliation: when an enemy is actively attacking us, TryTradeWindow fights back even during trade cooldown.
        var defender = MakeBot(BotRole.Mid);
        var defRec = (OrderRecorder)defender.Owner.AIScript;
        var attacker = MakeUnit<Champion>(TeamId.TEAM_CHAOS, LaneCenter + new Vector2(300, 0), 100);
        attacker.TargetUnit = defender.Owner;
        Set(defender, "_nextTradeAllowed", 130f);
        Set(defender, "_personality", Personality(0.2f, 0.2f, 0.9f, 0.2f)); // very passive personality
        That(Call<bool>(defender, "TryTradeWindow", attacker, 120f)
            && defRec.Orders.Any(o => o.Kind == OrderType.AttackTo && o.Target == attacker),
            "A laner being directly attacked retaliates immediately instead of idling on trade cooldown.");

        // 3. Active self-toggle spells are never toggled off mid-fight.
        var toggler = MakeBot(BotRole.Adc);
        var combat = Get<GenericBot.Combat>(toggler, "_combat");
        var toggleSpell = Blank<Spell>();
        Set(toggleSpell, "Level", 1);
        toggleSpell.State = SpellState.READY;
        toggleSpell.Toggle = true;
        Set(toggleSpell, "Data", new SpellData
        {
            IsToggleSpell = true,
            TargetingType = TargetingType.Self,
            Flags = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes,
            CastRange = Enumerable.Repeat(600f, 7).ToArray(),
            CastRadius = Enumerable.Repeat(100f, 7).ToArray(),
            ChannelDuration = Enumerable.Repeat(0f, 7).ToArray()
        });
        toggler.Owner.Spells[0] = toggleSpell;
        Set(toggler.Owner, "Status", StatusFlags.CanAttack | StatusFlags.CanCast | StatusFlags.Targetable);
        var enemyTarget = MakeUnit<Champion>(TeamId.TEAM_CHAOS, LaneCenter + new Vector2(300, 0), 100);
        That(!combat.TryOffensiveSpell(0, enemyTarget),
            "An already-active self-toggle ability is not toggled off mid-fight.");

        // 4. Support NeedsPeel does not override an AllIn on a low-HP enemy when the ADC is healthy.
        var sup = MakeBot(BotRole.Support);
        var adc = MakeUnit<Champion>(TeamId.TEAM_ORDER, LaneCenter, 90);
        var lowEnemy = MakeUnit<Champion>(TeamId.TEAM_CHAOS, LaneCenter + new Vector2(300, 0), 20);
        var healthyEnemy = MakeUnit<Champion>(TeamId.TEAM_CHAOS, LaneCenter + new Vector2(300, 0), 90);
        var champs = Get<SortedDictionary<uint, Champion>>(Game.ObjectManager, "_champions");
        champs.Add(9101, lowEnemy);
        try
        {
            That(!Call<bool>(sup, "NeedsPeel", adc),
                "A low-HP enemy not attacking a healthy ADC does not trigger peel panic.");
            champs.Add(9102, healthyEnemy);
            That(Call<bool>(sup, "NeedsPeel", adc),
                "A healthy enemy closing in near the ADC still triggers peel.");
        }
        finally
        {
            champs.Remove(9101);
            champs.Remove(9102);
        }
    }

    private static void LaneDancingAndMissteps()
    {
        // 1. Laner dance produces continuous non-trivial strides that stay out of enemy turret range.
        var bot = MakeBot(BotRole.Mid);
        var lane = Get<object>(bot, "_lane");
        var dance = Get<GenericBot.LaneDance>(bot, "_dance");
        var enemy = MakeUnit<Champion>(TeamId.TEAM_CHAOS, LaneCenter + new Vector2(520, 0), 100);
        Get<List<Champion>>(lane, "Enemies").Add(enemy);

        Vector2 first = dance.NextLaneSpot((dynamic)lane, LaneCenter, 120f);
        That(Vector2.Distance(bot.Owner.Position, first) >= 115f,
            "LaneDance picks a real stride away from the bot's current position.");
        That(dance.NextLaneSpot((dynamic)lane, LaneCenter, 120.2f) == first,
            "LaneDance holds the active stride until arrival or expiry.");
        Vector2 second = dance.NextLaneSpot((dynamic)lane, LaneCenter, 122f);
        That(second != first && Vector2.Distance(bot.Owner.Position, second) >= 115f,
            "LaneDance refreshes into a new stride after expiry.");

        // 2. Last-hit orbit keeps the bot moving while staying inside attack range of the upcoming minion.
        var minion = Minion(MinionSpawnType.MINION_TYPE_MELEE, 480, 120);
        Vector2 orbit = dance.NextLaneSpot((dynamic)lane, LaneCenter, 124f, allowMisstep: false, upcomingMinion: minion);
        That(Vector2.Distance(orbit, minion.Position) <= bot.Owner.GetTotalAttackRange() + 5f,
            "Last-hit orbit stays within attack range of the upcoming minion.");

        // 3. Over many strides with an enemy present, deliberate missteps occasionally occur (but never constantly).
        int before = dance.Missteps;
        float t = 130f;
        for (int i = 0; i < 80; i++)
        {
            dance.NextLaneSpot((dynamic)lane, LaneCenter, t, allowMisstep: true);
            t += 1.5f;
        }
        int delta = dance.Missteps - before;
        That(delta > 0 && delta < 25, $"Deliberate spacing missteps occur occasionally ({delta} in 80 strides).");

        // 4. Expert dodge skill leaves an intentional playmaking gap (< 100% dodge).
        That(BotSkill.Expert.Dodge < 1f && BotSkill.Expert.Dodge > BotSkill.For(1).Dodge,
            "Expert bots keep a non-zero intentional skillshot miss gap while staying above intermediate.");
    }

    private static object Personality(float aggression, float confidence, float patience, float initiative) =>
        Activator.CreateInstance(PersonalityType, aggression, confidence, patience, 0.5f, 0.5f, initiative, 1)!;

    private static string Choose(object personality, float advantage, float losses, bool canCast, Random rng) =>
        Call<object>(personality, "Choose", advantage, losses, false, false, canCast, rng).ToString()!;

    private static GenericBot MakeBot(BotRole role)
    {
        var owner = MakeUnit<Champion>(TeamId.TEAM_ORDER, LaneCenter, 100);
        owner.BotLane = Lane.LANE_C;
        owner.BotRole = role;
        owner.BotTuning = BotTuning.For(role);
        Set(owner, "AIScript", new OrderRecorder());
        Set(owner, "Spells", new SpellInventory(owner));
        Set(owner, "ChampionStatistics", new ChampionStatistics());
        Set(owner, "Waypoints", new List<Vector2> { owner.Position });
        var bot = new GenericBot { Owner = owner };
        Set(bot, "_lastHitRandom", new NoMistake());
        var lane = Activator.CreateInstance(typeof(GenericBot).GetNestedType("LaneView", BindingFlags.NonPublic)!)!;
        Set(lane, "Path", new List<Vector2> { new(0, 1000), new(3000, 1000) });
        Set(lane, "PathLength", new[] { 0f, 3000f });
        Set(bot, "_lane", lane);
        return bot;
    }

    private static T MakeUnit<T>(TeamId team, Vector2 position, float health) where T : AttackableUnit
    {
        T unit = Blank<T>();
        Set(unit, "Team", team);
        Set(unit, "Position", position);
        Set(unit, "Model", typeof(T).Name);
        Set(unit, "Stats", new Stats(new CharData { Armor = 0, AttackRange = 550, BaseDamage = 60, BaseMoveSpeed = 325 }));
        Set(unit, "Status", StatusFlags.CanAttack | StatusFlags.Targetable);
        Set(unit, "_visibleByTeam", new Dictionary<TeamId, bool> { [TeamId.TEAM_ORDER] = true, [TeamId.TEAM_CHAOS] = true });
        unit.Stats.CurrentHealth = health;
        return unit;
    }

    private static LaneMinion Minion(MinionSpawnType kind, float distance, float health)
    {
        var minion = MakeUnit<LaneMinion>(TeamId.TEAM_CHAOS, LaneCenter + new Vector2(distance, 0), health);
        Set(minion, "MinionSpawnType", (int)kind);
        return minion;
    }

    private static LaneTurret OuterTurret(TeamId team)
    {
        var turret = MakeUnit<LaneTurret>(team, Vector2.Zero, 100);
        Set(turret, "Lane", Lane.LANE_C);
        Set(turret, "TurretIndex", 3);
        return turret;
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

    /// <summary>Never rolls a deliberate last-hit mistake, so order fixtures stay deterministic.</summary>
    private sealed class NoMistake : Random
    {
        public override double NextDouble() => 0.999;
    }

    private sealed class OrderRecorder : AiScript
    {
        public List<(OrderType Kind, AttackableUnit? Target, Vector2 Position)> Orders { get; } = [];

        public override bool OnOrder(OrderType orderType, AttackableUnit target, Vector2 position)
        {
            Orders.Add((orderType, target, position));
            return true;
        }
    }
}
