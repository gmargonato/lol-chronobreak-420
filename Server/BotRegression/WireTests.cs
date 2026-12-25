using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerCore.Enums;
using static Check;

/// <summary>What a client is told, and in which order, while real champions walk, attack and cast.</summary>
internal static class WireTests
{
    private const string Attacks = "Basic_Attack";
    private static readonly Vector2 Spot = new(6900, 6900);

    private static WireSim sim = null!;
    private static Champion ashe = null!;
    private static Champion garen = null!;
    private static Champion dummy = null!;

    public static void Run()
    {
        sim = new WireSim(("Ashe", "BLUE"), ("Garen", "BLUE"), ("Garen", "RED"));
        ashe = WireSim.Champion("Ashe");
        garen = WireSim.Champion("Garen");
        dummy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(dummy);

        StandingAttackerSendsNoMovement(ashe);
        StandingAttackerSendsNoMovement(garen);
    }

    /// <summary>Puts the attacker just outside its range of the dummy, with the other champions out of the way.</summary>
    private static void Approach(ObjAIBase unit)
    {
        foreach (var other in WireSim.Champions)
        {
            WireSim.Stop(other);
            WireSim.Place(other, new Vector2(600, 600));
        }
        WireSim.Place(dummy, Spot);
        WireSim.Place(unit, Spot - new Vector2(unit.GetTotalAttackRange(dummy) + 250, 0));
        sim.Run(2);
    }

    private static int Count(List<(int Tick, string Kind, LeaguePackets.BasePacket Packet)> packets, string prefix) =>
        packets.Count(p => p.Kind.StartsWith(prefix, StringComparison.Ordinal));

    private static void StandingAttackerSendsNoMovement(Champion unit)
    {
        Approach(unit);
        int from = sim.Log.Count;
        WireSim.Attack(unit, dummy);
        sim.RunUntil(() => sim.About(unit, from).Any(p => p.Kind.StartsWith(Attacks)));
        That(sim.About(unit, from).Any(p => p.Kind == "Path:stop"), $"{unit.Model}: walking into range ends in a stop.");
        from = sim.Log.Count;
        sim.Run(5);
        var sent = sim.About(unit, from);
        That(Count(sent, Attacks) >= 3 && Count(sent, "Path") == 0,
            $"{unit.Model}: an attacker standing still sends no movement packets between attacks.\n{sim.Dump(unit, from)}");
    }
}
