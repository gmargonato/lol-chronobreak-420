using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerCore.Enums;
using static Check;

/// <summary>Fear, taunt and charm on champions, whose AI script does not handle them.</summary>
internal static class ForcedMovementTests
{
    private static readonly Vector2 Spot = new(6900, 6900);

    private static WireSim sim = null!;
    private static Champion victim = null!;
    private static Champion source = null!;

    public static void Run()
    {
        sim = new WireSim([("Ashe", "BLUE"), ("Garen", "RED")]);
        victim = WireSim.Champion("Ashe");
        source = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(source);

        FearWalksAway();
        TauntAttacksTheSource();
        CharmWalksToTheSource();
        RootedStandsStill();
        DeadSourceIsHandled();
    }

    private static float Gap => Vector2.Distance(victim.Position, source.Position);
    private static float Health => source.Stats.CurrentHealth;

    private static void Reset(float gap)
    {
        foreach (var champion in WireSim.Champions)
        {
            champion.Buffs.RemoveStacks("Fear", champion);
            champion.Buffs.RemoveStacks("Taunt", champion);
            champion.Buffs.RemoveStacks("Charm", champion);
            WireSim.Stop(champion);
        }
        WireSim.Place(source, Spot);
        WireSim.Place(victim, Spot - new Vector2(gap, 0));
        sim.Run(2);
    }

    private static void Apply(string buff, float duration) => victim.Buffs.Add(buff, duration, 1, null!, victim, source);

    /// <summary>Orders of the player or of a bot's behaviour tree, which arrive the same way.</summary>
    private static void OrderTowardsSource(float seconds)
    {
        for (int i = (int)(seconds * 60); i > 0; i--)
        {
            victim.IssueOrDelayOrder(OrderType.AttackTo, source, source.Position);
            sim.Step();
        }
    }

    private static void Recovers(string what)
    {
        var at = victim.Position;
        sim.Run(0.5f);
        That(Vector2.Distance(at, victim.Position) < 1, $"{what}: the champion stops when it ends.");
        victim.IssueOrDelayOrder(OrderType.MoveTo, null!, victim.Position - new Vector2(0, 300));
        sim.Run(0.4f);
        That(Vector2.Distance(at, victim.Position) > 50, $"{what}: orders work again.");
    }

    private static void FearWalksAway()
    {
        Reset(400);
        float health = Health;
        WireSim.Attack(victim, source);
        sim.RunUntil(() => victim.AutoAttackSpell.State == SpellState.CASTING);
        Apply("Fear", 2);
        float gap = Gap;
        OrderTowardsSource(1.5f);
        That(Gap > gap + 250, $"A feared champion walks away from the source, not from {gap:0} to {Gap:0}.");
        That(Health >= health, "A feared champion does not finish its attack.");
        sim.Run(0.6f);
        Recovers("Fear");
    }

    private static void TauntAttacksTheSource()
    {
        Reset(900);
        float health = Health;
        Apply("Taunt", 3);
        victim.IssueOrDelayOrder(OrderType.MoveTo, null!, victim.Position - new Vector2(600, 0));
        sim.Run(2.5f);
        That(Gap <= victim.GetTotalAttackRange(source) + 1 && Health < health,
            $"A taunted champion walks into range and attacks the source (gap {Gap:0}, damage {health - Health:0}).");
        sim.Run(1);
        health = Health;
        sim.Run(1);
        That(Health >= health, "The attacks end with the taunt.");
        Recovers("Taunt");
    }

    private static void CharmWalksToTheSource()
    {
        Reset(700);
        float health = Health;
        Apply("Charm", 1.5f);
        sim.Run(1);
        That(Gap < 450 && Health >= health, $"A charmed champion walks to the source without attacking, gap {Gap:0}.");
        sim.Run(0.7f);
        Recovers("Charm");
    }

    private static void RootedStandsStill()
    {
        Reset(400);
        var at = victim.Position;
        victim.SetStatus(StatusFlags.Rooted, true);
        Apply("Fear", 2);
        sim.Run(1);
        That(Vector2.Distance(at, victim.Position) < 1, "A rooted champion stands still while feared.");
        victim.SetStatus(StatusFlags.Rooted, false);
        sim.Run(0.5f);
        That(victim.Position.X < at.X - 50, "It walks away once the root is over.");
    }

    private static void DeadSourceIsHandled()
    {
        foreach (var buff in new[] { "Charm", "Taunt" })
        {
            Reset(700);
            Apply(buff, 2);
            sim.Run(0.3f);
            source.Stats.HealthPoints.FlatBonus = 0;
            source.Die(Chronobreak.GameServer.API.ApiFunctionManager.CreateDeathData(false, 0, source, victim,
                DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_RAW, 0));
            sim.Run(0.5f);
            var at = victim.Position;
            sim.Run(0.5f);
            That(source.Stats.IsDead && Vector2.Distance(at, victim.Position) < 1, $"{buff}: stands still once the source is dead.");
            source.Respawn();
            WireSim.MakeDummy(source);
        }
    }
}
