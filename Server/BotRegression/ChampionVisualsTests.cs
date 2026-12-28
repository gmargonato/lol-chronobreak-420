using System.Numerics;
using System.Text;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServerConsole.Logic;
using GameServerCore.Enums;
using GameServerCore.Content;
using LeaguePackets.Game;
using LeaguePackets.Game.Common;
using static Check;

/// <summary>What the client is told for the fixes from Amumu to Miss Fortune: charges, clips, effects and client files.</summary>
internal static class ChampionVisualsTests
{
    private static readonly Vector2 Spot = new(6900, 6900);

    public static void Run()
    {
        ClientFiles();
        AmumuChargesAreShown();
        CorkiRocketsAreCounted();
        ClipsKeepTheirSpeed();
        JarvanSwingsOnce();
        JarvanArenaDropsThePath();
        JinxShowsHerWeapons();
        YiHopsBetweenTargets();
        DianaShowsAndClearsHerEffects();
        DravenBleedShowsForItsWholeTime();
    }

    private static Vector2 Flat(Vector3 p) => new(p.X, p.Z);

    private static Vector3 Ground(Vector2 p) => new(p.X, 0, p.Y);

    private static (WireSim Sim, Champion Hero, Champion Enemy) Duel(string name, float distance)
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

    private static List<T> Sent<T>(WireSim sim, int from) => sim.Log.Skip(from).Select(s => s.Packet).OfType<T>().ToList();

    private static List<uint> Effects(WireSim sim, int from, string name)
    {
        uint hash = HashFunctions.HashString(name + ".troy");
        return Sent<FX_Create_Group>(sim, from).SelectMany(p => p.FXCreateGroup)
            .Where(g => g.EffectNameHash == hash).SelectMany(g => g.FXCreateData).Select(d => d.NetAssignedNetID).ToList();
    }

    private static bool Killed(WireSim sim, uint effect) => Sent<FX_Kill>(sim, 0).Any(k => k.NetID == effect);

    private static void ClientFiles()
    {
        static uint Key(string name) => InibinFile.Hash("SpellData", name);
        var spell = new InibinFile();
        spell.Set(Key("InventoryIcon"), "LuxLightStrikeKugel.dds");
        spell.Set(Key("CastRange"), "1100");
        byte[] original = spell.Write();

        var amumu = InibinFile.Read(ChampionClientFiles.BandageCharges(original));
        That(amumu.GetString(Key("MaxAmmo")) == "2" && amumu.GetString(Key("CastRange")) == "1100", "Amumu's Q has two charges.");

        byte[] recast = ChampionClientFiles.LuxRecast(original);
        That(InibinFile.Read(recast).GetString(Key("InventoryIcon")) == "LuxIlluminatingFraulein.dds"
            && InibinFile.Read(recast).GetString(Key("DynamicTooltip")) == "game_spell_tooltip_LuxLightstrikeToggle", "Lux's recast has its own icon and tooltip.");
        That(ChampionClientFiles.LuxRecast(recast).SequenceEqual(recast), "A second pass changes nothing.");

        byte[] ring = ChampionClientFiles.LuxRing(new InibinFile().Write());
        byte[] offset = InibinFile.Read(ring).GetRaw(7, InibinFile.Hash("teamring", "p-postoffset"))!;
        That(BitConverter.ToSingle(offset, 4) == 10f && ChampionClientFiles.LuxRing(ring).SequenceEqual(ring), "Lux's ring lies above the ground.");

        var daggers = new InibinFile();
        daggers.SetRaw(6, InibinFile.Hash("Dagger_Mesh", "p-scale"), [16, 15, 16]);
        daggers = InibinFile.Read(ChampionClientFiles.KatarinaDaggers(daggers.Write()));
        That(daggers.GetRaw(6, InibinFile.Hash("Dagger_Mesh", "p-scale"))![0] == 12
            && daggers.GetRaw(6, InibinFile.Hash("Dagger_Cyber", "p-scale")) == null, "Katarina's daggers are resized where the file has them.");

        byte[] menu = Encoding.Latin1.GetBytes("tr \"a\" = \"\u00e9\"\r\ntr \"game_spell_tooltip_LuxLightStrikeKugel\" = \"x\"\r\ntr \"b\" = \"c\"\r\n");
        byte[] text = ChampionClientFiles.LuxText(menu);
        string[] lines = Encoding.Latin1.GetString(text).Split("\r\n");
        That(lines.Length == 5 && lines[0].EndsWith("\u00e9\"") && lines[2].StartsWith("tr \"game_spell_tooltip_LuxLightstrikeToggle\"")
            && lines[3] == "tr \"b\" = \"c\"", "The tooltip is added and the other lines are kept.");
        That(ChampionClientFiles.LuxText(text).SequenceEqual(text), "The tooltip is added once.");
    }

    private static List<S2C_AmmoUpdate> Ammo(WireSim sim, int from, Champion hero, int slot) =>
        Sent<S2C_AmmoUpdate>(sim, from).Where(a => a.SenderNetID == hero.NetId && a.SpellSlot == slot).ToList();

    private static void AmumuChargesAreShown()
    {
        var (sim, amumu, _) = Duel("Amumu", 3000);
        int start = sim.Log.Count;
        var q = WireSim.Learn(amumu, 0);
        ApiEventManager.OnUnitLevelUpSpell.Publish(amumu, q);
        sim.Run(0.3f);
        That(Ammo(sim, start, amumu, 0) is [.., { CurrentAmmo: 2, MaxAmmo: 2 }], "Learning Q shows two charges.");
        That(q.TryCast(null, Ground(Spot + new Vector2(0, 700)), Ground(Spot + new Vector2(0, 700))), "Amumu casts Q.");
        sim.Run(0.5f);
        var shown = Ammo(sim, start, amumu, 0)[^1];
        // The client starts the full cooldown itself when the cast ends (0.25 s): only a later message frees the button.
        int freed = sim.Log.FindLastIndex(s => s.Packet is CHAR_SetCooldown c && c.SenderNetID == amumu.NetId && c.Slot == 0);
        int cast = sim.Log.FindIndex(start, s => s.Packet is NPC_CastSpellAns a && a.SenderNetID == amumu.NetId);
        That(freed > 0 && sim.Log[freed].Tick - sim.Log[cast].Tick > 20 && ((CHAR_SetCooldown)sim.Log[freed].Packet).Cooldown < 0.5f, "The button is freed after the cast.");
        That(shown.CurrentAmmo == 1 && shown.AmmoRecharge > 10 && shown.AmmoRechargeTotalTime >= shown.AmmoRecharge,
            $"One charge is left and the next is counting down, {shown.CurrentAmmo} and {shown.AmmoRecharge} s.");
        sim.Run(shown.AmmoRecharge + 0.5f);
        That(Ammo(sim, start, amumu, 0)[^1].CurrentAmmo == 2, "The charge comes back on the button.");
    }

    private static void CorkiRocketsAreCounted()
    {
        var (sim, corki, _) = Duel("Corki", 3000);
        int start = sim.Log.Count;
        var r = WireSim.Learn(corki, 3);
        ApiEventManager.OnUnitLevelUpSpell.Publish(corki, r);
        sim.Run(0.3f);
        That(Ammo(sim, start, corki, 3) is [.., { CurrentAmmo: 7, MaxAmmo: 7 }], "Learning R shows seven rockets.");
        var to = Ground(Spot + new Vector2(0, 700));
        for (int shot = 1; shot <= 6; shot++)
        {
            r.SetCooldown(0);
            corki.Stats.CurrentMana = corki.Stats.ManaPoints.Total;
            That(r.IconIndex == (shot % 3 == 0 ? 1 : 0), $"Shot {shot} shows the {(shot % 3 == 0 ? "big" : "normal")} rocket.");
            int fired = sim.Log.Count;
            That(r.TryCast(null, to, to), $"Corki fires rocket {shot}.");
            sim.Run(0.5f);
            That(Ammo(sim, fired, corki, 3).Any(a => a.CurrentAmmo == 7 - shot), $"{7 - shot} rockets are left after {shot}.");
        }
        int waiting = sim.Log.Count;
        sim.Run(12.5f);
        That(Ammo(sim, waiting, corki, 3) is [.., { CurrentAmmo: 2 }], "A rocket comes back on the button.");
    }

    // A clip's time is its length in seconds; 0 leaves it as animated, and then the speed has to be 1: at 0 it is frozen.
    private static void ClipsKeepTheirSpeed()
    {
        foreach (var (name, slot, clip) in new[]
                 { ("Jax", 2, "Spell3"), ("Garen", 2, "Spell3"), ("Lux", 3, "Spell4") })
        {
            var (sim, hero, enemy) = Duel(name, 400);
            var spell = WireSim.Learn(hero, slot);
            sim.Run(0.1f);
            int start = sim.Log.Count;
            bool aimed = name == "Lux";
            var at = aimed ? enemy.Position3D : hero.Position3D;
            That(spell.TryCast(aimed ? null : hero, at, at), $"{name} casts.");
            sim.Run(1);
            var clips = Sent<S2C_PlayAnimation>(sim, start).Where(p => p.SenderNetID == hero.NetId).ToList();
            That(clips.Count(c => c.AnimationName == clip) == 1 && clips.Where(c => c.AnimationName == clip).All(c => c is { ScaleTime: 0, SpeedRatio: 1 }),
                $"{name}: the clip plays once at its own speed, got {string.Join(" ", clips.Select(c => $"{c.AnimationName}:{c.ScaleTime}:{c.SpeedRatio}"))}.");
        }
    }

    private static void JarvanSwingsOnce()
    {
        var (sim, jarvan, enemy) = Duel("JarvanIV", 150);
        int start = sim.Log.Count;
        WireSim.Attack(jarvan, enemy);
        sim.Run(5);
        var swings = sim.About(jarvan, start).Where(e => e.Packet is Basic_Attack or Basic_Attack_Pos
            || e.Packet is NPC_CastSpellAns c && c.CastInfo.IsAutoAttack).Select(e => e.Tick).ToList();
        That(swings.Count is 3 or 4 && swings.Zip(swings.Skip(1)).All(p => p.Second - p.First > 60),
            $"One swing for each attack: {string.Join(" ", swings.Select(t => t - swings[0]))}.");
        That(!Sent<NPC_InstantStop_Attack>(sim, start).Any(s => s.SenderNetID == jarvan.NetId), "The empowered attack is not restarted.");
    }

    private static Vector2 Middle()
    {
        var rocks = Game.ObjectManager.GetObjects().Values.OfType<Minion>().Where(m => m.Model == "JarvanIVWall").ToList();
        return rocks.Aggregate(Vector2.Zero, (sum, m) => sum + m.Position) / rocks.Count;
    }

    private static void JarvanArenaDropsThePath()
    {
        var (sim, jarvan, enemy) = Duel("JarvanIV", 200);
        var r = WireSim.Learn(jarvan, 3);
        sim.Run(0.1f);
        That(r.TryCast(enemy, enemy.Position3D, enemy.Position3D), "Jarvan casts R.");
        sim.RunUntil(() => Game.ObjectManager.GetObjects().Values.OfType<Minion>().Count(m => m.Model == "JarvanIVWall") == 12, 2);
        sim.Run(0.2f);
        var center = enemy.Position;
        var jarvanSpot = Middle();
        WireSim.MoveTo(enemy, center + new Vector2(0, 800));
        sim.Run(1.5f);
        int held = sim.Log.Count;
        sim.Run(0.5f);
        That(Vector2.Distance(enemy.Position, center) < 320, "The wall holds the enemy.");
        That(!Sent<WaypointGroup>(sim, held).SelectMany(g => g.Movements).Any(m => m.TeleportNetID == enemy.NetId && m.Waypoints.Count > 1),
            "The client is not told to walk through it.");
        // Rocks: their facing has to come after the client knows them, or all point the same way.
        foreach (var rock in Game.ObjectManager.GetObjects().Values.OfType<Minion>().Where(m => m.Model == "JarvanIVWall"))
        {
            int known = sim.Log.FindIndex(s => s.Packet is OnEnterVisibilityClient v && v.SenderNetID == rock.NetId);
            int faced = sim.Log.FindLastIndex(s => s.Packet is S2C_FaceDirection f && f.SenderNetID == rock.NetId);
            var inward = Vector2.Normalize(jarvanSpot - rock.Position);
            That(known >= 0 && faced > known && ((S2C_FaceDirection)sim.Log[faced].Packet).Direction is var d
                && Vector2.Dot(Vector2.Normalize(new Vector2(d.X, d.Z)), inward) > 0.95f, "Each rock is turned to the middle.");
        }
    }

    private static void JinxShowsHerWeapons()
    {
        var (sim, jinx, enemy) = Duel("Jinx", 300);
        int start = sim.Log.Count;
        WireSim.Attack(jinx, enemy);
        sim.Run(3);
        int shots = Sent<MissileReplication>(sim, start).Count(m => m.SenderNetID != 0 && m.CastInfo.CasterNetID == jinx.NetId);
        int bursts = new[] { "Cas", "Crit_Cas" }.Sum(kind => Effects(sim, start, $"Jinx_Q_Minigun_{kind}_Medium").Count);
        That(shots > 0 && bursts == shots, $"Every minigun attack shows its burst, {bursts} for {shots}.");
        WireSim.Stop(jinx);
        sim.Run(1);

        start = sim.Log.Count;
        var w = WireSim.Learn(jinx, 1);
        sim.Run(0.1f);
        That(w.TryCast(null, enemy.Position3D, enemy.Position3D), "Jinx casts W.");
        sim.Run(0.3f);
        That(Effects(sim, start, "Jinx_W_Beam").Count == 1 && Sent<MissileReplication>(sim, start).Count == 0, "The warning line comes before the shot.");
        sim.Run(0.7f);
        That(Effects(sim, start, "Jinx_W_Cas").Count == 1, "The shot flashes once.");
        sim.Run(1);

        // The first mine is stepped on, the others run out.
        start = sim.Log.Count;
        var e = WireSim.Learn(jinx, 2);
        sim.Run(0.1f);
        That(e.TryCast(null, enemy.Position3D, enemy.Position3D), "Jinx casts E.");
        var mines = new Dictionary<Minion, (int Hidden, int Dead)>();
        for (int i = 0; i < 60 * 8; i++)
        {
            sim.Step();
            foreach (var mine in Game.ObjectManager.GetObjects().Values.OfType<Minion>().Where(m => m.Model == "JinxMine"))
            {
                var seen = mines.GetValueOrDefault(mine);
                if (seen.Hidden == 0 && mine.Status.HasFlag(StatusFlags.NoRender)) seen.Hidden = sim.Tick;
                if (seen.Dead == 0 && mine.Stats.IsDead) seen.Dead = sim.Tick;
                mines[mine] = seen;
            }
        }
        That(mines.Count == 3 && mines.Values.All(m => m.Hidden > 0 && m.Dead - m.Hidden is >= 3 and < 20),
            $"Three mines, hidden before they die: {string.Join(" ", mines.Values)}.");
        var fires = Effects(sim, start, "Jinx_E_Fire");
        That(fires.Count == 3 && fires.All(f => Killed(sim, f)), $"Each explosion burns and is put out, {fires.Count}.");
    }

    private static void YiHopsBetweenTargets()
    {
        var sim = new WireSim([("MasterYi", "BLUE"), ("Garen", "RED"), ("Olaf", "RED"), ("Annie", "RED")]);
        var yi = WireSim.Champion("MasterYi");
        WireSim.Place(yi, Spot);
        var enemies = new[] { "Garen", "Olaf", "Annie" }.Select(name => WireSim.Champion(name, TeamId.TEAM_CHAOS)).ToList();
        foreach (var unit in enemies)
        {
            WireSim.MakeDummy(unit);
            WireSim.Place(unit, Spot + new Vector2(400, 120 * enemies.IndexOf(unit)));
        }
        var enemy = enemies[0];
        var q = WireSim.Learn(yi, 0);
        sim.Run(0.5f);
        int start = sim.Log.Count;
        That(q.TryCast(enemy, enemy.Position3D, enemy.Position3D), "Yi casts Q.");
        sim.RunUntil(() => yi.HasBuff("AlphaStrike"), 1);
        sim.RunUntil(() => !yi.HasBuff("AlphaStrike"), 3);
        int streaks = Sent<MissileReplication>(sim, start).Count(m => m.CastInfo.CasterNetID == yi.NetId);
        int marks = Effects(sim, start, "MasterYi_Base_Q_Tar_Mark").Count;
        That(Effects(sim, start, "MasterYi_Base_Q_Cas").Count == 1 && marks == 3 && streaks == 3,
            $"He leaves with a flash and strikes with a streak and a mark: {streaks} and {marks}.");
        sim.Run(1);
        That(yi.Status.HasFlag(StatusFlags.Targetable) && !yi.Status.HasFlag(StatusFlags.NoRender), "He is back.");
    }

    private static void DravenBleedShowsForItsWholeTime()
    {
        var (sim, draven, enemy) = Duel("Draven", 400);
        // The bleed is an option in GameInfo.json; the suite runs with the default passive.
        typeof(Chronobreak.GameServer.Config).GetProperty("UseWickedBlades")!.SetValue(Game.Config, true);
        var axe = WireSim.Learn(draven, 0);
        sim.Run(0.1f);
        int start = sim.Log.Count;
        That(axe.TryCast(draven, draven.Position3D, draven.Position3D), "Draven spins an axe.");
        WireSim.Attack(draven, enemy);
        sim.RunUntil(() => enemy.Buffs.Has("DravenDot"), 5);
        That(enemy.Buffs.Has("DravenDot"), "Draven's axe makes the target bleed.");
        WireSim.Stop(draven);
        sim.Run(2.5f);
        var trail = Effects(sim, start, "Draven_Base_P_trail");
        That(trail.Count > 0 && !Killed(sim, trail[^1]), "The blood stays while the target bleeds.");
        That(Effects(sim, start, "Draven_Base_P_tar").Count >= 3, "The spray repeats with the damage.");
        sim.Run(4);
        That(Effects(sim, start, "Draven_Base_P_trail").All(f => Killed(sim, f)), "No blood stays after the bleed.");
    }

    private static void DianaShowsAndClearsHerEffects()
    {
        var (sim, diana, enemy) = Duel("Diana", 500);
        int start = sim.Log.Count;
        Champion hero = diana;
        void Cast(int slot, AttackableUnit? target, float wait)
        {
            var spell = WireSim.Learn(hero, slot);
            sim.Run(0.1f);
            var at = (target ?? enemy).Position3D;
            That(spell.TryCast(target, at, at), $"Diana casts slot {slot}.");
            sim.Run(wait);
        }

        Cast(0, null, 1);
        var bolts = Sent<MissileReplication>(sim, start).Where(m => m.CastInfo.CasterNetID == diana.NetId).ToList();
        That(bolts.Count == 9 && bolts.All(b => MathF.Abs(b.Direction.X - Vector2.Distance(Flat(b.Position), Flat(b.CastInfo.TargetPosition))) < 5
            && b.Direction.X > 200), $"Each bolt carries the radius of its circle: {string.Join(" ", bolts.Select(b => b.Direction.X))}.");
        var mark = Effects(sim, start, "Diana_Base_Q_Moonlight_Champ");
        That(Effects(sim, start, "Diana_Base_Q_Tar").Count == 1 && mark.Count == 1 && !Killed(sim, mark[0]), "Q hits and marks.");

        Cast(3, enemy, 1);
        foreach (string name in new[] { "R_Cas", "R_Tar", "R_End", "R_Teleport_Success" })
        {
            That(Effects(sim, start, "Diana_Base_" + name).Count == 1, $"{name} shows once.");
        }
        That(Sent<S2C_PlayAnimation>(sim, start).Any(p => p.SenderNetID == diana.NetId && p.AnimationName == "Spell4"), "R plays its own clip.");
        That(Sent<S2C_StopAnimation>(sim, start).Any(p => p.SenderNetID == diana.NetId && p.AnimationName == "Spell4"), "R's flying pose ends when she lands.");
        That(Killed(sim, Effects(sim, start, "Diana_Base_R_Cas")[0]), "The effect that hides her ends when she lands.");
        That(Killed(sim, mark[0]), "R uses the mark up.");

        Cast(1, diana, 1);
        var shield = Effects(sim, start, "Diana_Base_W_Shield");
        That(shield.Count > 0 && Effects(sim, start, "Diana_Base_W_Orb_End").Count == 3 && Effects(sim, start, "Diana_Base_W_Tar").Count >= 3,
            "The shield shows and each orb bursts on the enemy.");

        WireSim.Attack(diana, enemy);
        sim.Run(6);
        WireSim.Stop(diana);
        var blade = Effects(sim, start, "Diana_Base_P_Buf");
        That(blade.Count > 0 && Effects(sim, start, "Diana_Base_P").Count > 0, "The third strike charges the blade and cleaves.");
        sim.Run(8);
        shield = Effects(sim, start, "Diana_Base_W_Shield");
        blade = Effects(sim, start, "Diana_Base_P_Buf");
        That(shield.Concat(blade).All(f => Killed(sim, f)), "Nothing stays on her.");
    }
}
