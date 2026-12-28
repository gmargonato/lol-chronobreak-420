using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Content;
using GameServerCore.Enums;
using LeaguePackets.Game;
using LeaguePackets.Game.Common;
using static Check;

/// <summary>Maokai W/E/R, Master Yi Q, Miss Fortune E/R and Mordekaiser's custom passive, W, E and R effects.</summary>
internal static class ChampionsMaokaiToMordekaiserTests
{
    private static readonly Vector2 Spot = new(6900, 6900);
    private static readonly Vector2 Away = new(2500, 2500);

    private static WireSim _sim = null!;
    private static Champion _enemy = null!;
    private static Champion _other = null!;

    public static void Run()
    {
        _sim = new WireSim(("Maokai", "BLUE"), ("MasterYi", "BLUE"), ("MissFortune", "BLUE"), ("Mordekaiser", "BLUE"),
            ("Garen", "RED"), ("Annie", "RED"));
        var maokai = WireSim.Champion("Maokai");
        var yi = WireSim.Champion("MasterYi");
        var mf = WireSim.Champion("MissFortune");
        var morde = WireSim.Champion("Mordekaiser");
        _enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        _other = WireSim.Champion("Annie", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(_enemy);
        WireSim.MakeDummy(_other);
        Park(maokai, yi, mf, morde, _enemy, _other);
        _sim.Run(0.5f);

        MaokaiDash(maokai);
        MaokaiSapling(maokai);
        MaokaiRing(maokai);
        Park(maokai);
        YiStrike(yi);
        Park(yi);
        MakeItRain(mf);
        BulletTime(mf);
        Park(mf);
        MordeBar(morde);
        MordeStorm(morde);
        MordeChildren(morde);
        // Its own game, with Mordekaiser as the viewer, to see what is sent to him.
        MordeSyphon();
    }

    private static LaneMinion LaneMinionAt(TeamId team, Vector2 at)
    {
        var minion = new LaneMinion("t" + Guid.NewGuid(), team == TeamId.TEAM_ORDER ? "SRU_OrderMinionMelee" : "SRU_ChaosMinionMelee",
            at, Barrack.Manager[team][0], new MinionData(), 0, 1);
        Game.ObjectManager.AddObject(minion);
        return minion;
    }

    private static NeutralMinion MonsterAt(string model, Vector2 at)
    {
        var ground = new Vector3(at.X, 0, at.Y);
        var camp = new NeutralMinionCamp("TestCamp_" + model, ground, "Camp", "Camp", 900);
        Game.ObjectManager.AddObject(camp);
        var monster = new NeutralMinion("Test_" + model, model, ground, ground + new Vector3(1, 0, 0), camp);
        camp.Minions.Add(monster);
        Game.ObjectManager.AddObject(monster);
        return monster;
    }

    private static void MordeSyphon()
    {
        _sim = new WireSim(("Mordekaiser", "BLUE"), ("Garen", "RED"), ("Sivir", "RED"), ("Olaf", "RED"));
        var morde = WireSim.Champion("Mordekaiser");
        var garen = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        var sivir = WireSim.Champion("Sivir", TeamId.TEAM_CHAOS);
        var olaf = WireSim.Champion("Olaf", TeamId.TEAM_CHAOS);
        foreach (var dummy in new[] { garen, sivir, olaf }) WireSim.MakeDummy(dummy);
        var parked = new Vector2(10500, 2500);
        Champion[] targets = [garen, sivir, olaf];
        void SendAway(Champion unit) => WireSim.Place(unit, parked + new Vector2(0, 600 * Array.IndexOf(targets, unit)));
        foreach (var unit in targets) SendAway(unit);
        WireSim.Place(morde, Spot);
        // What the first enemy's client is sent, for the other team's marker.
        var enemyLog = new List<LeaguePackets.BasePacket>();
        Game.PacketServer.PacketHandlerManager.PacketSink = (user, packet, _) =>
        {
            if (user <= 0) _sim.Log.Add(new WireSim.Sent(_sim.Tick, packet));
            else if (user == garen.ClientId) enemyLog.Add(packet);
        };
        _sim.Run(1);

        int Preloads() => _sim.Log.Count(s => s.Packet is S2C_PreloadCharacterData { SkinName: "Velkoz", SkinID: 0 });
        List<string> Names(int from) => _sim.Log.Skip(from).Select(s => s.Packet).OfType<ChangeSlotSpellData>()
            .Where(p => p.SenderNetID == morde.NetId && p.ChangeSpellData is ChangeSpellDataSpellName { SpellSlot: 2 })
            .Select(p => ((ChangeSpellDataSpellName)p.ChangeSpellData).SpellName).ToList();
        List<float> Ranges(int from) => _sim.Log.Skip(from).Select(s => s.Packet).OfType<ChangeSlotSpellData>()
            .Where(p => p.SenderNetID == morde.NetId && p.ChangeSpellData is ChangeSpellDataRangeDisplay { SpellSlot: 2 })
            .Select(p => ((ChangeSpellDataRangeDisplay)p.ChangeSpellData).OverrideCastRangeDisplay).ToList();
        void Told(int from, string when)
        {
            var packets = _sim.Log.Skip(from).Select(s => s.Packet).ToList();
            int name = packets.FindLastIndex(p => p is ChangeSlotSpellData { ChangeSpellData: ChangeSpellDataSpellName { SpellSlot: 2 } });
            int range = packets.FindLastIndex(p => p is ChangeSlotSpellData { ChangeSpellData: ChangeSpellDataRangeDisplay { SpellSlot: 2 } });
            int line = packets.FindLastIndex(p => p is ChangeSlotSpellData { ChangeSpellData: ChangeSpellDataTargetingType
                { SpellSlot: 2, TargetingType: (byte)TargetingType.Location } });
            That(Names(from).LastOrDefault() == "MordekaiserSyphonOfDestruction" && Ranges(from).LastOrDefault() == 700 && line > name && range > name,
                $"{when}: his own spell, aimed as a line, shown 700 long ({string.Join(",", Names(from))}; {string.Join(",", Ranges(from))}).");
            That(!packets.OfType<S2C_AmmoUpdate>().Any(p => p.SenderNetID == morde.NetId && p.SpellSlot == 2), $"{when}: no charges.");
            That(morde.Spells.E.SpellName == "MordekaiserSyphonOfDestruction", $"{when}: the server keeps his own E.");
        }
        void PreloadedFirst(int from, string when)
        {
            var packets = _sim.Log.Skip(from).Select(s => s.Packet).ToList();
            int preload = packets.FindIndex(p => p is S2C_PreloadCharacterData { SkinName: "Velkoz", SkinID: 0 });
            int aim = packets.FindIndex(p => p is ChangeSlotSpellData { ChangeSpellData: ChangeSpellDataRangeDisplay { SpellSlot: 2, OverrideCastRangeDisplay: 700 } });
            That(preload >= 0 && preload < aim, $"{when}: Vel'Koz is loaded before the aim is sent ({preload}, {aim}).");
        }

        That(Preloads() == 1 && Names(0).Count == 1, $"Told once at match start ({Preloads()}, {Names(0).Count}).");
        PreloadedFirst(0, "Match start");
        Told(0, "Before E is learned");
        int start = _sim.Log.Count;
        var e = WireSim.Learn(morde, 2);
        _sim.Run(0.2f);
        Told(start, "After learning");
        That(Names(start).Count == 1 && Preloads() == 1, "Told once more, without loading again.");
        start = _sim.Log.Count;
        e.SetLevel(2);
        e.SetLevel(1);
        _sim.Run(0.2f);
        That(Names(start).Count == 0, "A rank-up says nothing new.");
        Game.ObjectManager.OnReconnect(0, morde.Team, true);
        That(Names(start).Count == 1 && Preloads() == 2, "A reconnecting client is told again.");
        PreloadedFirst(start, "Reconnect");
        Told(start, "Reconnect");

        start = _sim.Log.Count;
        That(morde.SwapChampion("Garen", 0), "Swap Mordekaiser -> Garen.");
        _sim.Run(0.5f);
        That(Names(start).LastOrDefault() == morde.Spells.E.SpellName && morde.Spells.E.SpellName != "MordekaiserSyphonOfDestruction",
            $"Garen has his own E ({string.Join(",", Names(start))}).");
        That(Ranges(start).LastOrDefault() == 0, "The arrow's length is undone.");
        start = _sim.Log.Count;
        // With a skin, to see that Vel'Koz's effects still come from his base package.
        That(morde.SwapChampion("Mordekaiser", 1), "Swap back to Mordekaiser.");
        _sim.Run(0.5f);
        PreloadedFirst(start, "Swap back");
        Told(start, "Swap back");
        WireSim.Stop(morde);
        WireSim.Place(morde, Spot);
        e = WireSim.Learn(morde, 2);
        _sim.Run(0.2f);
        Told(start, "Learned after a swap");

        var profile = Chronobreak.GameServer.Scripting.CSharp.GenericBot.ProfileOf(e)!;
        That(profile.Shape == Chronobreak.GameServer.Scripting.CSharp.ShotShape.Line && profile.Delay == 0.5f
            && profile.HalfWidth == 87.5f && profile.Range == 700,
            $"Bots aim a delayed line ({profile.Shape}, {profile.Delay}, {profile.HalfWidth}, {profile.Range}).");

        var data = e.Data;
        float Damage(AttackableUnit unit) => AfterResist(data.Effect3Amount[1] + morde.Stats.AbilityPower.Total * data.Coefficient, unit.Stats.MagicResist.Total);
        float Gap(AttackableUnit unit) => Vector2.Distance(unit.Position, morde.Position);
        Vector3 Ground(Vector2 at) => new(at.X, morde.Position3D.Y, at.Y);
        void Cast(Vector2 at)
        {
            WireSim.Stop(morde);
            e.SetCooldown(0);
            _sim.Run(0.05f);
            That(e.TryCast(null, Ground(at), Ground(at)), "E casts.");
        }
        void Reset(float distance, Champion unit)
        {
            _sim.Run(1);
            WireSim.Place(morde, Spot);
            WireSim.Place(unit, Spot + new Vector2(distance, 0));
            _sim.Run(0.1f);
            Heal(unit);
        }
        List<MissileReplication> Rifts(int from) => _sim.Log.Skip(from).Select(s => s.Packet).OfType<MissileReplication>()
            .Where(p => p.CastInfo.SpellHash == HashFunctions.HashString("VelkozWMissile")).ToList();
        int Destroyed(int from, MissileReplication rift) =>
            _sim.Log.Skip(from).Count(s => s.Packet is S2C_DestroyClientMissile d && d.SenderNetID == rift.SenderNetID);
        FXCreateGroupData Sent(int from, string name) => _sim.Log.Skip(from).Select(s => s.Packet).OfType<FX_Create_Group>()
            .SelectMany(p => p.FXCreateGroup).First(g => g.EffectNameHash == HashFunctions.HashString(name));

        // Timing, visuals and the pull from afar.
        Reset(600, garen);
        start = _sim.Log.Count;
        enemyLog.Clear();
        float health = morde.Stats.CurrentHealth;
        Cast(garen.Position);
        var marker = Fx(start, "Velkoz_Base_W_Telegraph_Green.troy");
        That(marker.Count == 1 && Fx(start, "Velkoz_Base_W_Telegraph_Red.troy").Count == 0, "His team sees the green marker at once.");
        That(enemyLog.OfType<FX_Create_Group>().SelectMany(p => p.FXCreateGroup)
            .Count(g => g.EffectNameHash == HashFunctions.HashString("Velkoz_Base_W_Telegraph_Red.troy")) == 1, "The enemy sees the red one.");
        _sim.Run(0.45f);
        That(Lost(garen) == 0 && MathF.Abs(Gap(garen) - 600) < 5, "Nothing happens before 0.5 s.");
        That(Fx(start, "Velkoz_Base_W_Explode.troy").Count == 0, "No explosion yet.");
        _sim.Run(0.5f);
        That(MathF.Abs(Lost(garen) - Damage(garen)) < 1, $"The rift deals {Damage(garen):0.0} and only once ({Lost(garen):0.0}).");
        That(MathF.Abs(Gap(garen) - 350) < 15, $"A target at 600 ends 250 closer ({Gap(garen)}).");
        var explosions = Fx(start, "Velkoz_Base_W_Explode.troy");
        That(explosions.Count == 4 && explosions.Distinct().Count() == 4, $"Four explosions along the line ({explosions.Count}).");
        var group = Sent(start, "Velkoz_Base_W_Telegraph_Green.troy");
        That(group.PackageHash == HashFunctions.HashStringNorm("[Character]Velkoz00"), "From Vel'Koz's base package whatever Mordekaiser wears.");
        That(group.FXCreateData[0].OrientationVector.X > 0.99f && MathF.Abs(group.FXCreateData[0].ScriptScale - 700f / 1210f) < 0.01f,
            "The marker points along the cast and is shrunk to 700.");
        var rifts = Rifts(start);
        That(rifts.Count == 1 && MathF.Abs(Vector3.Distance(rifts[0].StartPoint, rifts[0].EndPoint) - 700) < 1
            && rifts[0].EndPoint.X > rifts[0].StartPoint.X, "One rift flies 700 towards the mouse.");
        That(!_sim.Log.Skip(start).Any(s => s.Packet is S2C_LineMissileHitList), "The rift hits nothing.");
        That(!garen.Buffs.All().Any(b => b.Name.StartsWith("Velkoz", StringComparison.OrdinalIgnoreCase)), "Nothing of Vel'Koz's kit applies.");
        _sim.Run(1);
        That(Killed(start, marker) && Killed(start, explosions) && Destroyed(start, rifts[0]) == 1, "Marker, rift and explosions are removed.");
        var answers = _sim.Log.Skip(start).Select(s => s.Packet).OfType<NPC_CastSpellAns>().Where(a => a.CastInfo.SpellSlot == 2).ToList();
        That(answers.Count == 1 && answers[0].CastInfo.SpellHash == HashFunctions.HashString("MordekaiserSyphonOfDestruction")
            && answers[0].CastInfo.ManaCost == 0, "One cast answer, of his own spell and free: his swing plays.");
        That(e.CurrentCooldown > 3 && e.CurrentCooldown <= 6 * (1 - morde.Stats.CooldownReduction.Total) + 0.01f, $"6 s cooldown ({e.CurrentCooldown}).");
        That(morde.Stats.CurrentHealth >= health, "E costs no health.");

        // Anywhere beyond 700, in any direction, it casts at once; the client's click has no height.
        SendAway(garen);
        _sim.Run(1);
        WireSim.Place(morde, Spot);
        _sim.Run(0.2f);
        var home = morde.Position;
        for (int i = 0; i < 24; i++)
        {
            var dir = new Vector2(MathF.Cos(i * MathF.PI / 12 + 0.01f), MathF.Sin(i * MathF.PI / 12 + 0.01f));
            float far = i % 3 == 0 ? 701 : i % 3 == 1 ? 1500 : 5000;
            var click = home + dir * far;
            Vector3 at = i % 2 == 0 ? Ground(click) : new Vector3(click.X, 0, click.Y);
            start = _sim.Log.Count;
            e.SetCooldown(0);
            That(e.TryCast(null, at, at), $"E at {far} casts at once (angle {i * 15}).");
            _sim.Run(0.7f);
            var rift = Rifts(start);
            var flown = rift[0].EndPoint - rift[0].StartPoint;
            That(rift.Count == 1 && Vector2.Distance(morde.Position, home) < 1 && MathF.Abs(flown.Length() - 700) < 1
                && Vector2.Distance(Vector2.Normalize(new Vector2(flown.X, flown.Z)), dir) < 0.02f, $"Without walking, 700 that way (angle {i * 15}).");
        }

        // The line's width and ends, the target's size counted.
        float reach = 87.5f + garen.CollisionRadius;
        foreach (var (offset, hit, where) in new (Vector2, bool, string)[]
        {
            (new(400, reach - 4), true, "just inside the side"),
            (new(400, -(reach - 4)), true, "just inside the other side"),
            (new(400, reach + 4), false, "just outside the side"),
            (new(700 + reach - 4, 0), true, "just inside the far end"),
            (new(700 + reach + 4, 0), false, "just past the far end"),
            (new(-(reach + 4), 0), false, "behind him"),
        })
        {
            _sim.Run(1);
            WireSim.Place(morde, Spot);
            WireSim.Place(garen, Spot + offset);
            _sim.Run(0.1f);
            Heal(garen);
            That(Vector2.Distance(garen.Position, Spot + offset) < 2, $"Placed {where}.");
            // A click well short of the target: the line is 700 long anyway.
            Cast(Spot + new Vector2(150, 0));
            _sim.Run(0.7f);
            That(Lost(garen) > 0 == hit, $"A target {where} is {(hit ? "" : "not ")}hit ({Lost(garen)}).");
        }

        // Stopping in front of him, and towards where he stands when the claws rise.
        Reset(200, garen);
        Cast(garen.Position);
        _sim.Run(1);
        That(MathF.Abs(Gap(garen) - morde.CollisionRadius - garen.CollisionRadius) < 10, $"A close target stops in front of him ({Gap(garen)}).");
        Reset(500, garen);
        Cast(garen.Position);
        _sim.Run(0.3f);
        WireSim.Place(morde, Spot + new Vector2(500, 500));
        _sim.Run(0.7f);
        That(garen.Position.Y > Spot.Y + 200 && MathF.Abs(garen.Position.X - Spot.X - 500) < 15, $"The pull follows him ({garen.Position}).");

        // Stepping out in time.
        Reset(500, garen);
        Cast(garen.Position);
        _sim.Run(0.3f);
        WireSim.Place(garen, Spot + new Vector2(500, 400));
        _sim.Run(0.7f);
        That(Lost(garen) == 0, "Leaving the line in time avoids it.");

        // A stun after the cast does not stop it; one during the swing does.
        Reset(500, garen);
        Cast(garen.Position);
        _sim.Run(0.35f);
        morde.SetStatus(StatusFlags.Stunned, true);
        _sim.Run(0.5f);
        morde.SetStatus(StatusFlags.Stunned, false);
        That(Lost(garen) > 0, "A stun after the cast does not stop the rift.");
        Reset(500, garen);
        start = _sim.Log.Count;
        Cast(garen.Position);
        _sim.Run(0.1f);
        morde.SetStatus(StatusFlags.Stunned, true);
        _sim.Run(0.2f);
        morde.SetStatus(StatusFlags.Stunned, false);
        _sim.Run(0.7f);
        That(Lost(garen) == 0 && Fx(start, "Velkoz_Base_W_Explode.troy").Count == 0, "An interrupted swing raises nothing.");
        That(Killed(start, Fx(start, "Velkoz_Base_W_Telegraph_Green.troy")) && Destroyed(start, Rifts(start)[0]) == 1, "The marker and rift go.");

        // A spell shield blocks both; crowd control immunity only the pull.
        SendAway(garen);
        Reset(500, sivir);
        WireSim.Learn(sivir, 2).TryCast(null, sivir.Position3D, sivir.Position3D);
        _sim.Run(0.1f);
        Cast(sivir.Position);
        _sim.Run(1);
        That(Lost(sivir) == 0 && MathF.Abs(Gap(sivir) - 500) < 10, $"A spell shield blocks damage and pull ({Lost(sivir)}, {Gap(sivir)}).");
        That(!sivir.HasBuff("Spell Shield"), "And is used up.");
        SendAway(sivir);
        Reset(500, olaf);
        WireSim.Learn(olaf, 3).TryCast(null, olaf.Position3D, olaf.Position3D);
        _sim.Run(0.3f);
        That(olaf.HasBuff("OlafRagnarok"), "Olaf is immune.");
        Cast(olaf.Position);
        _sim.Run(1);
        That(Lost(olaf) > 0 && MathF.Abs(Gap(olaf) - 500) < 10, $"An immune target is hurt but not pulled ({Lost(olaf)}, {Gap(olaf)}).");
        SendAway(olaf);

        // Minions and camp monsters move, the dragon does not.
        foreach (var (name, make, moves) in new (string, Func<Vector2, AttackableUnit>, bool)[]
        {
            ("A minion", at => LaneMinionAt(TeamId.TEAM_CHAOS, at), true),
            ("A camp monster", at => MonsterAt("SRU_Razorbeak", at), true),
            ("The dragon", at => MonsterAt("SRU_Dragon", at), false),
        })
        {
            _sim.Run(1);
            WireSim.Place(morde, Spot);
            var unit = make(Spot + new Vector2(600, 0));
            _sim.Run(0.1f);
            unit.Stats.HealthPoints.FlatBonus = 100000;
            unit.Stats.CurrentHealth = unit.Stats.HealthPoints.Total;
            unit.Stats.HealthRegeneration.BaseValue = 0;
            WireSim.Place(unit, Spot + new Vector2(600, 0));
            Cast(unit.Position);
            _sim.Run(0.45f);
            var before = unit.Position;
            float hp = unit.Stats.CurrentHealth;
            _sim.Run(0.35f);
            float moved = Vector2.Distance(before, unit.Position);
            That(hp - unit.Stats.CurrentHealth >= Damage(unit) - 1, $"{name} takes the damage.");
            That(moves ? moved > 200 : moved < 80, $"{name} moved {moved}.");
            unit.SetToRemove();
            _sim.Run(0.1f);
        }

        // Death before it erupts.
        Reset(500, garen);
        start = _sim.Log.Count;
        Cast(garen.Position);
        _sim.Run(0.35f);
        Die(morde, garen);
        _sim.Run(0.7f);
        That(Lost(garen) == 0 && MathF.Abs(Vector2.Distance(garen.Position, Spot) - 500) < 10, "His death stops damage and pull.");
        That(Fx(start, "Velkoz_Base_W_Explode.troy").Count == 0 && Killed(start, Fx(start, "Velkoz_Base_W_Telegraph_Green.troy"))
            && Destroyed(start, Rifts(start)[0]) == 1, "The marker and rift go, nothing explodes.");

        // None of the old look, to either side, in the whole game.
        var sentEffects = _sim.Log.Select(s => s.Packet).Concat(enemyLog).OfType<FX_Create_Group>()
            .SelectMany(p => p.FXCreateGroup).Select(g => g.EffectNameHash).ToHashSet();
        foreach (string old in new[]
        {
            "Swain_shadowGrasp_warning_green.troy", "Swain_shadowGrasp_warning_red.troy", "SwainShadowGraspRootTemp.troy", "Thresh_E_mis.troy",
            "mordakaiser_siphonOfDestruction_self.troy", "mordakaiser_siphonOfDestruction_tar.troy", "mordakaiser_siphonOfDestruction_tar_02.troy", "mordekaiser_siphonOfDestruction_cas.troy",
        })
        {
            That(!sentEffects.Contains(HashFunctions.HashString(old)), $"{old} is never sent.");
        }
        That(!_sim.Log.Any(s => s.Packet is S2C_PreloadCharacterData { SkinName: "Thresh" or "Swain" }), "Neither Thresh nor Swain is loaded.");
    }

    private static void Park(params Champion[] units)
    {
        for (int i = 0; i < units.Length; i++)
        {
            WireSim.Stop(units[i]);
            WireSim.Place(units[i], Away + new Vector2(units[i].Team == TeamId.TEAM_ORDER ? 0 : 8000, 600 * i));
        }
    }

    private static List<uint> Fx(int from, string name)
    {
        uint hash = HashFunctions.HashString(name);
        return _sim.Log.Skip(from).Select(s => s.Packet).OfType<FX_Create_Group>()
            .SelectMany(p => p.FXCreateGroup).Where(g => g.EffectNameHash == hash)
            .SelectMany(g => g.FXCreateData).Select(d => d.NetAssignedNetID).ToList();
    }

    private static bool Killed(int from, IEnumerable<uint> ids)
    {
        var killed = _sim.Log.Skip(from).Select(s => s.Packet).OfType<FX_Kill>().Select(k => k.NetID).ToHashSet();
        return ids.All(killed.Contains);
    }

    private static List<string> Animations(int from, AttackableUnit unit) =>
        _sim.Log.Skip(from).Select(s => s.Packet).OfType<S2C_PlayAnimation>()
            .Where(p => p.SenderNetID == unit.NetId).Select(p => p.AnimationName).ToList();

    private static void Heal(params Champion[] units)
    {
        foreach (var unit in units)
        {
            unit.Stats.HealthRegeneration.BaseValue = 0;
            unit.Stats.CurrentHealth = unit.Stats.HealthPoints.Total;
        }
    }

    private static float Lost(Champion unit) => unit.Stats.HealthPoints.Total - unit.Stats.CurrentHealth;

    private static float AfterResist(float raw, float resist) => raw * 100f / (100f + resist);

    private static void Ready(ObjAIBase unit, Spell spell)
    {
        spell.SetCooldown(0);
        unit.Stats.CurrentMana = unit.Stats.ManaPoints.Total;
    }

    private static void MaokaiDash(Champion maokai)
    {
        var w = WireSim.Learn(maokai, 1);
        WireSim.Place(maokai, Spot);
        WireSim.Place(_enemy, Spot + new Vector2(500, 0));
        _sim.Run(0.2f);
        Heal(_enemy);
        int start = _sim.Log.Count;
        That(w.TryCast(_enemy, _enemy.Position3D, _enemy.Position3D), "Maokai casts W.");
        _sim.RunUntil(() => maokai.HasBuff("MaokaiUnstableGrowthDash"), 1);
        That(!maokai.Status.HasFlag(StatusFlags.Targetable), "He is untargetable on the way.");
        That(!maokai.Status.HasFlag(StatusFlags.NoRender), "He stays visible on the way.");
        That(Animations(start, maokai).Contains("Spell2c_BASE"), "The travel pose plays.");
        maokai.FaceDirection(new Vector3(-1, 0, 0));
        _sim.Run(0.05f);
        That(maokai.Direction.X > 0.9f, "He faces his target on the way.");
        _sim.RunUntil(() => !maokai.HasBuff("MaokaiUnstableGrowthDash"), 2);
        That(Animations(start, maokai).Contains("Spell2b"), "The arrival animation plays.");
        That(maokai.Status.HasFlag(StatusFlags.Targetable), "Targetable again.");
        That(Lost(_enemy) > 0, "The arrival still hurts.");
        _sim.Run(2);
    }

    private static void MaokaiSapling(Champion maokai)
    {
        var e = WireSim.Learn(maokai, 2);
        WireSim.Place(maokai, Spot);
        var landing = Spot + new Vector2(800, 0);
        WireSim.Place(_enemy, landing + new Vector2(0, 420));
        _sim.Run(0.2f);
        Heal(_enemy);
        var ground = new Vector3(landing.X, maokai.Position3D.Y, landing.Y);
        int start = _sim.Log.Count;
        That(e.TryCast(null, ground, ground), "Maokai casts E.");
        _sim.RunUntil(() => _sim.Log.Skip(start).Any(s => s.Packet is MissileReplication m && m.CastInfo.CasterNetID == maokai.NetId), 1);
        int thrown = _sim.Tick;
        That(Fx(start, "Maokai_Base_E_Explo.troy").Count == 0, "Nothing lands while the sapling flies.");
        _sim.RunUntil(() => Fx(start, "Maokai_Base_E_Explo.troy").Count > 0, 2);
        float flight = (_sim.Tick - thrown) / 60f;
        That(flight is > 0.75f and < 0.95f, $"The sapling flies 0.85 s, not {flight:0.00}.");
        That(Lost(_enemy) == 0, "Landing 420 away does not hurt.");

        Minion Sapling() => Chronobreak.GameServer.Game.ObjectManager.GetObjects().Values.OfType<Minion>()
            .First(m => m.Model == "MaokaiSproutling" && !m.Stats.IsDead);
        var sapling = Sapling();
        var landed = sapling.Position;
        _sim.RunUntil(() => Animations(start, sapling).Contains("Run"), 1);
        _sim.Run(0.3f);
        That(Vector2.Distance(sapling.Position, landed) > 60, "The sapling walks at its target.");
        _sim.RunUntil(() => Fx(start, "Maokai_Base_E_Tar.troy").Count > 0, 4);
        _sim.Run(1);
        var data = e.Data;
        float boom = AfterResist(data.Effect2Amount[1] + maokai.Stats.AbilityPower.Total * data.Coefficient2, _enemy.Stats.MagicResist.Total);
        That(MathF.Abs(Lost(_enemy) - boom) < 1, $"The burst deals {boom:0.0}, not {Lost(_enemy):0.0}.");
        That(Fx(start, "Maokai_Base_E_Tar.troy").Count == 1 && Fx(start, "Maokai_Base_E_Explo.troy").Count == 1, "Each effect once.");

        // A direct hit on landing.
        Ready(maokai, e);
        WireSim.Place(_enemy, landing);
        _sim.Run(0.2f);
        Heal(_enemy);
        start = _sim.Log.Count;
        e.TryCast(null, ground, ground);
        _sim.RunUntil(() => Fx(start, "Maokai_Base_E_Explo.troy").Count > 0, 2);
        float hit = AfterResist(data.Effect1Amount[1] + maokai.Stats.AbilityPower.Total * data.Coefficient, _enemy.Stats.MagicResist.Total);
        That(MathF.Abs(Lost(_enemy) - hit) < 1, $"Landing deals {hit:0.0}, not {Lost(_enemy):0.0}.");
        _sim.Run(3);
        WireSim.Place(_enemy, Away + new Vector2(8000, 0));
    }

    private static void MaokaiRing(Champion maokai)
    {
        var r = WireSim.Learn(maokai, 3);
        WireSim.Place(maokai, Spot);
        _sim.Run(0.2f);
        int start = _sim.Log.Count;
        That(r.TryCast(null, maokai.Position3D, maokai.Position3D), "Maokai casts R.");
        _sim.Run(1);
        var ring = Fx(start, "Maokai_Base_R_TeamID_Blue.troy");
        That(ring.Count == 1, "His team sees the blue edge once.");
        That(Fx(start, "Maokai_Base_R_TeamID_Red.troy").Count == 0, "The red edge is not for his team.");
        SpellRemove(maokai, "MaokaiDrain3");
        _sim.Run(0.3f);
        That(Killed(start, ring), "The edge goes when R ends.");

        Ready(maokai, maokai.Spells.R);
        start = _sim.Log.Count;
        That(maokai.Spells.R.TryCast(null, maokai.Position3D, maokai.Position3D), "Maokai casts R again.");
        _sim.Run(0.5f);
        ring = Fx(start, "Maokai_Base_R_TeamID_Blue.troy");
        Die(maokai, _enemy);
        _sim.Run(0.3f);
        That(ring.Count == 1 && Killed(start, ring), "The edge goes when he dies.");
    }

    private static void SpellRemove(AttackableUnit unit, string buff) =>
        Chronobreak.GameServer.Scripting.Lua.Functions.SpellBuffClear(unit, buff);

    private static void Die(Champion unit, Champion killer)
    {
        unit.TakeDamage(killer, 10_000_000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, false);
    }

    private static void YiStrike(Champion yi)
    {
        var q = WireSim.Learn(yi, 0);
        WireSim.Place(yi, Spot);
        WireSim.Place(_enemy, Spot + new Vector2(400, 0));
        WireSim.Place(_other, Spot + new Vector2(450, 150));
        _sim.Run(0.2f);
        Heal(_enemy, _other);
        int start = _sim.Log.Count;
        That(q.TryCast(_enemy, _enemy.Position3D, _enemy.Position3D), "Yi casts Q.");
        _sim.RunUntil(() => yi.HasBuff("AlphaStrike"), 1);
        That(Fx(start, "MasterYi_Base_Q_Tar.troy").Count == 0, "No hit effect before the damage.");
        _sim.RunUntil(() => !yi.HasBuff("AlphaStrike"), 3);
        That(Lost(_enemy) > 0 && Lost(_other) > 0, "Both are struck.");
        That(Fx(start, "MasterYi_Base_Q_Tar.troy").Count == 2, "Each target struck shows a hit effect.");
        WireSim.Stop(yi);
        WireSim.Place(_other, Away + new Vector2(8000, 3000));
    }

    private static void MakeItRain(Champion mf)
    {
        var e = WireSim.Learn(mf, 2);
        WireSim.Place(mf, Spot);
        var target = Spot + new Vector2(500, 0);
        WireSim.Place(_enemy, target);
        _sim.Run(0.2f);
        Heal(_enemy);
        var ground = new Vector3(target.X, mf.Position3D.Y, target.Y);
        int start = _sim.Log.Count;
        That(e.TryCast(null, ground, ground), "Miss Fortune casts E.");
        _sim.RunUntil(() => Fx(start, "missFortune_makeItRain_incoming.troy").Count > 0, 1);
        var floor = Fx(start, "missFortune_makeItRain_tar_green.troy");
        var rain = Fx(start, "missFortune_makeItRain_incoming.troy");
        _sim.Run(2.5f);
        That(floor.Count == 1 && rain.Count == 1, "Floor and rain show once.");
        That(!_sim.Log.Skip(start).Any(s => s.Packet is FX_Kill k && (floor.Contains(k.NetID) || rain.Contains(k.NetID))), "They last the whole zone.");
        _sim.Run(1.5f);
        That(Killed(start, floor) && Killed(start, rain), "They end with the zone.");
        That(Lost(_enemy) > 0, "The rain still hurts.");
        _sim.Run(1);
    }

    private static void BulletTime(Champion mf)
    {
        var r = WireSim.Learn(mf, 3);
        var aim = Spot + new Vector2(600, 0);
        var ground = new Vector3(aim.X, 0, aim.Y);
        bool Channelling() => mf.ChannelSpell == r;
        void Start()
        {
            WireSim.Stop(mf);
            Ready(mf, r);
            WireSim.Place(mf, Spot);
            _sim.Run(0.2f);
            That(r.TryCast(null, ground, ground), "Miss Fortune casts R.");
            _sim.RunUntil(Channelling, 1);
        }
        void Press() => r.TryCast(null, ground, ground);
        void FreeToMove(string after)
        {
            _sim.Run(0.05f);
            That(!mf.HasBuff("MissFortuneBulletTime"), $"The hold ends {after}.");
            var from = mf.Position;
            WireSim.MoveTo(mf, from + new Vector2(0, 600));
            _sim.Run(0.5f);
            That(Vector2.Distance(mf.Position, from) > 100, $"She can move {after}.");
        }
        WireSim.Place(_enemy, Spot + new Vector2(400, 0));
        _sim.Run(0.2f);

        Start();
        var held = mf.Position;
        Press();
        _sim.Run(0.1f);
        That(Channelling(), "A double tap does not cancel it.");
        WireSim.MoveTo(mf, Spot + new Vector2(0, 600));
        _sim.Run(0.3f);
        WireSim.Attack(mf, _enemy);
        _sim.Run(0.3f);
        WireSim.Stop(mf);
        _sim.Run(0.3f);
        That(Channelling() && Vector2.Distance(mf.Position, held) < 5, "Move, attack and stop orders do not end it.");
        That(((Chronobreak.GameServer.Scripting.CSharp.Converted.CSpellScript)r.Script).BotWantsCast(_enemy) == false, "A bot does not press it again.");
        _sim.RunUntil(() => !Channelling(), 2);
        That(r.State == SpellState.COOLDOWN, "A full channel goes on cooldown.");
        FreeToMove("after a full channel");

        Start();
        _sim.Run(0.5f);
        Press();
        _sim.Run(0.05f);
        That(!Channelling(), "A second press ends it.");
        That(r.State == SpellState.COOLDOWN && r.CurrentCooldown > 30, $"The recast leaves R on cooldown ({r.State} {r.CurrentCooldown}).");
        Press();
        _sim.Run(0.5f);
        That(!Channelling() && r.CurrentCooldown > 30, "A third press does nothing.");
        FreeToMove("after the recast");

        Start();
        _sim.Run(0.4f);
        mf.SetStatus(StatusFlags.Stunned, true);
        _sim.Run(0.1f);
        That(!Channelling(), "A stun interrupts it.");
        mf.SetStatus(StatusFlags.Stunned, false);
        _sim.Run(0.1f);
        FreeToMove("after a stun");

        Start();
        _sim.Run(0.4f);
        mf.SetStatus(StatusFlags.Silenced, true);
        _sim.Run(0.1f);
        That(!Channelling(), "A silence interrupts it.");
        mf.SetStatus(StatusFlags.Silenced, false);
        _sim.Run(0.1f);

        Start();
        _sim.Run(0.4f);
        Die(mf, _enemy);
        _sim.Run(0.1f);
        That(!Channelling() && !mf.HasBuff("MissFortuneBulletTime"), "Death ends it.");
    }

    private static void Morde(Champion morde)
    {
        Heal(morde, _enemy);
        morde.Stats.CurrentMana = 0;
    }

    private static void MordeBar(Champion morde)
    {
        var w = WireSim.Learn(morde, 1);
        WireSim.Place(morde, Spot);
        _sim.Run(6);
        Morde(morde);
        _sim.Run(0.1f);
        float max = morde.Stats.HealthPoints.Total;
        That(MathF.Abs(morde.Stats.ManaPoints.Total - max * 0.3f) < 1, $"The bar holds 30% of health ({morde.Stats.ManaPoints.Total} of {max}).");
        That(morde.Stats.CurrentMana == 0, "It starts empty.");
        That(w.TargetingType == TargetingType.Self, "W is self cast.");

        _enemy.TakeDamage(morde, 100, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, false);
        That(MathF.Abs(morde.Stats.CurrentMana - 45) < 0.5f, $"45% of damage dealt is stored ({morde.Stats.CurrentMana}).");
        float before = morde.Stats.CurrentHealth;
        morde.TakeDamage(_enemy, 200, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, false);
        float taken = before - morde.Stats.CurrentHealth;
        That(taken < 200 && MathF.Abs(morde.Stats.CurrentMana - 45 - taken * 0.15f) < 0.5f, "15% of the damage taken after reductions is stored.");
        _enemy.TakeDamage(morde, 5000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, false);
        That(MathF.Abs(morde.Stats.CurrentMana - max * 0.3f) < 1, "The bar stops at the cap.");
        float full = morde.Stats.CurrentMana;
        _sim.Run(3);
        That(MathF.Abs(morde.Stats.CurrentMana - full) < 1, "No decay while in combat.");
        _sim.Run(4);
        That(morde.Stats.CurrentMana < full - 1, "It drains slowly out of combat.");

        // Q and E cost no health.
        Heal(morde);
        morde.Stats.HealthRegeneration.BaseValue = 0;
        float healthBefore = morde.Stats.CurrentHealth = morde.Stats.HealthPoints.Total - 100;
        var q = WireSim.Learn(morde, 0);
        _sim.Run(0.1f);
        That(q.TryCast(null, morde.Position3D, morde.Position3D), "Q casts.");
        WireSim.Learn(morde, 2);
        _sim.Run(0.1f);
        var aim = new Vector3(Spot.X + 400, 0, Spot.Y);
        That(morde.Spells.E.TryCast(null, aim, aim), "E casts at nothing.");
        _sim.Run(1.2f);
        That(MathF.Abs(morde.Stats.CurrentHealth - healthBefore) < 0.5f, $"Q and E cost no health ({healthBefore - morde.Stats.CurrentHealth}).");
        SpellRemove(morde, "MordekaiserMaceOfSpades");
        _sim.Run(0.2f);

        // Small targets fill the bar at 15%.
        var minion = LaneMinionAt(TeamId.TEAM_CHAOS, Spot + new Vector2(2000, 0));
        _sim.Step();
        morde.Stats.CurrentMana = 0;
        minion.TakeDamage(morde, 100, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, false);
        That(MathF.Abs(morde.Stats.CurrentMana - 15) < 0.5f, $"15% of damage to a minion is stored ({morde.Stats.CurrentMana}).");
        minion.SetToRemove();

        // Shield, recast heal, cooldown from the first cast.
        Heal(morde);
        morde.Stats.CurrentMana = 100;
        float health = morde.Stats.CurrentHealth;
        That(w.TryCast(null, morde.Position3D, morde.Position3D), "W casts.");
        _sim.Run(0.5f);
        That(MathF.Abs(morde.TotalShield - 100) < 1, $"The bar becomes the shield ({morde.TotalShield}).");
        That(morde.Stats.CurrentMana < 1 && morde.Stats.CurrentHealth >= health - 1, "The bar empties and W costs no health.");
        That(w.State == SpellState.READY, "W stays pressable.");
        morde.TakeDamage(_enemy, 40, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, false);
        That(MathF.Abs(morde.TotalShield - 60) < 1, "The shield absorbs.");
        That(morde.Stats.CurrentMana < 1, "Absorbed damage is not stored.");
        morde.Stats.CurrentHealth = 100;
        That(w.TryCast(null, morde.Position3D, morde.Position3D), "W recast.");
        _sim.Run(0.1f);
        That(morde.TotalShield == 0 && MathF.Abs(morde.Stats.CurrentHealth - 100 - 60 * 0.35f) < 1.5f,
            $"The recast heals 35% of what was left ({morde.Stats.CurrentHealth - 100}).");
        That(w.State == SpellState.COOLDOWN && w.CurrentCooldown is > 10.5f and < 11.6f, $"12 s from the first cast ({w.CurrentCooldown}).");

        // Empty bar: the minimum. Expiry.
        Morde(morde);
        w.SetCooldown(0);
        w.TryCast(null, morde.Position3D, morde.Position3D);
        _sim.Run(0.5f);
        That(MathF.Abs(morde.TotalShield - morde.Stats.HealthPoints.Total * 0.05f) < 1, "An empty bar gives 5% of maximum health.");
        _sim.Run(3.7f);
        That(morde.TotalShield == 0, "The shield ends after 4 s.");
        That(w.State == SpellState.COOLDOWN && w.CurrentCooldown is > 7 and < 8, $"Expiry leaves the rest of the cooldown ({w.CurrentCooldown}).");

        // Broken by damage.
        Morde(morde);
        w.SetCooldown(0);
        w.TryCast(null, morde.Position3D, morde.Position3D);
        _sim.Run(0.5f);
        morde.TakeDamage(_enemy, 300, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, false);
        _sim.Run(0.1f);
        That(!morde.HasBuff("MordekaiserCreepingDeathShield") && w.CurrentCooldown > 10, "A broken shield starts the cooldown.");
    }

    private static void MordeStorm(Champion morde)
    {
        var e = WireSim.Learn(morde, 2);
        var ground = new Vector3(Spot.X + 300, 0, Spot.Y);
        WireSim.Place(morde, Spot);
        WireSim.Place(_enemy, Spot + new Vector2(200, 0));
        _sim.Run(6);
        Morde(morde);
        int Stacks() => morde.Buffs.Count("MordekaiserIronMan", morde);
        void CastE()
        {
            Heal(morde);
            e.SetCooldown(0);
            WireSim.Place(morde, Spot);
            // E drags them in: put them back.
            WireSim.Place(_enemy, Spot + new Vector2(200, 0));
            if (Vector2.Distance(_other.Position, Spot) < 1000) WireSim.Place(_other, Spot + new Vector2(250, 0));
            That(e.TryCast(null, ground, ground), "E casts.");
            _sim.Run(0.6f);
        }
        CastE();
        That(Stacks() == 1, $"A spell hit on a champion gives one stack ({Stacks()}).");
        WireSim.Place(_other, Spot + new Vector2(250, 0));
        CastE();
        That(Stacks() == 2, $"One stack per cast, however many it hits ({Stacks()}).");
        WireSim.Place(_other, Away + new Vector2(8000, 3000));
        _sim.Run(4.2f);
        That(Stacks() == 0, "Stacks last 4 s.");

        CastE();
        CastE();
        int start = _sim.Log.Count;
        That(!morde.HasBuff("MordekaiserCreepingDeath"), "No storm at two stacks.");
        CastE();
        That(morde.HasBuff("MordekaiserCreepingDeath"), "Three stacks raise the storm.");
        var aura = Fx(start, "mordekaiser_creepingDeath_aura.troy");
        That(aura.Count == 1, "With the old cloud visual.");

        // Storm damage: by level, once a second, and no stacks or renewal from itself. 5% movement speed with it.
        Heal(_enemy);
        _sim.Run(1.05f);
        float fast = morde.Stats.MoveSpeed.Total;
        var data = morde.Spells.W.Data;
        float Tick(float raw) => AfterResist(raw + morde.Stats.AbilityPower.Total * data.Coefficient, _enemy.Stats.MagicResist.Total);
        That(morde.Experience.Level == 1 && MathF.Abs(Lost(_enemy) - Tick(24)) < 1, $"One tick of {Tick(24):0.0} at level 1 ({Lost(_enemy):0.0}).");
        _sim.Run(4);
        That(!morde.HasBuff("MordekaiserCreepingDeath") && Stacks() == 0, "The storm does not keep itself up.");
        That(Killed(start, aura), "Its visual goes with it.");
        float normal = morde.Stats.MoveSpeed.Total;
        That(MathF.Abs(fast - normal * 1.05f) < 1, $"5% movement speed only during the storm ({fast} / {normal}).");

        // New hits refresh it.
        CastE();
        CastE();
        CastE();
        _sim.Run(2.5f);
        CastE();
        _sim.Run(2.5f);
        That(morde.HasBuff("MordekaiserCreepingDeath") && Stacks() == 3, "A new hit refreshes the storm.");
        _sim.Run(3);
        That(!morde.HasBuff("MordekaiserCreepingDeath"), "Then it ends.");

        // A basic attack counts; damage over time and items do not.
        _enemy.TakeDamage(morde, 50, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PERIODIC, false);
        _enemy.TakeDamage(morde, 50, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, false);
        That(Stacks() == 0, "Periodic and item damage give none.");
        WireSim.Attack(morde, _enemy);
        _sim.RunUntil(() => Stacks() == 1, 3);
        WireSim.Stop(morde);
        That(Stacks() == 1, "A basic attack gives a stack.");
        _sim.Run(4.2f);

        morde.Experience.LevelUp(17);
        CastE();
        CastE();
        CastE();
        Heal(_enemy);
        _sim.Run(1.05f);
        That(morde.Experience.Level == 18 && MathF.Abs(Lost(_enemy) - Tick(80)) < 1, $"One tick of {Tick(80):0.0} at level 18 ({Lost(_enemy):0.0}).");
        _sim.Run(4.2f);
    }

    private static void MordeChildren(Champion morde)
    {
        var r = WireSim.Learn(morde, 3);
        WireSim.Place(morde, Spot);
        WireSim.Place(_other, Spot + new Vector2(300, 0));
        _other.Stats.CurrentHealth = _other.Stats.HealthPoints.Total;
        _other.Stats.HealthPoints.FlatBonus = 0;
        _sim.Run(0.2f);
        int start = _sim.Log.Count;
        That(r.TryCast(_other, _other.Position3D, _other.Position3D), "Mordekaiser casts R.");
        _sim.Run(0.6f);
        var mark = Fx(start, "mordekeiser_cotg_tar.troy");
        That(mark.Count == 1, "The cursed champion wears the helmet.");
        Die(_other, morde);
        _sim.Run(0.5f);
        That(Killed(start, mark), "The helmet goes with the curse.");
        var skin = Fx(start, "mordekeiser_cotg_skin.troy");
        var ring = Fx(start, "mordekaiser_cotg_ring.troy");
        That(skin.Count == 1 && ring.Count == 1, $"The ghost wears its skin and ring ({skin.Count}, {ring.Count}).");
        var ghost = morde.GetPet();
        ghost.TakeDamage(_enemy, 10_000_000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, false);
        _sim.Run(0.5f);
        That(Killed(start, skin) && Killed(start, ring), "Both go with the ghost.");
    }
}
