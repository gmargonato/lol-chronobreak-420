using System.Numerics;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static Check;

/// <summary>An effect on a unit made in the same frame is useless to a client that does not have the unit yet.</summary>
internal static class MarkerFxTests
{
    public static void Run()
    {
        var sim = new WireSim([("Brand", "BLUE"), ("Malzahar", "BLUE"), ("Garen", "RED")]);
        var spot = new Vector2(6900, 6900);
        foreach (var (name, slot) in new[] { ("Brand", 1), ("Malzahar", 1) })
        {
            var unit = WireSim.Champion(name);
            var spell = WireSim.Learn(unit, slot);
            WireSim.Place(unit, spot);
            sim.Run(1);
            int start = sim.Log.Count;
            var ground = new Vector3(spot.X + 500, 0, spot.Y);
            That(spell.TryCast(null, ground, ground), $"{name} casts W.");
            sim.Run(1);

            var sent = sim.Log.Skip(start).Select(s => s.Packet).ToList();
            var spawned = new HashSet<uint>();
            int onMarker = 0;
            var spawns = new Dictionary<uint, int>();
            foreach (var packet in sent)
            {
                if (packet is SpawnMinionS2C or OnEnterVisibilityClient)
                {
                    uint id = packet is SpawnMinionS2C m ? m.SenderNetID : ((OnEnterVisibilityClient)packet).SenderNetID;
                    spawned.Add(id);
                    spawns[id] = spawns.GetValueOrDefault(id) + 1;
                }
                if (packet is not FX_Create_Group group) continue;
                foreach (var fx in group.FXCreateGroup.SelectMany(g => g.FXCreateData))
                {
                    foreach (uint id in new[] { fx.BindNetID, fx.TargetNetID }.Where(id => id != 0))
                    {
                        if (WireSim.Champions.Any(c => c.NetId == id)) continue;
                        That(spawned.Contains(id), $"{name}: an effect on unit {id} is sent after that unit.");
                        onMarker++;
                    }
                }
            }
            That(onMarker > 0, $"{name}: an effect sits on the marker.");
            That(spawns.Values.All(n => n == 1), $"{name}: no unit is created twice.");
        }
    }
}
