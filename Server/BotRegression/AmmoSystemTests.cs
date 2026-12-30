using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static ChampionsPantheonToVayneTests;
using static Check;

/// <summary>Engine ammo system checks for every enabled ammo champion and custom charge spell.</summary>
internal static class AmmoSystemTests
{
    public static void Run()
    {
        TeemoR();
        CorkiR();
        AkaliR();
        VelkozW();
        HeimerdingerQ();
        XerathAmmoCooldowns();
    }

    private static List<S2C_AmmoUpdate> AmmoPackets(WireSim sim, int from, int slot) =>
        Sent<S2C_AmmoUpdate>(sim, from).Where(p => p.SpellSlot == slot).ToList();

    private static List<NPC_CastSpellAns> CastAnswers(WireSim sim, int from, int slot) =>
        Sent<NPC_CastSpellAns>(sim, from).Where(p => p.CastInfo.SpellSlot == slot).ToList();

    private static void TeemoR()
    {
        var (sim, teemo, enemy) = Duel("Teemo", 300);
        var r = teemo.Spells.R;
        That(r.UsesAmmo && r.MaxAmmo == 3, $"Teemo R uses ammo with max 3 (UsesAmmo={r.UsesAmmo}, Max={r.MaxAmmo}).");
        That(MathF.Abs(r.Data.AmmoRechargeTime[1] - 35f) < 0.01f
             && MathF.Abs(r.Data.AmmoRechargeTime[2] - 31f) < 0.01f
             && MathF.Abs(r.Data.AmmoRechargeTime[3] - 27f) < 0.01f,
            "Teemo R AmmoRechargeTime is 1-indexed (35/31/27).");

        int start = sim.Log.Count;
        WireSim.Learn(teemo, 3);
        sim.Run(0.1f);
        That(r.CurrentAmmo == 3, $"Teemo R starts full at 3, has {r.CurrentAmmo}.");
        That(AmmoPackets(sim, start, 3).LastOrDefault() is { CurrentAmmo: 3, MaxAmmo: 3 },
            "Learning Teemo R sends S2C_AmmoUpdate(3/3).");

        teemo.Stats.CurrentMana = teemo.Stats.ManaPoints.Total;
        for (int i = 0; i < 3; i++)
        {
            start = sim.Log.Count;
            That(r.TryCast(null, Ground(120 + i * 30), Ground(120 + i * 30)), $"Teemo R cast #{i + 1}.");
            sim.Run(0.35f);
            That(r.CurrentAmmo == 2 - i, $"Teemo R ammo after cast #{i + 1}: {r.CurrentAmmo}.");
            That(CastAnswers(sim, start, 3).LastOrDefault()?.CastInfo.AmmoUsed == 1,
                $"Teemo R cast #{i + 1} sends AmmoUsed=1 in CastInfo.");
            if (i < 2)
            {
                That(r.CurrentCooldown is > 0.3f and <= 1.05f, $"Teemo R between-cast lockout is ~1s, got {r.CurrentCooldown}.");
                That(!r.TryCast(null, Ground(150), Ground(150)), "Cannot cast during 1s lockout.");
                sim.Run(1.0f);
                teemo.Stats.CurrentMana = teemo.Stats.ManaPoints.Total;
            }
        }

        That(r.CurrentAmmo == 0, "Teemo R is empty after 3 casts.");
        That(r.CurrentCooldown > 30f && r.CurrentCooldown <= 35f, $"Empty Teemo R goes on recharge CD, got {r.CurrentCooldown}.");
        That(!r.TryCast(null, Ground(150), Ground(150)), "Teemo R cannot cast with 0 mushrooms.");

        // Recharge continues through death!
        float leftBefore = r.CurrentAmmoCooldown;
        teemo.TakeDamage(enemy, 99999, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK);
        sim.Run(2f);
        That(teemo.Stats.IsDead && r.CurrentAmmoCooldown < leftBefore - 1.5f,
            $"Teemo R recharges while dead ({leftBefore:0.0} -> {r.CurrentAmmoCooldown:0.0}).");

        sim.Run(r.CurrentAmmoCooldown + 0.3f);
        That(r.CurrentAmmo == 1 && r.CurrentCooldown <= 0f, $"Teemo R recharged 1 mushroom ({r.CurrentAmmo}, cd={r.CurrentCooldown}).");
    }

    private static void CorkiR()
    {
        var (sim, corki, _) = Duel("Corki", 500);
        var r = corki.Spells.R;
        That(r.UsesAmmo && r.MaxAmmo == 7, $"Corki R uses ammo with max 7 ({r.MaxAmmo}).");
        WireSim.Learn(corki, 3);
        sim.Run(0.2f);
        That(r.CurrentAmmo == 7, $"Corki R starts with 7 rockets, has {r.CurrentAmmo}.");

        for (int i = 0; i < 3; i++)
        {
            corki.Stats.CurrentMana = corki.Stats.ManaPoints.Total;
            int start = sim.Log.Count;
            bool shouldBeBig = i == 2;
            That(r.IconIndex == (shouldBeBig ? 1 : 0), $"Corki R icon before shot #{i + 1} is {r.IconIndex}.");
            That(r.TryCast(null, Ground(400), Ground(400)), $"Corki R shot #{i + 1}.");
            That(CastAnswers(sim, start, 3).LastOrDefault()?.CastInfo.AmmoUsed == 1,
                $"Corki R shot #{i + 1} sends AmmoUsed=1.");
            sim.Run(2.1f);
        }
        That(r.CurrentAmmo == 4, $"Corki R has 4 left after 3 shots, got {r.CurrentAmmo}.");
        That(r.IconIndex == 0, $"Corki R icon resets after Big One, got {r.IconIndex}.");
    }

    private static void AkaliR()
    {
        var (sim, akali, enemy) = Duel("Akali", 400);
        var r = akali.Spells.R;
        WireSim.Learn(akali, 3);
        sim.Run(0.2f);
        That(r.CurrentAmmo == 2 && r.MaxAmmo == 3 && r.CurrentAmmoCooldown > 25f,
            $"Akali R starts at 2/3 and recharges ({r.CurrentAmmo}/{r.MaxAmmo}, cd={r.CurrentAmmoCooldown:0.0}).");

        That(r.TryCast(enemy, enemy.Position3D, enemy.Position3D), "Akali R cast #1.");
        sim.Run(2.2f);
        That(r.TryCast(enemy, enemy.Position3D, enemy.Position3D), "Akali R cast #2.");
        sim.Run(0.2f);
        That(r.CurrentAmmo == 0 && r.CurrentCooldown > 20f,
            $"Akali R empty waits on recharge ({r.CurrentAmmo}, cd={r.CurrentCooldown:0.0}).");

        // Killing an enemy champion restores 1 charge and immediately unlocks R!
        enemy.TakeDamage(akali, 2_000_000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK);
        sim.Run(0.2f);
        That(enemy.Stats.IsDead, "Enemy Garen dummy died.");
        That(r.CurrentAmmo == 1 && r.CurrentCooldown <= 0f,
            $"Champion kill grants Akali R charge and clears wait CD ({r.CurrentAmmo}, cd={r.CurrentCooldown}).");
    }

    private static void VelkozW()
    {
        var (sim, velkoz, _) = Duel("Velkoz", 400);
        var w = velkoz.Spells.W;
        That(w.UsesAmmo && w.MaxAmmo == 2, $"Vel'Koz W uses ammo with max 2 ({w.MaxAmmo}).");
        int start = sim.Log.Count;
        WireSim.Learn(velkoz, 1);
        sim.Run(0.2f);
        That(w.CurrentAmmo == 2, $"Vel'Koz W starts full at 2, has {w.CurrentAmmo}.");
        That(AmmoPackets(sim, start, 1).LastOrDefault() is { CurrentAmmo: 2, MaxAmmo: 2 },
            "Learning Vel'Koz W sends S2C_AmmoUpdate(2/2).");

        velkoz.Stats.CurrentMana = velkoz.Stats.ManaPoints.Total;
        start = sim.Log.Count;
        That(w.TryCast(null, Ground(400), Ground(400)), "Vel'Koz W cast #1.");
        sim.Run(0.35f);
        That(w.CurrentAmmo == 1, $"Vel'Koz W has 1 left, got {w.CurrentAmmo}.");
        That(CastAnswers(sim, start, 1).LastOrDefault()?.CastInfo.AmmoUsed == 1,
            "Vel'Koz W cast #1 sends AmmoUsed=1.");
        That(AmmoPackets(sim, start, 1).Any(p => p.CurrentAmmo == 1 && p.MaxAmmo == 2),
            "Vel'Koz W cast #1 sends S2C_AmmoUpdate(1/2).");

        sim.Run(1.6f);
        velkoz.Stats.CurrentMana = velkoz.Stats.ManaPoints.Total;
        That(w.TryCast(null, Ground(400), Ground(400)), "Vel'Koz W cast #2.");
        sim.Run(0.35f);
        That(w.CurrentAmmo == 0 && w.CurrentCooldown > 14f && w.CurrentCooldown <= 18f,
            $"Vel'Koz W empty waits on ~16s recharge ({w.CurrentAmmo}, cd={w.CurrentCooldown:0.0}).");
        That(!w.TryCast(null, Ground(400), Ground(400)), "Vel'Koz W cannot cast when empty.");
    }

    private static void HeimerdingerQ()
    {
        var (sim, heimer, _) = Duel("Heimerdinger", 300);
        var q = heimer.Spells.Q;
        var r = heimer.Spells.R;
        WireSim.Learn(heimer, 0);
        WireSim.Learn(heimer, 3);
        sim.Run(0.2f);
        That(q.MaxAmmo == 1 && q.CurrentAmmo == 1, $"Heimer Q rank 1 starts 1/1 ({q.CurrentAmmo}/{q.MaxAmmo}).");

        heimer.Stats.CurrentMana = heimer.Stats.ManaPoints.Total;
        That(q.TryCast(null, Ground(200), Ground(200)), "Heimer Q spends kit.");
        sim.Run(0.4f);
        That(q.CurrentAmmo == 0 && q.CurrentCooldown > 20f, $"Heimer Q empty ({q.CurrentAmmo}, cd={q.CurrentCooldown:0.0}).");

        // UPGRADE!!! lets Q cast Apex Turret even at 0 kits!
        heimer.Stats.CurrentMana = heimer.Stats.ManaPoints.Total;
        That(r.TryCast(heimer, heimer.Position3D, heimer.Position3D), "Heimer casts R.");
        sim.Run(0.2f);
        That(q.TryCast(null, Ground(220), Ground(220)), "Heimer R+Q works with 0 kits.");
        That(q.CurrentAmmo == 0, "Heimer R+Q does not spend a kit.");

        // Rank up Q to rank 5 -> max kits becomes 3!
        for (int i = 0; i < 4; i++)
        {
            q.LevelUp();
        }
        That(q.MaxAmmo == 3, $"Heimer Q rank 5 has max 3 kits, got {q.MaxAmmo}.");
    }

    private static void XerathAmmoCooldowns()
    {
        var (sim, xerath, _) = Duel("Xerath", 500);
        var w = xerath.Spells.W;
        var e = xerath.Spells.E;
        That(w.Data.AmmoCountHiddenInUI && e.Data.AmmoCountHiddenInUI, "Xerath W & E hide ammo UI.");
        WireSim.Learn(xerath, 1);
        WireSim.Learn(xerath, 2);
        sim.Run(0.1f);

        int start = sim.Log.Count;
        xerath.Stats.CurrentMana = xerath.Stats.ManaPoints.Total;
        That(w.TryCast(null, Ground(400), Ground(400)), "Xerath casts W.");
        sim.Run(0.4f);
        That(w.CurrentCooldown is > 13f and <= 14.1f, $"Xerath W uses 14s recharge, not 1s ({w.CurrentCooldown:0.00}).");
        That(AmmoPackets(sim, start, 1).Count == 0, "Hidden-UI ammo spell W sends no S2C_AmmoUpdate.");

        start = sim.Log.Count;
        xerath.Stats.CurrentMana = xerath.Stats.ManaPoints.Total;
        That(e.TryCast(null, Ground(400), Ground(400)), "Xerath casts E.");
        sim.Run(0.4f);
        That(e.CurrentCooldown is > 12f and <= 13.1f, $"Xerath E uses 13s recharge, not 18s ({e.CurrentCooldown:0.00}).");
        That(AmmoPackets(sim, start, 2).Count == 0, "Hidden-UI ammo spell E sends no S2C_AmmoUpdate.");
    }
}
