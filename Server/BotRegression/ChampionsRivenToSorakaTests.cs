using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerCore.Content;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static ChampionsPantheonToVayneTests;
using static Check;

/// <summary>Playtest notes of Riven, Rumble, Ryze, Sona and Soraka: missiles that fly, rockets that fall and the effects they show.</summary>
internal static class ChampionsRivenToSorakaTests
{
    public static void Run()
    {
        RivenDrawsHerSword();
        RumbleBurnsForward();
        RumbleRainsRockets();
        RyzeBouncesHisFlux();
        SonaFiresTwoBolts();
        SorakaCallsHerStar();
        SorakaRunsToHelp();
        SorakaOpensTheSky();
    }

    private static int Missiles(WireSim sim, int from, string spell)
    {
        uint hash = HashFunctions.HashString(spell);
        return Sent<MissileReplication>(sim, from).Count(m => m.CastInfo.SpellHash == hash);
    }

    private static float Lost(Champion unit) => unit.Stats.HealthPoints.Total - unit.Stats.CurrentHealth;

    private static void RivenDrawsHerSword()
    {
        var (sim, riven, _) = Duel("Riven", 3000);
        var r = Ready(sim, riven, 3);
        int start = sim.Log.Count;
        That(r.TryCast(riven, riven.Position3D, riven.Position3D), "Riven casts R.");
        sim.Run(1);
        var sword = Effects(sim, start, "Riven_Base_R_Sword");
        That(sword.Count == 1, "The whole sword shows.");
        sim.Run(16);
        That(Killed(sim, sword[0].NetAssignedNetID), "It breaks again when R ends.");
    }

    private static void RumbleBurnsForward()
    {
        var (sim, rumble, enemy) = Duel("Rumble", 300);
        var q = Ready(sim, rumble, 0);
        rumble.FaceDirection(new Vector3(1, 0, 0));
        int start = sim.Log.Count;
        That(q.TryCast(rumble, rumble.Position3D, rumble.Position3D), "Rumble casts Q.");
        sim.Run(1);
        var flame = Effects(sim, start, "rumble_gun_cas").Concat(Effects(sim, start, "rumble_gun_cas_02")).ToList(); // the second in the Danger Zone
        That(flame.Count == 1 && flame[0].BindNetID == rumble.NetId, "The flames are on him.");
        That(Lost(enemy) > 0, "They burn what is in front.");
        sim.Run(3);
        That(Killed(sim, flame[0].NetAssignedNetID), "They end with Q.");
    }

    private static void RumbleRainsRockets()
    {
        var (sim, rumble, enemy) = Duel("Rumble", 900);
        var r = Ready(sim, rumble, 3);
        int start = sim.Log.Count;
        r.TryCast(null, Ground(300), Ground(1300));
        sim.RunUntil(() => Effects(sim, start, "rumble_incoming_mis").Count > 0, 2);
        sim.Run(0.3f);
        That(Lost(enemy) == 0 && Effects(sim, start, "rumble_ult_impact_burn_teamID_green").Count == 0, "The rockets are still in the air.");
        sim.Run(1.2f);
        var burn = Effects(sim, start, "rumble_ult_impact_burn_teamID_green");
        That(Effects(sim, start, "rumble_incoming_mis").Count == 5 && burn.Count == 5, "Five rockets fall and burn.");
        That(Lost(enemy) > 0, "The ground burns after they land.");
        sim.Run(5);
        That(burn.All(f => Killed(sim, f.NetAssignedNetID)), "Every fire goes out.");
        float lost = Lost(enemy);
        sim.Run(1);
        That(Lost(enemy) <= lost, "And stops hurting.");
    }

    private static void RyzeBouncesHisFlux()
    {
        // Alone with one enemy: enemy, Ryze, enemy, Ryze, enemy.
        var (sim, ryze, enemy) = Duel("Ryze", 300);
        var e = Ready(sim, ryze, 2);
        int start = sim.Log.Count;
        That(e.TryCast(enemy, enemy.Position3D, enemy.Position3D), "Ryze casts E.");
        sim.Run(4);
        That(Missiles(sim, start, "SpellFlux") == 1 && Missiles(sim, start, "SpellFluxMissile") == 4,
            $"One orb and four bounces ({Missiles(sim, start, "SpellFlux")}, {Missiles(sim, start, "SpellFluxMissile")}).");
        That(Effects(sim, start, "SpellFlux_tar2").Count == 3, $"Three hits on the enemy ({Effects(sim, start, "SpellFlux_tar2").Count}).");
        That(!Chronobreak.GameServer.Game.ObjectManager.GetObjects().Values.OfType<Minion>().Any(m => m.Model == "TestCubeRender10Vision" && !m.IsToRemove() && !m.Stats.IsDead), "The hidden unit is gone.");
        That(ryze.Stats.CurrentHealth == ryze.Stats.HealthPoints.Total, "None on Ryze.");

        // Out of the bounce range of Ryze: one hit.
        WireSim.Place(enemy, Spot + new Vector2(550, 0));
        e.SetCooldown(0);
        sim.Run(0.2f);
        start = sim.Log.Count;
        That(e.TryCast(enemy, enemy.Position3D, enemy.Position3D), "Ryze casts E from afar.");
        sim.Run(3);
        That(Missiles(sim, start, "SpellFluxMissile") == 0, "No bounce without a unit nearby.");
    }

    private static void SonaFiresTwoBolts()
    {
        var sim = new WireSim([("Sona", "BLUE"), ("Garen", "RED"), ("Ryze", "RED")]);
        var sona = WireSim.Champion("Sona");
        var enemies = new[] { WireSim.Champion("Garen", TeamId.TEAM_CHAOS), WireSim.Champion("Ryze", TeamId.TEAM_CHAOS) };
        WireSim.Place(sona, Spot);
        for (int i = 0; i < 2; i++)
        {
            WireSim.MakeDummy(enemies[i]);
            WireSim.Place(enemies[i], Spot + new Vector2(500, i * 200));
        }
        sim.Run(0.5f);
        var q = Ready(sim, sona, 0);
        int start = sim.Log.Count;
        That(q.TryCast(sona, sona.Position3D, sona.Position3D), "Sona casts Q.");
        sim.Run(1.5f);
        That(Missiles(sim, start, "SonaQMissile") == 2, $"Two bolts fly ({Missiles(sim, start, "SonaQMissile")}).");
        That(enemies.All(u => Lost(u) > 0), "Both hit.");
    }

    private static void SorakaCallsHerStar()
    {
        var (sim, soraka, enemy) = Duel("Soraka", 500);
        var q = Ready(sim, soraka, 0);
        int start = sim.Log.Count;
        That(q.TryCast(null, Ground(500), Ground(500)), "Soraka casts Q.");
        sim.Run(1.5f);
        That(Missiles(sim, start, "SorakaQMissile") == 1, "The star flies.");
        var mark = Effects(sim, start, "soraka_base_q_indicator_green");
        That(mark.Count == 1 && Killed(sim, mark[0].NetAssignedNetID), "The landing spot shows until it lands.");
        That(Lost(enemy) > 0 && enemy.HasBuff("SorakaQSlow"), "It hurts and slows.");
        That(Effects(sim, start, "Soraka_Cleric_Starcall_tar").Count == 1, "A star falls on the one it hits.");
        That(!Chronobreak.GameServer.Game.ObjectManager.GetObjects().Values.OfType<Minion>().Any(m => m.Model == "TestCubeRender10Vision" && !m.IsToRemove() && !m.Stats.IsDead), "The hidden unit is gone.");
    }

    private static void SorakaRunsToHelp()
    {
        var sim = new WireSim([("Soraka", "BLUE"), ("Garen", "BLUE")]);
        var soraka = WireSim.Champion("Soraka");
        var ally = WireSim.Champion("Garen");
        WireSim.Place(soraka, Spot);
        WireSim.Place(ally, Spot + new Vector2(1500, 0));
        sim.Run(0.5f);

        void Walk(float dx, bool helps, string what)
        {
            soraka.IssueOrDelayOrder(OrderType.MoveTo, null, soraka.Position + new Vector2(dx, 0), null, true);
            sim.Run(0.6f);
            That(soraka.HasBuff("SorakaPassive") == helps, what);
        }

        Walk(500, false, "Nothing while her ally is healthy.");
        ally.Stats.HealthRegeneration.BaseValue = 0;
        ally.Stats.CurrentHealth = ally.Stats.HealthPoints.Total * 0.2f;
        float walk = soraka.Stats.MoveSpeed.Total;
        Walk(500, true, "She runs to an ally low on health.");
        That(soraka.Stats.MoveSpeed.Total > walk * 1.5f, $"Faster ({walk} to {soraka.Stats.MoveSpeed.Total}).");
        Walk(-500, false, "Not when she walks away.");
        soraka.IssueOrDelayOrder(OrderType.Stop, null, soraka.Position, null, true);
        soraka.FaceDirection(new Vector3(1, 0, 0));
        sim.Run(0.6f);
        That(!soraka.HasBuff("SorakaPassive"), "Nor when she only looks at the ally.");
    }

    private static void SorakaOpensTheSky()
    {
        var (sim, soraka, _) = Duel("Soraka", 3000);
        var e = Ready(sim, soraka, 2);
        int start = sim.Log.Count;
        That(e.TryCast(null, Ground(400), Ground(400)), "Soraka casts E.");
        sim.Run(1);
        var rune = Effects(sim, start, "Soraka_Base_E_rune");
        That(rune.Count == 1 && rune[0].BindNetID == 0, "The sky opens on the ground.");
        sim.Run(1.5f);
        That(Killed(sim, rune[0].NetAssignedNetID) && Effects(sim, start, "soraka_base_e_resolution").Count == 1, "It closes with its burst.");
    }
}
