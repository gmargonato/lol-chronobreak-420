using Chronobreak.GameServer.Scripting.CSharp;
using static Check;

internal static class SeedTests
{
    public static void Run()
    {
        var bot = BotMatch.Stream(7, 101, 0);
        var replay = BotMatch.Stream(7, 101, 0);
        var other = BotMatch.Stream(7, 102, 0);
        for (int i = 0; i < 50; i++)
        {
            other.Next();
            That(bot.Next() == replay.Next(), "another bot cannot advance this stream");
        }
        That(BotMatch.Stream(7, 101, 0).Next() != BotMatch.Stream(7, 102, 0).Next(), "distinct bot streams");
        That(BotMatch.Stream(7, 101, 0).Next() != BotMatch.Stream(7, 101, 1).Next(), "distinct jungle channel");
    }
}
