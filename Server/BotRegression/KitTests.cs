using Chronobreak.GameServer.Scripting.CSharp;
using static Check;

internal static class KitTests
{
    public static void Run()
    {
        var fighter = ChampionKit.For("Garen");
        var marksman = ChampionKit.For("ASHE");
        var assassin = ChampionKit.For("Katarina");
        var tank = ChampionKit.For("Malphite");
        var support = ChampionKit.For("Janna");
        var fallback = ChampionKit.For("unprofiled");
        That(fighter.Offense.SequenceEqual([3,0,2]) && !fighter.CanInitiate(3,.7f,1,false)
            && fighter.CanInitiate(3,.25f,0,false), "fighter saves execute and shield");
        That(marksman.Offense[0] == 1 && !marksman.Offense.Contains(2)
            && marksman.Escape(.35f,1,0,true) && !marksman.Escape(.35f,1,1,true), "marksman needs peel");
        That(assassin.Offense.SequenceEqual([0,2,1,3]) && !assassin.CanInitiate(2,.3f,1,true)
            && assassin.CanInitiate(2,.3f,0,false), "assassin gap close respects turrets");
        That(!tank.CanInitiate(3,.6f,0,false) && tank.CanInitiate(3,.6f,1,false)
            && !tank.CanInitiate(3,.6f,1,true), "tank waits for follow-up");
        That(support.Training[0] == 2 && support.Offense.SequenceEqual([1,0])
            && !support.CanSpend(160,400,50,false) && support.CanSpend(170,400,50,false), "reserve shield mana");
        foreach (var kit in new[] {fighter, marksman, assassin, tank, support})
        {
            That(kit.OpeningBonus(kit.SpikeLevel-1,true) == 0 && kit.OpeningBonus(kit.SpikeLevel,true) > 0,
                "opening timing " + kit.Style);
            That(kit.Training.Order().SequenceEqual([0,1,2]), "all basics trainable");
        }
        That(fallback.Offense.SequenceEqual([3,0,2,1]) && fallback.Training.SequenceEqual([0,2,1])
            && !fallback.Escape(.1f,5,0,false) && fallback.OpeningBonus(10,true) == 0, "generic fallback");
    }
}
