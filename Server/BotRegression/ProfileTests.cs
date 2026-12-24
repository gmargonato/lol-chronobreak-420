using Chronobreak.GameServer.Scripting.CSharp;
using static Check;

internal static class ProfileTests
{
    public static void Run()
    {
        const int personalitySeed = 173;
        BotProfile[] profiles = Enum.GetValues<BotProfile>();
        var personalities = profiles.ToDictionary(profile => profile, profile => Personality.For(profile, new Random(personalitySeed)));
        var replays = new Dictionary<BotProfile, TradeAction[]>();
        foreach (BotProfile profile in profiles)
        {
            Personality style = personalities[profile];
            TradeAction[] normal = Replay(style, losses: 0f);
            TradeAction[] afterLosses = Replay(style, losses: 0.8f);
            That(normal.SequenceEqual(Replay(Personality.For(profile, new Random(personalitySeed)), losses: 0f)),
                $"{profile} replays the same decisions from identical inputs and seeds.");
            That(!style.Equals(Personality.For(profile, new Random(personalitySeed + 1))),
                $"{profile} varies between bots.");
            That(afterLosses.Count(action => action != TradeAction.Wait) < normal.Count(action => action != TradeAction.Wait),
                $"{profile} accepts fewer openings after losses.");
            That(afterLosses.Zip(normal).All(choices => choices.First != TradeAction.Extended || choices.Second == TradeAction.Extended),
                $"{profile} cannot extend a trade because it recently lost.");
            replays.Add(profile, normal);
        }

        That(replays.Values.Select(actions => string.Join(",", actions)).Distinct().Count() == profiles.Length,
            "Each profile produces a distinct replay for the same opportunities.");
        That(replays[BotProfile.Bully].Count(action => action != TradeAction.Wait)
            > replays[BotProfile.Conservative].Count(action => action != TradeAction.Wait),
            "Bullies accept more of the same openings than conservative bots.");
        That(replays[BotProfile.Gambler].Count(action => action == TradeAction.Extended)
            > replays[BotProfile.Playmaker].Count(action => action == TradeAction.Extended),
            "Gamblers commit to more extended exchanges than playmakers.");
        That(personalities[BotProfile.Farmer].Greed > personalities[BotProfile.Bully].Greed
            && personalities[BotProfile.Playmaker].Initiative > personalities[BotProfile.Farmer].Initiative,
            "Farmer and playmaker profiles favor farm and initiative respectively.");
    }

    private static TradeAction[] Replay(Personality style, float losses)
    {
        // Seed each opportunity separately so a wait in one replay cannot shift later rolls.
        return Enumerable.Range(0, 512)
            .Select(i => style.Choose((i % 9 - 4) * 0.15f, losses, top: i % 3 == 0, melee: i % 2 == 0,
                canCast: i % 5 != 0, rng: BotMatch.Stream(714, (uint)i, 0)))
            .ToArray();
    }
}
