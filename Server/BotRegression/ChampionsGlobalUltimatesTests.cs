using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using GameServerCore.Content;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static Check;
using static ChampionsPantheonToVayneTests;

/// <summary>Pantheon and Twisted Fate reach the whole map, and Pantheon's block against turrets.</summary>
internal static class ChampionsGlobalUltimatesTests
{
    public static void Run()
    {
        TwistedFateReachesTheWholeMap();
        PantheonLandsAtOnceAnywhere();
        PantheonBlocksTurretMissiles();
    }

    private static void PantheonBlocksTurretMissiles()
    {
        foreach (bool laser in new[] { false, true })
        {
            var (sim, pantheon, _) = Duel("Pantheon", 3000);
            var turret = Game.ObjectManager.GetObjects().Values.OfType<BaseTurret>()
                .FirstOrDefault(t => t.Team == TeamId.TEAM_CHAOS && t.Model == (laser ? "SRUAP_Turret_Chaos4" : "SRUAP_Turret_Chaos1"));
            That(turret != null, $"The map has the turret (laser: {laser}).");
            WireSim.Place(pantheon, turret.Position + new Vector2(-400, 0));
            pantheon.Stats.HealthRegeneration.BaseValue = 0;
            Chronobreak.GameServer.API.ApiFunctionManager.AddBuff("PantheonpassiveShield", 25000, 1, null, pantheon, pantheon);
            float full = pantheon.Stats.CurrentHealth;
            sim.RunUntil(() => !pantheon.HasBuff("PantheonpassiveShield") || pantheon.Stats.CurrentHealth < full, 8);
            bool blocked = !pantheon.HasBuff("PantheonpassiveShield") && pantheon.Stats.CurrentHealth >= full;
            That(blocked == !laser, $"A turret's missile is blocked, its laser is not (laser: {laser}, health {pantheon.Stats.CurrentHealth} of {full}).");
            sim.RunUntil(() => pantheon.Stats.CurrentHealth < full, 8);
            That(pantheon.Stats.CurrentHealth < full, "The next shot hurts.");
        }
    }

    private static void PantheonLandsAtOnceAnywhere()
    {
        var (sim, pantheon, _) = Duel("Pantheon", 3000);
        var r = Ready(sim, pantheon, 3);
        That(Sent<ChangeSlotSpellData>(sim, 0).Count >= 2, "The client learns that R is global.");
        var far = new Vector3(12500, 0, 12500);
        That(r.TryCast(null, far, far), "Pantheon casts R across the map.");
        sim.RunUntil(() => pantheon.HasBuff("PantheonRJump"), 4);
        That(pantheon.HasBuff("PantheonRJump"), "He is up.");
        float air = 0;
        for (; air < 3 && pantheon.HasBuff("PantheonRJump"); air += 0.05f) sim.Run(0.05f);
        That(air < 0.4f, $"He comes straight down ({air}).");
        That(Vector2.Distance(pantheon.Position, new(far.X, far.Z)) < 300, $"There ({pantheon.Position}).");
    }

    private static void TwistedFateReachesTheWholeMap()
    {
        var (sim, tf, _) = Duel("TwistedFate", 3000);
        var r = Ready(sim, tf, 3);
        That(r.TryCast(tf, tf.Position3D, tf.Position3D), "Twisted Fate casts Destiny.");
        sim.Run(1);
        var far = new Vector3(12500, 0, 12500);
        That(tf.Spells.R.TryCast(null, far, far), "Twisted Fate casts Gate across the map.");
        sim.Run(2.5f);
        That(Vector2.Distance(tf.Position, new(far.X, far.Z)) < 300, $"He is there ({tf.Position}).");
        That(Sent<ChangeSlotSpellData>(sim, 0).Count >= 2, "The client learns that Gate is global.");
    }
}
