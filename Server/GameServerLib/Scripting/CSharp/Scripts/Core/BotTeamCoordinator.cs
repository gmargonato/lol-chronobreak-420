using Chronobreak.GameServer.GameObjects;
using System.Collections.Generic;
using System.Numerics;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;

namespace Chronobreak.GameServer.Scripting.CSharp;

internal enum ObjectiveDuty { Smite, Damage, Protect, Vision, Wave }

/// <summary>
/// Shared, per-team blackboard the bots use to coordinate (invade help calls). Champion-agnostic.
/// </summary>
public static class BotTeamCoordinator
{
    /// <summary>A jungler spotted on an invade asks nearby laners to come (for a few seconds).</summary>
    public sealed record HelpCall(Champion Caller, Vector2 Position, float Until);

    private static readonly Dictionary<TeamId, HelpCall> _help = [];

    /// <summary>How long a call for help stays open (game seconds).</summary>
    public const float HelpCallDuration = 8f;

    /// <summary>Jungler: ask the team's laners near <paramref name="position"/> to come and help.</summary>
    public static void CallForHelp(Champion caller, Vector2 position, float now) =>
        _help[caller.Team] = new HelpCall(caller, position, now + HelpCallDuration);

    /// <summary>Laners: the team's open call for help, if any.</summary>
    public static HelpCall? GetHelpCall(TeamId team, float now) =>
        _help.TryGetValue(team, out var h) && now <= h.Until && !h.Caller.Stats.IsDead ? h : null;

    private static readonly Dictionary<Champion, (Vector2 Spot, float Until)> _wardTrips = [];

    internal static bool WardClaimed(Champion owner, Vector2 spot, float now)
    {
        foreach (var (bot, trip) in _wardTrips)
            if (bot != owner && bot.Team == owner.Team && !bot.Stats.IsDead && trip.Until > now
                && Vector2.Distance(trip.Spot, spot) < 900f) return true;
        return false;
    }

    internal static void ReserveWard(Champion owner, Vector2 spot, float until) =>
        _wardTrips[owner] = (spot, until);

    internal static void ReleaseWard(Champion owner) => _wardTrips.Remove(owner);

    private const float RallyDuration = 1.5f;

    internal sealed record ObjectiveCall(Champion Leader, NeutralMinion Target, bool Baron, float Until)
    {
        private readonly record struct Reply(bool Accepted, ObjectiveDuty Duty, float Until);
        private readonly Dictionary<Champion, Reply> _replies = [];

        internal void Respond(Champion member, bool accept, ObjectiveDuty duty, float now)
        {
            if (now <= Until && member.Team == Leader.Team && !member.Stats.IsDead)
                _replies[member] = new(accept, duty, now + RallyDuration);
        }

        internal int Confirmed(float now, float radius)
        {
            int count = 0;
            foreach (var member in _replies.Keys)
                if (Committed(member, now) && Vector2.Distance(member.Position, Target.Position) <= radius)
                    count++;
            return count;
        }

        internal bool Committed(Champion member, float now) => Duty(member, now).HasValue;

        internal ObjectiveDuty? Duty(Champion member, float now) =>
            now <= Until && member.Team == Leader.Team && !member.Stats.IsDead
            && _replies.TryGetValue(member, out var reply) && reply.Accepted && now <= reply.Until
                ? reply.Duty : null;

        internal void RemoveReply(Champion member) => _replies.Remove(member);
    }

    private static readonly Dictionary<TeamId, ObjectiveCall> _rallies = [];

    internal static void Rally(Champion leader, NeutralMinion monster, bool baron, float now)
    {
        var current = GetRally(leader.Team, now);
        if (leader.Stats.IsDead || !monster.IsVisibleByTeam(leader.Team) || monster.Stats.IsDead) return;

        float until = now + RallyDuration;
        var call = current is not null && current.Leader == leader && current.Target == monster && current.Baron == baron
            ? current with { Until = until }
            : new ObjectiveCall(leader, monster, baron, until);
        call.Respond(leader, true, ObjectiveDuty.Smite, now);
        _rallies[leader.Team] = call;
    }

    internal static ObjectiveCall? GetRally(TeamId team, float now)
    {
        if (!_rallies.TryGetValue(team, out var call)) return null;
        if (now <= call.Until && call.Leader.Team == team && !call.Leader.Stats.IsDead
            && call.Target.IsVisibleByTeam(team) && !call.Target.Stats.IsDead)
            return call;

        _rallies.Remove(team);
        return null;
    }

    internal static void Withdraw(Champion member)
    {
        if (!_rallies.TryGetValue(member.Team, out var call)) return;
        if (call.Leader == member) _rallies.Remove(member.Team);
        else call.RemoveReply(member);
    }

    /// <summary>Clears all state (new game).</summary>
    public static void Reset()
    {
        GenericBot.ResetPaths();
        JungleCamps.ResetGeometry();
        _help.Clear();
        _rallies.Clear();
        _wardTrips.Clear();
        TeamPlan.Reset();
    }
}
