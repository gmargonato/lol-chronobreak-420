using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Chronobreak.GameServer.GameObjects;
using GameServerCore.Enums;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>Public opening schedule and witnessed deaths. Never consult a hidden monster's
/// state or the engine's respawn clock to decide whether to prepare.</summary>
internal static class ObjectiveSchedule
{
    private static readonly Dictionary<(TeamId, int), float> Respawns = [];
    internal static void Reset() => Respawns.Clear();

    internal static void WitnessDeath(NeutralMinion target, float now)
    {
        if (target.Camp is not { } camp || JungleCamps.Kind(camp) != JungleCampKind.Epic) return;
        foreach (var team in new[] { TeamId.TEAM_ORDER, TeamId.TEAM_CHAOS })
            if (target.IsVisibleByTeam(team))
                Respawns[(team, camp.CampIndex)] = now + JungleCamps.RespawnSeconds(camp);
    }

    internal static ObjectiveDuty Assignment(BotRole role, bool preparing, bool leader = false) =>
        leader || role == BotRole.Jungle ? ObjectiveDuty.Smite :
        role == BotRole.Support ? (preparing ? ObjectiveDuty.Vision : ObjectiveDuty.Protect) :
        preparing ? ObjectiveDuty.Wave : ObjectiveDuty.Damage;

    /// <summary>When the team may expect this objective: the public first spawn, or a death it saw plus the respawn time.</summary>
    internal static float? SpawnAt(TeamId team, int index)
    {
        if (Respawns.TryGetValue((team, index), out float at)) return at;
        var pacing = Game.Config?.Pacing ?? PacingConfig.Default;
        return index switch { 6 => pacing.FirstDragonSeconds ?? 150, 12 => pacing.FirstBaronSeconds ?? 1200, _ => null };
    }

    /// <summary>The next public spawn still ahead, for either team.</summary>
    internal static float? SpawnAt(int index, float now)
    {
        float? at = SpawnAt(TeamId.TEAM_ORDER, index);
        return at > now ? at : null;
    }

    internal static bool Due(TeamId team, int index, float now, PacingConfig pacing, float defaultBaronSeconds = 1200)
    {
        // Map 11 default: Baron spawns at 100s initial delay + 1100s = 1200s (20:00). (Map 1 is disabled.)
        float spawn = Respawns.GetValueOrDefault((team, index), index switch
        {
            6 => pacing.FirstDragonSeconds ?? 150,
            12 => pacing.FirstBaronSeconds ?? defaultBaronSeconds,
            _ => -1
        });
        return spawn - now is > 0 and <= 40;
    }
}

public partial class GenericBot
{
    internal Vector2? PreparingPit(float now)
    {
        // Map 1 (old Summoner's Rift) is disabled; only Map 11 is active.
        if (Game.Map.Id != 11 || _voluntaryRecall || HealthRatio(Owner) < .55f
            || _trading.Stance is LaneStance.Flee or LaneStance.AllIn || _trading.Danger >= BotSettings.Current.DangerLimit
            || (Owner.BotRole == BotRole.Jungle && !_jungle.FirstClearDone)
            || _lane is { EnemyFront: >= 0 } lane && lane.EnemyFront < lane.AllyTurretProgress + 1100) return null;

        var pacing = Game.Config?.Pacing ?? PacingConfig.Default;
        float defaultBaron = Game.Map.Id == 11 ? 1200 : 900;
        if (!ObjectiveSchedule.Due(Owner.Team, 6, now, pacing, defaultBaron)
            && !ObjectiveSchedule.Due(Owner.Team, 12, now, pacing, defaultBaron)) return null;
        foreach (var camp in JungleCamps.AllCamps())
        {
            if (JungleCamps.Kind(camp) != JungleCampKind.Epic
                || !ObjectiveSchedule.Due(Owner.Team, camp.CampIndex, now, pacing, defaultBaron)
                || Vector2.Distance(Owner.Position, camp.Position) > 4500) continue;
            if (!Game.ObjectManager.GetAllChampions().Any(e => e.Team != Owner.Team
                && e.IsVisibleByTeam(Owner.Team) && !e.Stats.IsDead
                && Vector2.Distance(e.Position, camp.Position) < 1650)) return camp.Position;
        }
        return null;
    }
}
