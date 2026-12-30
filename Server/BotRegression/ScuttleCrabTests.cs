using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using GameServerLib.GameObjects;
using static Check;

/// <summary>
/// The Scuttle Crab in a real Map 11 game: it walks its river, runs from attackers, leaves a ring and vision to the
/// team that kills it, and bots know when it is back instead of waiting on its empty spot.
/// </summary>
internal static class ScuttleCrabTests
{
    private const string AllyRing = "sru_crab_visionring_green.troy";
    private const string EnemyRing = "sru_crab_visionring_red.troy";
    private static readonly Vector2 DragonShrine = new(10500, 5000);

    public static void Run()
    {
        try
        {
            RunCore();
        }
        finally
        {
            JungleCamps.ResetGeometry();
        }
    }

    private static float Now => Game.Time.GameTime / 1000f;

    private static float SecondsUntilUp(GenericBot bot, NeutralMinionCamp camp) =>
        Get<GenericBot.Jungle>(bot, "_jungle").SecondsUntilUp(camp, Now);

    private static void RunCore()
    {
        var sim = new WireSim(("Garen", "BLUE"), ("Darius", "PURPLE"), ("Ashe", "PURPLE"));
        var garen = WireSim.Champion("Garen");
        var darius = WireSim.Champion("Darius", TeamId.TEAM_CHAOS);
        var ashe = WireSim.Champion("Ashe", TeamId.TEAM_CHAOS);
        foreach (var champion in WireSim.Champions) WireSim.MakeDummy(champion);

        var bottom = NeutralCampManager.FindCamp(15)!;
        var top = NeutralCampManager.FindCamp(16)!;
        NeutralMinion? Crab(NeutralMinionCamp camp) => JungleCamps.AliveMinions(camp).FirstOrDefault();

        // Camp timer against the real spawn.
        float start = Now;
        float firstSpawn = JungleCamps.SpawnsIn(bottom, start);
        That(firstSpawn is > 140 and < 151, $"The crab's first spawn is announced in seconds, got {firstSpawn}.");
        sim.RunUntil(() => Crab(bottom) != null && Crab(top) != null, 160);
        That(MathF.Abs(Now - start - firstSpawn) < 4, $"It spawns when announced ({firstSpawn}), got {Now - start}.");

        // Wandering.
        foreach (var camp in new[] { bottom, top })
        {
            var walker = Crab(camp)!;
            That(walker.AIScript.GetType().Name == "RiverCrabAI", $"The crab runs its own AI, got {walker.AIScript.GetType().Name}.");
        }
        var visited = new Dictionary<NeutralMinionCamp, List<Vector2>> { [bottom] = [], [top] = [] };
        for (int i = 0; i < 60; i++)
        {
            sim.Run(0.5f);
            foreach (var (camp, points) in visited) points.Add(Crab(camp)!.Position);
        }
        foreach (var (camp, points) in visited)
        {
            float spread = points.Max(p => Vector2.Distance(p, points[0]));
            That(spread > 800, $"Crab {camp.CampIndex} walks its river, got at most {spread:0} from its start.");
            That(points.All(p => Vector2.Distance(p, camp.Position) < 2200), $"Crab {camp.CampIndex} stays in its river.");
        }

        // Running away.
        var crab = Crab(bottom)!;
        WireSim.Place(garen, crab.Position + new Vector2(0, 150));
        sim.Run(0.1f);
        float before = Vector2.Distance(garen.Position, crab.Position);
        crab.TakeDamage(garen, 1, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        sim.Run(3);
        float after = Vector2.Distance(garen.Position, crab.Position);
        That(after > before + 150, $"A hit crab runs away, got {before:0} to {after:0}.");
        sim.Run(4);
        Vector2 calm = crab.Position;
        // The furthest point, not the last one: it may turn around at the end of its path.
        float walked = 0;
        var trail = new List<Vector2>();
        for (int i = 0; i < 12; i++)
        {
            sim.Run(0.5f);
            trail.Add(crab.Position);
            walked = MathF.Max(walked, Vector2.Distance(calm, crab.Position));
        }
        That(walked > 200, $"It walks on once nobody hits it, got {walked:0}: {calm} {string.Join(" ", trail)} state {crab.GetAIState()}.");

        // Dash out of a corner: the far end of the river, with the attacker between it and the middle.
        WireSim.Place(crab, new Vector2(11700, 4150));
        WireSim.Place(garen, new Vector2(11500, 4400));
        sim.Run(0.1f);
        bool dashed = false;
        crab.TakeDamage(garen, 1, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        for (int i = 0; i < 240; i++)
        {
            sim.Step();
            dashed |= crab.MovementParameters != null;
        }
        That(dashed, "A cornered crab dashes back towards the middle of the river.");

        // Death: ring and vision.
        WireSim.Place(garen, new Vector2(1000, 1000));
        WireSim.Place(darius, new Vector2(13800, 13800));
        WireSim.Place(ashe, DragonShrine + new Vector2(150, 0));
        sim.Run(1);
        That(!ashe.IsVisibleByTeam(TeamId.TEAM_ORDER), "Blue sees nothing at the shrine before the crab dies.");
        WireSim.Place(ashe, new Vector2(13000, 13800));
        float killedAt = Now;
        crab.TakeDamage(garen, 100000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        sim.Run(0.2f);
        That(Crab(bottom) == null, "The crab died.");

        List<EffectEmitter> Rings() => Game.ObjectManager.GetObjects().Values.OfType<EffectEmitter>()
            .Where(e => e.Name is AllyRing or EnemyRing).ToList();
        var rings = Rings();
        That(rings.Count == 2, $"One ring per team, got {rings.Count}.");
        var ally = rings.Single(r => r.Name == AllyRing);
        var enemy = rings.Single(r => r.Name == EnemyRing);
        That(rings.All(r => Vector2.Distance(r.Position, DragonShrine) < 1), "The rings lie on the shrine.");
        That(ally.IsAudience(TeamId.TEAM_ORDER, garen) && !ally.IsAudience(TeamId.TEAM_CHAOS, darius), "Only the killers get the blue ring.");
        That(enemy.IsAudience(TeamId.TEAM_CHAOS, darius) && !enemy.IsAudience(TeamId.TEAM_ORDER, garen), "Only the enemies get the red ring.");
        That(ally.IsVisibleByTeam(TeamId.TEAM_ORDER) && enemy.IsVisibleByTeam(TeamId.TEAM_CHAOS), "Each team sees its ring from anywhere.");

        WireSim.Place(ashe, DragonShrine + new Vector2(150, 0));
        sim.Run(1);
        That(ashe.IsVisibleByTeam(TeamId.TEAM_ORDER), "The killers' team has vision of the shrine.");
        WireSim.Place(ashe, new Vector2(13000, 13800));
        WireSim.Place(garen, DragonShrine + new Vector2(-100, 0));
        sim.Run(1);
        That(!garen.IsVisibleByTeam(TeamId.TEAM_CHAOS), "The other team gets no vision from its ring.");
        That(garen.Buffs.Has("Sru_CrabSpeedBoost"), "The killers' team is faster on the shrine.");

        // Bots: a camp killed by someone else is known to be down.
        var bot = new GenericBot { Owner = darius };
        float back = SecondsUntilUp(bot, bottom);
        That(back is > 165 and < 180, $"A bot knows the crab is gone for minutes, got {back:0}s.");
        Set(bot, "_clearRoute", new List<NeutralMinionCamp> { bottom });
        Set(bot, "_jungleStarted", true);
        Invoke(bot, "ClearTick", Now, new List<Champion>());
        That(Get<bool>(bot, "FirstClearDone"), "It skips the dead crab instead of waiting on its spot.");
        // An old clear of its own must not hide a later kill by someone else.
        Get<Dictionary<int, float>>(bot, "_campClearedAt")[bottom.CampIndex] = Now - 1000;
        That(SecondsUntilUp(bot, bottom) > 165, "Its own old clear time does not say the crab is due.");

        // Control ends.
        sim.Run(killedAt + 74 - Now);
        That(Rings().Count == 2, "The rings stay while the shrine lasts.");
        sim.Run(2);
        That(Rings().Count == 0, "The rings go when the shrine ends.");
        WireSim.Place(garen, new Vector2(1000, 1000));
        WireSim.Place(ashe, DragonShrine + new Vector2(150, 0));
        sim.Run(1);
        That(!ashe.IsVisibleByTeam(TeamId.TEAM_ORDER), "So does the vision.");
        WireSim.Place(ashe, new Vector2(13000, 13800));

        sim.RunUntil(() => Crab(bottom) != null, 120);
        That(Now - killedAt is > 172 and < 181, $"A new crab comes after about 3 minutes, got {Now - killedAt:0}s.");
    }
}
