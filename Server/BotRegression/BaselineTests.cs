using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using static Check;

/// <summary>The role-agnostic layer: what a spell does, how far it reaches, and stepping around obstacles.</summary>
internal static class BaselineTests
{
    private sealed class Recorder : AiScript
    {
        public readonly List<(OrderType Type, Vector2 Point)> Orders = [];
        public override bool OnOrder(OrderType type, AttackableUnit target, Vector2 position)
        {
            Orders.Add((type, position));
            return true;
        }
    }

    private sealed class Driver : GenericBot
    {
        public bool Move(float x) => IssueMoveToPositionOrder(new Vector2(x, 0));
        public void Aside(float y) => StepAside(new Vector2(0, y), 0.5f);
    }

    public static void Run()
    {
        SpellFacts();
        Sidestep();
    }

    private static void SpellFacts()
    {
        static Spell Make(float range, float shown, SpellDataFlags flags, TargetingType type = TargetingType.Target)
        {
            var spell = Blank<Spell>();
            Set(spell, "Data", new SpellData
            {
                CastRange = Enumerable.Repeat(range, 7).ToArray(),
                CastRangeDisplayOverride = shown,
                Flags = flags,
                TargetingType = type
            });
            return spell;
        }

        var allyBuff = Make(700, 0, SpellDataFlags.AffectFriends | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes);
        var consume = Make(125, 0, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions);
        var nuke = Make(550, 0, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes);
        var skillshot = Make(10000, 1050, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, TargetingType.Direction);
        That(!Call<bool>(typeof(GenericBot), "Harms", allyBuff), "An ally buff is not an attack, whatever unit kinds it lists.");
        That(Call<bool>(typeof(GenericBot), "Harms", consume) && !Call<bool>(typeof(GenericBot), "HarmsChampions", consume),
            "A minion-only execute never counts as a poke.");
        That(Call<bool>(typeof(GenericBot), "HarmsChampions", nuke), "A targeted nuke can poke champions.");
        That(Call<float>(typeof(GenericBot), "SpellReach", nuke) == 550f && Call<float>(typeof(GenericBot), "SpellReach", skillshot) == 1050f,
            "A placeholder cast range yields to the displayed range.");
    }

    private static void Sidestep()
    {
        float saved = Game.Time.GameTime;
        try
        {
            var recorder = new Recorder();
            var bot = new Driver { Owner = Blank<Champion>() };
            Set(bot.Owner, "Stats", new Stats(new CharData { BaseHp = 1000 }));
            Set(bot.Owner, "AIScript", recorder);
            Game.Time.GameTime = 1000;
            bot.Move(1000);
            bot.Aside(170);
            Game.Time.GameTime = 1300;
            bot.Move(1000);
            Game.Time.GameTime = 1600;
            bot.Move(1000);
            That(recorder.Orders.SequenceEqual(new (OrderType, Vector2)[]
            {
                (OrderType.MoveTo, new(1000, 0)), (OrderType.MoveTo, new(0, 170)), (OrderType.MoveTo, new(1000, 0))
            }), "The original walk waits for the sidestep and then resumes.");
        }
        finally { Game.Time.GameTime = saved; }
    }
}
