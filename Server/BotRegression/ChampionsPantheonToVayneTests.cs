using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using GameServerCore.Content;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static Check;

/// <summary>The easy playtest notes from Pantheon to Vayne: forms, passives, blocks and the effects the client is sent.</summary>
internal static class ChampionsPantheonToVayneTests
{
    internal static readonly Vector2 Spot = new(6900, 6900);

    public static void Run()
    {
        RammusUnrolls();
        PassivesCannotBeClicked();
        MushroomsStay();
        VayneMarksHerTarget();
        ShacoFades();
        TalonShowsHisJump();
        SkarnerHoldsHisVictim();
        ShenThrowsOneBlade();
        PantheonBlocksWhatCounts();
        PantheonLands();
        PantheonAimsHisSpears();
        SingedLeavesHisGas();
        TwitchCountsHisPoison();
        TwitchHides();
        TwistedFateShowsOneCard();
    }

    internal static Vector3 Ground(float dx, float dy = 0) => new(Spot.X + dx, 0, Spot.Y + dy);

    internal static (WireSim Sim, Champion Hero, Champion Enemy) Duel(string name, float distance)
    {
        var sim = new WireSim([(name, "BLUE"), ("Garen", "RED")]);
        var hero = WireSim.Champion(name);
        var enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(enemy);
        WireSim.Place(hero, Spot);
        WireSim.Place(enemy, Spot + new Vector2(distance, 0));
        sim.Run(0.5f);
        return (sim, hero, enemy);
    }

    /// <summary>Learned, and one update later: a spell cannot be cast in the tick it is learned.</summary>
    internal static Chronobreak.GameServer.GameObjects.SpellNS.Spell Ready(WireSim sim, Champion hero, int slot)
    {
        var spell = WireSim.Learn(hero, slot);
        sim.Run(0.1f);
        return spell;
    }

    internal static List<T> Sent<T>(WireSim sim, int from) => sim.Log.Skip(from).Select(s => s.Packet).OfType<T>().ToList();

    internal static List<LeaguePackets.Game.Common.FXCreateData> Effects(WireSim sim, int from, string name)
    {
        uint hash = HashFunctions.HashString(name + ".troy");
        return Sent<FX_Create_Group>(sim, from).SelectMany(p => p.FXCreateGroup)
            .Where(g => g.EffectNameHash == hash).SelectMany(g => g.FXCreateData).ToList();
    }

    internal static bool Killed(WireSim sim, uint effect) => Sent<FX_Kill>(sim, 0).Any(k => k.NetID == effect);

    private static string Form(WireSim sim, Champion hero) =>
        Sent<S2C_ChangeCharacterData>(sim, 0).Last(p => p.SenderNetID == hero.NetId).Data.SkinName;

    private static void RammusUnrolls()
    {
        var (sim, rammus, _) = Duel("Rammus", 3000);
        That(Ready(sim, rammus, 0).TryCast(rammus, rammus.Position3D, rammus.Position3D), "Rammus casts Q.");
        sim.Run(0.5f);
        That(Form(sim, rammus) == "RammusPB", "He rolls up.");
        sim.RunUntil(() => !rammus.HasBuff("PowerBall"), 12);
        sim.Run(0.1f);
        That(Form(sim, rammus) == "Rammus", $"He is himself when the roll runs out ({Form(sim, rammus)}).");
        That(Ready(sim, rammus, 1).TryCast(rammus, rammus.Position3D, rammus.Position3D), "Rammus casts W.");
        sim.Run(0.5f);
        That(Form(sim, rammus) == "RammusDBC", "He curls up.");
        sim.RunUntil(() => !rammus.HasBuff("DefensiveBallCurl"), 12);
        sim.Run(0.1f);
        That(Form(sim, rammus) == "Rammus", "He is himself after W.");
    }

    private static void PassivesCannotBeClicked()
    {
        foreach (var (name, slot, buff) in new[] { ("Teemo", 2, "ToxicShot"), ("Vayne", 1, "VayneSilverBolts"), ("TwistedFate", 2, "") })
        {
            var (sim, hero, _) = Duel(name, 3000);
            hero.LevelUpSpell((byte)slot);
            sim.Run(0.2f);
            var spell = hero.Spells[slot];
            That(spell.Level == 1 && (buff == "" || hero.HasBuff(buff)), $"{name} has learned the passive.");
            That(spell.Sealed && !spell.TryCast(hero, hero.Position3D, hero.Position3D), $"{name}'s passive cannot be cast.");
        }
    }

    private static void MushroomsStay()
    {
        var (sim, teemo, _) = Duel("Teemo", 3000);
        for (int i = 0; i < 3; i++)
        {
            That(Ready(sim, teemo, 3).TryCast(null, Ground(150 + 40 * i), Ground(150 + 40 * i)), "Teemo throws a mushroom.");
            sim.Run(1.5f);
        }
        var shrooms = Game.ObjectManager.GetObjects().Values.OfType<Minion>().Where(m => m.Model == "TeemoMushroom").ToList();
        That(shrooms.Count == 3 && new[] { 150, 190, 230 }.All(x => shrooms.Any(m => Vector2.Distance(m.Position, Spot + new Vector2(x, 0)) < 5)),
            $"Mushrooms stay where they land: {string.Join(" ", shrooms.Select(m => m.Position - Spot))}.");
    }

    private static void VayneMarksHerTarget()
    {
        var (sim, vayne, enemy) = Duel("Vayne", 400);
        vayne.LevelUpSpell(1);
        sim.Run(0.2f);
        int start = sim.Log.Count;
        WireSim.Attack(vayne, enemy);
        sim.RunUntil(() => Effects(sim, start, "vayne_W_ring2").Count == 1, 6);
        WireSim.Stop(vayne);
        var one = Effects(sim, start, "vayne_W_ring1");
        var two = Effects(sim, start, "vayne_W_ring2");
        That(one.Count == 1 && one[0].BindNetID == enemy.NetId && two[0].BindNetID == enemy.NetId, "One ring, then two, on the target.");
        sim.Run(0.2f);
        That(Killed(sim, one[0].NetAssignedNetID) && !Killed(sim, two[0].NetAssignedNetID), "The second mark replaces the first.");
        sim.Run(5);
        That(Killed(sim, two[0].NetAssignedNetID), "The mark goes with the stacks.");
    }

    private static void ShacoFades()
    {
        var (sim, shaco, _) = Duel("Shaco", 3000);
        That(Ready(sim, shaco, 0).TryCast(null, Ground(300), Ground(300)), "Shaco casts Q.");
        sim.Run(0.5f);
        That(shaco.HasBuff("DeceiveStealth") && Sent<S2C_SetFadeOut>(sim, 0).Any(f => f.SenderNetID == shaco.NetId && f.FadeTargetValue < 0.5f), "He fades.");
        sim.RunUntil(() => !shaco.HasBuff("DeceiveStealth"), 6);
        sim.Run(0.1f);
        That(Sent<S2C_SetFadeOut>(sim, 0).Last(f => f.SenderNetID == shaco.NetId).FadeTargetValue == 1, "He comes back.");
    }

    private static void TalonShowsHisJump()
    {
        var (sim, talon, enemy) = Duel("Talon", 500);
        int start = sim.Log.Count;
        That(Ready(sim, talon, 2).TryCast(enemy, enemy.Position3D, enemy.Position3D), "Talon casts E.");
        sim.Run(1);
        That(Effects(sim, start, "talon_E_cast").Count == 1 && Effects(sim, start, "talon_E_tar").Count == 1, "Both effects are sent once.");
    }

    private static void SkarnerHoldsHisVictim()
    {
        var (sim, skarner, enemy) = Duel("Skarner", 200);
        int start = sim.Log.Count;
        That(Ready(sim, skarner, 3).TryCast(enemy, enemy.Position3D, enemy.Position3D), "Skarner casts R.");
        sim.Run(1);
        var held = new[] { "tar_04", "beam", "tail_tip" }.SelectMany(n => Effects(sim, start, "Skarner_Base_R_" + n)).ToList();
        That(held.Count == 3 && held.All(f => !Killed(sim, f.NetAssignedNetID)), $"Shell, beam and tail are shown ({held.Count}).");
        sim.RunUntil(() => !enemy.HasBuff("SkarnerImpale"), 4);
        sim.Run(0.1f);
        That(held.All(f => Killed(sim, f.NetAssignedNetID)), "They end with the hold.");
    }

    private static void ShenThrowsOneBlade()
    {
        var (sim, shen, enemy) = Duel("Shen", 350);
        int start = sim.Log.Count;
        That(Ready(sim, shen, 0).TryCast(enemy, enemy.Position3D, enemy.Position3D), "Shen casts Q.");
        sim.Run(1.5f);
        That(Effects(sim, start, "shen_vorpalStar_mis").Count == 0, "The blade is the missile, not an effect on Shen.");
        That(Ready(sim, shen, 2).TryCast(null, Ground(500), Ground(500)), "Shen casts E.");
        sim.Run(1.5f);
        That(Sent<S2C_PlayAnimation>(sim, start).Count(p => p.SenderNetID == shen.NetId && p is { AnimationName: "Dash", SpeedRatio: 1 }) == 1, "He plays the dash.");
        That(Sent<S2C_StopAnimation>(sim, start).Any(p => p.SenderNetID == shen.NetId && p.AnimationName == "Dash"), "And stops it.");
    }

    private static NeutralMinion Monster(string model, Vector2 at)
    {
        var ground = new Vector3(at.X, 0, at.Y);
        var camp = new NeutralMinionCamp("TestCamp_" + model, ground, "Camp", "Camp", 900);
        Game.ObjectManager.AddObject(camp);
        var monster = new NeutralMinion("Test_" + model, model, ground, ground + new Vector3(1, 0, 0), camp);
        camp.Minions.Add(monster);
        Game.ObjectManager.AddObject(monster);
        return monster;
    }

    private static void PantheonBlocksWhatCounts()
    {
        var (sim, pantheon, enemy) = Duel("Pantheon", 150);
        WireSim.Attack(pantheon, enemy);
        sim.RunUntil(() => pantheon.HasBuff("PantheonpassiveShield"), 12);
        WireSim.Stop(pantheon);
        pantheon.Stats.HealthRegeneration.BaseValue = 0;

        float Lost(ObjAIBase from)
        {
            pantheon.Stats.CurrentHealth = pantheon.Stats.HealthPoints.Total;
            pantheon.TakeDamage(from, 60, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK);
            return pantheon.Stats.HealthPoints.Total - pantheon.Stats.CurrentHealth;
        }

        void Recharge()
        {
            sim.Run(0.1f);
            Chronobreak.GameServer.API.ApiFunctionManager.AddBuff("PantheonpassiveShield", 25000, 1, null, pantheon, pantheon);
            sim.Run(0.1f);
            That(pantheon.HasBuff("PantheonpassiveShield"), "The shield is up.");
        }

        var minion = new LaneMinion("t", "SRU_ChaosMinionMelee", Spot + new Vector2(0, 200), Barrack.Manager[TeamId.TEAM_CHAOS][0], new MinionData(), 0, 1);
        Game.ObjectManager.AddObject(minion);
        var blue = Monster("SRU_Blue", Spot + new Vector2(0, -300));
        var krug = Monster("SRU_KrugMini", Spot + new Vector2(200, -300));
        var dragon = Monster("SRU_Dragon", Spot + new Vector2(-300, -300));
        sim.Run(0.1f);
        That(Lost(minion) > 0 && pantheon.HasBuff("PantheonpassiveShield"), "A lane minion hits him and does not use up the block.");
        That(Lost(krug) > 0 && pantheon.HasBuff("PantheonpassiveShield"), "Nor does a small monster.");
        foreach (var attacker in new ObjAIBase[] { enemy, blue, dragon })
        {
            That(Lost(attacker) == 0, $"{attacker.Model} is blocked.");
            sim.Run(0.1f);
            That(!pantheon.HasBuff("PantheonpassiveShield"), $"{attacker.Model} uses up the block.");
            That(Lost(attacker) > 0, $"The next hit of {attacker.Model} lands.");
            Recharge();
        }
    }

    private static void PantheonLands()
    {
        var (sim, pantheon, enemy) = Duel("Pantheon", 450);
        int start = sim.Log.Count;
        That(Ready(sim, pantheon, 1).TryCast(enemy, enemy.Position3D, enemy.Position3D), "Pantheon casts W.");
        sim.Run(2);
        That(Effects(sim, start, "Pantheon_Base_W_tar").Count == 1, "The landing shows, with its sound.");
    }

    private static void PantheonAimsHisSpears()
    {
        var (sim, pantheon, _) = Duel("Pantheon", 3000);
        foreach (var aim in new[] { new Vector2(1, 0), new Vector2(0, 1), new Vector2(-1, 0) })
        {
            int start = sim.Log.Count;
            That(Ready(sim, pantheon, 2).TryCast(null, Ground(400 * aim.X, 400 * aim.Y), Ground(400 * aim.X, 400 * aim.Y)), "Pantheon casts E.");
            sim.Run(0.5f);
            That(Effects(sim, start, "Pantheon_Base_E_cas").Count == 1, "The spears start right after his only wind-up.");
            sim.Run(2.5f);
            var spears = Effects(sim, start, "Pantheon_Base_E_cas");
            That(spears.Count == 1 && Vector2.Distance(new(spears[0].OrientationVector.X, spears[0].OrientationVector.Z), -aim) < 0.1f,
                $"The client gets the direction it draws as {aim}.");
            That(Killed(sim, spears[0].NetAssignedNetID), "The spears end with the channel.");
        }
    }

    private static void TwitchCountsHisPoison()
    {
        var (sim, twitch, enemy) = Duel("Twitch", 400);
        int start = sim.Log.Count;
        WireSim.Attack(twitch, enemy);
        sim.RunUntil(() => Effects(sim, start, "twitch_poison_counter_06").Count > 0, 14);
        sim.Run(3);
        WireSim.Stop(twitch);
        That(Effects(sim, start, "Twitch_Venom_Debuff_buf").Count == 0, "No poison burst on attacks.");
        var counters = Enumerable.Range(1, 6).Select(i => Effects(sim, start, "twitch_poison_counter_0" + i)).ToList();
        That(counters.All(c => c.Count == 1 && c[0].BindNetID == enemy.NetId), $"One counter for each stack ({string.Join(" ", counters.Select(c => c.Count))}).");
        That(counters.Take(5).All(c => Killed(sim, c[0].NetAssignedNetID)) && !Killed(sim, counters[5][0].NetAssignedNetID), "Only the newest one stays.");
        sim.Run(8);
        That(!enemy.HasBuff("DeadlyVenom") && Killed(sim, counters[5][0].NetAssignedNetID), "It goes with the poison.");
    }

    private static void TwistedFateShowsOneCard()
    {
        var (sim, tf, _) = Duel("TwistedFate", 3000);
        int start = sim.Log.Count;
        That(Ready(sim, tf, 1).TryCast(tf, tf.Position3D, tf.Position3D), "Twisted Fate shuffles.");
        sim.Run(0.3f);
        Spells.TwistedFateKit.LockCard(tf, Spells.TwistedFateKit.CardType.Gold);
        sim.Run(0.3f);
        var shuffles = new[] { "Blue", "Red", "Gold" }.SelectMany(c => Effects(sim, start, $"TwistedFate_Base_W_{c}Card")).ToList();
        That(tf.HasBuff("GoldCardPreAttack") && shuffles.Count > 0 && shuffles.All(f => Killed(sim, f.NetAssignedNetID)), $"No shuffled cards behind the chosen one ({shuffles.Count}).");
    }

    private static void TwitchHides()
    {
        var (sim, twitch, _) = Duel("Twitch", 3000);
        That(Ready(sim, twitch, 0).TryCast(twitch, twitch.Position3D, twitch.Position3D), "Twitch casts Q.");
        sim.RunUntil(() => twitch.HasBuff("TwitchHideInShadows"), 3);
        sim.Run(0.2f);
        That(twitch.HasBuff("TwitchHideInShadows") && Sent<S2C_SetFadeOut>(sim, 0).Any(f => f.SenderNetID == twitch.NetId && f.FadeTargetValue < 0.5f), "He fades.");
        sim.RunUntil(() => !twitch.HasBuff("TwitchHideInShadows"), 10);
        sim.Run(0.1f);
        That(Sent<S2C_SetFadeOut>(sim, 0).Last(f => f.SenderNetID == twitch.NetId).FadeTargetValue == 1, "He comes back.");
        That(Effects(sim, 0, "Twitch_Base_Q_Buff_Hands").Count == 2, "Both hands show the attack speed.");
    }

    private static void SingedLeavesHisGas()
    {
        var (sim, singed, _) = Duel("Singed", 3000);
        int start = sim.Log.Count;
        That(Ready(sim, singed, 0).TryCast(singed, singed.Position3D, singed.Position3D), "Singed casts Q.");
        WireSim.MoveTo(singed, Spot + new Vector2(600, 0));
        sim.Run(2);
        var gas = Effects(sim, start, "Acidtrail_buf").Concat(Effects(sim, start, "Acidtrail_buf_red")).ToList();
        That(gas.Count > 0 && gas.All(g => g.BindNetID == singed.NetId), $"The gas streams from Singed ({gas.Count}).");
        singed.Spells.Q.SetCooldown(0);
        That(singed.Spells.Q.TryCast(singed, singed.Position3D, singed.Position3D), "Singed stops.");
        sim.Run(0.2f);
        That(gas.All(g => Killed(sim, g.NetAssignedNetID)), "The streams stop with the toggle.");
        That(Ready(sim, singed, 1).TryCast(null, Ground(900), Ground(900)), "Singed casts W.");
        sim.Run(1);
        var pool = Effects(sim, start, "MegaAdhesive_green_pool");
        That(pool.Count == 1 && pool[0].BindNetID == 0, "The pool is placed on the ground, not on a unit.");
    }
}
