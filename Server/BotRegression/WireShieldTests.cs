using System.Numerics;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Enums;
using static Check;

/// <summary>A spell shield blocks the spell that breaks it, and ignores summoner spells.</summary>
internal static class WireShieldTests
{
    public static void Run()
    {
        var sim = new WireSim(("Vladimir", "BLUE"), ("Sivir", "RED"));
        var vladimir = WireSim.Champion("Vladimir");
        var sivir = WireSim.Champion("Sivir", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(sivir);
        WireSim.Place(vladimir, new Vector2(7400, 7400));
        WireSim.Place(sivir, vladimir.Position + new Vector2(300, 300));
        sim.Run(0.2f);

        // Vladimir's script never breaks shields itself: only the engine does.
        var transfusion = WireSim.Learn(vladimir, 0);
        var ignite = vladimir.Spells[(int)SpellSlotType.SummonerSpellSlots];

        float Hit(Spell spell, float seconds)
        {
            sivir.Stats.HealthRegeneration.BaseValue = 0;
            sivir.Stats.CurrentHealth = 500_000;
            spell.SetCooldown(0);
            spell.TryCast(sivir, sivir.Position3D, sivir.Position3D);
            sim.Run(seconds);
            return 500_000 - sivir.Stats.CurrentHealth;
        }
        void Shield()
        {
            WireSim.Learn(sivir, 2).TryCast(null, sivir.Position3D, sivir.Position3D);
            sim.Run(0.1f);
        }
        bool Shielded() => Chronobreak.GameServer.Scripting.Lua.Functions.SpellBuffCount(sivir, "SpellShield", null) > 0;

        Shield();
        That(Shielded(), "Sivir's shield is up");
        That(Hit(transfusion, 1.2f) <= 0, "A shield blocks the damage of the spell that breaks it");
        That(!Shielded(), "Blocking a spell uses up the shield");
        That(Hit(transfusion, 1.2f) > 50, "The next spell hurts again");
        Shield();
        That(Hit(ignite, 1.2f) > 0 && Shielded(), "Ignite goes through a shield and leaves it up");
    }
}
