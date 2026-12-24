using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.Scripting.CSharp;
using static Check;

internal static class ReactionTests
{
    public static void Run()
    {
        var bot = new GenericBot();
        var reactions = new GenericBot.Reactions(bot);
        var enemy = Blank<Champion>();
        foreach (int level in new[] { 0, 1, 2 })
        {
            var skill = BotSkill.For(level);
            Set(bot, "_skill", skill);
            reactions.Observe([enemy], 10f);
            That(reactions.Ready(enemy, 10f) == (skill.ReactionSeconds == 0), "skill reaction delay");
            That(reactions.Ready(enemy, 11f), "react after delay");
            reactions.Observe([], 12f);
            reactions.Observe([enemy], 13f);
            That(reactions.Ready(enemy, 13f) == (skill.ReactionSeconds == 0), "fog resets reaction");
            reactions.Reset();
        }
        Vector2 end = new(600, 0), position = new(300, 0);
        That(GenericBot.Reactions.Sidestep(default, end, position, 100, true) == new Vector2(300, 170), "exit incoming line");
        That(GenericBot.Reactions.Sidestep(default, end, position, 100, false) == null, "area ends beyond bot");
        That(GenericBot.Reactions.Sidestep(default, end, new(-200, 0), 100, true) == null, "line faces away");
    }
}
