using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore.Enums;
using GameServerCore.Packets.Enums;
using LeaguePackets.Game;
using LeaguePackets.Game.Common;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content.Navigation;
using Chronobreak.GameServer.GameObjects;

namespace GameServerLib.Services;
//TODO: I am leaning towards Service classes being internal only but might just depends on the service and APIs
//NOTE: There are probably better ways of handling Emitter groups but atm all i can think of his arrays of arrays.
/// <summary>
/// Class that handles spawning and killing FX.
/// Effects are registered with the ObjectManager and created on each client only when that
/// player can see them (EffectEmitter.OnSpawn), so FX inside fog of war are not revealed.
/// </summary>
public static class SpecialEffectService
{
    public static void SpawnTeamFx(TeamId allyTeam, TeamId enemyTeam, EffectEmitter[][] allyEffects, EffectEmitter[][] enemyEffects, uint senderNetId = 0)
    {
        Track(allyEffects.SelectMany(g => g), senderNetId, allyTeam);
        Track(enemyEffects.SelectMany(g => g), senderNetId, enemyTeam);
    }

    public static void SpawnFx(EffectEmitter[][] emitterGroups, uint senderNetId = 0)
    {
        Track(emitterGroups.SelectMany(g => g), senderNetId);
    }

    public static void SpawnFx(EffectEmitter[] emitters, uint senderNetId = 0)
    {
        Track(emitters, senderNetId);
    }

    public static void KillFx(params EffectEmitter[] emitters)
    {
        foreach (EffectEmitter emitter in emitters)
        {
            emitter?.SetToRemove();
        }
    }

    private static void Track(IEnumerable<EffectEmitter> emitters, uint senderNetId, TeamId? specificTeam = null)
    {
        foreach (EffectEmitter emitter in emitters)
        {
            if (emitter is null)
            {
                continue;
            }
            emitter.SenderNetId = senderNetId;
            if (specificTeam is not null)
            {
                emitter.SpecificTeam = specificTeam;
            }
            // A client draws an effect on a unit it does not have yet at the caster.
            Game.ObjectManager.SpawnIfNew(emitter.BindObject);
            Game.ObjectManager.SpawnIfNew(emitter.TargetObject);
            Game.ObjectManager.AddObject(emitter);
            // Sync right away (instead of at the end of the frame) so the effect is created
            // before any movement/teleport the script performs next is sent.
            Game.ObjectManager.SpawnObject(emitter);
        }
    }

    /// <summary>
    /// Sends the creation packet of one effect to one player. Called when the effect spawns for that player.
    /// </summary>
    internal static void SendFxToPlayer(EffectEmitter emitter, int userId)
    {
        FX_Create_Group fxPacket = new()
        {
            FXCreateGroup =
            [
                new FXCreateGroupData()
                {
                    PackageHash = emitter.PackageHash,
                    EffectNameHash = emitter.EffectNameHash,
                    Flags = (ushort)emitter.Flags,
                    TargetBoneNameHash = emitter.TargetBoneNameHash,
                    BoneNameHash = emitter.BoneNameHash,
                    FXCreateData = [CreateFxData(emitter)]
                }
            ],
            SenderNetID = emitter.SenderNetId
        };

        Game.PacketServer.PacketHandlerManager.SendPacket(userId, fxPacket, Channel.CHL_S2C);
    }

    private static FXCreateData CreateFxData(EffectEmitter effectEmitter)
    {
        NavigationGrid navGrid = Game.Map.NavigationGrid;

        Vector2 ownerPos = effectEmitter.Caster?.Position ?? Vector2.Zero;
        Vector2 targetPos = effectEmitter.TargetPosition ?? Vector2.Zero;
        Vector2 position = effectEmitter.Position;

        return new FXCreateData()
        {
            NetAssignedNetID = effectEmitter.NetId,
            KeywordNetID = effectEmitter.KeywordNetID, //TODO: Find out what it is.

            CasterNetID = effectEmitter.Caster?.NetId ?? 0,
            OwnerPositionX = (short)((ownerPos.X - navGrid.MapWidth / 2) / 2),
            OwnerPositionY = navGrid.GetHeightAtLocation(ownerPos),
            OwnerPositionZ = (short)((ownerPos.Y - navGrid.MapHeight / 2) / 2),

            BindNetID = effectEmitter.BindObject?.NetId ?? 0,
            PositionX = (short)((position.X - navGrid.MapWidth / 2) / 2),
            PositionY = navGrid.GetHeightAtLocation(position),
            PositionZ = (short)((position.Y - navGrid.MapHeight / 2) / 2),

            TargetNetID = effectEmitter.TargetObject?.NetId ?? 0,
            TargetPositionX = (short)((targetPos.X - navGrid.MapWidth / 2) / 2),
            TargetPositionY = navGrid.GetHeightAtLocation(targetPos),
            TargetPositionZ = (short)((targetPos.Y - navGrid.MapHeight / 2) / 2),

            TimeSpent = effectEmitter.TimeSpent,
            ScriptScale = effectEmitter.ScriptScale,
            OrientationVector = effectEmitter.Orientation
        };
    }
}