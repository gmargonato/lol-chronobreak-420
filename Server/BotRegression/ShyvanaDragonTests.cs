using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using GameServerCore.Enums;
using GameServerLib.GameObjects;
using GameServerLib.Services;
using LeaguePackets.Game;
using static Check;

/// <summary>Shyvana's Dragon form: seen through fog, its size before its model, its fireball; and where camp monsters look.</summary>
internal static class ShyvanaDragonTests
{
    public static void Run()
    {
        try { RunCore(); }
        finally { Chronobreak.GameServer.Scripting.CSharp.JungleCamps.ResetGeometry(); }
    }

    private static void RunCore()
    {
        var sim = new WireSim(("Garen", "BLUE"), ("Shyvana", "PURPLE"));
        var garen = WireSim.Champion("Garen", TeamId.TEAM_ORDER);
        var shyvana = WireSim.Champion("Shyvana", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(garen);
        shyvana.Stats.HealthRegeneration.BaseValue = 0;
        garen.Stats.HealthRegeneration.BaseValue = 0;
        var spot = new Vector2(6900f, 6900f);
        WireSim.Place(garen, spot);
        WireSim.Place(shyvana, spot + new Vector2(250f, 0f));
        sim.Run(0.2f);

        string Forms() => string.Join(",", VisionService.ConstructEnterVisibilityClientPacket(shyvana).CharacterDataStack.Select(d => d.SkinName));
        void Swap()
        {
            var r = WireSim.Learn(shyvana, 3);
            r.SetCooldown(0);
            r.TryCast(shyvana, shyvana.Position3D, shyvana.Position3D);
            sim.Run(0.8f);
        }

        That(Forms() == "", $"A human Shyvana enters vision without a form (got '{Forms()}').");
        Swap();
        That(shyvana.Stats.Size.Total < 1f && Forms() == "SRU_Dragon", $"A Dragon Shyvana enters vision as the Dragon (got '{Forms()}').");

        // The attack is a fireball that takes time to land, and lands once.
        float health = garen.Stats.CurrentHealth;
        int log = sim.Log.Count;
        WireSim.Attack(shyvana, garen);
        SpellMissile? fireball = null;
        for (int i = 0; i < 120 && fireball == null; i++)
        {
            sim.Run(1f / 60f);
            fireball = Game.ObjectManager.GetObjects().Values.OfType<SpellMissile>().FirstOrDefault(m => m.CastInfo.Caster == shyvana);
        }
        That(fireball != null && garen.Stats.CurrentHealth >= health, "The Dragon's attack releases a fireball before it hurts.");
        WireSim.Stop(shyvana);
        sim.Run(0.6f);
        int hits = sim.Log.Skip(log).Select(e => e.Packet).OfType<UnitApplyDamage>().Count(p => p.TargetNetID == garen.NetId && p.SourceNetID == shyvana.NetId);
        That(hits == 1, $"The fireball hits once (got {hits}).");

        Swap();
        That(Forms() == "" && shyvana.Stats.Size.Total >= 1f, $"Back in human form she enters vision as herself (got '{Forms()}').");
        WireSim.Attack(shyvana, garen);
        bool missile = false;
        for (int i = 0; i < 90; i++)
        {
            sim.Run(1f / 60f);
            missile |= Game.ObjectManager.GetObjects().Values.OfType<SpellMissile>().Any(m => m.CastInfo.Caster == shyvana);
        }
        That(!missile, "Her human attacks have no projectile.");

        // The client takes a point to look at.
        var camp = NeutralCampManager.FindCamp(6)!;
        var look = Vector3.Normalize(new Vector3(652f, 0f, 758f));
        var dragon = new NeutralMinion("SRU_Dragon6.1.1", "SRU_Dragon", new Vector3(9866f, -70f, 4414f), look, camp,
            TeamId.TEAM_NEUTRAL, "spawn", true, false, null, "Leashed.lua");
        NeutralCampManager.AddMinionToCamp(6, dragon, dragon.Position3D, dragon.Name, TeamId.TEAM_UNKNOWN,
            AudioVOComponentEvent.NUM_VO_COMPONENT_EVENTS, 0f);
        WireSim.Place(garen, dragon.Position + new Vector2(600f, 0f));
        log = sim.Log.Count;
        Game.ObjectManager.AddObject(dragon);
        sim.Run(0.2f);
        var created = sim.Log.Skip(log).Select(e => e.Packet)
            .SelectMany(p => p is OnEnterVisibilityClient v ? v.Packets.Cast<object>() : [p])
            .OfType<S2C_CreateNeutral>().First(p => p.NetID == dragon.NetId);
        That(Vector3.Dot(Vector3.Normalize(created.FaceDirectionPosition - created.Position), look) > 0.99f,
            $"A camp monster looks where its map script says (point {created.FaceDirectionPosition}).");
    }
}
