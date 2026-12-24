using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using static Check;

internal static class OrderTests
{
    private sealed class Recorder : AiScript
    {
        public readonly List<(OrderType Type, AttackableUnit? Target, Vector2 Point)> Orders = [];
        public override bool OnOrder(OrderType type, AttackableUnit target, Vector2 position)
        {
            Orders.Add((type, target, position));
            return true;
        }
    }

    private sealed class Driver : GenericBot
    {
        public bool Move(float x) => IssueMoveToPositionOrder(new Vector2(x, 0));
        public bool Fine(float x) => IssueMoveFine(new(x, 0));
        public bool Stop() => IssueStopOrder();
    }

    public static void Run()
    {
        float saved = Game.Time.GameTime;
        try
        {
            var recorder = new Recorder();
            var bot = new Driver { Owner = Blank<Champion>() };
            Set(bot.Owner, "Stats", new Stats(new CharData { BaseHp = 1000 }));
            Set(bot.Owner, "AIScript", recorder);
            Game.Time.GameTime = 1000;
            That(bot.Move(1000) && bot.Move(1100), "keep coarse route");
            Game.Time.GameTime = 1500;
            That(bot.Move(1100) && bot.Fine(1124) && bot.Fine(1125), "refresh then micro-adjust");
            That(bot.Stop() && bot.Stop(), "hold position");
            bot.Owner.Stats.IsDead = true;
            That(!bot.Move(900) && !bot.Fine(900), "dead bots cannot move");
            bot.Owner.Stats.IsDead = false;
            That(bot.Move(900), "resume after spawn");
            That(recorder.Orders.SequenceEqual(new (OrderType, AttackableUnit?, Vector2)[] {
                (OrderType.MoveTo, null, new(1000, 0)), (OrderType.MoveTo, null, new(1100, 0)),
                (OrderType.MoveTo, null, new(1125, 0)), (OrderType.Stop, null, default),
                (OrderType.MoveTo, null, new(900, 0))
            }), "engine order sequence, targets and positions");
        }
        finally { Game.Time.GameTime = saved; }
    }
}
