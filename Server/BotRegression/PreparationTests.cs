using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.Scripting.CSharp;
using static Check;

internal static class PreparationTests
{
    public static void Run()
    {
        var pit = new Vector2(5000f, 6000f);
        var nearCamp = pit + new Vector2(300f, 0f);
        var farCamp = pit - new Vector2(1900f, 0f);
        float nearBonus = GenericBot.Jungle.ObjectiveCampBonus(pit, nearCamp);
        float farBonus = GenericBot.Jungle.ObjectiveCampBonus(pit, farCamp);
        That(GenericBot.Jungle.ObjectiveCampBonus(null, nearCamp) == 0f,
            "Without a scheduled objective, camp routing keeps its normal score.");
        That(GenericBot.Jungle.ObjectiveCampBonus(pit, pit + new Vector2(2500f, 0f)) == 0f,
            "Distant camps receive no objective preparation bonus.");
        That(0.95f + nearBonus > 1.05f + farBonus,
            "A scheduled objective can favor a similarly valuable camp near its pit.");
        That(0.8f + nearBonus < 1.2f + farBonus,
            "A much better camp keeps priority even during objective preparation.");

        var lane = new GenericBot.LaneView
        {
            Path = [new(0, 1000), new(3000, 1000)],
            PathLength = [0f, 3000f],
            AllyFront = 1300f,
            EnemyFront = 1450f
        };
        That(GenericBot.Farming.CanPrepareWave(lane, GenericBot.LaneStance.Neutral, 0f, 0.5f),
            "An uncontested, balanced pair of waves is safe to advance for an objective.");
        That(!GenericBot.Farming.CanPrepareWave(lane, GenericBot.LaneStance.Passive, 0f, 0.5f)
            && !GenericBot.Farming.CanPrepareWave(lane, GenericBot.LaneStance.Flee, 0f, 0.5f)
            && !GenericBot.Farming.CanPrepareWave(lane, GenericBot.LaneStance.Neutral, 0.5f, 0.5f)
            && !GenericBot.Farming.CanPrepareWave(lane, GenericBot.LaneStance.Neutral, 0.2f, 0.1f),
            "Passive play, retreat and dangerous lanes preserve the usual wave behavior.");
        lane.Enemies.Add(Blank<Champion>());
        That(!GenericBot.Farming.CanPrepareWave(lane, GenericBot.LaneStance.Aggressive, 0f, 0.5f),
            "A visible lane opponent blocks an objective preparation push.");
        lane.Enemies.Clear();
        lane.WaveBalance = -1f;
        That(!GenericBot.Farming.CanPrepareWave(lane, GenericBot.LaneStance.Neutral, 0f, 0.5f),
            "A losing wave stays with the ordinary wave plan.");
        lane.WaveBalance = 1f;
        lane.AllyFront = -1f;
        That(!GenericBot.Farming.CanPrepareWave(lane, GenericBot.LaneStance.Aggressive, 0f, 0.5f),
            "An absent allied wave blocks objective preparation.");
    }
}
