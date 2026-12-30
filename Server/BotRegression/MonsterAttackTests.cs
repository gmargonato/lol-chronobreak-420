using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static Check;

/// <summary>Every jungle monster has a basic attack and hits back. The small Krug had none and failed on every tick.</summary>
internal static class MonsterAttackTests
{
    public static void Run()
    {
        var sim = new WireSim([("Garen", "BLUE"), ("Garen", "RED")]);
        var garen = WireSim.Champion("Garen");
        WireSim.MakeDummy(garen);
        sim.Run(152);

        List<NeutralMinion> Monsters() => Game.ObjectManager.GetObjects().Values.OfType<NeutralMinion>().Where(m => !m.Stats.IsDead).ToList();
        var peaceful = Monsters().Where(m => m.AutoAttackSpell is null).Select(m => m.Model).Distinct().ToList();
        That(peaceful is ["Sru_Crab"], $"Only the Scuttle Crab has no attack, got {string.Join(" ", peaceful)}.");

        var krug = Monsters().First(m => m.Model == "SRU_KrugMini");
        WireSim.Place(garen, krug.Position + new Vector2(80, 0));
        sim.Run(0.2f);
        int start = sim.Log.Count;
        krug.TakeDamage(garen, 1, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        sim.Run(5);
        That(sim.Log.Skip(start).Any(s => s.Packet is Basic_Attack a && a.SenderNetID == krug.NetId || s.Packet is Basic_Attack_Pos b && b.SenderNetID == krug.NetId),
            "The small Krug attacks who hit it.");
        // Not his health: small monsters don't stop his passive, which heals more than this.
        That(sim.Log.Skip(start).Any(s => s.Packet is UnitApplyDamage { Damage: > 0 } d && d.SourceNetID == krug.NetId && d.TargetNetID == garen.NetId),
            "Its attack hurts.");

        // The crab has a target but nothing to hit it with: that must not break its update.
        var crab = Monsters().First(m => m.Model == "Sru_Crab");
        WireSim.Place(garen, crab.Position + new Vector2(80, 0));
        sim.Run(0.2f);
        crab.SetTargetUnit(garen);
        // Called directly: the game loop catches and logs what a unit throws.
        crab.Update();
    }
}
