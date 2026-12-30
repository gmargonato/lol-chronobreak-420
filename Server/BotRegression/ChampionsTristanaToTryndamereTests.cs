using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static ChampionsPantheonToVayneTests;
using static Check;

/// <summary>Playtest notes of Tristana, Trundle and Tryndamere: animations and the effects each team is sent.</summary>
internal static class ChampionsTristanaToTryndamereTests
{
    public static void Run()
    {
        TryndamereSpins();
        TryndamereMocks();
        TryndamereRages();
        TryndamereCannotDie();
        TryndamereBurnsWithFury();
        TristanaJumps();
        TristanaMarksHerTarget();
        TrundleFreezesTheGround();
        TrundleRaisesHisPillar();
    }

    private static bool Animated(WireSim sim, int from, Champion hero, string name) =>
        Sent<S2C_PlayAnimation>(sim, from).Count(p => p.SenderNetID == hero.NetId && p.AnimationName == name && p.SpeedRatio == 1) == 1
        && Sent<S2C_StopAnimation>(sim, from).Any(p => p.SenderNetID == hero.NetId && p.AnimationName == name);

    private static void TryndamereSpins()
    {
        var (sim, trynd, _) = Duel("Tryndamere", 3000);
        var e = Ready(sim, trynd, 2);
        int start = sim.Log.Count;
        That(e.TryCast(null, Ground(500), Ground(500)), "Tryndamere casts E.");
        sim.Run(2);
        That(Animated(sim, start, trynd, "Spell3"), "He spins while he dashes, and stops.");
        var slash = Effects(sim, start, "Slash");
        That(slash.Count == 1 && Killed(sim, slash[0].NetAssignedNetID), "The slash shows once and ends.");
    }

    private static void TryndamereMocks()
    {
        foreach (bool away in new[] { true, false })
        {
            var (sim, trynd, enemy) = Duel("Tryndamere", 300);
            var w = Ready(sim, trynd, 1);
            enemy.FaceDirection(new Vector3(away ? 1 : -1, 0, 0));
            That(w.TryCast(trynd, trynd.Position3D, trynd.Position3D), "Tryndamere casts W.");
            sim.Run(0.6f);
            That(enemy.HasBuff("MockingShoutSlow") == away, $"Only an enemy facing away is a chicken (away: {away}).");
        }
    }

    private static void TryndamereBurnsWithFury()
    {
        const string Flame = "Tryndamere_Base_BloodLust_Flame";
        var (sim, trynd, enemy) = Duel("Tryndamere", 150);
        That(Effects(sim, 0, Flame).Count == 0, "No sparks without Fury.");
        var q = WireSim.Learn(trynd, 0);
        trynd.Stats.CurrentMana = 0; // learning fills it
        sim.Run(0.1f);
        WireSim.Attack(trynd, enemy);
        sim.RunUntil(() => trynd.Stats.CurrentMana >= 15, 10);
        WireSim.Stop(trynd);
        sim.Run(0.3f);
        var sparks = Effects(sim, 0, Flame);
        That(sparks.Count == 1 && !Killed(sim, sparks[0].NetAssignedNetID), $"Sparks once, from his first hits on ({sparks.Count}).");
        That(q.TryCast(trynd, trynd.Position3D, trynd.Position3D), "Tryndamere casts Q.");
        sim.Run(0.5f);
        That(Killed(sim, sparks[0].NetAssignedNetID), "Q spends the Fury and ends them.");
        trynd.Stats.CurrentMana = 10;
        sim.Run(0.3f);
        sparks = Effects(sim, 0, Flame);
        That(sparks.Count == 2 && !Killed(sim, sparks[1].NetAssignedNetID), "New Fury, new sparks.");
        sim.RunUntil(() => trynd.Stats.CurrentMana < 3, 14);
        sim.Run(0.2f);
        That(Killed(sim, sparks[1].NetAssignedNetID), "They end when the Fury drains away.");
        trynd.Stats.CurrentMana = 50;
        sim.Run(0.3f);
        trynd.TakeDamage(enemy, 99999, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK);
        sim.Run(0.3f);
        sparks = Effects(sim, 0, Flame);
        That(trynd.Stats.IsDead && sparks.Count == 3 && Killed(sim, sparks[2].NetAssignedNetID), "And when he dies.");
    }

    private static void TryndamereCannotDie()
    {
        var (sim, trynd, enemy) = Duel("Tryndamere", 150);
        int start = sim.Log.Count;
        That(Ready(sim, trynd, 0).TryCast(trynd, trynd.Position3D, trynd.Position3D), "Tryndamere casts Q.");
        sim.Run(1);
        That(Effects(sim, start, "Tryndamere_Heal").Count == 1 && Effects(sim, 0, "Tryndamere_Base_BloodLust_Flame").All(f => Killed(sim, f.NetAssignedNetID)), "Q heals, and leaves no sparks behind.");
        That(Ready(sim, trynd, 3).TryCast(trynd, trynd.Position3D, trynd.Position3D), "Tryndamere casts R.");
        sim.Run(0.3f);
        start = sim.Log.Count;
        trynd.TakeDamage(enemy, 10, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK);
        That(Sent<DisplayFloatingText>(sim, start).Count == 0, "No text for a hit he survives.");
        for (int i = 0; i < 3; i++) trynd.TakeDamage(enemy, 99999, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK);
        That(!trynd.Stats.IsDead && Sent<DisplayFloatingText>(sim, start).Count == 1, "Saved, and told once.");
    }

    private static void TryndamereRages()
    {
        var (sim, trynd, _) = Duel("Tryndamere", 3000);
        var r = Ready(sim, trynd, 3);
        int start = sim.Log.Count;
        That(r.TryCast(trynd, trynd.Position3D, trynd.Position3D), "Tryndamere casts R.");
        sim.Run(0.5f);
        var rage = Effects(sim, start, "UndyingRage_buf").Concat(Effects(sim, start, "UndyingRage_glow")).ToList();
        That(trynd.HasBuff("UndyingRage"), "He rages.");
        sim.RunUntil(() => !trynd.HasBuff("UndyingRage"), 8);
        sim.Run(0.2f);
        That(rage.Count == 3 && rage.All(f => Killed(sim, f.NetAssignedNetID)), $"Every rage effect ends with the rage ({rage.Count}).");
    }

    private static void TristanaJumps()
    {
        var (sim, tristana, enemy) = Duel("Tristana", 550);
        var w = Ready(sim, tristana, 1);
        float health = enemy.Stats.CurrentHealth;
        int start = sim.Log.Count;
        That(w.TryCast(null, Ground(450), Ground(450)), "Tristana casts W.");
        sim.RunUntil(() => Effects(sim, start, "tristana_rocketJump_land").Count > 0, 3);
        sim.Run(0.5f);
        var land = Effects(sim, start, "tristana_rocketJump_land");
        That(land.Count == 1 && !Killed(sim, land[0].NetAssignedNetID), "The landing shows once and is not cut off.");
        That(Animated(sim, start, tristana, "Spell2"), "She plays the jump, and stops it.");
        That(enemy.Stats.CurrentHealth < health && enemy.HasBuff("RocketJumpSlow"), "The landing hurts and slows.");
    }

    private static void TristanaMarksHerTarget()
    {
        var (sim, tristana, enemy) = Duel("Tristana", 400);
        var e = Ready(sim, tristana, 2);
        int start = sim.Log.Count;
        That(e.TryCast(enemy, enemy.Position3D, enemy.Position3D), "Tristana casts E.");
        sim.RunUntil(() => Effects(sim, start, "ExplosiveShot_buf").Count > 0, 3);
        var mark = Effects(sim, start, "ExplosiveShot_buf");
        That(mark.Count == 1 && mark[0].BindNetID == enemy.NetId, "The mark is over the enemy.");
        sim.Run(6);
        That(Killed(sim, mark[0].NetAssignedNetID), "The mark ends with the burn.");
    }

    /// <summary>Trundle as an ally or as an enemy of the player whose packets are logged.</summary>
    private static (WireSim Sim, Champion Trundle) TrundleSeen(bool ally)
    {
        var sim = ally ? new WireSim([("Trundle", "BLUE"), ("Garen", "RED")]) : new WireSim([("Garen", "BLUE"), ("Trundle", "RED")]);
        var trundle = WireSim.Champion("Trundle", ally ? TeamId.TEAM_ORDER : TeamId.TEAM_CHAOS);
        var garen = WireSim.Champion("Garen", ally ? TeamId.TEAM_CHAOS : TeamId.TEAM_ORDER);
        WireSim.MakeDummy(garen);
        WireSim.Place(trundle, Spot);
        WireSim.Place(garen, Spot + new Vector2(700, 0));
        sim.Run(0.5f);
        return (sim, trundle);
    }

    private static void TrundleShows(int slot, string what, string mine, string theirs, float duration)
    {
        foreach (bool ally in new[] { true, false })
        {
            var (sim, trundle) = TrundleSeen(ally);
            var spell = Ready(sim, trundle, slot);
            int start = sim.Log.Count;
            That(spell.TryCast(null, Ground(300), Ground(300)), $"Trundle casts {what}.");
            sim.Run(1);
            var seen = Effects(sim, start, what).Concat(Effects(sim, start, ally ? mine : theirs)).ToList();
            That(seen.Count == 2 && seen.All(f => f.BindNetID == 0), $"{what} and its ring are on the ground (ally: {ally}, {seen.Count}).");
            That(Effects(sim, start, ally ? theirs : mine).Count == 0, "The ring of the other team is not shown.");
            sim.Run(duration);
            That(seen.All(f => Killed(sim, f.NetAssignedNetID)), $"They end with {what}.");
        }
    }

    private static void TrundleFreezesTheGround() => TrundleShows(1, "Trundle_W_ground", "Trundle_W_Green_Ring", "Trundle_W_Red_Ring", 8.5f);

    private static void TrundleRaisesHisPillar() => TrundleShows(2, "Trundle_Base_E_PlagueBlock", "Trundle_E_green", "Trundle_E_red", 6.5f);
}
