using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerCore.Content;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static Check;

/// <summary>Verifies Lee Sin's Flurry passive buff name/hand bones/charges and FX_Kill cleanup for infinite-life emitters.</summary>
internal static class LeeSinFxTests
{
    private static readonly Vector2 Spot = new(6900, 6900);

    public static void Run()
    {
        var sim = new WireSim([("LeeSin", "BLUE"), ("Garen", "BLUE"), ("Garen", "RED"), ("Olaf", "RED")]);
        var lee = WireSim.Champion("LeeSin");
        var ally = WireSim.Champion("Garen", TeamId.TEAM_ORDER);
        var enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        var olaf = WireSim.Champion("Olaf", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(ally);
        WireSim.MakeDummy(enemy);
        WireSim.MakeDummy(olaf);

        var q = WireSim.Learn(lee, 0);
        var w = WireSim.Learn(lee, 1);
        var r = WireSim.Learn(lee, 3);
        var olafR = WireSim.Learn(olaf, 3);

        FlurryUsesPassiveNameHandBonesAndOneStack(sim, lee, enemy, q);
        QOneAndQTwoEmitAndKillFx(sim, lee, enemy, q);
        WOneDashEmitsAndKillsFx(sim, lee, ally, w);
        RKickEmitsAndKillsFx(sim, lee, enemy, r);
        RKickOnCcImmuneTargetDoesNotLeakFx(sim, lee, olaf, r, olafR);
    }

    private static List<(uint NetId, uint BoneHash)> CreatedFx(WireSim sim, int from, string effectName)
    {
        uint hash = HashFunctions.HashString(effectName);
        var created = new List<(uint, uint)>();
        foreach (var (_, packet) in sim.Log.Skip(from))
        {
            if (packet is not FX_Create_Group group) continue;
            foreach (var g in group.FXCreateGroup)
            {
                if (g.EffectNameHash != hash) continue;
                foreach (var d in g.FXCreateData)
                {
                    created.Add((d.NetAssignedNetID, g.BoneNameHash));
                }
            }
        }
        return created;
    }

    private static HashSet<uint> KilledFx(WireSim sim, int from)
    {
        var killed = new HashSet<uint>();
        foreach (var (_, packet) in sim.Log.Skip(from))
        {
            if (packet is FX_Kill kill) killed.Add(kill.NetID);
        }
        return killed;
    }

    private static void FlurryUsesPassiveNameHandBonesAndOneStack(
        WireSim sim, Champion lee, Champion enemy, Chronobreak.GameServer.GameObjects.SpellNS.Spell q)
    {
        WireSim.Place(lee, Spot);
        WireSim.Place(enemy, Spot + new Vector2(400, 0));
        sim.Run(0.1f);

        int start = sim.Log.Count;
        That(q.TryCast(null, enemy.Position3D, enemy.Position3D), "Lee Sin casts Q1 to trigger Flurry.");
        sim.Run(0.35f);

        That(lee.HasBuff("BlindMonkPassive"),
            $"Flurry buff must be named BlindMonkPassive. Active: [{string.Join(", ", lee.Buffs.All().Select(b => b.Name))}]");
        That(!lee.HasBuff("BlindMonkFlurry"), "Flurry buff must not use legacy name BlindMonkFlurry.");
        int stacks = lee.Buffs.Count("BlindMonkPassive", lee);
        That(stacks == 1,
            $"BlindMonkPassive should have 1 stack, not {stacks}.");

        var fx = CreatedFx(sim, start, "blindMonk_passive_buf.troy");
        uint lHand = HashFunctions.HashString("L_hand");
        uint rHand = HashFunctions.HashString("R_hand");
        That(fx.Count == 2, $"Expected 2 blindMonk_passive_buf.troy emitters, got {fx.Count}.");
        That(fx.Any(f => f.BoneHash == lHand) && fx.Any(f => f.BoneHash == rHand),
            "blindMonk_passive_buf.troy must attach to L_hand and R_hand (not bone 0).");

        // Consume both charges via basic attacks and confirm the buff drops cleanly.
        WireSim.Place(enemy, Spot + new Vector2(100, 0));
        sim.Run(0.05f);
        WireSim.Attack(lee, enemy);
        sim.RunUntil(() => !lee.HasBuff("BlindMonkPassive"), limit: 4f);
        That(!lee.HasBuff("BlindMonkPassive"), "BlindMonkPassive should be removed after 2 attacks.");
        WireSim.Stop(lee);
    }

    private static void QOneAndQTwoEmitAndKillFx(
        WireSim sim, Champion lee, Champion enemy, Chronobreak.GameServer.GameObjects.SpellNS.Spell q)
    {
        if (lee.Spells.Q.SpellName != "BlindMonkQOne")
        {
            sim.RunUntil(() => lee.Spells.Q.SpellName == "BlindMonkQOne", limit: 5f);
        }
        q = lee.Spells.Q;
        q.SetCooldown(0);
        lee.Stats.CurrentMana = lee.Stats.ManaPoints.Total;
        WireSim.Place(lee, Spot);
        WireSim.Place(enemy, Spot + new Vector2(450, 0));
        sim.Run(0.1f);

        int start = sim.Log.Count;
        That(q.TryCast(null, enemy.Position3D, enemy.Position3D), "Lee Sin casts Q1 at enemy.");
        sim.RunUntil(() => lee.Spells.Q.SpellName == "BlindMonkQTwo", limit: 2f);

        var qTar = CreatedFx(sim, start, "blindMonk_Q_tar.troy");
        That(qTar.Count > 0, "Q1 hit should emit blindMonk_Q_tar.troy.");

        var q2 = lee.Spells.Q;
        q2.SetCooldown(0);
        lee.Stats.CurrentMana = lee.Stats.ManaPoints.Total;
        That(q2.TryCast(null, enemy.Position3D, enemy.Position3D), "Lee Sin casts Q2.");
        sim.Run(1.2f);

        var qDash = CreatedFx(sim, start, "blindMonk_Q_resonatingStrike_mis.troy");
        That(qDash.Count > 0, "Q2 should emit blindMonk_Q_resonatingStrike_mis.troy.");

        var killed = KilledFx(sim, start);
        That(qTar.All(f => killed.Contains(f.NetId)), "blindMonk_Q_tar.troy must receive FX_Kill.");
        That(qDash.All(f => killed.Contains(f.NetId)), "blindMonk_Q_resonatingStrike_mis.troy must receive FX_Kill.");
    }

    private static void WOneDashEmitsAndKillsFx(
        WireSim sim, Champion lee, Champion ally, Chronobreak.GameServer.GameObjects.SpellNS.Spell w)
    {
        w.SetCooldown(0);
        lee.Stats.CurrentMana = lee.Stats.ManaPoints.Total;
        WireSim.Place(lee, Spot);
        WireSim.Place(ally, Spot + new Vector2(400, 0));
        sim.Run(0.1f);

        int start = sim.Log.Count;
        That(w.TryCast(ally, ally.Position3D, ally.Position3D), "Lee Sin casts W1 on ally.");
        sim.Run(1.0f);

        var wDash = CreatedFx(sim, start, "blindMonk_W_self_mis.troy");
        That(wDash.Count > 0, "W1 dash should emit blindMonk_W_self_mis.troy.");

        var killed = KilledFx(sim, start);
        That(wDash.All(f => killed.Contains(f.NetId)), "blindMonk_W_self_mis.troy must receive FX_Kill.");
    }

    private static void RKickEmitsAndKillsFx(
        WireSim sim, Champion lee, Champion enemy, Chronobreak.GameServer.GameObjects.SpellNS.Spell r)
    {
        r.SetCooldown(0);
        lee.Stats.CurrentMana = lee.Stats.ManaPoints.Total;
        WireSim.Place(lee, Spot);
        WireSim.Place(enemy, Spot + new Vector2(180, 0));
        sim.Run(0.1f);

        int start = sim.Log.Count;
        That(r.TryCast(enemy, enemy.Position3D, enemy.Position3D), "Lee Sin casts R on enemy.");
        sim.Run(0.35f);
        That(enemy.HasBuff("BlindMonkRKick") && !enemy.HasBuff("BlindMonkRKickKnockback"),
            "R knockback buff uses client-known name BlindMonkRKick.");
        sim.Run(1.2f);

        var rFx = CreatedFx(sim, start, "blindMonk_R_self_mis.troy");
        That(rFx.Count > 0, "R kick should emit blindMonk_R_self_mis.troy.");

        var killed = KilledFx(sim, start);
        That(rFx.All(f => killed.Contains(f.NetId)), "blindMonk_R_self_mis.troy must receive FX_Kill.");
    }

    private static void RKickOnCcImmuneTargetDoesNotLeakFx(
        WireSim sim, Champion lee, Champion olaf,
        Chronobreak.GameServer.GameObjects.SpellNS.Spell r,
        Chronobreak.GameServer.GameObjects.SpellNS.Spell olafR)
    {
        r.SetCooldown(0);
        olafR.SetCooldown(0);
        lee.Stats.CurrentMana = lee.Stats.ManaPoints.Total;
        olaf.Stats.CurrentMana = olaf.Stats.ManaPoints.Total;
        WireSim.Place(lee, Spot);
        WireSim.Place(olaf, Spot + new Vector2(180, 0));
        sim.Run(0.1f);

        That(olafR.TryCast(null, olaf.Position3D, olaf.Position3D), "Olaf activates Ragnarok (CC immunity).");
        sim.Run(0.15f);

        int start = sim.Log.Count;
        That(r.TryCast(olaf, olaf.Position3D, olaf.Position3D), "Lee Sin casts R on CC-immune Olaf.");
        sim.Run(1.2f);

        That(!olaf.HasBuff("BlindMonkRKick"), "CC-immune Olaf must not receive BlindMonkRKick knockback.");
        var rFx = CreatedFx(sim, start, "blindMonk_R_self_mis.troy");
        var killed = KilledFx(sim, start);
        That(rFx.All(f => killed.Contains(f.NetId)),
            "Casting R on a CC-immune target must not leak blindMonk_R_self_mis.troy.");
    }
}
