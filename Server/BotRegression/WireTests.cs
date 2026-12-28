using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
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
            ("Ashe", "RED"), ("Sivir", "BLUE"), ("Caitlyn", "BLUE"), ("Syndra", "BLUE"), ("Draven", "BLUE"),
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
        BouncesDescribeTheirOwnStretch();
        ABrokenWindupLeavesNoOrb();
        AttackStopsBeforeTheCastThatBreaksIt();
        PositionCastOfAHomingSpellIsSafe();
    }

    /// <summary>Syndra's throw is a target-missile spell cast at the ground; it used to fail an assert.</summary>
    private static void PositionCastOfAHomingSpellIsSafe()
    {
        var syndra = WireSim.Champion("Syndra");
        var sphere = WireSim.Learn(syndra, 0);
        WireSim.Learn(syndra, 1);
        Approach(syndra);
        var near = syndra.Position3D + new Vector3(0, 0, 400);
        sphere.TryCast(null, near, near);
        sim.Run(0.8f);
        syndra.Spells.W.TryCast(null, near, near);
        sim.Run(0.5f);
        var release = syndra.Spells.W;
        That(release.SpellName == "SyndraWCast", $"Syndra holds her sphere, not {release.SpellName}.");
        // Open ground: no unit inside the landing area.
        var ground = syndra.Position3D + new Vector3(0, 0, -600);
        release.SetCooldown(0);
        That(release.TryCast(null, ground, ground), "The sphere is thrown at the ground.");
        sim.Run(1);
        That(syndra.Spells.W.SpellName == "SyndraW", "The throw ran its script.");
    }

    private static void ABrokenWindupLeavesNoOrb()
    {
        var anivia = WireSim.Champion("Anivia");
        var orb = WireSim.Learn(anivia, 0);
        Approach(anivia);
        orb.TryCast(dummy, dummy.Position3D, dummy.Position3D);
        sim.Run(0.1f);
        That(anivia.HasBuff("FlashFrost"), "The orb's state is kept through the wind-up.");
        anivia.SetStatus(StatusFlags.CanCast, false);
        sim.Run(0.4f);
        That(!anivia.HasBuff("FlashFrost"), "A wind-up broken by crowd control gives the Q back.");
        anivia.SetStatus(StatusFlags.CanCast, true);
    }

    private static void AttackStopsBeforeTheCastThatBreaksIt()
    {
        var unit = WireSim.Champion("Caitlyn");
        var shot = WireSim.Learn(unit, 0);
        Approach(unit);
        int start = sim.Log.Count;
        WireSim.Attack(unit, dummy);
        sim.RunUntil(() => Count(sim.About(unit, start), "Basic_Attack") > 0);
        sim.Run(0.05f);
        shot.TryCast(dummy, dummy.Position3D, dummy.Position3D);
        var sent = sim.About(unit, start);
        int stop = sent.FindIndex(p => p.Kind.StartsWith("InstantStop"));
        That(stop >= 0 && stop < sent.FindIndex(p => p.Kind.StartsWith("CastSpellAns")),
            $"The broken attack is stopped before the cast is announced.\n{sim.Dump(unit, start)}");
        WireSim.Stop(unit);
    }

    /// <summary>A client draws a missile from its start point for as long as the packet says it has flown.</summary>
    private static void Agrees(MissileReplication p, string what)
    {
        float flown = Vector2.Distance(new(p.Position.X, p.Position.Z), new(p.StartPoint.X, p.StartPoint.Z));
        That(Math.Abs(flown - p.Speed * p.TimeFromCreation) <= p.Speed / 60f + 1,
            $"{what}: {flown:0} units from its start after {p.TimeFromCreation:0.00} s at {p.Speed:0}.");
    }

    private static MissileReplication Resend(SpellMissile missile)
    {
        int from = sim.Log.Count;
        // What a player who sees the missile only now is sent.
        Game.PacketNotifier.NotifyMissileReplication(missile, 0);
        return sim.Log.Skip(from).Select(s => s.Packet).OfType<MissileReplication>().Single();
    }

    private static void BouncesDescribeTheirOwnStretch()
    {
        // A chain missile between two enemies (Sivir's ricochet).
        var sivir = WireSim.Champion("Sivir");
        var second = WireSim.Champion("Ashe", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(second);
        var ricochet = WireSim.Learn(sivir, 1);
        Approach(sivir);
        WireSim.Place(second, Spot + new Vector2(0, 300));
        sim.Run(1);
        ricochet.TryCast(sivir, sivir.Position3D, sivir.Position3D);
        sim.Run(0.3f);
        int start = sim.Log.Count;
        WireSim.Attack(sivir, dummy);
        List<MissileReplication> Legs() => sim.About(sivir, start).Select(p => p.Packet).OfType<MissileReplication>().ToList();
        sim.RunUntil(() => Legs().Count >= 2);
        WireSim.Stop(sivir);
        foreach (var leg in Legs()) Agrees(leg, "Chain missile");
        var bounce = Legs()[1];
        var aim = new Vector2(second.Position.X - bounce.Position.X, second.Position.Y - bounce.Position.Z);
        That(Vector2.Dot(Vector2.Normalize(new(bounce.Velocity.X, bounce.Velocity.Z)), Vector2.Normalize(aim)) > 0.99f,
            $"A bounced missile leaves toward its next target, not {bounce.Velocity}.");
        sim.Run(3);
        WireSim.Place(second, new Vector2(600, 600));

        // A line missile turned back, then seen by a late viewer.
        var draven = WireSim.Champion("Draven");
        var ult = WireSim.Learn(draven, 3);
        Approach(draven);
        ult.TryCast(null, new Vector3(Spot.X, 0, Spot.Y + 3000), new Vector3(Spot.X, 0, Spot.Y + 3000));
        SpellLineMissile? Flying() => Game.ObjectManager.GetObjects().Values.OfType<SpellLineMissile>()
            .FirstOrDefault(m => m.CastInfo.Caster == draven && !m.IsToRemove());
        sim.RunUntil(() => Flying() != null);
        var missile = Flying()!;
        sim.Run(0.4f);
        Agrees(Resend(missile), "Line missile on the way out");
        float age = missile.TimeSinceCreation;
        missile.ReturnToCaster();
        sim.Run(0.3f);
        var back = Resend(missile);
        That(back.Bounced, "A returning missile is marked as bounced.");
        Agrees(back, "Returning line missile");
        That(missile.TimeSinceCreation >= age + 0.29f, "The server still counts a returning missile's age from its launch.");
        missile.Speed = 900;
        var slowed = Resend(missile);
        That(slowed.Speed == 900 && Math.Abs(new Vector2(slowed.Velocity.X, slowed.Velocity.Z).Length() - 900) < 1,
            $"A missile whose speed a script set is described at that speed, not {slowed.Speed}.");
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
            // Only the pressed spell is answered; the missile spell it casts is seen as its missile.
            int answer = sent.FindIndex(p => p.Kind.StartsWith("CastSpellAns"));
            int launch = sent.FindIndex(p => p.Kind.StartsWith("Missile"));
            int halt = sent.FindIndex(p => p.Kind == "Path:stop");
            That(Count(sent, "CastSpellAns") == 1 && sent[answer].Kind == $"CastSpellAns(slot={slot})"
                && Count(sent, "Missile") == 1 && halt >= 0 && halt < launch && launch > answer
                && Math.Abs((sent[launch].Tick - tick) / 60f - windup) < 0.05f,
                $"{spell.Name}: one answer, the caster stops, winds up {windup} s and only then launches one missile.\n{sim.Dump(unit, start)}");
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
        // Within casting range, so the cast starts at once instead of walking closer first.
        WireSim.Place(ashe, Spot - new Vector2(600, 0));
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
