using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using static Check;

internal static class MemoryTests
{
    public static void Run()
    {
        var memory = new BotMemory();
        var owner = Blank<Champion>();
        var enemy = Blank<Champion>();
        Set(owner, "Team", TeamId.TEAM_ORDER);
        Set(enemy, "Team", TeamId.TEAM_CHAOS);
        Set(enemy, "Stats", new Stats(new CharData()));
        Set(enemy, "_visibleByTeam", new Dictionary<TeamId, bool> { [owner.Team] = true });
        Set(enemy, "Spells", new SpellInventory(enemy));
        enemy.BotRole = BotRole.Jungle;
        enemy.TargetUnit = owner;
        int slot = (int)SpellSlotType.SummonerSpellSlots;
        var spell = Blank<Spell>();
        enemy.Spells[slot] = spell;
        memory.Observe(owner, enemy, 10);
        memory.Observe(owner, enemy, 10.1f);
        That(memory.ApproachRisk(default, 10.1f) <= .45f, "no per-frame amplification");
        enemy.SetVisibleByTeam(owner.Team, false);
        spell.State = SpellState.COOLDOWN;
        memory.Observe(owner, enemy, 10.2f);
        enemy.SetVisibleByTeam(owner.Team);
        memory.Observe(owner, enemy, 10.3f);
        That(memory.CastConfidence(enemy, slot, 10.3f) == 0, "no reconstructed hidden cast");
        spell.State = SpellState.READY;
        memory.Observe(owner, enemy, 11);
        spell.State = SpellState.COOLDOWN;
        spell.CurrentCooldown = 60;
        memory.Observe(owner, enemy, 11.1f);
        That(memory.CastConfidence(enemy, slot, 11.1f) == 1 && memory.CastConfidence(enemy, slot, 41) < .51f,
            "observed summoner confidence decays");
        enemy.TargetUnit = null;
        memory.Observe(owner, enemy, 39);
        enemy.TargetUnit = owner;
        memory.Observe(owner, enemy, 40);
        That(memory.ApproachRisk(default, 40) > .6f && memory.Pressure(enemy, 40) > .35f,
            "repeated ganks cross the invasion veto and increase trade caution");
        That(memory.ApproachRisk(new Vector2(3000, 0), 40) == 0, "risk stays local");
        enemy.SetVisibleByTeam(owner.Team, false);
        Set(enemy, "Position", new Vector2(3000, 0));
        memory.Observe(owner, enemy, 60);
        That(memory.Sightings[enemy].Time == 40 && memory.ApproachRisk(enemy.Position, 60) == 0, "no hidden update");
        That(memory.ApproachRisk(default, 240) == 0 && memory.Pressure(enemy, 240) == 0
            && memory.CastConfidence(enemy, slot, 240) == 0, "old evidence expires");
        That(new BotMemory().ApproachRisk(default, 40) == 0, "a fresh match forgets ambushes");
    }
}
