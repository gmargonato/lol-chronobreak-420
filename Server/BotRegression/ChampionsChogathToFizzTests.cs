using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Content;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static Check;

/// <summary>Cho'Gath, Corki, Diana, Dr. Mundo, Evelynn and Fizz fixes, plus the knock-ups that had no lift.</summary>
internal static class ChampionsChogathToFizzTests
{
    private static readonly Vector2 Spot = new(6900, 6900);

    public static void Run()
    {
        KnockupsLiftForTheirWholeDuration();
        SadismCostsNoHealth();
        ValkyrieArcsAndGatlingGunIsACone();
        CrescentStrikeDrawsACrescent();
        PaleCascadeShowsThreeOrbs();
        EvelynnShowsHerSpells();
        RevealRingIsOnlyHers();
        PlayfulPlaysItsPhases();
    }

    private static Champion Dummy(string name, Vector2 at)
    {
        var unit = WireSim.Champion(name, TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(unit);
        WireSim.Place(unit, at);
        return unit;
    }

    private static Vector3 Ground(Vector2 p) => new(p.X, 0, p.Y);

    private static List<T> Sent<T>(WireSim sim, int from) => sim.Log.Skip(from).Select(s => s.Packet).OfType<T>().ToList();

    private static List<uint> Effects(WireSim sim, int from, string name)
    {
        uint hash = HashFunctions.HashString(name.ToLower());
        return Sent<FX_Create_Group>(sim, from).SelectMany(p => p.FXCreateGroup)
            .Where(g => g.EffectNameHash == hash).SelectMany(g => g.FXCreateData).Select(d => d.NetAssignedNetID).ToList();
    }

    private static bool AllKilled(WireSim sim, int from, List<uint> effects) =>
        effects.All(id => Sent<FX_Kill>(sim, from).Any(k => k.NetID == id));

    private static List<string> Animations(WireSim sim, int from, ObjAIBase unit) =>
        Sent<S2C_PlayAnimation>(sim, from).Where(p => p.SenderNetID == unit.NetId).Select(p => p.AnimationName).ToList();

    private static void KnockupsLiftForTheirWholeDuration()
    {
        var sim = new WireSim([("Garen", "BLUE"), ("Garen", "RED")]);
        var caster = WireSim.Champion("Garen");
        WireSim.Place(caster, Spot + new Vector2(-600, 0));
        var victim = Dummy("Garen", Spot);
        foreach (var (buff, duration) in new[]
                 { ("RuptureLaunch", 1f), ("FizzMarinerDoomKnockup", 1f), ("RivenTriCleaveKnockup", 0.75f), ("XenZhaoKnockup", 0.75f) })
        {
            WireSim.Place(victim, Spot);
            sim.Run(0.5f);
            int start = sim.Log.Count;
            var from = victim.Position;
            ApiFunctionManager.AddBuff(buff, duration, 1, null!, victim, caster);
            int ticks = 0;
            for (; victim.MovementParameters != null && ticks < 200; ticks++) sim.Step();
            That(Math.Abs(ticks / 60f - duration) <= 0.05f, $"{buff}: the lift lasts {duration}s, not {ticks / 60f:0.00}s.");
            float moved = Vector2.Distance(from, victim.Position);
            That(moved is > 8 and < 12, $"{buff}: a 10 unit hop, not {moved:0}.");
            That(Sent<WaypointGroupWithSpeed>(sim, start).SelectMany(p => p.Movements)
                .Any(m => m.TeleportNetID == victim.NetId && m.SpeedParams.ParabolicGravity > 0), $"{buff}: the client gets gravity.");
            sim.Run(0.5f);
        }
    }

    private static void SadismCostsNoHealth()
    {
        var sim = new WireSim([("DrMundo", "BLUE"), ("Garen", "RED")]);
        var mundo = WireSim.Champion("DrMundo");
        WireSim.Place(mundo, Spot);
        var r = WireSim.Learn(mundo, 3);
        sim.Run(0.5f);
        mundo.Stats.CurrentHealth = mundo.Stats.HealthPoints.Total * 0.5f;
        float before = mundo.Stats.CurrentHealth;
        That(r.TryCast(mundo, mundo.Position3D, mundo.Position3D), "Mundo casts R.");
        float lowest = before;
        for (int i = 0; i < 90; i++)
        {
            sim.Step();
            lowest = Math.Min(lowest, mundo.Stats.CurrentHealth);
        }
        That(mundo.HasBuff("Sadism") && lowest >= before, $"Sadism costs no health ({before:0} -> {lowest:0}).");
    }

    private static void ValkyrieArcsAndGatlingGunIsACone()
    {
        var sim = new WireSim([("Corki", "BLUE"), ("Garen", "RED"), ("Olaf", "RED"), ("Ashe", "RED")]);
        var corki = WireSim.Champion("Corki");
        var w = WireSim.Learn(corki, 1);
        WireSim.Place(corki, Spot);
        sim.Run(0.5f);
        int start = sim.Log.Count;
        That(w.TryCast(null, Ground(Spot + new Vector2(700, 0)), Ground(Spot + new Vector2(700, 0))), "Corki casts W.");
        sim.Run(1.5f);
        That(Sent<WaypointGroupWithSpeed>(sim, start).SelectMany(p => p.Movements)
            .Any(m => m.TeleportNetID == corki.NetId && m.SpeedParams.ParabolicGravity > 0), "Valkyrie is flown in an arc.");

        var e = WireSim.Learn(corki, 2);
        WireSim.Place(corki, Spot);
        static Vector2 At(float degrees, float range) =>
            Spot + range * new Vector2(MathF.Cos(degrees * MathF.PI / 180), MathF.Sin(degrees * MathF.PI / 180));
        corki.FaceDirection(Ground(At(0, 100)) - Ground(Spot));
        var inside = Dummy("Garen", At(20, 700));
        var wide = Dummy("Olaf", At(50, 400));
        var behind = Dummy("Ashe", At(180, 300));
        sim.Run(0.3f);
        float insideStart = inside.Stats.CurrentHealth, wideStart = wide.Stats.CurrentHealth, behindStart = behind.Stats.CurrentHealth;
        float armor = inside.Stats.Armor.Total;
        That(e.TryCast(corki, corki.Position3D, corki.Position3D), "Corki casts E.");
        var losses = new List<(int Tick, float Amount)>();
        float last = insideStart, lowestArmor = armor;
        for (int i = 0; i < 300; i++)
        {
            foreach (var unit in new[] { inside, wide, behind }) unit.Stats.CurrentHealth += 0; // dummies only stand
            sim.Step();
            // Regeneration is far below a tick of damage.
            if (last - inside.Stats.CurrentHealth > 2) losses.Add((sim.Tick, last - inside.Stats.CurrentHealth));
            last = inside.Stats.CurrentHealth;
            lowestArmor = Math.Min(lowestArmor, inside.Stats.Armor.Total);
        }
        That(losses.Count == 8, $"Four seconds of fire are 8 ticks, not {losses.Count}.");
        That(losses.Zip(losses.Skip(1)).All(p => Math.Abs(p.Second.Tick - p.First.Tick - 30) <= 1), "A tick every half second.");
        // Rank 1: 20 damage and 2 armor a second, so 10 damage and 1 armor a tick.
        float expected = 10 * 100 / (100 + armor - 1);
        That(Math.Abs(losses[0].Amount - expected) < 1, $"First tick is {expected:0.0}, not {losses[0].Amount:0.0}.");
        That(Math.Abs(armor - lowestArmor - 8) < 0.1f, $"The shred stacks to 8 armor, not {armor - lowestArmor:0.0}.");
        That(wide.Stats.CurrentHealth >= wideStart, "Nothing 50 degrees off his facing is hit (the data's angle is 28).");
        That(behind.Stats.CurrentHealth >= behindStart, "Nothing behind him is hit.");
    }

    private static void CrescentStrikeDrawsACrescent()
    {
        var sim = new WireSim([("Diana", "BLUE"), ("Garen", "RED")]);
        var diana = WireSim.Champion("Diana");
        var q = WireSim.Learn(diana, 0);
        WireSim.Place(diana, Spot);
        var victim = Dummy("Garen", Spot + new Vector2(2000, 2000));
        sim.Run(0.5f);
        var end = Spot + new Vector2(800, 0);
        WireSim.Place(victim, end);
        sim.Run(0.3f);
        int start = sim.Log.Count;
        float health = victim.Stats.CurrentHealth;
        var missiles = new Dictionary<uint, (float Spin, Vector2 Last)>();
        That(q.TryCast(null, Ground(end), Ground(end)), "Diana casts Q.");
        var losses = 0;
        float last = health;
        for (int i = 0; i < 90; i++)
        {
            sim.Step();
            foreach (var m in Game.ObjectManager.GetObjects().Values.OfType<Chronobreak.GameServer.GameObjects.SpellNS.Missile.SpellCircleMissile>())
            {
                missiles[m.NetId] = (m.SpellOrigin.Data.CircleMissileAngularVelocity, m.Position);
            }
            if (last - victim.Stats.CurrentHealth > 5) losses++;
            last = victim.Stats.CurrentHealth;
        }
        var sent = Sent<MissileReplication>(sim, start);
        That(sent.Count == 9, $"The bolt, five inner and three outer trails: {sent.Count} missiles.");
        That(sent.Select(m => m.EndPoint).Distinct().Count() >= 7, "Each trail curves round its own centre.");
        foreach (var (_, (spin, position)) in missiles)
        {
            That(Vector2.Distance(position, end) < 120, $"The trail spinning at {spin} ends at the cursor, not {Vector2.Distance(position, end):0} away.");
        }
        That(losses == 1, $"Only the bolt hits: {losses} hits.");
        That(Effects(sim, start, "Diana_Base_Q_End.troy").Count == 1, "The end burst shows once.");
        That(sent.All(m => Sent<S2C_DestroyClientMissile>(sim, start).Any(d => d.SenderNetID == m.SenderNetID)), "Every arc is removed.");
    }

    private static void PaleCascadeShowsThreeOrbs()
    {
        var sim = new WireSim([("Diana", "BLUE"), ("Garen", "RED")]);
        var diana = WireSim.Champion("Diana");
        var w = WireSim.Learn(diana, 1);
        WireSim.Place(diana, Spot);
        var victim = Dummy("Garen", Spot + new Vector2(3000, 0));
        sim.Run(0.5f);
        foreach (bool detonate in new[] { false, true })
        {
            w.SetCooldown(0);
            diana.Stats.CurrentMana = diana.Stats.ManaPoints.Total;
            WireSim.Place(victim, Spot + new Vector2(3000, 0));
            sim.Run(0.2f);
            int start = sim.Log.Count;
            That(w.TryCast(diana, diana.Position3D, diana.Position3D), "Diana casts W.");
            sim.Run(0.6f);
            var orbs = Sent<MissileReplication>(sim, start);
            That(orbs.Count == 3 && orbs.Select(o => o.StartPoint).Distinct().Count() == 3, "Three orbs, each in its own place.");
            That(orbs.All(o => Vector2.Distance(new(o.EndPoint.X, o.EndPoint.Z), diana.Position) < 1), "All orbit Diana.");
            That(Effects(sim, start, "Diana_Base_W_Cas.troy").Count == 1, "The cast effect shows once.");
            if (detonate) WireSim.Place(victim, Spot + new Vector2(0, 150));
            sim.Run(detonate ? 2.5f : 5f);
            That(orbs.All(o => Sent<S2C_DestroyClientMissile>(sim, start).Any(d => d.SenderNetID == o.SenderNetID)),
                detonate ? "Detonated orbs disappear." : "Expired orbs disappear.");
        }
    }

    private static void EvelynnShowsHerSpells()
    {
        var sim = new WireSim([("Evelynn", "BLUE"), ("Garen", "RED")]);
        var eve = WireSim.Champion("Evelynn");
        var q = WireSim.Learn(eve, 0);
        var r = WireSim.Learn(eve, 3);
        WireSim.Place(eve, Spot);
        var victim = Dummy("Garen", Spot + new Vector2(300, 0));
        sim.Run(0.5f);
        int start = sim.Log.Count;
        That(q.TryCast(eve, eve.Position3D, eve.Position3D), "Evelynn casts Q.");
        sim.Run(1f);
        var missile = Sent<MissileReplication>(sim, start).Single();
        // One second of spikes on a missile that lives a third of that: nothing may cut them off.
        var spikes = Effects(sim, start, "evelynn_q_mis.troy");
        That(spikes.Count == 1 && !Sent<FX_Kill>(sim, start).Any(k => k.NetID == spikes[0]), "The spikes are sent once and left to finish.");
        That(Sent<FX_Create_Group>(sim, start).SelectMany(p => p.FXCreateGroup).SelectMany(g => g.FXCreateData)
            .Count(d => d.BindNetID == missile.SenderNetID) == 1, "They ride the missile.");

        start = sim.Log.Count;
        That(r.TryCast(null, victim.Position3D, victim.Position3D), "Evelynn casts R.");
        sim.Run(1f);
        That(Effects(sim, start, "evelynn_r_cas.troy").Count == 1, "R bursts at the cast point.");
        That(Effects(sim, start, "Evelynn_R_tar.troy").Count == 1, "R marks the one enemy it hit.");
    }

    private static void RevealRingIsOnlyHers()
    {
        // Player 0 is an ally, player 1 is Evelynn, player 2 an enemy.
        var sim = new WireSim([("Garen", "BLUE"), ("Evelynn", "BLUE"), ("Garen", "RED")]);
        var sentTo = new List<(int User, LeaguePackets.BasePacket Packet)>();
        var server = Game.PacketServer.PacketHandlerManager;
        var record = server.PacketSink;
        server.PacketSink = (user, packet, channel) =>
        {
            sentTo.Add((user, packet));
            record!(user, packet, channel);
        };
        var eve = WireSim.Champion("Evelynn");
        WireSim.Place(eve, Spot);
        var enemy = Dummy("Garen", Spot + new Vector2(4000, 0));
        WireSim.Place(WireSim.Champion("Garen"), Spot + new Vector2(200, 0));
        uint hash = HashFunctions.HashString("evelynn_ring_green.troy");
        List<(int User, uint Id)> Rings(int from) => sentTo.Skip(from)
            .Where(s => s.Packet is FX_Create_Group)
            .SelectMany(s => ((FX_Create_Group)s.Packet).FXCreateGroup.Where(g => g.EffectNameHash == hash)
                .SelectMany(g => g.FXCreateData).Select(d => (s.User, d.NetAssignedNetID)))
            .ToList();
        bool Killed(uint id) => sentTo.Any(s => s.Packet is FX_Kill k && k.NetID == id);

        sim.RunUntil(() => eve.HasBuff("EvelynnStealthMarker"), limit: 10);
        sim.Run(1);
        var rings = Rings(0);
        That(rings.Count == 1 && rings[0].User == 1, $"One ring, sent to her player only ({string.Join(",", rings.Select(x => x.User))}).");

        WireSim.Place(enemy, Spot + new Vector2(500, 0));
        sim.Run(1);
        That(Killed(rings[0].Id), "An enemy champion within 600 removes the ring.");

        int from = sentTo.Count;
        WireSim.Place(enemy, Spot + new Vector2(4000, 0));
        sim.Run(1);
        rings = Rings(from);
        That(rings.Count == 1 && rings[0].User == 1, "The ring is back once she is hidden again.");
        eve.Die(new Chronobreak.GameServer.GameObjects.AttackableUnits.DeathData
        {
            Unit = eve, Killer = enemy, DieType = DieType.MINION_DIE, DamageType = DamageType.DAMAGE_TYPE_TRUE,
            DamageSource = DamageSource.DAMAGE_SOURCE_INTERNALRAW
        });
        sim.Run(0.5f);
        That(Killed(rings[0].Id), "Death removes the ring.");
    }

    private static void PlayfulPlaysItsPhases()
    {
        var sim = new WireSim([("Fizz", "BLUE"), ("Garen", "RED")]);
        var fizz = WireSim.Champion("Fizz");
        WireSim.Learn(fizz, 2);
        Dummy("Garen", Spot + new Vector2(3000, 0));
        foreach (bool recast in new[] { false, true })
        {
            WireSim.Place(fizz, Spot);
            fizz.Spells[2].SetCooldown(0);
            fizz.Stats.CurrentMana = fizz.Stats.ManaPoints.Total;
            sim.Run(0.5f);
            int start = sim.Log.Count;
            var to = Ground(Spot + new Vector2(300, 0));
            That(fizz.Spells[2].TryCast(null, to, to), "Fizz casts E.");
            sim.Run(0.5f);
            // The packet holds the live table, so read it while he is still up there.
            var perched = Sent<S2C_SetAnimStates>(sim, start).Last(p => p.SenderNetID == fizz.NetId);
            That(perched.AnimationOverrides.GetValueOrDefault("Idle1") == "Spell3b", "Spell3b is the idle while he is perched.");
            if (recast)
            {
                var back = Ground(Spot + new Vector2(300, 200));
                That(fizz.Spells[2].TryCast(null, back, back), "Fizz recasts E.");
            }
            sim.Run(2f);
            var played = string.Join(",", Animations(sim, start, fizz));
            That(played == (recast ? "Spell3a,Spell3d" : "Spell3a,Spell3c"), $"Playful's clips: {played}.");
            That(Sent<S2C_SetAnimStates>(sim, start).Count(p => p.SenderNetID == fizz.NetId) == 2 &&
                 perched.AnimationOverrides.Count == 0, "The idle is given back when he comes down.");

            // The cooldown the client shows ends as the whole one, never as the recast's placeholder.
            var shown = Sent<CHAR_SetCooldown>(sim, start).Where(p => p.SenderNetID == fizz.NetId && p.Slot == 2).Last();
            float left = fizz.Spells[2].CurrentCooldown;
            That(fizz.Spells[2].SpellName == "FizzJump" && left > 10, "E is back on its own cooldown.");
            That(shown.Cooldown > 10 && shown.Cooldown - left < 3, $"Client told {shown.Cooldown:0.0}, server holds {left:0.0}.");
        }
    }
}
