
using System;
using System.Collections.Concurrent;
using GameServerLib.Packets;
using LeaguePackets.Game;
using log4net;

namespace Chronobreak.GameServer.Packets.PacketHandlers
{
    public class HandleLoadPing : IPacketHandler<C2S_Ping_Load_Info>
    {
        private static readonly ILog _loadingLogger = LogManager.GetLogger("Chronobreak.GameServer.Loading");
        private static readonly ConcurrentDictionary<int, (int Percent, bool Ready)> _lastReported = new();

        public bool HandlePacket(int userId, C2S_Ping_Load_Info req)
        {
            var peerInfo = Game.PlayerManager.GetPeerInfo(userId);
            if (peerInfo == null)
            {
                return false;
            }

            int percent = (int)Math.Round(req.ConnectionInfo.Percentage);
            bool ready = req.ConnectionInfo.Ready;
            var current = (percent, ready);
            if (!_lastReported.TryGetValue(userId, out var previous) || previous != current)
            {
                _lastReported[userId] = current;
                _loadingLogger.Info($"Loading: {percent}%");
            }

            Game.PacketNotifier.NotifyPingLoadInfo(peerInfo, req);
            foreach (var player in Game.PlayerManager.GetPlayers())
            {
                if (player.Champion.IsBot)
                {
                    Game.PacketNotifier.NotifyBotLoaded(userId, player);
                }
            }
            return true;
        }
    }
}
