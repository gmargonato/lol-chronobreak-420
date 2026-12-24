using Chronobreak.GameServer.GameObjects;
using System.Numerics;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using static Check;

internal static class ParticipationTests
{
    private const TeamId Allies = TeamId.TEAM_ORDER;
    private const TeamId Enemies = TeamId.TEAM_CHAOS;

    public static void Run()
    {
        BotTeamCoordinator.Reset();
        try
        {
            RepliesAndExpiry();
            CancellationAndReset();
        }
        finally
        {
            BotTeamCoordinator.Reset();
        }
    }

    private static void RepliesAndExpiry()
    {
        var dragon = Unit<NeutralMinion>(TeamId.TEAM_NEUTRAL, 2000);
        var leader = Unit<Champion>(Allies, 2100);
        var member = Unit<Champion>(Allies, 2400);
        var absent = Unit<Champion>(Allies, 2300);
        var rival = Unit<Champion>(Enemies, 2200);

        BotTeamCoordinator.Rally(leader, dragon, false, 10f);
        var rally = BotTeamCoordinator.GetRally(Allies, 10f)!;
        That(rally.Confirmed(10f, 900f) == 1 && rally.Duty(leader, 10f) == ObjectiveDuty.Smite,
            "Only the leader confirms automatically and takes Smite");

        rally.Respond(member, true, ObjectiveDuty.Damage, 10.25f);
        rally.Respond(rival, true, ObjectiveDuty.Damage, 10.25f);
        That(rally.Committed(member, 10.25f) && rally.Duty(member, 10.25f) == ObjectiveDuty.Damage
            && !rally.Committed(absent, 10.25f) && !rally.Committed(rival, 10.25f)
            && rally.Confirmed(10.25f, 900f) == 2, "Confirmation requires the ally's reply");
        That(rally.Confirmed(10.25f, 300f) == 1, "Confirmed participants must also be within the requested radius");

        rally.Respond(member, false, ObjectiveDuty.Damage, 10.4f);
        That(rally.Duty(member, 10.4f) is null && rally.Confirmed(10.4f, 900f) == 1,
            "A decline supersedes the previous commitment");
        rally.Respond(member, true, ObjectiveDuty.Protect, 10.5f);
        BotTeamCoordinator.Rally(leader, dragon, false, 11.25f);
        rally = BotTeamCoordinator.GetRally(Allies, 11.25f)!;
        That(rally.Duty(member, 11.25f) == ObjectiveDuty.Protect && rally.Confirmed(11.25f, 900f) == 2,
            "Refreshing a rally retains the ally's reply and assigned duty");
        That(rally.Confirmed(12.1f, 900f) == 1 && rally.Duty(member, 12.1f) is null,
            "Rally refreshes the leader while the ally's earlier reply expires");

        rally.Respond(member, true, ObjectiveDuty.Vision, 12.2f);
        BotTeamCoordinator.Withdraw(member);
        That(rally.Confirmed(12.2f, 900f) == 1 && BotTeamCoordinator.GetRally(Allies, 12.2f) == rally,
            "An ally can withdraw while the leader's rally stays active");
        That(BotTeamCoordinator.GetRally(Allies, 12.8f) is null, "An unrefreshed rally expires");
    }

    private static void CancellationAndReset()
    {
        var dragon = Unit<NeutralMinion>(TeamId.TEAM_NEUTRAL, 2000);
        var baron = Unit<NeutralMinion>(TeamId.TEAM_NEUTRAL, 2200);
        var leader = Unit<Champion>(Allies, 2000);
        var ally = Unit<Champion>(Allies, 2100);
        var rival = Unit<Champion>(Enemies, 2000);
        BotTeamCoordinator.Rally(leader, dragon, false, 20f);
        BotTeamCoordinator.Rally(rival, dragon, false, 20f);
        var own = BotTeamCoordinator.GetRally(Allies, 20f)!;
        own.Respond(ally, true, ObjectiveDuty.Wave, 20f);
        That(BotTeamCoordinator.GetRally(Enemies, 20f)?.Confirmed(20f, 900f) == 1
            && own.Duty(ally, 20f) == ObjectiveDuty.Wave, "The two teams keep independent replies at the same objective");

        ally.Stats.IsDead = true;
        That(own.Confirmed(20.1f, 900f) == 1, "A dead ally is excluded despite a current reply");
        ally.Stats.IsDead = false;

        dragon.SetVisibleByTeam(Allies, false);
        That(BotTeamCoordinator.GetRally(Allies, 20.2f) is null && BotTeamCoordinator.GetRally(Enemies, 20.2f) is not null,
            "Losing team vision cancels only that team's rally");
        dragon.SetVisibleByTeam(Allies);
        That(BotTeamCoordinator.GetRally(Allies, 20.3f) is null, "Seeing the target again requires a new rally");

        BotTeamCoordinator.Rally(leader, dragon, false, 20.4f);
        BotTeamCoordinator.GetRally(Allies, 20.4f)!.Respond(ally, true, ObjectiveDuty.Damage, 20.4f);
        BotTeamCoordinator.Rally(leader, baron, true, 20.5f);
        var replacement = BotTeamCoordinator.GetRally(Allies, 20.5f)!;
        That(replacement.Target == baron && replacement.Confirmed(20.5f, 900f) == 1,
            "A different objective starts with fresh commitments");
        BotTeamCoordinator.Withdraw(leader);
        That(BotTeamCoordinator.GetRally(Allies, 20.6f) is null, "Leader withdrawal cancels the rally");

        BotTeamCoordinator.Rally(leader, baron, true, 20.7f);
        baron.Stats.IsDead = true;
        That(BotTeamCoordinator.GetRally(Allies, 20.8f) is null, "A dead objective cancels the rally");
        BotTeamCoordinator.Rally(leader, dragon, false, 20.9f);
        leader.Stats.IsDead = true;
        That(BotTeamCoordinator.GetRally(Allies, 21f) is null, "Leader death cancels the rally");
        leader.Stats.IsDead = false;
        BotTeamCoordinator.Rally(leader, dragon, false, 21.1f);
        BotTeamCoordinator.Reset();
        That(BotTeamCoordinator.GetRally(Allies, 21.1f) is null && BotTeamCoordinator.GetRally(Enemies, 21.1f) is null,
            "Match reset clears both teams' objective commitments");
    }

    private static T Unit<T>(TeamId team, float x) where T : AttackableUnit
    {
        var unit = Blank<T>();
        Set(unit, "Team", team);
        Set(unit, "Position", new Vector2(x, 2000f));
        Set(unit, "Stats", new Stats(new CharData()));
        Set(unit, "_visibleByTeam", new Dictionary<TeamId, bool> { [Allies] = true, [Enemies] = true });
        return unit;
    }
}
