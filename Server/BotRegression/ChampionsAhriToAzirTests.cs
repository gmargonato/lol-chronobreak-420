using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using GameServerCore.Content;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static Check;

/// <summary>Ahri, Amumu, Anivia, Ashe and Azir: effects sent and removed, damage, range, timing and charges.</summary>
internal static class ChampionsAhriToAzirTests
{
    private static readonly Vector2 Spot = new(6900, 6900);

    public static void Run()
    {
        Ahri();
        Amumu();
        Anivia();
        Ashe();
        Azir();
    }

    private static WireSim Sim(string champion) => new([(champion, "BLUE"), ("Garen", "RED")]);

    private static (Champion Hero, Champion Dummy) Pair(string champion)
    {
        var hero = WireSim.Champion(champion);
        var dummy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(dummy);
        WireSim.Place(hero, Spot);
        WireSim.Place(dummy, Spot + new Vector2(0, 3000));
        return (hero, dummy);
    }

    private static List<uint> Created(WireSim sim, string effect, int from = 0)
    {
        uint hash = HashFunctions.HashString(effect);
        return sim.Log.Skip(from).Select(s => s.Packet).OfType<FX_Create_Group>()
            .SelectMany(p => p.FXCreateGroup).Where(g => g.EffectNameHash == hash)
            .SelectMany(g => g.FXCreateData).Select(d => d.NetAssignedNetID).Distinct().ToList();
    }

    private static List<uint> Alive(WireSim sim, string effect, int from = 0)
    {
        var killed = sim.Log.Select(s => s.Packet).OfType<FX_Kill>().Select(k => k.NetID).ToHashSet();
        return Created(sim, effect, from).Where(id => !killed.Contains(id)).ToList();
    }

    private static void Ready(Champion hero, Spell spell)
    {
        spell.SetCooldown(0);
        hero.Stats.CurrentMana = hero.Stats.ManaPoints.Total;
    }

    private static bool Cast(Spell spell, Vector2 at)
    {
        var point = new Vector3(at.X, 0, at.Y);
        return spell.TryCast(null, point, point);
    }

    private static void Ahri()
    {
        var sim = Sim("Ahri");
        var (ahri, dummy) = Pair("Ahri");
        var q = WireSim.Learn(ahri, 0);
        sim.Run(0.5f);
        That(Alive(sim, "Ahri_Orb.troy").Count == 1, "Ahri holds one orb.");

        // Out and back over the same unit: magic damage out, true damage back.
        WireSim.Place(dummy, Spot + new Vector2(400, 0));
        sim.Run(0.1f);
        float health = dummy.Stats.CurrentHealth;
        That(Cast(q, Spot + new Vector2(880, 0)), "Ahri casts Q.");
        sim.RunUntil(() => dummy.Stats.CurrentHealth < health - 1, 2);
        That(Alive(sim, "Ahri_Orb.troy").Count == 0, "The hand is empty while the orb flies.");
        float outward = health - dummy.Stats.CurrentHealth;
        health = dummy.Stats.CurrentHealth;
        sim.Run(2.5f);
        float back = health - dummy.Stats.CurrentHealth; // less a little health regen
        float expected = q.Data.Effect1Amount[1] + ahri.Stats.AbilityPower.Total * q.Data.Coefficient;
        That(back > expected - 6 && back < expected + 1, $"The return deals {expected} true damage, dealt {back} (out {outward}).");
        That(Alive(sim, "Ahri_Orb.troy").Count == 1, "The orb is back in her hand.");

        // A unit only the returning orb reaches.
        Ready(ahri, q);
        WireSim.Place(ahri, Spot);
        WireSim.Place(dummy, Spot + new Vector2(440, 300));
        sim.Run(0.1f);
        health = dummy.Stats.CurrentHealth;
        That(Cast(q, Spot + new Vector2(880, 0)), "Ahri casts Q again.");
        sim.Run(0.55f);
        That(Math.Abs(dummy.Stats.CurrentHealth - health) < 1.5f, "The way out misses the dummy.");
        WireSim.Place(ahri, Spot + new Vector2(0, 600));
        sim.Run(3);
        back = health - dummy.Stats.CurrentHealth;
        That(back > expected - 6 && back < expected + 1, $"A hit on the way back only deals {expected}, dealt {back}.");

        ahri.TakeDamage(dummy, 100000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, false);
        sim.Run(0.5f);
        That(ahri.Stats.IsDead && Alive(sim, "Ahri_Orb.troy").Count == 0, "A dead Ahri holds no orb.");
        sim.RunUntil(() => !ahri.Stats.IsDead, 60);
        sim.Run(0.5f);
        That(Alive(sim, "Ahri_Orb.troy").Count == 1, "The orb returns when she respawns.");
    }

    private static void Amumu()
    {
        var sim = Sim("Amumu");
        var (amumu, dummy) = Pair("Amumu");
        var q = WireSim.Learn(amumu, 0);
        var away = Spot - new Vector2(800, 0);
        int Charges() => amumu.Buffs.Count("BandageToss");

        sim.Run(0.5f);
        That(Charges() == 1, $"Learning Q gives a charge, has {Charges()}.");
        sim.Run(16.2f);
        That(Charges() == 2, $"The second charge takes 16 s at rank 1, has {Charges()}.");

        Ready(amumu, q);
        float mana = amumu.Stats.CurrentMana;
        That(Cast(q, away), "First Q.");
        sim.Run(0.4f);
        That(Charges() == 1, "The first Q spends a charge.");
        That(q.CurrentCooldown is > 0.4f and <= 1f, $"1 s lockout between charges, {q.CurrentCooldown}.");
        That(!Cast(q, away), "No second Q inside the lockout.");
        sim.Run(1);
        That(Cast(q, away), "Second Q after 1 s.");
        sim.Run(0.4f);
        That(Charges() == 0, "Both charges spent.");
        That(mana - amumu.Stats.CurrentMana > 140, "Each cast costs mana.");
        That(q.CurrentCooldown is > 13 and < 15, $"An empty Q shows the time to the next charge, {q.CurrentCooldown}.");
        float wait = q.CurrentCooldown;
        sim.Run(wait - 0.2f);
        That(Charges() == 0 && !Cast(q, away), "No cast before the charge is back.");
        sim.Run(0.4f);
        That(Charges() == 1 && q.CurrentCooldown <= 0, $"One charge at a time: {Charges()}, cooldown {q.CurrentCooldown}.");
        That(Cast(q, away), "The recharged Q can be cast.");
        sim.Run(1.2f);

        var r = WireSim.Learn(amumu, 3);
        sim.Run(0.1f);
        int start = sim.Log.Count;
        That(Cast(r, amumu.Position), "Amumu casts R.");
        sim.Run(1);
        That(Alive(sim, "CurseBandages_cas1.troy", start).Count == 1, "R shows its bandages.");
        sim.Run(1.8f);
        That(Created(sim, "CurseBandages_cas1.troy", start).Count == 1
            && Alive(sim, "CurseBandages_cas1.troy", start).Count == 0, "The bandages are removed after 2 s.");
    }

    private static void Anivia()
    {
        var sim = Sim("Anivia");
        var (anivia, dummy) = Pair("Anivia");
        var w = WireSim.Learn(anivia, 1);
        sim.Run(0.1f);
        float FarthestWalk()
        {
            WireSim.Place(dummy, Spot + new Vector2(900, 0));
            sim.Run(0.1f);
            WireSim.MoveTo(dummy, Spot + new Vector2(300, 0));
            sim.Run(3);
            float x = dummy.Position.X - Spot.X;
            WireSim.Stop(dummy);
            return x;
        }
        float free = FarthestWalk();
        That(free < 350, $"Without a wall the walk arrives, at {free}.");

        WireSim.Place(dummy, Spot + new Vector2(0, 3000));
        sim.Run(0.1f);
        int start = sim.Log.Count;
        That(Cast(w, Spot + new Vector2(600, 0)), "Anivia casts W.");
        sim.Run(0.6f);
        var blocks = Game.ObjectManager.GetObjects().Values.OfType<Minion>().Where(m => m.Model == "AniviaIceblock").ToList();
        That(blocks.Count == 4, $"Rank 1 has 4 blocks, got {blocks.Count}.");
        That(Created(sim, "cryo_Crystalize.troy", start).Count == 4, "Every block shows ice.");
        float centre = blocks.Average(b => b.Position.Y) - Spot.Y;
        That(Math.Abs(centre) < 30, $"The wall is centred on the click, off by {centre}.");
        float walled = FarthestWalk();
        Console.WriteLine($"Anivia wall at x=600: a walk from 900 to 300 ends at {walled:0} (without wall {free:0}).");
        That(walled > 600, $"A walking unit is held at the wall, got to {walled}.");
        sim.Run(3);
        That(Alive(sim, "cryo_Crystalize.troy", start).Count == 0, "The ice is removed with the wall.");
    }

    private static void Ashe()
    {
        var sim = Sim("Ashe");
        var (ashe, _) = Pair("Ashe");
        var e = WireSim.Learn(ashe, 2);
        sim.Run(0.1f);
        SpellMissile? Hawk() => Game.ObjectManager.GetObjects().Values.OfType<SpellMissile>()
            .FirstOrDefault(m => m.SpellOrigin.SpellName == "AsheSpiritOfTheHawk" && !m.IsToRemove());

        int start = sim.Log.Count;
        That(Cast(e, Spot + new Vector2(300, 0)), "Ashe casts E.");
        sim.Run(1.5f);
        That(Hawk() != null && ashe.Spells.E.SpellName == "AsheSpiritOfTheHawkCast", "The hawk flies and E can be pressed again.");
        float early = Hawk()!.Position.X - Spot.X;
        That(early > 900, $"The hawk flies past the click, at {early}.");
        ashe.Spells.E.SetCooldown(0);
        That(Cast(ashe.Spells.E, Spot + new Vector2(300, 0)), "Ashe presses E again.");
        sim.Run(0.3f);
        That(Hawk() == null, "The recast ends the flight.");
        That(Created(sim, "Ashe_Base_E_tar_explode.troy", start).Count == 1, "One explosion at the recast.");
        That(ashe.Spells.E.SpellName == "AsheSpiritOfTheHawk", "E is the hawk again.");
        That(ashe.Spells.E.CurrentCooldown is > 55 and <= 60, $"Cooldown counted from the launch, {ashe.Spells.E.CurrentCooldown}.");

        ashe.Spells.E.SetCooldown(0);
        start = sim.Log.Count;
        That(Cast(ashe.Spells.E, Spot + new Vector2(300, 0)), "Ashe casts E once more.");
        sim.Run(1);
        float last = 0;
        sim.RunUntil(() =>
        {
            if (Hawk() is { } hawk) last = hawk.Position.X;
            return Hawk() == null;
        }, 20);
        float edge = Game.Map.NavigationGrid.MaxGridPosition.X;
        That(last > edge - 100 && last <= edge + 1, $"The hawk reaches the map edge {edge}, got {last}.");
        That(Created(sim, "Ashe_Base_E_tar_explode.troy", start).Count == 1, "It explodes at the end too.");
        That(ashe.Spells.E.SpellName == "AsheSpiritOfTheHawk", "E is the hawk again after a full flight.");
    }

    private static void Azir()
    {
        var sim = Sim("Azir");
        var (azir, dummy) = Pair("Azir");
        const string beam = "Azir_Base_BA_Beam.troy";

        WireSim.Place(dummy, Spot + new Vector2(400, 0));
        sim.Run(0.5f);
        float health = dummy.Stats.CurrentHealth;
        int start = sim.Log.Count;
        WireSim.Attack(azir, dummy);
        sim.RunUntil(() => Created(sim, beam, start).Count > 0, 2);
        int shown = sim.Tick;
        That(dummy.Stats.CurrentHealth >= health - 1, "The laser shows before the damage.");
        sim.RunUntil(() => dummy.Stats.CurrentHealth < health - 1, 2);
        That(sim.Tick - shown > 10, $"Damage still lands after the wind-up, {sim.Tick - shown} ticks later.");
        WireSim.Stop(azir);
        That(Created(sim, beam, start).Count == 1, "One laser per attack.");

        sim.Run(2);
        health = dummy.Stats.CurrentHealth;
        start = sim.Log.Count;
        WireSim.Attack(azir, dummy);
        sim.RunUntil(() => Created(sim, beam, start).Count > 0, 2);
        WireSim.MoveTo(azir, Spot - new Vector2(300, 0));
        sim.Run(0.1f);
        That(Alive(sim, beam, start).Count == 0, "A cancelled attack takes its laser away.");
        That(dummy.Stats.CurrentHealth >= health - 1, "A cancelled attack deals nothing.");
        WireSim.Stop(azir);

        That(azir.LevelUpSpell((byte)1) != null, "Azir learns W.");
        var w = azir.Spells.W;
        sim.Run(0.2f);
        That(Azir_W(azir) >= 1, "Azir has a W charge.");

        // A W refused for mana is dropped, not queued.
        WireSim.Place(azir, Spot);
        azir.Stats.CurrentMana = 0;
        w.SetCooldown(0);
        That(!Cast(w, Spot + new Vector2(300, 0)), "No mana, no W.");
        That(azir.SpellToCast == null, "The refused W is not queued.");

        // Soldier effects are removed with the soldier.
        string[] lasting =
        [
            "Azir_Base_W_SoldierIndicator.troy", "Azir_Base_W_SoldierCape.troy",
            "Azir_Base_W_WeaponGlow.troy", "Azir_base_W_Sandbib.troy",
        ];
        w.SetLevel(1);
        WireSim.Place(dummy, Spot + new Vector2(600, 0));
        sim.Run(0.1f);
        start = sim.Log.Count;
        Ready(azir, w);
        That(Cast(w, Spot + new Vector2(400, 0)), "Azir summons a soldier.");
        sim.Run(1);
        That(lasting.All(n => Alive(sim, n, start).Count > 0), "The soldier has its effects.");

        // Another spell during the wind-up of a soldier attack.
        var q = WireSim.Learn(azir, 0);
        sim.Run(0.1f);
        WireSim.Attack(azir, dummy);
        sim.RunUntil(() => azir.AutoAttackSpell.SpellName == "AzirBasicAttackSoldier" && azir.AutoAttackSpell.State == SpellState.CASTING, 3);
        That(Cast(q, Spot + new Vector2(600, 0)), "Q is accepted during a soldier attack wind-up.");
        WireSim.Stop(azir);
        sim.Run(10);
        foreach (var name in lasting)
        {
            That(Alive(sim, name, start).Count == 0, $"{name} is removed with the soldier.");
        }

        var r = WireSim.Learn(azir, 3);
        sim.Run(0.1f);
        WireSim.Place(azir, Spot);
        start = sim.Log.Count;
        That(Cast(r, Spot + new Vector2(400, 0)), "Azir casts R.");
        sim.Run(1);
        That(Created(sim, "Azir_Base_R_Ult_Cas_01.troy", start).Count == 1, "Rank 1 sand wave.");
        That(Alive(sim, "Azir_Base_R_SoldierCape.troy", start).Count == 4, "Four wall soldiers with capes.");
        // The log is what one blue player receives, so the red team's capes are counted on the server.
        int EnemyCapes() => Game.ObjectManager.GetObjects().Values.OfType<EffectEmitter>()
            .Count(f => f.Name.Equals("Azir_Base_R_SoldierCape_Enemy.troy", StringComparison.OrdinalIgnoreCase) && !f.IsToRemove());
        That(EnemyCapes() == 4, $"Enemies get their own cape, {EnemyCapes()}.");
        sim.Run(6);
        That(Alive(sim, "Azir_Base_R_SoldierCape.troy", start).Count == 0 && EnemyCapes() == 0, "The capes go with the wall.");

        // Recharge up to the rank's maximum, through real level ups.
        int[] charges = [2, 2, 3, 3, 4];
        float[] recharge = [13, 1, 11, 1, 9]; // only ranks 1, 3 and 5 add a charge
        azir.Spells.W.SetLevel(0);
        foreach (var buff in new[] { "AzirW", "AzirWRecharge" })
        {
            azir.Buffs.RemoveAllStacks(buff);
        }
        sim.Run(0.1f);
        azir.Experience.AddEXP(30000);
        for (int rank = 1; rank <= 5; rank++)
        {
            That(azir.LevelUpSpell((byte)1) != null && azir.Spells.W.Level == rank, $"W rank {rank}.");
            sim.Run(recharge[rank - 1]);
            That(Azir_W(azir) == charges[rank - 1], $"Rank {rank} holds {charges[rank - 1]} soldiers, has {Azir_W(azir)}.");
        }
    }

    private static int Azir_W(Champion azir) => azir.Buffs.Count("AzirW");
}
