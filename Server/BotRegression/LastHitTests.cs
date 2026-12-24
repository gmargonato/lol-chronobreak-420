using System.Numerics;
using System.Reflection;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using static Check;

internal static partial class LaneTests
{
    private static void LastHitPrediction()
    {
        That(GenericBot.Navigation.FlightTicks(550f, 2000f) == 9 && GenericBot.Navigation.FlightTicks(550f, 0f) == 0
            && GenericBot.Navigation.Ticks(0.3f) == 9, "Missiles fly whole ticks to the centre of the target; melee hits have no flight.");

        static (int, int)? Window(float hp, params (int Tick, float Damage)[] hits) =>
            GenericBot.Farming.KillWindow(hp, 60f, hits.Select(h => new GenericBot.Navigation.Hit(h.Tick, h.Damage)).ToList(), 90)
                is { } w ? (w.First, w.Last) : null;
        That(Window(50) == (0, 90), "A minion already low enough is killable at once.");
        That(Window(100, (10, 30), (20, 30)) == (21, 90), "Our hit kills from the tick after the hit that brings the minion low enough.");
        That(Window(50, (5, 60)) == (0, 4), "The window closes on the tick someone else's hit would kill the minion.");
        That(Window(80, (5, 30), (5, 60)) is null, "Health that jumps from too high to dead leaves no window.");
        That(Window(90, (5, 40), (30, 60)) == (6, 29), "A turret shot after a minion hit bounds the window on both sides.");

        var bot = MakeBot(BotRole.Adc);
        var nav = Get<GenericBot.Navigation>(bot, "_navigation");
        var target = Minion(MinionSpawnType.MINION_TYPE_MELEE, 400, 100);
        Set(target, "CollisionRadius", 65f);
        var shooter = MakeUnit<LaneMinion>(TeamId.TEAM_ORDER, LaneCenter, 100);
        float now = 120f;
        Set(nav, "LastTrackTime", now);

        AddPendingHit(nav, shooter, target, now - 0.3f, now, 0f, 25f, null);
        That(nav.PredictHealth(target, 1f, false) == 100f, "A melee hit that has landed is not counted a second time.");
        ClearPendingHits(nav);

        var missile = Blank<SpellTargetMissile>();
        Set(missile, "Position", LaneCenter);
        AddPendingHit(nav, shooter, target, now - 0.5f, now + 0.2f, 1200f, 25f, missile);
        That(nav.PredictHealth(target, 9 * GenericBot.Navigation.TickSeconds, false) == 100f
            && nav.PredictHealth(target, 10 * GenericBot.Navigation.TickSeconds, false) == 75f,
            "A missile in flight hits when it reaches the target's centre.");
        Set(missile, "_toRemove", true);
        That(nav.PredictHealth(target, 1f, false) == 100f, "A missile that has hit is already part of the health bar.");
        ClearPendingHits(nav);

        // Range, wind-up and flight make up our own hit time; the collision radius does not shorten it.
        var auto = Blank<Spell>();
        Set(auto, "Data", new SpellData { MissileSpeed = 1200f, CastType = CastType.CAST_TargetMissile });
        Set(auto, "Caster", bot.Owner);
        Set(bot.Owner, "CharData", new CharData());
        Set(bot.Owner, "AutoAttackSpell", auto);
        float windup = GenericBot.Navigation.WindupTicks(bot.Owner) * GenericBot.Navigation.TickSeconds;
        That(MathF.Abs(Call<float>(nav, "MyHitTime", target) - windup - 10 * GenericBot.Navigation.TickSeconds) < 0.001f,
            "Our own hit takes the wind-up plus the flight to the target's centre.");
    }

    private static void LastHitReservation()
    {
        (GenericBot Bot, OrderRecorder Orders, List<LaneMinion> Minions) Fresh(string mode = "Lane")
        {
            var bot = MakeBot(BotRole.Adc);
            Set(bot, "_mode", Enum.Parse(typeof(GenericBot).GetNestedType("Mode", BindingFlags.NonPublic)!, mode));
            return (bot, (OrderRecorder)bot.Owner.AIScript, Get<List<LaneMinion>>(Get<object>(bot, "_lane"), "EnemyMinions"));
        }

        foreach (string mode in new[] { "Lane", "Fight", "Ward" })
        {
            var (bot, orders, minions) = Fresh(mode);
            var low = Minion(MinionSpawnType.MINION_TYPE_MELEE, 300, 40);
            minions.Add(low);
            Invoke(bot, "LaneFastTick", 120f);
            That(orders.Orders.Count == 1 && orders.Orders[0].Target == low, $"A safe last hit is taken in {mode} mode.");
        }

        foreach (var unsafeState in new Action<GenericBot>[]
                 {
                     bot => Set(bot, "Danger", 0.8f),
                     bot => Set(bot, "Stance", Enum.Parse(typeof(GenericBot).GetNestedType("LaneStance", BindingFlags.NonPublic)!, "AllIn")),
                     bot => Set(bot, "_mode", Enum.Parse(typeof(GenericBot).GetNestedType("Mode", BindingFlags.NonPublic)!, "Retreat")),
                     // Only an enemy we would have to walk into makes this one costly.
                     bot => Get<List<Champion>>(Get<object>(bot, "_lane"), "Enemies")
                         .Add(MakeUnit<Champion>(TeamId.TEAM_CHAOS, LaneCenter + new Vector2(690, 0), 100)),
                 })
        {
            var (bot, orders, minions) = Fresh();
            minions.Add(Minion(MinionSpawnType.MINION_TYPE_MELEE, 700, 40));
            unsafeState(bot);
            Invoke(bot, "LaneFastTick", 120f);
            That(orders.Orders.Count == 0, "No last hit is taken when it is not safe.");
        }

        var (imminent, _, wave) = Fresh();
        var dying = Minion(MinionSpawnType.MINION_TYPE_MELEE, 300, 40);
        wave.Add(dying);
        var nav = Get<GenericBot.Navigation>(imminent, "_navigation");
        Set(nav, "LastTrackTime", 120f);
        AddPendingHit(nav, MakeUnit<LaneMinion>(TeamId.TEAM_ORDER, LaneCenter, 100), dying, 120f, 120.6f, 1000f, 45f, null);
        That(Call<bool>(imminent, "HasImminentLastHit", 1.1f),
            "A minion killable now but dead by the horizon still counts as a last hit to take.");

        var (keeper, keeperOrders, pair) = Fresh();
        var reserved = Minion(MinionSpawnType.MINION_TYPE_MELEE, 300, 100);
        var other = Minion(MinionSpawnType.MINION_TYPE_MELEE, 320, 400);
        pair.AddRange([reserved, other]);
        var clock = Get<GenericBot.Navigation>(keeper, "_navigation");
        Set(clock, "LastTrackTime", 120f);
        var ally = MakeUnit<LaneMinion>(TeamId.TEAM_ORDER, LaneCenter, 100);
        AddPendingHit(clock, ally, reserved, 120f, 120.5f, 1000f, 50f, null);
        AddPendingHit(clock, ally, reserved, 120f, 121.5f, 1000f, 60f, null);
        Invoke(keeper, "PlanLastHits", 120f);
        That(!Call<bool>(keeper, "AllowsAttack", other) && Call<bool>(keeper, "AllowsAttack", reserved),
            "An attack that would leave us on cooldown when the reserved minion dies is refused.");
        Invoke(clock, "Orbwalk", other, (Vector2?)null);
        That(keeperOrders.Orders.All(o => o.Target != other), "The orbwalker holds the attack for the reserved minion.");
        Set(keeper, "Stance", Enum.Parse(typeof(GenericBot).GetNestedType("LaneStance", BindingFlags.NonPublic)!, "AllIn"));
        That(Call<bool>(keeper, "AllowsAttack", other), "An all-in outranks the reserved minion.");

        // A shot that takes a healthy minion straight to dead: chip it first, so that the next swing finishes it.
        var (preparer, _, sieged) = Fresh();
        var healthy = Minion(MinionSpawnType.MINION_TYPE_MELEE, 300, 100);
        sieged.Add(healthy);
        var prepNav = Get<GenericBot.Navigation>(preparer, "_navigation");
        Set(prepNav, "LastTrackTime", 120f);
        var turret = MakeUnit<LaneTurret>(TeamId.TEAM_ORDER, LaneCenter, 100);
        AddPendingHit(prepNav, turret, healthy, 120f, 122.6f, 1000f, 150f, null);
        That(ReferenceEquals(Call<LaneMinion>(preparer, "PrepTarget"), healthy), "A minion the turret would take outright gets a prep hit.");

        var (support, supportOrders, theirs) = Fresh();
        support.Owner.BotRole = BotRole.Support;
        theirs.Add(Minion(MinionSpawnType.MINION_TYPE_MELEE, 300, 40));
        Invoke(support, "LaneFastTick", 120f);
        That(supportOrders.Orders.Count == 0 && !Call<bool>(support, "HasImminentLastHit", 1.1f),
            "A support reserves nothing and leaves the creep score to its carry.");

        // A botched minion is not corrected at once: the bot got it wrong once, and only once.
        var (clumsy, clumsyOrders, missed) = Fresh();
        Set(clumsy, "_lastHitRandom", new Random(1));
        Set(clumsy, "_skill", BotSkill.For(0));
        var shaky = Minion(MinionSpawnType.MINION_TYPE_MELEE, 300, 70);
        missed.Add(shaky);
        var fumbles = Get<object>(clumsy, "_fumbles");
        var fumble = Activator.CreateInstance(typeof(GenericBot.Farming).GetNestedType("Fumble", BindingFlags.NonPublic)!)!;
        Set(fumble, "Kind", GenericBot.Farming.Mistake.Early);
        ((System.Collections.IDictionary)fumbles)[shaky] = fumble;
        var shakyNav = Get<GenericBot.Navigation>(clumsy, "_navigation");
        Set(shakyNav, "LastTrackTime", 120f);
        AddPendingHit(shakyNav, MakeUnit<LaneMinion>(TeamId.TEAM_ORDER, LaneCenter, 100), shaky, 120f, 120.6f, 1000f, 20f, null);
        Invoke(clumsy, "LaneFastTick", 120f);
        That(clumsyOrders.Orders.Count == 1 && Call<bool>(clumsy, "MadeMistake", shaky),
            "An early mistake swings while the minion still has a sliver to spare, and is recorded.");
        Invoke(clumsy, "PlanLastHits", 120.3f);
        That(Get<object?>(clumsy, "Reserved") is null, "The fumbled minion is not tried again straight away.");

        foreach (var (level, chance) in new[] { (0, 0.12), (1, 0.07), (2, 0.03) })
        {
            var (bot, _, _) = Fresh();
            Set(bot, "_skill", BotSkill.For(level));
            Set(bot, "_lastHitRandom", new Random(4711));
            var rolls = Enumerable.Range(0, 20000).Select(_ => Call<GenericBot.Farming.Mistake>(bot, "RollMistake")).ToList();
            double rate = rolls.Count(r => r != GenericBot.Farming.Mistake.None) / 20000.0;
            That(Math.Abs(rate - chance) < 0.006 && rolls.Contains(GenericBot.Farming.Mistake.Early)
                && rolls.Contains(GenericBot.Farming.Mistake.Late),
                $"Skill level {level} fumbles about {chance:P0} of minions, early or late.");
        }
    }

    private static void AddPendingHit(GenericBot.Navigation nav, ObjAIBase attacker, AttackableUnit target, float start,
        float land, float speed, float damage, SpellMissile? missile)
    {
        var type = typeof(GenericBot.Navigation).GetNestedType("PendingHit", BindingFlags.NonPublic)!;
        var hit = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        foreach (var (name, value) in new (string, object?)[]
                 {
                     ("Attacker", attacker), ("Target", target), ("CastStart", start), ("ReleaseTime", start),
                     ("LandTime", land), ("Speed", speed), ("Damage", damage), ("Missile", missile)
                 })
        {
            Set(hit, name, value);
        }
        ((System.Collections.IList)Get<object>(nav, "_pendingHits")).Add(hit);
    }

    private static void ClearPendingHits(GenericBot.Navigation nav) =>
        ((System.Collections.IList)Get<object>(nav, "_pendingHits")).Clear();
}
