using Chronobreak.GameServer.Scripting.CSharp;
using static Check;

internal static class DecisionTests
{
    public static void Run()
    {
        var board = new ActionBoard();
        var farm = new Proposal(BotAction.Farm, 30, "cannon");
        var ward = new Proposal(BotAction.Ward, 45, "river", Point: new(1, 2), Rule: Interruption.Commit);
        var rotate = new Proposal(BotAction.Rotate, 47, "defend");
        var recall = new Proposal(BotAction.Recall, 75, "spend");
        var fight = new Proposal(BotAction.Combat, 85, "trade");
        var protect = new Proposal(BotAction.Protect, 10, "peel", Rule: Interruption.Urgent);
        void Expect(float now, Proposal expected, params Proposal[] offers)
        {
            board.Begin(now);
            foreach (var p in offers) board.Offer(p);
            That(board.Next(out var best) && best == expected, $"selected {expected.Action}");
            var trace = new List<string>();
            board.Accept(best, (_, why) => trace.Add(why));
            That(trace.Count == offers.Length && trace.Count(s => s == "selected") == 1
                && !board.Next(out _), "exactly one winner and all rejections traced");
        }
        Expect(1, ward, farm, ward);
        Expect(1.1f, ward, rotate, ward);
        Expect(1.2f, rotate, rotate, ward with { Point = new(5, 6) });
        Expect(2, ward, ward);
        Expect(3, rotate, ward, rotate);
        Expect(4, recall, farm, rotate, recall);
        Expect(5, fight, ward, recall, fight);
        Expect(6, protect, protect, fight, rotate, ward, farm);
        board.Begin(7);
        board.Offer(ward);
        board.Offer(farm);
        That(board.Next(out var first) && first == ward && board.Next(out var alternative)
            && alternative == farm, "a ward without a safe cell yields to farming");
    }
}
