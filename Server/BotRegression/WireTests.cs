using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerCore.Enums;
using LeaguePackets.Game;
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
        sim = new WireSim([("Ashe", "BLUE"), ("Garen", "BLUE"), ("Garen", "RED"),
            .. ChildWindups.Select(s => s.Champion).Distinct().Select(c => (c, "BLUE"))]);
        ashe = WireSim.Champion("Ashe");
        garen = WireSim.Champion("Garen");
        dummy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(dummy);

        StandingAttackerSendsNoMovement(ashe);
        StandingAttackerSendsNoMovement(garen);
        StopIsSentBeforeAttackAndCast();
        NoAttackStopWithoutAnAttack();
        MissilesStartAtTheirLaunch();
        ChildMissilesHaveTheirWindup();
    }

    /// <summary>Instant spells whose missile is a second spell with its own wind-up, as in Riot's scripts.</summary>
    private static readonly (string Champion, int Slot, float Windup)[] ChildWindups =
    [
        ("Anivia", 0, 0.25f), ("Blitzcrank", 0, 0.25f), ("Brand", 0, 0.25f), ("DrMundo", 0, 0.25f), ("Ezreal", 0, 0.25f),
        ("Ezreal", 1, 0.25f), ("KogMaw", 0, 0.25f), ("KogMaw", 2, 0.25f), ("Skarner", 2, 0.25f), ("Urgot", 0, 0.175f)
    ];

    private static void ChildMissilesHaveTheirWindup()
    {
        foreach (var (name, slot, windup) in ChildWindups)
        {
            var unit = WireSim.Champion(name);
            var spell = WireSim.Learn(unit, slot);
            Approach(unit);
            WireSim.MoveTo(unit, Spot);
            sim.Run(0.2f);
            int start = sim.Log.Count, tick = sim.Tick;
            spell.TryCast(dummy, dummy.Position3D, dummy.Position3D);
            sim.Run(windup + 0.2f);
            var sent = sim.About(unit, start);
            // The last answer is the child's, the one before it the pressed spell's.
            int answer = sent.FindLastIndex(p => p.Kind.StartsWith("CastSpellAns"));
            int launch = sent.FindIndex(p => p.Kind.StartsWith("Missile"));
            int halt = sent.FindIndex(p => p.Kind == "Path:stop");
            That(Count(sent, "CastSpellAns") == 2 && halt >= 0 && halt < answer && launch > answer
                && Math.Abs((sent[launch].Tick - tick) / 60f - windup) < 0.05f,
                $"{spell.Name}: the caster stops, winds up {windup} s and only then launches.\n{sim.Dump(unit, start)}");
        }
    }

    private static List<MissileReplication> Fire(ObjAIBase unit, Action order)
    {
        int from = sim.Log.Count;
        order();
        sim.RunUntil(() => sim.About(unit, from).Any(p => p.Kind.StartsWith("Missile")));
        return sim.About(unit, from).Select(p => p.Packet).OfType<MissileReplication>().ToList();
    }

    private static void MissilesStartAtTheirLaunch()
    {
        Approach(ashe);
        var arrow = Fire(ashe, () => WireSim.Attack(ashe, dummy))[0];
        That(arrow.TimeFromCreation < 0.02f, $"An attack missile is new when launched, not {arrow.TimeFromCreation:0.00} s old.");
        // The target stands due east of the attacker.
        That(arrow.Velocity.X > 0.99f * arrow.Speed, $"A targeted missile is launched toward its target, not {arrow.Velocity}.");

        var volley = WireSim.Learn(ashe, 1);
        Approach(ashe);
        var spell = Fire(ashe, () => volley.TryCast(dummy, dummy.Position3D, dummy.Position3D))[0];
        That(spell.TimeFromCreation < 0.02f, $"A spell missile is new when launched, not {spell.TimeFromCreation:0.00} s old.");
    }

    private static void NoAttackStopWithoutAnAttack()
    {
        Approach(ashe);
        int from = sim.Log.Count;
        WireSim.Attack(ashe, dummy);
        sim.RunUntil(() => sim.About(ashe, from).Any(p => p.Kind.StartsWith("Missile")));
        // Kite after the arrow is away, chase again and attack: no attack is ever interrupted.
        WireSim.MoveTo(ashe, ashe.Position - new Vector2(150, 0));
        sim.Run(0.4f);
        WireSim.Attack(ashe, dummy);
        sim.Run(2);
        That(Count(sim.About(ashe, from), "InstantStop") == 0 && Count(sim.About(ashe, from), Attacks) >= 2,
            $"Walking, chasing and kiting send no attack stop.\n{sim.Dump(ashe, from)}");

        sim.RunUntil(() => ashe.AutoAttackSpell.State == SpellState.CASTING);
        from = sim.Log.Count;
        WireSim.MoveTo(ashe, ashe.Position - new Vector2(150, 0));
        sim.Run(0.3f);
        That(sim.About(ashe, from).Any(p => p.Kind == "InstantStop(destroy=1)") && Count(sim.About(ashe, from), "Missile") == 0,
            $"A move order during a ranged windup still stops the attack and its missile.\n{sim.Dump(ashe, from)}");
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
