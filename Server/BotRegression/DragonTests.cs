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
/// End-to-end Map 11 verification for SRU_Dragon:
/// - CharScriptSRU_Dragon, SRU_DragonResistantSkin, S5_DragonVengeance
/// - Takeoff knockback (DragonTakeoffKnockback), FlyingIdle override, and landing reset
/// - DragonFireBall -> DragonFireBall2 missile replication, AoE impact/target FX, and splash damage
/// - All 5 tiers of Patch 4.20 Dragon Slayer (S5Test_DragonSlayerBuff), S5_AspectOfTheDragon
///   (doubled bonuses + 150 true-damage burn), dead teammate respawn sync, and HUD counter packet
/// </summary>
internal static class DragonTests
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

    private static NeutralMinion SpawnDragon(NeutralMinionCamp camp, int index)
    {
        Vector3 pos = new(9866f, -70f, 4414f);
        Vector3 face = new(9566f, -70f, 4714f);
        var dragon = new NeutralMinion(
            $"SRU_Dragon6.1.{index}", "SRU_Dragon", pos, face, camp,
            TeamId.TEAM_NEUTRAL, "spawn", true, false, null, "Leashed.lua");
        NeutralCampManager.AddMinionToCamp(6, dragon, pos, dragon.Name, TeamId.TEAM_UNKNOWN,
            AudioVOComponentEvent.NUM_VO_COMPONENT_EVENTS, 6.5f);
        Game.ObjectManager.AddObject(dragon);
        return dragon;
    }

    private static void RunCore()
    {
        var sim = new WireSim(
            ("Garen", "BLUE"),
            ("Ashe", "BLUE"),
            ("Annie", "BLUE"),
            ("Darius", "PURPLE"));

        var garen = WireSim.Champion("Garen", TeamId.TEAM_ORDER);
        var ashe = WireSim.Champion("Ashe", TeamId.TEAM_ORDER);
        var annie = WireSim.Champion("Annie", TeamId.TEAM_ORDER);
        var darius = WireSim.Champion("Darius", TeamId.TEAM_CHAOS);

        WireSim.MakeDummy(garen);
        WireSim.MakeDummy(ashe);
        WireSim.MakeDummy(annie);
        WireSim.MakeDummy(darius);

        // Give Ashe some flat AP so we can verify +8% / +16% AP scaling accurately.
        ashe.Stats.AbilityPower.IncFlatBonusPerm(100f);
        garen.Stats.HealthRegeneration.BaseValue = 0;
        ashe.Stats.HealthRegeneration.BaseValue = 0;
        annie.Stats.HealthRegeneration.BaseValue = 0;
        darius.Stats.HealthRegeneration.BaseValue = 0;

        var dragonCamp = NeutralCampManager.FindCamp(6);
        That(dragonCamp != null, "Map 11 Camp 6 (Dragon) exists.");

        // --- 1. Spawn, scripts, and CC immunity ---
        var dragon = SpawnDragon(dragonCamp!, 1);
        sim.Run(0.1f);

        That(dragon.CharScript?.GetType().Name == "CharScriptSRU_Dragon",
            $"SRU_Dragon loads CharScriptSRU_Dragon (got {dragon.CharScript?.GetType().Name}).");
        That(dragon.AutoAttackSpell?.SpellName == "DragonFireBall" && dragon.AutoAttackSpell.Slot == 65,
            $"SRU_Dragon uses DragonFireBall on slot 65 (got {dragon.AutoAttackSpell?.SpellName} slot {dragon.AutoAttackSpell?.Slot}).");
        That(dragon.Spells[3]?.SpellName == "DragonFireBall2" && dragon.Spells[3].Level == 1,
            $"DragonFireBall2 is leveled to 1 on slot 3 (got {dragon.Spells[3]?.SpellName} lvl {dragon.Spells[3]?.Level}).");
        That(dragon.Buffs.Has("SRU_DragonResistantSkin") && dragon.Buffs.Has("S5_DragonVengeance"),
            "SRU_Dragon receives SRU_DragonResistantSkin and S5_DragonVengeance on spawn.");

        Chronobreak.GameServer.Scripting.Lua.Functions.SpellBuffAdd(
            darius, dragon, "DragonTestStun", 1, 1, 2f,
            buffAddType: BuffAddType.REPLACE_EXISTING, buffType: BuffType.STUN);
        Chronobreak.GameServer.Scripting.Lua.Functions.SpellBuffAdd(
            darius, dragon, "DragonTestKnockup", 1, 1, 1f,
            buffAddType: BuffAddType.REPLACE_EXISTING, buffType: BuffType.KNOCKUP);
        That(!dragon.Buffs.Has("DragonTestStun") && !dragon.Buffs.Has("DragonTestKnockup"),
            "SRU_DragonResistantSkin blocks enemy STUN and KNOCKUP buffs.");

        // --- 2. Takeoff knockback & FlyingIdle posture ---
        Vector2 dragonPos = dragon.Position;
        WireSim.Place(garen, dragonPos + new Vector2(-180f, 0f));
        WireSim.Place(ashe, new Vector2(1500f, 1500f));
        WireSim.Place(annie, new Vector2(1500f, 1500f));
        WireSim.Place(darius, new Vector2(13000f, 13000f));
        sim.Run(0.1f);

        float distBeforeTakeoff = Vector2.Distance(garen.Position, dragonPos);
        int takeoffLogStart = sim.Log.Count;
        dragon.TakeDamage(garen, 1f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        sim.Run(0.6f);

        float distAfterTakeoff = Vector2.Distance(garen.Position, dragonPos);
        That(distAfterTakeoff > distBeforeTakeoff + 80f,
            $"Dragon takeoff knocks back nearby champions (dist {distBeforeTakeoff:0} -> {distAfterTakeoff:0}).");

        bool setFlyingIdle = sim.Log.Skip(takeoffLogStart)
            .Select(e => e.Packet)
            .OfType<S2C_SetAnimStates>()
            .Any(p => p.SenderNetID == dragon.NetId && p.AnimationOverrides.Any(o => o.Key == "Idle1" && o.Value == "FlyingIdle"));
        bool playedTakeoffAnim = sim.Log.Skip(takeoffLogStart)
            .Select(e => e.Packet)
            .OfType<S2C_PlayAnimation>()
            .Any(p => p.SenderNetID == dragon.NetId && p.AnimationName == "Spell2");
        uint spawnTarHash = HashFunctions.HashString("sru_dragon_spawn_tar.troy");
        bool sentTakeoffTarFx = sim.Log.Skip(takeoffLogStart)
            .Select(e => e.Packet)
            .OfType<FX_Create_Group>()
            .Any(p => p.FXCreateGroup.Any(g => g.EffectNameHash == spawnTarHash));

        That(setFlyingIdle, "Dragon overrides Idle1 -> FlyingIdle upon entering combat.");
        That(playedTakeoffAnim, "Dragon plays Spell2 (takeoff) animation on first aggro.");
        That(sentTakeoffTarFx, "Dragon takeoff emits SRU_Dragon_Spawn_tar.troy on knocked-back champions.");

        // --- 3. Fireball projectile & AoE blast ---
        // Place Garen in attack range, Ashe 140u behind Garen (inside 250u splash), Annie 500u away (outside splash).
        int attackLogStart = sim.Log.Count;
        WireSim.Place(garen, dragon.Position + new Vector2(-280f, 0f));
        WireSim.Place(ashe, garen.Position + new Vector2(-140f, 0f));
        WireSim.Place(annie, garen.Position + new Vector2(-500f, 0f));
        garen.Stats.CurrentHealth = garen.Stats.HealthPoints.Total;
        ashe.Stats.CurrentHealth = ashe.Stats.HealthPoints.Total;
        annie.Stats.CurrentHealth = annie.Stats.HealthPoints.Total;

        float garenHpBefore = garen.Stats.CurrentHealth;
        float asheHpBefore = ashe.Stats.CurrentHealth;
        float annieHpBefore = annie.Stats.CurrentHealth;

        // Allow windup (0.8s) + missile travel (0.34s) + margin.
        sim.RunUntil(() => garen.Stats.CurrentHealth < garenHpBefore, 3.0f);
        sim.Run(0.1f);

        bool sentSlot65Attack = sim.Log.Skip(attackLogStart)
            .Select(e => e.Packet)
            .Any(p => (p is Basic_Attack a && a.SenderNetID == dragon.NetId && a.Attack.AttackSlot == 65)
                   || (p is Basic_Attack_Pos b && b.SenderNetID == dragon.NetId && b.Attack.AttackSlot == 65));
        uint fb2Hash = HashFunctions.HashString("DragonFireBall2");
        bool sentFb2Missile = sim.Log.Skip(attackLogStart)
            .Select(e => e.Packet)
            .OfType<MissileReplication>()
            .Any(p => p.CastInfo.CasterNetID == dragon.NetId && p.CastInfo.SpellHash == fb2Hash && p.CastInfo.SpellLevel == 1);
        uint impactHash = HashFunctions.HashString("sru_dragon_ba2_impact.troy");
        uint tarHash = HashFunctions.HashString("sru_dragon_ba2_tar.troy");
        var impactPackets = sim.Log.Skip(attackLogStart)
            .Select(e => e.Packet)
            .OfType<FX_Create_Group>()
            .Where(p => p.FXCreateGroup.Any(g => g.EffectNameHash == impactHash))
            .ToList();
        bool sentTarFx = sim.Log.Skip(attackLogStart)
            .Select(e => e.Packet)
            .OfType<FX_Create_Group>()
            .Any(p => p.FXCreateGroup.Any(g => g.EffectNameHash == tarHash));

        That(sentSlot65Attack, "Dragon attacks with Basic_Attack on slot 65 (DragonFireBall -> Spell1).");
        That(sentFb2Missile, "Dragon launches DragonFireBall2 missile (level 1) after windup.");
        That(impactPackets.Count >= 1, "DragonFireBall2 impact emits SRU_Dragon_BA2_Impact.troy.");
        That(sentTarFx, "DragonFireBall2 impact emits SRU_Dragon_BA2_tar.troy.");

        // Check orientation points from impact back toward Dragon (+X here since Garen is west of Dragon).
        Vector3 orient = impactPackets[0].FXCreateGroup[0].FXCreateData[0].OrientationVector;
        That(orient.X > 0.5f, $"Impact orientation points toward Dragon so -Z cone blasts away (orient={orient}).");

        That(garen.Stats.CurrentHealth < garenHpBefore, "Dragon fireball damages primary target.");
        That(ashe.Stats.CurrentHealth < asheHpBefore, "Dragon fireball splashes onto nearby champion within 250u.");
        That(MathF.Abs(annie.Stats.CurrentHealth - annieHpBefore) < 0.01f, "Champion 500u away takes no fireball splash.");

        // --- 4. Leash reset & landing animation ---
        // Grant pit vision (like a ward) while moving champions outside the 850u leash radius so Blue observes landing.
        int resetLogStart = sim.Log.Count;
        ApiFunctionManager.AddPosPerceptionBubble(dragonPos, 500f, 15f, TeamId.TEAM_ORDER);
        WireSim.Place(garen, new Vector2(1500f, 1500f));
        WireSim.Place(ashe, new Vector2(1500f, 1500f));
        WireSim.Place(annie, new Vector2(1500f, 1500f));
        sim.RunUntil(() => dragon.RoamState == MinionRoamState.Inactive && dragon.GetAIState() != AIState.AI_RETREAT, 12.0f);
        sim.Run(0.2f);

        bool playedLanding = sim.Log.Skip(resetLogStart)
            .Select(e => e.Packet)
            .OfType<S2C_PlayAnimation>()
            .Any(p => p.SenderNetID == dragon.NetId && p.AnimationName == "landing");
        That(!dragon.AnimationStates.ContainsKey("Idle1"), "Dragon clears Idle1 -> FlyingIdle override on leash reset.");
        That(playedLanding, $"Dragon plays landing animation on leash reset (roam={dragon.RoamState}, ai={dragon.GetAIState()}, vis={dragon.IsVisibleByTeam(TeamId.TEAM_ORDER)}).");

        // --- 5. Dragon Slayer Buff (stacks 1-5), Aspect of the Dragon, HUD counter, Ancient Grudge ---
        // Record baseline stats before any Dragon kills.
        float asheBaseAd = ashe.Stats.AttackDamage.Total;
        float asheBaseAp = ashe.Stats.AbilityPower.Total;
        float asheBaseMs = ashe.Stats.MoveSpeed.Total;

        // Prepare a minion & turret to measure Stack 2 (+15% vs minions) and Stack 4 (+15% vs turrets).
        var barrack = Game.ObjectManager.GetObjects().Values
            .OfType<Barrack>()
            .First(b => b.Team == TeamId.TEAM_CHAOS);
        var testMinion = new LaneMinion("DragonTestMinion", "SRU_ChaosMinionMelee",
            new Vector2(7000f, 7000f), barrack, new MinionData(), 0, 1);
        testMinion.PauseAI(true);
        testMinion.Stats.HealthPoints.IncBaseValuePerm(5000f);
        testMinion.Stats.CurrentHealth = testMinion.Stats.HealthPoints.Total;
        Game.ObjectManager.AddObject(testMinion);

        var enemyTurret = Game.ObjectManager.GetObjects().Values
            .OfType<LaneTurret>()
            .First(t => t.Team == TeamId.TEAM_CHAOS && !t.Stats.IsDead);
        enemyTurret.SetStatus(StatusFlags.Invulnerable, false);
        enemyTurret.SetIsTargetableToTeam(TeamId.TEAM_ORDER, true);

        float TrueDamageDealtTo(AttackableUnit victim, DamageSource source = DamageSource.DAMAGE_SOURCE_ATTACK)
        {
            float hpBefore = victim.Stats.CurrentHealth;
            victim.TakeDamage(ashe, 100f, DamageType.DAMAGE_TYPE_TRUE, source, false);
            return hpBefore - victim.Stats.CurrentHealth;
        }

        // Kill Annie before Dragon #1 so we verify dead-teammate respawn sync.
        annie.Stats.CurrentHealth = 0;
        annie.Die(ApiFunctionManager.CreateDeathData(
            false, 0, annie, darius, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, 0));
        sim.Run(0.1f);
        That(annie.Stats.IsDead, "Annie is dead before Dragon #1.");

        // Dragon #1: Stack 1 (+8% AD/AP), OnKillDragon, S2C_TeamUpdateDragonBuffCount(1), SRU_Dragon_Death.troy
        int kill1Log = sim.Log.Count;
        dragon.TakeDamage(ashe, 50000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        sim.Run(0.15f);

        That(dragon.Stats.IsDead, "Dragon #1 is slain.");
        That(ashe.Buffs.Count("S5Test_DragonSlayerBuff") == 1 && garen.Buffs.Count("S5Test_DragonSlayerBuff") == 1,
            "Living teammates receive 1 stack of S5Test_DragonSlayerBuff.");
        That(!darius.Buffs.Has("S5Test_DragonSlayerBuff"), "Enemy team does not receive Dragon Slayer.");
        That(sim.Log.Skip(kill1Log).Any(e => e.Packet is S2C_OnEventWorld p && p.EventWorld?.Event is OnKillDragon),
            "Server emits OnKillDragon announcement.");
        That(sim.Log.Skip(kill1Log).Any(e => e.Packet is S2C_TeamUpdateDragonBuffCount p && p.TeamIsOrder && p.Count == 1),
            "Server emits S2C_TeamUpdateDragonBuffCount(Order, 1).");
        uint deathFxHash = HashFunctions.HashString("sru_dragon_death.troy");
        That(sim.Log.Skip(kill1Log).Select(e => e.Packet).OfType<FX_Create_Group>()
            .Any(p => p.FXCreateGroup.Any(g => g.EffectNameHash == deathFxHash)),
            "Dragon death emits SRU_Dragon_Death.troy.");

        That(MathF.Abs(ashe.Stats.AttackDamage.Total - asheBaseAd * 1.08f) < 0.5f,
            $"Stack 1 grants +8% total AD (base={asheBaseAd:0.0}, now={ashe.Stats.AttackDamage.Total:0.0}).");
        That(MathF.Abs(ashe.Stats.AbilityPower.Total - asheBaseAp * 1.08f) < 0.5f,
            $"Stack 1 grants +8% AP (base={asheBaseAp:0.0}, now={ashe.Stats.AbilityPower.Total:0.0}).");

        // Resurrect Annie and verify she catches up on permanent Stack 1.
        annie.Respawn();
        sim.Run(0.15f);
        That(annie.Buffs.Count("S5Test_DragonSlayerBuff") == 1,
            $"Dead teammate receives permanent Dragon Slayer stack on respawn (got {annie.Buffs.Count("S5Test_DragonSlayerBuff")}).");

        // Dragon #2: Stack 2 (+15% damage to minions & monsters)
        var dragon2 = SpawnDragon(dragonCamp!, 2);
        sim.Run(0.1f);
        dragon2.TakeDamage(ashe, 50000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        sim.Run(0.15f);
        That(ashe.Buffs.Count("S5Test_DragonSlayerBuff") == 2, "Teammates reach 2 Dragon Slayer stacks.");
        float dmgMinion2 = TrueDamageDealtTo(testMinion);
        That(MathF.Abs(dmgMinion2 - 115f) < 0.5f, $"Stack 2 deals +15% damage to minions (got {dmgMinion2:0.0}).");

        // Dragon #3: Stack 3 (+5% movement speed)
        var dragon3 = SpawnDragon(dragonCamp!, 3);
        sim.Run(0.1f);
        dragon3.TakeDamage(ashe, 50000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        sim.Run(0.15f);
        That(ashe.Buffs.Count("S5Test_DragonSlayerBuff") == 3, "Teammates reach 3 Dragon Slayer stacks.");
        That(MathF.Abs(ashe.Stats.MoveSpeed.Total - asheBaseMs * 1.05f) < 1f,
            $"Stack 3 grants +5% movement speed (base={asheBaseMs:0.0}, now={ashe.Stats.MoveSpeed.Total:0.0}).");

        // Dragon #4: Stack 4 (+15% damage to turrets)
        float dmgTurretBase = TrueDamageDealtTo(enemyTurret, DamageSource.DAMAGE_SOURCE_SPELL);
        var dragon4 = SpawnDragon(dragonCamp!, 4);
        sim.Run(0.1f);
        dragon4.TakeDamage(ashe, 50000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        sim.Run(0.15f);
        That(ashe.Buffs.Count("S5Test_DragonSlayerBuff") == 4, "Teammates reach 4 Dragon Slayer stacks.");
        float dmgTurret4 = TrueDamageDealtTo(enemyTurret, DamageSource.DAMAGE_SOURCE_SPELL);
        That(MathF.Abs(dmgTurret4 - dmgTurretBase * 1.15f) < 0.5f,
            $"Stack 4 deals +15% damage to turrets (base={dmgTurretBase:0.0}, stack4={dmgTurret4:0.0}).");

        // Dragon #5: Stack 5 + Aspect of the Dragon (doubled bonuses + 150 true damage burn over 3s)
        int kill5Log = sim.Log.Count;
        var dragon5 = SpawnDragon(dragonCamp!, 5);
        sim.Run(0.1f);
        dragon5.TakeDamage(ashe, 50000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        sim.Run(0.15f);

        That(ashe.Buffs.Count("S5Test_DragonSlayerBuff") == 5, "Teammates reach 5 Dragon Slayer stacks.");
        That(ashe.Buffs.Has("S5_AspectOfTheDragon") && garen.Buffs.Has("S5_AspectOfTheDragon"),
            "5th Dragon grants S5_AspectOfTheDragon to living teammates.");
        That(sim.Log.Skip(kill5Log).Any(e => e.Packet is S2C_TeamUpdateDragonBuffCount p && p.TeamIsOrder && p.Count == 5),
            "Server emits S2C_TeamUpdateDragonBuffCount(Order, 5).");

        // Verify doubled bonuses (+16% AD/AP, +10% MS, +30% vs minions, +30% vs turrets).
        That(MathF.Abs(ashe.Stats.AttackDamage.Total - asheBaseAd * 1.16f) < 0.5f,
            $"Aspect doubles AD bonus to +16% (base={asheBaseAd:0.0}, now={ashe.Stats.AttackDamage.Total:0.0}).");
        That(MathF.Abs(ashe.Stats.AbilityPower.Total - asheBaseAp * 1.16f) < 0.5f,
            $"Aspect doubles AP bonus to +16% (base={asheBaseAp:0.0}, now={ashe.Stats.AbilityPower.Total:0.0}).");
        That(MathF.Abs(ashe.Stats.MoveSpeed.Total - asheBaseMs * 1.10f) < 1f,
            $"Aspect doubles MS bonus to +10% (base={asheBaseMs:0.0}, now={ashe.Stats.MoveSpeed.Total:0.0}).");
        float dmgMinion5 = TrueDamageDealtTo(testMinion);
        float dmgTurret5 = TrueDamageDealtTo(enemyTurret, DamageSource.DAMAGE_SOURCE_SPELL);
        That(MathF.Abs(dmgMinion5 - 130f) < 0.5f, $"Aspect doubles minion bonus to +30% (got {dmgMinion5:0.0}).");
        That(MathF.Abs(dmgTurret5 - dmgTurretBase * 1.30f) < 0.5f,
            $"Aspect doubles turret bonus to +30% (base={dmgTurretBase:0.0}, stack5={dmgTurret5:0.0}).");

        // Verify Aspect of the Dragon burn (150 true damage over 3s) on basic attack hit.
        darius.Stats.HealthPoints.IncBaseValuePerm(2000f);
        darius.Stats.CurrentHealth = darius.Stats.HealthPoints.Total;
        WireSim.Place(ashe, new Vector2(1200f, 1200f));
        WireSim.Place(darius, new Vector2(13000f, 13000f));
        sim.Run(0.1f);
        darius.TakeDamage(ashe, 10f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, false);
        float dariusHpAfterHit = darius.Stats.CurrentHealth;
        That(darius.Buffs.Has("S5_AspectOfTheDragonBurn"), "Basic attack with Aspect applies S5_AspectOfTheDragonBurn.");
        sim.Run(3.2f);
        float burnDealt = dariusHpAfterHit - darius.Stats.CurrentHealth;
        That(MathF.Abs(burnDealt - 150f) < 1f, $"Aspect burn deals 150 true damage over 3 seconds (dealt {burnDealt:0.0}).");

        // Verify Ancient Grudge (S5_DragonVengeance): fresh Dragon takes 35% less damage from 5-stack Blue team vs 0-stack Red team.
        var dragon6 = SpawnDragon(dragonCamp!, 6);
        sim.Run(0.1f);
        float d6Hp1 = dragon6.Stats.CurrentHealth;
        dragon6.TakeDamage(darius, 100f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, false);
        float redDmg = d6Hp1 - dragon6.Stats.CurrentHealth;
        float d6Hp2 = dragon6.Stats.CurrentHealth;
        dragon6.TakeDamage(garen, 100f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, false);
        float blueDmg = d6Hp2 - dragon6.Stats.CurrentHealth;
        // Blue has +30% vs monsters (Aspect) and Dragon reduces by 35% (5 * 7%) => 100 * 1.30 * 0.65 = 84.5 vs 100 from Red.
        That(MathF.Abs(redDmg - 100f) < 0.5f && MathF.Abs(blueDmg - 84.5f) < 1f,
            $"Ancient Grudge reduces Dragon damage taken by 7%/stack (red={redDmg:0.0}, blue={blueDmg:0.0}).");

        // Verify persistence through death for both Dragon Slayer and Aspect of the Dragon.
        garen.Stats.CurrentHealth = 0;
        garen.Die(ApiFunctionManager.CreateDeathData(
            false, 0, garen, darius, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_ATTACK, 0));
        sim.Run(0.1f);
        That(garen.Buffs.Count("S5Test_DragonSlayerBuff") == 5 && garen.Buffs.Has("S5_AspectOfTheDragon"),
            "Dragon Slayer stacks and Aspect of the Dragon persist through death.");
    }
}
