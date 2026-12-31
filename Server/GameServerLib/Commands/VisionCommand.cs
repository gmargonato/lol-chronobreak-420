using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Chatbox;
using Chronobreak.GameServer.Commands;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerCore.Enums;
using GameServerLib.Services;

namespace Commands;

public class VisionCommand(CommandManager commandManager) : CommandBase(commandManager)
{
    public override string Command => "vision";
    public override string Syntax => "vision [all]";

    public override void Execute(Champion champion, int clientId, bool hasReceivedArguments, string arguments = "")
    {
        bool includeNonChamps = hasReceivedArguments && arguments.Contains("all", System.StringComparison.OrdinalIgnoreCase);
        TeamId team = champion.Team;

        ChatManager.Send($"[Vision] Team={team}, ClientId={clientId}", clientId);

        foreach (var enemy in Game.ObjectManager.GetAllChampions())
        {
            if (enemy.Team == team)
            {
                continue;
            }

            ReportUnit(enemy, team, clientId);
        }

        if (includeNonChamps)
        {
            int count = 0;
            foreach (var obj in Game.ObjectManager.GetObjects().Values)
            {
                if (obj is AttackableUnit unit && unit is not Champion && unit.Team != team && unit.IsVisibleForPlayer(clientId))
                {
                    ReportUnit(unit, team, clientId);
                    if (++count >= 15)
                    {
                        break;
                    }
                }
            }
        }
    }

    private static void ReportUnit(AttackableUnit unit, TeamId team, int clientId)
    {
        bool visTeam = unit.IsVisibleByTeam(team);
        bool visPlayer = unit.IsVisibleForPlayer(clientId);
        string flags = unit.Status.HasFlag(StatusFlags.RevealSpecificUnit) ? " [RevealSpecificUnit]" : "";

        if (!visTeam && !visPlayer)
        {
            ChatManager.Send($"  {unit.Model} ({unit.Name}): HIDDEN on server (pos={unit.Position.X:F0},{unit.Position.Y:F0}){flags}", clientId);
            return;
        }

        GameObject? provider = VisionService.GetVisionProvider(team, unit);
        if (provider == null)
        {
            ChatManager.Send($"  {unit.Model} ({unit.Name}): VISIBLE (team={visTeam}, player={visPlayer}) provider=NONE{flags}", clientId);
            return;
        }

        float dist = Vector2.Distance(provider.Position, unit.Position);
        string extra = provider is AttackableUnit au
            ? $" dead={au.Stats.IsDead} noRender={au.Status.HasFlag(StatusFlags.NoRender)}"
            : provider is Region r
                ? $" regionLOS={r.RequiresLineOfSight} target={r.VisionTarget?.Name ?? "any"} unit={r.CollisionUnit?.Name ?? "none"}"
                : "";
        ChatManager.Send(
            $"  {unit.Model} ({unit.Name}): VISIBLE via {provider.GetType().Name} '{provider.Name}' (r={provider.VisionRadius:F0}, dist={dist:F0}, pos={provider.Position.X:F0},{provider.Position.Y:F0}{extra}){flags}",
            clientId);
    }
}
