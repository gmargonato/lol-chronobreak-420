using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static Check;

/// <summary>Draven's R brakes, turns and speeds up again, both on a champion hit and when recalled.</summary>
internal static class DravenReturnTests
{
    public static void Run()
    {
        var sim = new WireSim([("Draven", "BLUE"), ("Garen", "RED")]);
        var draven = WireSim.Champion("Draven");
        var target = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(target);
        var spot = new Vector2(6400, 6900);
        var ult = WireSim.Learn(draven, 3);

        foreach (bool recalled in new[] { false, true })
        {
            WireSim.Place(draven, spot);
            WireSim.Place(target, recalled ? new Vector2(600, 600) : spot + new Vector2(700, 0));
            sim.Run(1);
            ult = draven.Spells.R;
            ult.SetCooldown(0);
            draven.Stats.CurrentMana = draven.Stats.ManaPoints.Total;
            var aim = new Vector3(spot.X + 3000, 0, spot.Y);
            float health = target.Stats.CurrentHealth;
            That(ult.TryCast(null, aim, aim), "Draven throws his axes.");
            SpellLineMissile? Flying() => Game.ObjectManager.GetObjects().Values.OfType<SpellLineMissile>()
                .FirstOrDefault(m => m.CastInfo.Caster == draven && !m.IsToRemove());
            sim.RunUntil(() => Flying() != null);
            var axes = Flying()!;
            int start;
            if (recalled)
            {
                sim.Run(0.5f);
                start = sim.Log.Count;
                That(draven.Spells.R.TryCast(null, aim, aim), "R again calls the axes back.");
            }
            else
            {
                start = sim.Log.Count;
                sim.RunUntil(() => target.Stats.CurrentHealth < health);
            }
            float x = axes.Position.X;
            sim.Step();
            That(!axes.Bounced && axes.Position.X > x, "The axes fly on while they brake.");
            float outbound = health - target.Stats.CurrentHealth;
            sim.RunUntil(() => axes.Bounced, 1);
            float turn = axes.Position.X;
            That(turn > x + 150 && axes.Speed < 500, $"They turn slowly, after {turn - x:0} units, at {axes.Speed:0}.");
            float slow = axes.Speed;
            sim.Run(0.45f);
            That(axes.Position.X < turn && axes.Speed > slow && axes.Speed == 2000, $"They speed back up to {axes.Speed:0}.");

            var speeds = sim.Log.Skip(start).Select(s => s.Packet).OfType<S2C_ChangeMissileSpeed>().ToList();
            That(Math.Abs(speeds.Sum(p => p.Speed)) < 1 && speeds.Count >= 6,
                "Every speed step is sent to the clients, ending at the launch speed.");
            sim.RunUntil(() => Flying() == null, 5);
            if (!recalled)
            {
                That(health - target.Stats.CurrentHealth > outbound, "The returning axes hit the champion again.");
            }
            That(draven.Spells.R.SpellName == "DravenRCast", "The R button is back.");
        }
    }
}
