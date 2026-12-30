using System.Numerics;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerCore.Content;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static ChampionsPantheonToVayneTests;
using static Check;

/// <summary>Playtest notes of Nasus, Nocturne, Sivir, Swain, Syndra, Urgot and Veigar: stacks that show, and effects in the right place.</summary>
internal static class ChampionsNasusToVeigarTests
{
    public static void Run()
    {
        NasusCountsHisStrikes();
        NocturneTurnsOffTheLights();
        NocturneFrightens();
        SivirKeepsHunting();
        SivirBouncesEveryAttack();
        SivirSparesTurrets();
        SwainFeedsHisFlock();
        SyndraPlacesHerSpheres();
        UrgotThrowsHisGrenade();
        VeigarGrows();
        VeigarBuildsHisCage();
    }

    /// <summary>An enemy minion that dies to the next hit.</summary>
    private static Minion Weak()
    {
        var minion = ApiFunctionManager.AddMinion(null, "SRU_ChaosMinionMelee", "Weak", Spot + new Vector2(150, 0), TeamId.TEAM_CHAOS);
        minion.Stats.CurrentHealth = 5;
        return minion;
    }

    private static void NasusCountsHisStrikes()
    {
        var (sim, nasus, _) = Duel("Nasus", 3000);
        var q = Ready(sim, nasus, 0);
        for (int kill = 1; kill <= 2; kill++)
        {
            var minion = Weak();
            q.SetCooldown(0);
            sim.Run(0.3f);
            That(q.TryCast(nasus, nasus.Position3D, nasus.Position3D), "Nasus casts Q.");
            nasus.IssueOrDelayOrder(OrderType.AttackTo, minion, minion.Position, null, true);
            sim.Run(2.5f);
            That(minion.Stats.IsDead, "Siphoning Strike kills the minion.");
            var shown = Sent<NPC_BuffUpdateNumCounter>(sim, 0).Select(p => p.Counter).ToList();
            That(shown.Count == kill && shown[^1] == 3 * kill, $"The icon shows {3 * kill} ({string.Join(", ", shown)}).");
        }
        uint known = HashFunctions.HashString("NasusQ");
        That(Sent<NPC_BuffAdd2>(sim, 0).Any(b => b.BuffNameHash == known && b.BuffType == (byte)BuffType.COUNTER), "Under a name the client draws.");
        That(!nasus.HasBuff("NasusQ"), "The empowered attack is over.");
    }

    private static void NocturneTurnsOffTheLights()
    {
        var (sim, nocturne, enemy) = Duel("Nocturne", 1000);
        var r = Ready(sim, nocturne, 3);
        int start = sim.Log.Count;
        That(r.TryCast(nocturne, nocturne.Position3D, nocturne.Position3D), "Nocturne casts R.");
        sim.Run(1);
        var tints = Sent<S2C_ColorRemapFX>(sim, start);
        That(tints.Any(t => t.IsFadingIn && t.TeamID == (uint)TeamId.TEAM_CHAOS && t.Color.Red == 75), "The screen darkens for his enemies.");
        That(tints.Any(t => t.IsFadingIn && t.TeamID == (uint)TeamId.TEAM_ORDER && t.Color.Blue == 75), "And for his team.");
        That(Effects(sim, start, "NocturneParanoiaFriend").Count == 1, "He hears the sound of his side.");
        var blade = Effects(sim, start, "NocturneParanoiaTargeting");
        That(blade.Count == 1 && blade[0].BindNetID == enemy.NetId, "Blades mark the enemy in reach.");
        sim.Run(4);
        That(Killed(sim, blade[0].NetAssignedNetID) && Sent<S2C_ColorRemapFX>(sim, start).Any(t => !t.IsFadingIn), "The light returns.");
    }

    private static void NocturneFrightens()
    {
        var (sim, nocturne, enemy) = Duel("Nocturne", 300);
        var e = Ready(sim, nocturne, 2);
        int start = sim.Log.Count;
        That(e.TryCast(enemy, enemy.Position3D, enemy.Position3D), "Nocturne casts E.");
        sim.Run(1);
        That(Effects(sim, start, "NocturneUnspeakableHorror_beam").Count == 2, "A beam from each hand.");
        sim.Run(1.6f);
        That(Effects(sim, start, "Global_Fear").Count == 1, "The fear icon shows.");
    }

    private static void SivirKeepsHunting()
    {
        var (sim, sivir, _) = Duel("Sivir", 3000);
        var r = Ready(sim, sivir, 3);
        float walk = sivir.Stats.MoveSpeed.Total;
        That(r.TryCast(sivir, sivir.Position3D, sivir.Position3D), "Sivir casts R.");
        sim.Run(1);
        float fast = sivir.Stats.MoveSpeed.Total;
        sim.Run(6);
        float late = sivir.Stats.MoveSpeed.Total;
        That(fast > late && late > walk, $"Fast first, then a smaller speed to the end ({walk}, {fast}, {late}).");
        sim.Run(2);
        That(sivir.Stats.MoveSpeed.Total < late, "Over after 8 seconds.");
    }

    private static void SivirBouncesEveryAttack()
    {
        var sim = new WireSim([("Sivir", "BLUE"), ("Garen", "RED"), ("Ryze", "RED")]);
        var sivir = WireSim.Champion("Sivir");
        var enemies = new[] { WireSim.Champion("Garen", TeamId.TEAM_CHAOS), WireSim.Champion("Ryze", TeamId.TEAM_CHAOS) };
        WireSim.Place(sivir, Spot);
        for (int i = 0; i < 2; i++)
        {
            WireSim.MakeDummy(enemies[i]);
            WireSim.Place(enemies[i], Spot + new Vector2(400, i * 200));
        }
        sim.Run(0.5f);
        var w = Ready(sim, sivir, 1);
        for (int cast = 1; cast <= 2; cast++)
        {
            w.SetCooldown(0);
            sim.Run(0.2f);
            That(w.TryCast(sivir, sivir.Position3D, sivir.Position3D), "Sivir casts W.");
            sivir.IssueOrDelayOrder(OrderType.AttackTo, enemies[0], enemies[0].Position, null, true);
            for (int attack = 1; attack <= 3; attack++)
            {
                float before = Lost(enemies[1]);
                for (float t = 0; t < 3 && Lost(enemies[1]) <= before; t += 0.05f)
                {
                    sim.Run(0.05f);
                }
                That(Lost(enemies[1]) > before, $"Attack {attack} of cast {cast} bounces.");
            }
            sivir.IssueOrDelayOrder(OrderType.Stop, null, sivir.Position, null, true);
            sim.Run(1);
        }
    }

    private static void SivirSparesTurrets()
    {
        var (sim, sivir, enemy) = Duel("Sivir", 400);
        var turret = Chronobreak.GameServer.Game.ObjectManager.GetObjects().Values.OfType<BaseTurret>()
            .First(t => t.Team == TeamId.TEAM_CHAOS && t.Model == "SRUAP_Turret_Chaos1");
        turret.PauseAI(true);
        turret.SetStatus(StatusFlags.Targetable, true);
        turret.SetIsTargetableToTeam(TeamId.TEAM_ORDER, true);
        WireSim.Place(sivir, turret.Position + new Vector2(-550, 0));
        WireSim.Place(enemy, turret.Position + new Vector2(-200, 0));
        var w = Ready(sim, sivir, 1);
        float health = turret.Stats.CurrentHealth;
        That(w.TryCast(sivir, sivir.Position3D, sivir.Position3D), "Sivir casts W.");
        WireSim.Attack(sivir, enemy);
        sim.RunUntil(() => Lost(enemy) > 0, 4);
        sim.Run(1);
        That(Lost(enemy) > 0 && turret.Stats.CurrentHealth >= health, "The blade does not bounce to a turret.");
    }

    private static void SwainFeedsHisFlock()
    {
        var (sim, swain, _) = Duel("Swain", 400);
        var r = Ready(sim, swain, 3);
        int start = sim.Log.Count;
        That(r.TryCast(swain, swain.Position3D, swain.Position3D), "Swain casts R.");
        sim.Run(2.5f);
        var flock = Effects(sim, start, "swain_demonForm_idle");
        That(Effects(sim, start, "swain_metamorph").Count == 1 && flock.Count == 1, "He changes in a cloud, with ravens around him.");
        r.SetCooldown(0);
        sim.Run(0.1f);
        That(r.TryCast(swain, swain.Position3D, swain.Position3D), "Swain ends R.");
        sim.Run(1);
        That(Effects(sim, start, "swain_metamorph").Count == 2 && Killed(sim, flock[0].NetAssignedNetID), "Both again on the way back.");
    }

    private static void SyndraPlacesHerSpheres()
    {
        var (sim, syndra, _) = Duel("Syndra", 3000);
        var q = Ready(sim, syndra, 0);
        That(q.TryCast(null, Ground(500), Ground(500)), "Syndra casts Q.");
        sim.Run(1);
        var sphere = Units().OfType<Minion>().Single(m => m.Model == "SyndraSphere");
        That(Vector2.Distance(sphere.Position, Spot + new Vector2(500, 0)) < 30, "The sphere is where she aimed.");
        int start = sim.Log.Count;
        var w = Ready(sim, syndra, 1);
        That(w.TryCast(null, sphere.Position3D, sphere.Position3D), "Syndra grabs it.");
        sim.Run(0.5f);
        That(Effects(sim, start, "Syndra_Base_W_tether").Count == 1, "A thread holds it.");
    }

    private static void UrgotThrowsHisGrenade()
    {
        var (sim, urgot, enemy) = Duel("Urgot", 600);
        var e = Ready(sim, urgot, 2);
        int start = sim.Log.Count;
        That(e.TryCast(null, Ground(600), Ground(600)), "Urgot casts E.");
        sim.Run(1.5f);
        uint grenade = HashFunctions.HashString("UrgotPlasmaGrenadeBoom");
        That(Sent<MissileReplication>(sim, start).Count(m => m.CastInfo.SpellHash == grenade) == 1, "The grenade flies.");
        That(Lost(enemy) > 0, "It hurts.");
        That(!Units().OfType<Minion>().Any(m => m.Model == "TestCubeRender10Vision" && !m.IsToRemove() && !m.Stats.IsDead), "The hidden unit is gone.");
    }

    private static void VeigarGrows()
    {
        var (sim, veigar, _) = Duel("Veigar", 3000);
        var q = Ready(sim, veigar, 0);
        float power = veigar.Stats.AbilityPower.Total;
        for (int kill = 1; kill <= 2; kill++)
        {
            var minion = Weak();
            q.SetCooldown(0);
            sim.Run(0.3f);
            That(q.TryCast(minion, minion.Position3D, minion.Position3D), "Veigar casts Q.");
            sim.Run(1.5f);
            That(minion.Stats.IsDead && veigar.Stats.AbilityPower.Total > power, $"Every kill gives Ability Power ({power}, {veigar.Stats.AbilityPower.Total}).");
            power = veigar.Stats.AbilityPower.Total;
        }
    }

    private static void VeigarBuildsHisCage()
    {
        var (sim, veigar, _) = Duel("Veigar", 3000);
        var e = Ready(sim, veigar, 2);
        int start = sim.Log.Count;
        That(e.TryCast(null, Ground(500), Ground(500)), "Veigar casts E.");
        sim.Run(1.5f);
        var cage = Effects(sim, start, "Veigar_Base_E_cage_green");
        var center = Chronobreak.GameServer.Game.Map.NavigationGrid.MiddleOfMap; // the packet counts half units from here
        That(cage.Count == 1 && cage[0].BindNetID == 0, "The cage is tied to nobody.");
        var at = new Vector2(cage[0].PositionX * 2 + center.X, cage[0].PositionZ * 2 + center.Y);
        That(Vector2.Distance(at, Spot + new Vector2(500, 0)) < 30, $"It stands where he aimed ({at}).");
        That(Effects(sim, start, "Veigar_Base_E_cas").Count == 0, "Without the blue disc.");
    }

    private static float Lost(Champion unit) => unit.Stats.HealthPoints.Total - unit.Stats.CurrentHealth;

    private static IEnumerable<GameObject> Units() => Chronobreak.GameServer.Game.ObjectManager.GetObjects().Values;
}
