using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using GameServerCore.Content;
using GameServerCore.Enums;
using GameServerLib.GameObjects;
using LeaguePackets.Game;
using LeaguePackets.Game.Events;
using static Check;

/// <summary>
/// End-to-end Map 11 verification for Baron Nashor (SRU_Baron):
/// CharScriptSRU_Baron, Hand of Baron (ExaltedWithBaronNashor), global gold/XP,
/// KillWorm announcement, Empowered Recall (SuperRecall + ExaltedSpeed),
/// minion empowerment aura (ExaltedWithBaronNashorMinion), and SRU_BaronSpawn cleanup.
/// </summary>
internal static class BaronBuffTests
{
    public static void Run()
    {
        try
        {
            RunCore();
        }
        finally
        {
            Chronobreak.GameServer.Scripting.CSharp.JungleCamps.ResetGeometry();
        }
    }

    private static void RunCore()
    {
        var sim = new WireSim(
            ("Ashe", "BLUE"),
            ("Garen", "BLUE"),
            ("Annie", "BLUE"),
            ("Darius", "PURPLE"));

        var ashe = WireSim.Champion("Ashe", TeamId.TEAM_ORDER);
        var garen = WireSim.Champion("Garen", TeamId.TEAM_ORDER);
        var annie = WireSim.Champion("Annie", TeamId.TEAM_ORDER);
        var darius = WireSim.Champion("Darius", TeamId.TEAM_CHAOS);

        var baronCamp = NeutralCampManager.FindCamp(12);
        That(baronCamp != null, "Map 11 Camp 12 (Baron) exists.");

        Vector3 baronPos = new(5007f, 24f, 10471f);
        Vector3 facePos = new(4736f, -71f, 10107f);

        var baron = new NeutralMinion(
            "SRU_Baron12.1.1", "SRU_Baron", baronPos, facePos, baronCamp!,
            TeamId.TEAM_NEUTRAL, "spawn", true, false, null, "Leashed.lua");
        var baronSpawn = new NeutralMinion(
            "SRU_BaronSpawn12.1.2", "SRU_BaronSpawn", baronPos, facePos, baronCamp!,
            TeamId.TEAM_NEUTRAL, "spawn", true, false, null, "Leashed.lua");

        NeutralCampManager.AddMinionToCamp(12, baron, baronPos, baron.Name, TeamId.TEAM_UNKNOWN,
            AudioVOComponentEvent.NUM_VO_COMPONENT_EVENTS, 8.5f);
        NeutralCampManager.AddMinionToCamp(12, baronSpawn, baronPos, baronSpawn.Name, TeamId.TEAM_UNKNOWN,
            AudioVOComponentEvent.NUM_VO_COMPONENT_EVENTS, 8.5f);
        Game.ObjectManager.AddObject(baron);
        Game.ObjectManager.AddObject(baronSpawn);
        sim.Run(0.1f);

        That(baron.CharScript?.GetType().Name == "CharScriptSRU_Baron",
            $"SRU_Baron loads CharScriptSRU_Baron (got {baron.CharScript?.GetType().Name}).");
        That(baron.Buffs.Has("SRU_BaronResistantSkin"),
            "SRU_Baron receives SRU_BaronResistantSkin on spawn.");
        That(!baronSpawn.Status.HasFlag(StatusFlags.Targetable),
            "SRU_BaronSpawn dummy is untargetable.");

        // CC immunity check: enemy stun must be rejected by SRU_BaronResistantSkin.
        Chronobreak.GameServer.Scripting.Lua.Functions.SpellBuffAdd(
            darius, baron, "BaronTestStun", 1, 1, 2f,
            buffAddType: BuffAddType.REPLACE_EXISTING, buffType: BuffType.STUN);
        That(!baron.Buffs.Has("BaronTestStun"),
            "SRU_BaronResistantSkin blocks enemy STUN buffs.");

        // Place Ashe near Baron and kill Annie so Annie is dead when Baron dies.
        WireSim.Place(ashe, new Vector2(5000f, 10200f));
        WireSim.Place(garen, new Vector2(4600f, 9900f));
        annie.Stats.CurrentHealth = 0;
        annie.Die(ApiFunctionManager.CreateDeathData(
            false, 0, annie, darius, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, 0));
        sim.Run(0.1f);
        That(annie.Stats.IsDead, "Annie is dead before Baron is slain.");

        float asheAdBonusBefore = ashe.Stats.AttackDamage.TotalBonus;
        float asheApBefore = ashe.Stats.AbilityPower.Total;
        float asheGoldBefore = ashe.GoldOwner.Gold;
        float asheXpBefore = ashe.Experience.Exp;

        float garenAdBonusBefore = garen.Stats.AttackDamage.TotalBonus;
        float garenApBefore = garen.Stats.AbilityPower.Total;
        float garenGoldBefore = garen.GoldOwner.Gold;
        float garenXpBefore = garen.Experience.Exp;

        float dariusGoldBefore = darius.GoldOwner.Gold;
        int logBeforeKill = sim.Log.Count;

        // Ashe slays Baron.
        baron.TakeDamage(ashe, 50000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        sim.Run(0.1f);

        That(baron.Stats.IsDead, "SRU_Baron is dead.");
        That(baronSpawn.Stats.IsDead && baronCamp!.Minions.Count == 0,
            $"Camp 12 clears SRU_BaronSpawn and empties on Baron death (remaining={baronCamp!.Minions.Count}).");

        // Team buffs: living blue champions get Hand of Baron; dead blue & enemy do not.
        That(ashe.Buffs.Has("ExaltedWithBaronNashor") && garen.Buffs.Has("ExaltedWithBaronNashor"),
            "Living teammates on the killing team receive ExaltedWithBaronNashor.");
        That(!annie.Buffs.Has("ExaltedWithBaronNashor"),
            "Dead teammates do not receive ExaltedWithBaronNashor.");
        That(!darius.Buffs.Has("ExaltedWithBaronNashor"),
            "Enemy champions do not receive ExaltedWithBaronNashor.");

        var asheBaronBuff = ashe.Buffs.GetStacks("ExaltedWithBaronNashor", ashe)?.FirstOrDefault();
        That(asheBaronBuff is { BuffType: BuffType.COMBAT_ENCHANCER, Duration: >= 179f and <= 181f },
            $"Hand of Baron uses COMBAT_ENCHANCER (visible on HUD) and 180s duration (got {asheBaronBuff?.BuffType}, {asheBaronBuff?.Duration}).");

        // Stat bonuses (+40 AD, +40 AP). Use TotalBonus for AD because Baron's XP levels champions up.
        That(MathF.Abs((ashe.Stats.AttackDamage.TotalBonus - asheAdBonusBefore) - 40f) < 0.05f
             && MathF.Abs((ashe.Stats.AbilityPower.Total - asheApBefore) - 40f) < 0.05f
             && MathF.Abs((garen.Stats.AttackDamage.TotalBonus - garenAdBonusBefore) - 40f) < 0.05f
             && MathF.Abs((garen.Stats.AbilityPower.Total - garenApBefore) - 40f) < 0.05f,
            $"Hand of Baron grants +40 AD and +40 AP (Ashe +{ashe.Stats.AttackDamage.TotalBonus - asheAdBonusBefore:0.0} AD / +{ashe.Stats.AbilityPower.Total - asheApBefore:0.0} AP, Garen +{garen.Stats.AttackDamage.TotalBonus - garenAdBonusBefore:0.0} AD / +{garen.Stats.AbilityPower.Total - garenApBefore:0.0} AP).");

        // Global gold & XP rewards (killer: 25 + 300g, 800 + 600 XP; teammate: 300g, 600 XP).
        That(MathF.Abs((ashe.GoldOwner.Gold - asheGoldBefore) - 325f) < 2f
             && MathF.Abs((garen.GoldOwner.Gold - garenGoldBefore) - 300f) < 2f
             && MathF.Abs(darius.GoldOwner.Gold - dariusGoldBefore) < 2f,
            $"Baron awards 300 global gold (+25 killer gold) to the killing team (Ashe +{ashe.GoldOwner.Gold - asheGoldBefore:0}, Garen +{garen.GoldOwner.Gold - garenGoldBefore:0}).");
        That(ashe.Experience.Exp - asheXpBefore >= 1399f
             && garen.Experience.Exp - garenXpBefore >= 599f,
            "Baron awards global XP (+600) and killer XP (+800).");

        // Packets: NPC_BuffAdd2 for ExaltedWithBaronNashor and OnKillWorm event.
        uint baronBuffHash = HashFunctions.HashString("ExaltedWithBaronNashor");
        bool sentBuffPacket = sim.Log.Skip(logBeforeKill)
            .Any(e => e.Packet is NPC_BuffAdd2 p && p.BuffNameHash == baronBuffHash);
        bool sentKillWormEvent = sim.Log.Skip(logBeforeKill)
            .Any(e => e.Packet is S2C_OnEventWorld p && p.EventWorld?.Event is OnKillWorm);
        That(sentBuffPacket, "Server emits NPC_BuffAdd2 for ExaltedWithBaronNashor.");
        That(sentKillWormEvent, "Server emits OnEventWorld(OnKillWorm) announcement.");

        // Empowered Recall swap (BluePillSlot -> SuperRecall, 4s channel).
        var asheRecall = ashe.Spells[(int)SpellSlotType.BluePillSlot];
        That(asheRecall.SpellName == "SuperRecall" && MathF.Abs(asheRecall.ChannelDuration - 4f) < 0.05f,
            $"Hand of Baron swaps Recall to SuperRecall with 4s channel (got {asheRecall.SpellName}, {asheRecall.ChannelDuration}s).");

        // Exercise Empowered Recall end-to-end: 4s channel, teleport to Order spawn, +50% HP/Mana, ExaltedSpeed.
        WireSim.Place(ashe, new Vector2(6000f, 6000f));
        ashe.Stats.CurrentHealth = ashe.Stats.HealthPoints.Total * 0.2f;
        ashe.Stats.CurrentMana = ashe.Stats.ManaPoints.Total * 0.2f;
        float hpBeforeRecall = ashe.Stats.CurrentHealth;
        float mpBeforeRecall = ashe.Stats.CurrentMana;

        bool castOk = asheRecall.TryCast(ashe, ashe.Position3D, ashe.Position3D);
        That(castOk, $"SuperRecall TryCast succeeded (state={asheRecall.State}).");
        sim.Run(1.0f);
        That(asheRecall.State == SpellState.CHANNELING,
            $"SuperRecall is channeling at 1.0s (state={asheRecall.State}).");
        sim.Run(3.6f);

        That(Vector2.Distance(ashe.Position, new Vector2(400f, 400f)) < 1500f,
            $"Empowered Recall teleports Ashe to Order fountain in 4s (pos={ashe.Position}).");
        That(ashe.Stats.CurrentHealth - hpBeforeRecall >= ashe.Stats.HealthPoints.Total * 0.45f,
            "Empowered Recall restores at least 50% Max Health on completion.");
        That(ashe.Stats.CurrentMana - mpBeforeRecall >= ashe.Stats.ManaPoints.Total * 0.45f,
            "Empowered Recall restores at least 50% Max Mana on completion.");
        That(ashe.Buffs.Has("ExaltedSpeed"),
            "Empowered Recall grants ExaltedSpeed (+50% MS) on completion.");

        // Minion empowerment aura: spawn allied Melee & Cannon near Garen.
        var barrack = Game.ObjectManager.GetObjects().Values
            .OfType<Barrack>()
            .First(b => b.Team == TeamId.TEAM_ORDER);
        var minionData = new MinionData();
        Vector2 laneSpot = new(7000f, 7000f);
        WireSim.Place(garen, laneSpot);
        WireSim.Place(darius, laneSpot + new Vector2(200f, 0f));

        var melee = new LaneMinion("TestOrderMelee", "SRU_OrderMinionMelee", laneSpot + new Vector2(100f, 0f),
            barrack, minionData, 0, 1) { Kind = MinionSpawnType.MINION_TYPE_MELEE };
        var cannon = new LaneMinion("TestOrderCannon", "SRU_OrderMinionSiege", laneSpot + new Vector2(150f, 0f),
            barrack, minionData, 2, 1) { Kind = MinionSpawnType.MINION_TYPE_CANNON };
        melee.PauseAI(true);
        cannon.PauseAI(true);
        Game.ObjectManager.AddObject(melee);
        Game.ObjectManager.AddObject(cannon);

        float meleeBaseRange = melee.Stats.Range.Total;
        float cannonBaseRange = cannon.Stats.Range.Total;
        sim.Run(0.7f);

        That(melee.Buffs.Has("ExaltedWithBaronNashorMinion") && cannon.Buffs.Has("ExaltedWithBaronNashorMinion"),
            "Allied lane minions within 1000 units of a Baron-buffed champion receive ExaltedWithBaronNashorMinion.");
        That(MathF.Abs((melee.Stats.Range.Total - meleeBaseRange) - 75f) < 1f,
            $"Baron-empowered Melee minion gains +75 range (base={meleeBaseRange}, total={melee.Stats.Range.Total}).");
        That(MathF.Abs((cannon.Stats.Range.Total - cannonBaseRange) - 600f) < 1f,
            $"Baron-empowered Cannon minion gains +600 range (base={cannonBaseRange}, total={cannon.Stats.Range.Total}).");

        // Verify 75% AoE damage reduction on empowered minions (true damage avoids armor math).
        float cannonHpBefore = cannon.Stats.CurrentHealth;
        cannon.TakeDamage(darius, 100f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELLAOE, false);
        That(MathF.Abs((cannonHpBefore - cannon.Stats.CurrentHealth) - 25f) < 1f,
            $"Baron-empowered minions take 75% reduced AoE damage (lost {cannonHpBefore - cannon.Stats.CurrentHealth:0.0} of 100).");

        // Verify Melee 75% combat damage reduction against champion attacks.
        float meleeHpBefore = melee.Stats.CurrentHealth;
        melee.TakeDamage(darius, 100f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        That(MathF.Abs((meleeHpBefore - melee.Stats.CurrentHealth) - 25f) < 1f,
            $"Baron-empowered Melee minions take 75% reduced damage from champions (lost {meleeHpBefore - melee.Stats.CurrentHealth:0.0} of 100).");

        // Verify Cannon deals 2x damage to turrets compared to unbuffed Cannon damage.
        var enemyTurret = Game.ObjectManager.GetObjects().Values
            .OfType<LaneTurret>()
            .First(t => t.Team == TeamId.TEAM_CHAOS && !t.Stats.IsDead);
        enemyTurret.SetStatus(StatusFlags.Invulnerable, false);
        enemyTurret.SetIsTargetableToTeam(TeamId.TEAM_ORDER, true);
        float turretHpBeforeBuffed = enemyTurret.Stats.CurrentHealth;
        enemyTurret.TakeDamage(cannon, 50f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        float buffedTurretDmg = turretHpBeforeBuffed - enemyTurret.Stats.CurrentHealth;

        // Move Garen away and verify minion buff expires.
        WireSim.Place(garen, new Vector2(1000f, 1000f));
        sim.Run(2.0f);
        That(!melee.Buffs.Has("ExaltedWithBaronNashorMinion") && !cannon.Buffs.Has("ExaltedWithBaronNashorMinion"),
            "Minions lose ExaltedWithBaronNashorMinion once no Baron-buffed champion is nearby.");

        float turretHpBeforeUnbuffed = enemyTurret.Stats.CurrentHealth;
        enemyTurret.TakeDamage(cannon, 50f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        float unbuffedTurretDmg = turretHpBeforeUnbuffed - enemyTurret.Stats.CurrentHealth;
        That(unbuffedTurretDmg > 0f && MathF.Abs(buffedTurretDmg - unbuffedTurretDmg * 2f) < 0.5f,
            $"Baron-empowered Cannon deals 2x damage to turrets (buffed={buffedTurretDmg:0.0}, unbuffed={unbuffedTurretDmg:0.0}).");

        // Death cleanup: killing Garen removes Hand of Baron, removes +40 AD/AP, restores Recall.
        garen.Stats.CurrentHealth = 0;
        garen.Die(ApiFunctionManager.CreateDeathData(
            false, 0, garen, darius, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, 0));
        sim.Run(0.1f);
        That(!garen.Buffs.Has("ExaltedWithBaronNashor"),
            "Hand of Baron is removed when the champion dies.");
        That(MathF.Abs(garen.Stats.AttackDamage.TotalBonus - garenAdBonusBefore) < 0.05f
             && MathF.Abs(garen.Stats.AbilityPower.Total - garenApBefore) < 0.05f,
            $"Hand of Baron +40 AD/AP bonus is cleanly removed on death (Garen bonus AD={garen.Stats.AttackDamage.TotalBonus:0.0}, AP={garen.Stats.AbilityPower.Total:0.0}).");
        That(garen.Spells[(int)SpellSlotType.BluePillSlot].SpellName == "Recall",
            $"Normal Recall is restored on death (got {garen.Spells[(int)SpellSlotType.BluePillSlot].SpellName}).");

        // Verify SRU_BaronSpawn self-despawns after its 8.5s spawn duration even if Baron lives.
        var spawnDummy = new NeutralMinion(
            "SRU_BaronSpawn12.1.2", "SRU_BaronSpawn", baronPos, facePos, baronCamp!,
            TeamId.TEAM_NEUTRAL, "spawn", true, false, null, "Leashed.lua");
        NeutralCampManager.AddMinionToCamp(12, spawnDummy, baronPos, spawnDummy.Name, TeamId.TEAM_UNKNOWN,
            AudioVOComponentEvent.NUM_VO_COMPONENT_EVENTS, 8.5f);
        Game.ObjectManager.AddObject(spawnDummy);
        sim.Run(9.0f);
        That(spawnDummy.Stats.IsDead && baronCamp!.Minions.Count == 0,
            "SRU_BaronSpawn self-despawns after its 8.5s spawn animation so it never blocks Baron respawn.");
    }
}
