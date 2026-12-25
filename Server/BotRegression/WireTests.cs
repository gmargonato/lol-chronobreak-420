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
        StopIsSentBeforeAttackAndCast();
    }

    private static void StopIsSentBeforeAttackAndCast()
    {
        foreach (var unit in new[] { ashe, garen })
        {
            Approach(unit);
            int from = sim.Log.Count;
            WireSim.Attack(unit, dummy);
            sim.RunUntil(() => sim.About(unit, from).Any(p => p.Kind.StartsWith(Attacks)));
            sim.Run(0.2f);
            var sent = sim.About(unit, from);
            int attack = sent.FindIndex(p => p.Kind.StartsWith(Attacks));
            That(sent.FindLastIndex(p => p.Kind.StartsWith("Path")) is var stop && stop >= 0 && stop < attack
                && sent[stop].Kind == "Path:stop",
                $"{unit.Model}: the stop is sent before the attack starts, and nothing moves it afterwards.\n{sim.Dump(unit, from)}");
        }

        var volley = WireSim.Learn(ashe, 1);
        Approach(ashe);
        WireSim.MoveTo(ashe, Spot);
        sim.Run(0.2f);
        int start = sim.Log.Count;
        volley.TryCast(dummy, dummy.Position3D, dummy.Position3D);
        sim.Run(0.1f);
        var cast = sim.About(ashe, start);
        int answer = cast.FindIndex(p => p.Kind.StartsWith("CastSpellAns"));
        That(answer > 0 && cast.FindIndex(p => p.Kind == "Path:stop") is var halt && halt >= 0 && halt < answer
            && !cast.Skip(answer).Any(p => p.Kind.StartsWith("Path")),
            $"A walking caster is stopped before the cast is announced.\n{sim.Dump(ashe, start)}");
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
