using System.Numerics;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Enums;
using static Check;

/// <summary>Each hit keeps its own crit or dodge, and resource bars start as they should.</summary>
internal static class WireHitTests
{
    public static void Run()
    {
        var sim = new WireSim(("Ashe", "BLUE"), ("Tryndamere", "BLUE"), ("Rumble", "BLUE"), ("Garen", "RED"));
        That(WireSim.Champion("Tryndamere").Stats.CurrentMana == 0, "Fury starts empty");
        That(WireSim.Champion("Rumble").Stats.CurrentMana == 0, "Heat starts empty");
        var ashe = WireSim.Champion("Ashe");
        That(ashe.Stats.CurrentMana >= ashe.Stats.ManaPoints.Total - 1, "Mana starts full");

        var dummy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(dummy);
        dummy.Stats.HealthRegeneration.BaseValue = 0;
        WireSim.Place(ashe, new Vector2(7400, 7400));
        WireSim.Place(dummy, ashe.Position + new Vector2(350, 350));
        sim.Run(0.2f);

        dummy.Stats.DodgeChance.PercentBonus = 1;
        dummy.Stats.CurrentHealth = 500_000;
        WireSim.Attack(ashe, dummy);
        sim.Run(1.5f);
        That(dummy.Stats.CurrentHealth >= 500_000, "A dodged attack does nothing");
        WireSim.Stop(ashe);
        sim.Run(1);
        dummy.Stats.DodgeChance.PercentBonus = 0;
        dummy.Stats.CurrentHealth = 500_000;
        dummy.TakeDamage(ashe, 100, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK);
        That(MathF.Abs(500_000 - dummy.Stats.CurrentHealth - 100) < 1, "Damage dealt later does not inherit an old dodge");
    }
}
