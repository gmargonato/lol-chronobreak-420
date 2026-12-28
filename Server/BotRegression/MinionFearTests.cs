using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using GameServerCore.Enums;
using static Check;

/// <summary>A lane minion feared in the middle of an attack stops it, walks away and attacks no more.</summary>
internal static class MinionFearTests
{
    public static void Run()
    {
        var sim = new WireSim([("Fiddlesticks", "BLUE"), ("Garen", "RED")]);
        var fiddle = WireSim.Champion("Fiddlesticks");
        var far = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        var spot = new Vector2(6900, 6900);
        WireSim.Place(fiddle, new(600, 600));
        WireSim.Place(far, new(13000, 13000));
        foreach (string model in new[] { "SRU_OrderMinionMelee", "SRU_OrderMinionRanged" })
        {
            LaneMinion Make(TeamId team, string m, Vector2 at)
            {
                var minion = new LaneMinion("t" + Guid.NewGuid(), m, at, Barrack.Manager[team][0], new MinionData(), 0, 1);
                Game.ObjectManager.AddObject(minion);
                return minion;
            }
            var mine = Make(TeamId.TEAM_ORDER, model, spot);
            var foe = Make(TeamId.TEAM_CHAOS, "SRU_ChaosMinionMelee", spot + new Vector2(150, 0));
            sim.Step();
            WireSim.Place(mine, spot);
            WireSim.Place(foe, spot + new Vector2(120, 0));
            foe.Stats.HealthPoints.FlatBonus = 100000;
            foe.Stats.CurrentHealth = foe.Stats.HealthPoints.Total;
            mine.Stats.HealthPoints.FlatBonus = 100000;
            mine.Stats.CurrentHealth = mine.Stats.HealthPoints.Total;
            sim.RunUntil(() => mine.AutoAttackSpell.State == SpellState.CASTING && mine.TargetUnit == foe);
            sim.Run(0.05f);
            float health = foe.Stats.CurrentHealth;
            var at = mine.Position;
            int start = sim.Log.Count;
            mine.Buffs.Add("Fear", 2, 1, null!, mine, fiddle);
            sim.Run(1.9f);
            var sent = sim.About(mine, start);
            That(health >= foe.Stats.CurrentHealth, $"{model}: the attack under way does no damage.\n{sim.Dump(mine, start)}");
            That(mine.GetAIState() == AIState.AI_FEARED && Vector2.Distance(at, mine.Position) > 250
                && sent.Any(p => p.Kind.StartsWith("InstantStop")) && !sent.Any(p => p.Kind.StartsWith("Basic_Attack")),
                $"{model}: the client is told to stop the attack and gets no new one while the minion walks away.\n{sim.Dump(mine, start)}");
            mine.SetToRemove();
            foe.SetToRemove();
            sim.Run(0.2f);
        }
    }
}
