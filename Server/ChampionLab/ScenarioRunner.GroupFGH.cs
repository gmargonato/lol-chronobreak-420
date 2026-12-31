using System.Numerics;
using System.Reflection;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;

namespace ChampionLab;

internal static partial class ScenarioRunner
{
    // ---- GROUP F: Top & Teleport (S30 - S33) ----

    // S30: TP back to save wave -- Top at base, big wave (>= 4) crashing own outer turret, TP up -> casts TP!
    private static (bool, string) RunS30(string content)
    {
        var w = Boot(content, [
            new("Malphite", "BLUE", "TOP", IsBot: true, Level: 6, Pos: new Vector2(1200, 1200), Summoner1: "SummonerFlash", Summoner2: "SummonerTeleport", HpRatio: 1.0f),
        ]);
        var malph = w.Champ("Malphite");
        var topTurret = LaneTurret.GetTurret(TeamId.TEAM_ORDER, Lane.LANE_L, 3)!;
        w.SpawnWave(TeamId.TEAM_CHAOS, Lane.LANE_L, topTurret.Position + new Vector2(0, 350), melee: 3, ranged: 3);

        var tp = malph.Spells[5];
        int crashingNow = Game.ObjectManager.GetUnitsInRange(topTurret.Position, 950f, true)
            .OfType<LaneMinion>().Count(m => m.Team != malph.Team && !m.Stats.IsDead);
        bool validTarget = tp != null && Chronobreak.GameServer.GameObjects.SpellNS.Spell.IsValidTarget(malph, topTurret, tp.SpellData.Flags);
        Console.WriteLine($"  S30 diag: tp={tp?.SpellName} state={tp?.State} cd={tp?.CurrentCooldown:0.0} crashing={crashingNow} validTurretTarget={validTarget} turretTargetable={topTurret.IsTargetable} nearFountain={GenericBot.Support.IsChampionNearFountain(malph)}");

        w.StepSeconds(5f);
        w.PrintCasts("Malphite");
        bool castTp = w.Casts.Any(c => c.Model == "Malphite" && c.Spell.Equals("SummonerTeleport", StringComparison.OrdinalIgnoreCase));
        Console.WriteLine($"  Malphite castTp={castTp}, pos=({malph.Position.X:0},{malph.Position.Y:0})");
        return (castTp, $"castTp={castTp}");
    }

    // S31: TP to flip a fight -- Bot skirmish where TP evens/flips numbers, allied turret/minion anchor -> casts TP!
    private static (bool, string) RunS31(string content)
    {
        var topMid = new Vector2(1800, 12200);
        var botLane = new Vector2(11800, 1800);
        var w = Boot(content, [
            new("Malphite", "BLUE", "TOP", IsBot: true, Level: 6, Pos: topMid, Summoner1: "SummonerFlash", Summoner2: "SummonerTeleport", HpRatio: 1.0f),
            new("Caitlyn", "BLUE", "ADC", IsBot: true, Level: 6, Pos: botLane, HpRatio: 0.60f),
            new("MissFortune", "RED", "ADC", IsBot: true, Level: 6, Pos: botLane + new Vector2(300, 0)),
            new("Leona", "RED", "SUP", IsBot: true, Level: 6, Pos: botLane + new Vector2(220, 100)),
        ]);
        var malph = w.Champ("Malphite");
        w.SpawnWave(TeamId.TEAM_ORDER, Lane.LANE_R, botLane + new Vector2(-150, 0), melee: 3, ranged: 3);

        w.StepSeconds(6f);
        w.PrintCasts("Malphite");
        bool castTp = w.Casts.Any(c => c.Model == "Malphite" && c.Spell.Equals("SummonerTeleport", StringComparison.OrdinalIgnoreCase));
        Console.WriteLine($"  Malphite TP to flip bot skirmish: castTp={castTp}, pos=({malph.Position.X:0},{malph.Position.Y:0})");
        return (castTp, $"castTp={castTp}");
    }

    // S32: Hold TP (no waste) -- Calm neutral wave (only 2 enemy minions) -> does NOT waste TP!
    private static (bool, string) RunS32(string content)
    {
        var w = Boot(content, [
            new("Malphite", "BLUE", "TOP", IsBot: true, Level: 6, Pos: new Vector2(1200, 1200), Summoner1: "SummonerFlash", Summoner2: "SummonerTeleport", HpRatio: 1.0f),
        ]);
        var topTurret = LaneTurret.GetTurret(TeamId.TEAM_ORDER, Lane.LANE_L, 3)!;
        w.SpawnWave(TeamId.TEAM_CHAOS, Lane.LANE_L, topTurret.Position + new Vector2(0, 350), melee: 2, ranged: 0);

        w.StepSeconds(5f);
        w.PrintCasts("Malphite");
        bool wastedTp = w.Casts.Any(c => c.Model == "Malphite" && c.Spell.Equals("SummonerTeleport", StringComparison.OrdinalIgnoreCase));
        Console.WriteLine($"  Malphite wastedTp={wastedTp}");
        return (!wastedTp, $"wastedTp={wastedTp}");
    }

    // ---- GROUP G: Support & 2v2 Bot (S34 - S36) ----

    // S34: Level 2 race (2v2) -- Caitlyn + Janna 50 XP shy of Level 2 -> pushes to hit Level 2 first and postures up.
    private static (bool, string) RunS34(string content)
    {
        var botLane = new Vector2(11800, 1800);
        var w = Boot(content, [
            new("Caitlyn", "BLUE", "ADC", IsBot: true, Level: 1, Pos: botLane + new Vector2(-320, 0)),
            new("Janna", "BLUE", "SUP", IsBot: true, Level: 1, Pos: botLane + new Vector2(-420, 220)),
            new("MissFortune", "RED", "ADC", IsBot: true, Level: 1, Pos: botLane + new Vector2(350, 0)),
            new("Leona", "RED", "SUP", IsBot: true, Level: 1, Pos: botLane + new Vector2(320, 200)),
        ]);
        var cait = w.Champ("Caitlyn");
        w.SpawnWave(TeamId.TEAM_ORDER, Lane.LANE_R, botLane + new Vector2(-120, 0), melee: 3, ranged: 3);
        w.SpawnWave(TeamId.TEAM_CHAOS, Lane.LANE_R, botLane + new Vector2(120, 0), melee: 3, ranged: 3);

        cait.Experience.Exp = Game.Map.MapData.ExpCurve[1] - 50f;
        w.StepSeconds(2f);
        string waveBefore = w.WaveIntentOf(cait);
        float aggrLvl1 = w.AggressionOf(cait);

        cait.Experience.LevelUp(1);
        cait.LevelUpSpell(1);
        float ours = 0, theirs = 0;
        foreach (var c in Game.ObjectManager.GetAllChampions())
            Chronobreak.GameServer.API.ApiEventManager.OnTakeDamage.AddListener(w, c, d => { if (d.Attacker is Champion from && from.Team != c.Team) { if (c.Team == TeamId.TEAM_ORDER) theirs += d.Damage; else ours += d.Damage; } });
        w.StepSeconds(8f);
        float aggrLvl2 = w.AggressionOf(cait);
        Console.WriteLine($"  2v2 Caitlyn waveBefore={waveBefore}, aggrLvl1={aggrLvl1:0.00} -> aggrLvl2={aggrLvl2:0.00}");
        bool ok = waveBefore == "FastPush" && ours > 0 && ours >= theirs;
        return (ok, $"damage given/taken at level 2={ours:0}/{theirs:0}, waveBefore={waveBefore}, aggr={aggrLvl1:0.00}->{aggrLvl2:0.00}");
    }

    // S35: Peel for carry -- Enemy diver jumps on Caitlyn ADC -> Janna shields ADC & casts CC on diver!
    private static (bool, string) RunS35(string content)
    {
        var botLane = new Vector2(11800, 1800);
        var w = Boot(content, [
            new("Caitlyn", "BLUE", "ADC", IsBot: true, Level: 6, Pos: botLane, HpRatio: 0.50f),
            new("Janna", "BLUE", "SUP", IsBot: true, Level: 6, Pos: botLane + new Vector2(-240, 120)),
            new("Maokai", "RED", "TOP", IsBot: true, Level: 6, Pos: botLane + new Vector2(180, 0)),
        ]);
        var cait = w.Champ("Caitlyn");
        var janna = w.Champ("Janna");
        var supField = typeof(GenericBot).GetField("_support", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var sup = (GenericBot.Support)supField.GetValue(w.BotOf(janna))!;
        bool detectedPeel = false;
        w.StepSeconds(5f, _ => { if (sup.NeedsPeel(cait)) detectedPeel = true; });
        w.PrintCasts("Janna");
        bool shieldedOrPeeled = w.Casts.Any(c => c.Model == "Janna" && (c.Reason == "ally" || c.Target.Contains("Maokai", StringComparison.OrdinalIgnoreCase)));
        Console.WriteLine($"  Janna detectedPeel={detectedPeel}, shieldedOrPeeled={shieldedOrPeeled}, caitDied={cait.Stats.IsDead}");
        return (detectedPeel && shieldedOrPeeled, $"detectedPeel={detectedPeel}, shieldedOrPeeled={shieldedOrPeeled}, caitDied={cait.Stats.IsDead}");
    }

    // S36: Post-first-tower roam -- Bot outer turret falls, ADC at base -> Support Janna roams to shadow Mid/JG instead of idling!
    private static (bool, string) RunS36(string content)
    {
        var mid = new Vector2(7400, 7400);
        var w = Boot(content, [
            new("Caitlyn", "BLUE", "ADC", IsBot: false, Level: 7), // stays at base
            new("Janna", "BLUE", "SUP", IsBot: true, Level: 7, Pos: new Vector2(9000, 4800)),
            new("Annie", "BLUE", "MID", IsBot: false, Level: 7, Pos: mid),
        ]);
        var janna = w.Champ("Janna");
        var annie = w.Champ("Annie");
        LaneTurret.GetTurret(TeamId.TEAM_CHAOS, Lane.LANE_R, 3)!.Stats.IsDead = true;

        float startDistToMid = Vector2.Distance(janna.Position, annie.Position);
        w.StepSeconds(6f);
        float endDistToMid = Vector2.Distance(janna.Position, annie.Position);
        float movedTowardMid = startDistToMid - endDistToMid;
        Console.WriteLine($"  Janna post-tower roam (ADC in base): distToMid={startDistToMid:0}->{endDistToMid:0} (moved {movedTowardMid:0}u)");
        bool ok = movedTowardMid > 400f;
        return (ok, $"movedTowardMid={movedTowardMid:0}u ({startDistToMid:0}->{endDistToMid:0})");
    }

    // ---- GROUP H: Objectives & Post-Lane Macro (S37 - S41) ----

    // S37: Clock-independent phase shift -- Same turret state at t=300s vs t=950s produces identical InLaningPhase.
    private static (bool, string) RunS37(string content)
    {
        var w = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 6),
        ]);
        var bot = w.BotOf(w.Champ("Annie"));
        var prop = typeof(GenericBot).GetProperty("InLaningPhase", BindingFlags.NonPublic | BindingFlags.Instance)!;

        Game.Time.GameTime = 300_000f;
        bool stand300 = (bool)prop.GetValue(bot)!;
        Game.Time.GameTime = 950_000f;
        bool stand950 = (bool)prop.GetValue(bot)!;

        LaneTurret.GetTurret(TeamId.TEAM_CHAOS, Lane.LANE_C, 3)!.Stats.IsDead = true;
        Game.Time.GameTime = 300_000f;
        bool down300 = (bool)prop.GetValue(bot)!;
        Game.Time.GameTime = 950_000f;
        bool down950 = (bool)prop.GetValue(bot)!;

        Console.WriteLine($"  Turrets up: t=300s->{stand300}, t=950s->{stand950} | Turret down: t=300s->{down300}, t=950s->{down950}");
        bool ok = stand300 && stand950 && !down300 && !down950;
        return (ok, $"up=({stand300},{stand950}), down=({down300},{down950})");
    }

    // S38: Dragon -- green light: Dragon spawned & visible, JG + ADC + Mid healthy nearby, no enemies -> rallies & attacks Dragon!
    private static (bool, string) RunS38(string content)
    {
        var dragonSpot = new Vector2(9866, 4414);
        var w = Boot(content, [
            new("Rammus", "BLUE", "JUNGLE", IsBot: true, Level: 7, Pos: dragonSpot + new Vector2(-500, 300), Summoner1: "SummonerFlash", Summoner2: "SummonerSmite"),
            new("Caitlyn", "BLUE", "ADC", IsBot: true, Level: 7, Pos: dragonSpot + new Vector2(-400, -400)),
            new("Annie", "BLUE", "MID", IsBot: true, Level: 7, Pos: dragonSpot + new Vector2(-600, 600)),
        ], firstDragon: 2);
        var rammus = w.Champ("Rammus");
        var jg = typeof(GenericBot).GetField("_jungle", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w.BotOf(rammus))!;
        jg.GetType().GetProperty("FirstClearDone", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(jg, true);

        // Wait until Dragon finishes its Map 11 spawn animation (IsTargetable && !IsSpawning), then stage team!
        var dragonCamp = JungleCamps.AllCamps().First(c => JungleCamps.Name(c) == "Dragon");
        NeutralMinion? dragon = null;
        for (int s = 0; s < 15; s++)
        {
            w.StepSeconds(1f);
            dragon = dragonCamp.Minions.OfType<NeutralMinion>().FirstOrDefault();
            if (dragon != null && dragon.IsTargetable && !dragon.IsSpawning) break;
        }
        rammus.TeleportTo(dragonSpot + new Vector2(-220, 120));
        w.Champ("Caitlyn").TeleportTo(dragonSpot + new Vector2(-260, -140));
        w.Champ("Annie").TeleportTo(dragonSpot + new Vector2(-300, 180));
        if (dragon != null) dragon.SetVisibleByTeam(TeamId.TEAM_ORDER, true);
        Console.WriteLine($"  S38 diag: campIcon={dragonCamp.CampIcon} kind={JungleCamps.Kind(dragonCamp)} dragonVis={dragon?.IsVisibleByTeam(TeamId.TEAM_ORDER)} targetable={dragon?.IsTargetable} spawning={dragon?.IsSpawning}");
        float startHp = dragon?.Stats.CurrentHealth ?? 0f;
        bool damagedDragon = false;
        w.StepSeconds(15f, _ =>
        {
            if (dragon != null && (dragon.Stats.IsDead || dragon.Stats.CurrentHealth < startHp * 0.90f))
                damagedDragon = true;
        });
        float endHp = dragon?.Stats.CurrentHealth ?? 0f;
        Console.WriteLine($"  Dragon spawned={dragon != null}, hp={startHp:0}->{endHp:0}, dead={dragon?.Stats.IsDead}");
        return (dragon != null && damagedDragon, $"dragonHp={startHp:0}->{endHp:0}, dead={dragon?.Stats.IsDead}");
    }

    // S40: Post-lane warding (incl. JG) -- Post-first-turret state: Jungler buys & places Warding Totem in river/objective brush!
    private static (bool, string) RunS40(string content)
    {
        var w = Boot(content, [
            new("Rammus", "BLUE", "JUNGLE", IsBot: true, Level: 7, Pos: new Vector2(8800, 5200), Summoner1: "SummonerFlash", Summoner2: "SummonerSmite", Items: [3340]),
        ], firstDragon: 25);
        var rammus = w.Champ("Rammus");
        var jg = typeof(GenericBot).GetField("_jungle", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w.BotOf(rammus))!;
        jg.GetType().GetProperty("FirstClearDone", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(jg, true);
        LaneTurret.GetTurret(TeamId.TEAM_CHAOS, Lane.LANE_R, 3)!.Stats.IsDead = true;
        // Post-lane state: Warding Totem is off its game-start 30s cooldown
        foreach (var s in rammus.Spells)
            if (s is not null && s.Slot >= (int)SpellSlotType.InventorySlots) s.SetCooldown(0f);

        int wardsBefore = Game.ObjectManager.GetObjects().Values.OfType<Minion>().Count(m => m.IsWard && m.Team == TeamId.TEAM_ORDER);
        w.StepSeconds(10f);
        int wardsAfter = Game.ObjectManager.GetObjects().Values.OfType<Minion>().Count(m => m.IsWard && m.Team == TeamId.TEAM_ORDER);
        Console.WriteLine($"  Jungler wards placed: {wardsBefore} -> {wardsAfter}, rammusPos=({rammus.Position.X:0},{rammus.Position.Y:0})");
        return (wardsAfter > wardsBefore, $"wards={wardsBefore}->{wardsAfter}");
    }

    // S41: Baron setup & siege -- 4 healthy Level 14 Blue bots near spawned Baron, enemies dead -> groups 4 bodies & attacks Baron!
    private static (bool, string) RunS41(string content)
    {
        var baronSpot = new Vector2(4950, 10400);
        var w = Boot(content, [
            new("Rammus", "BLUE", "JUNGLE", IsBot: true, Level: 14, Pos: baronSpot + new Vector2(400, -400), Summoner1: "SummonerFlash", Summoner2: "SummonerSmite", Items: [3068, 3065]),
            new("Malphite", "BLUE", "TOP", IsBot: true, Level: 14, Pos: baronSpot + new Vector2(-400, -300), Items: [3068, 3065]),
            new("Annie", "BLUE", "MID", IsBot: true, Level: 14, Pos: baronSpot + new Vector2(500, -500), Items: [3089, 3020]),
            new("Caitlyn", "BLUE", "ADC", IsBot: true, Level: 14, Pos: baronSpot + new Vector2(300, -600), Items: [3031, 3046]),
        ], firstBaron: 2);
        var rammus = w.Champ("Rammus");
        var jg = typeof(GenericBot).GetField("_jungle", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w.BotOf(rammus))!;
        jg.GetType().GetProperty("FirstClearDone", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(jg, true);

        // Wait until Baron finishes its Map 11 spawn animation (IsTargetable && !IsSpawning), then stage team!
        var baronCamp = JungleCamps.AllCamps().First(c => JungleCamps.Name(c) == "Baron");
        NeutralMinion? baron = null;
        for (int s = 0; s < 15; s++)
        {
            w.StepSeconds(1f);
            baron = baronCamp.Minions.OfType<NeutralMinion>().FirstOrDefault();
            if (baron != null && baron.IsTargetable && !baron.IsSpawning) break;
        }
        var pitPos = baronCamp.Position;
        rammus.TeleportTo(pitPos + new Vector2(180, -220));
        w.Champ("Malphite").TeleportTo(pitPos + new Vector2(-180, -180));
        w.Champ("Annie").TeleportTo(pitPos + new Vector2(240, -280));
        w.Champ("Caitlyn").TeleportTo(pitPos + new Vector2(120, -320));
        if (baron != null) baron.SetVisibleByTeam(TeamId.TEAM_ORDER, true);
        Console.WriteLine($"  S41 diag: pit=({pitPos.X:0},{pitPos.Y:0}) campIcon={baronCamp.CampIcon} kind={JungleCamps.Kind(baronCamp)} baronVis={baron?.IsVisibleByTeam(TeamId.TEAM_ORDER)} targetable={baron?.IsTargetable} spawning={baron?.IsSpawning}");
        float startHp = baron?.Stats.CurrentHealth ?? 0f;
        float minHp = startHp;
        int sec = 0;
        w.StepSeconds(28f, t =>
        {
            sec++;
            if (baron != null) minHp = MathF.Min(minHp, baron.Stats.CurrentHealth);
            if (sec % 5 == 0 && baron != null)
            {
                var hps = string.Join(" ", Game.ObjectManager.GetAllChampions().Select(c => $"{c.Model}:{c.Stats.CurrentHealth:0}({w.ModeOf(c)})"));
                Console.WriteLine($"    [+{sec,2}s] Baron={baron.Stats.CurrentHealth:0}/{startHp:0} dead={baron.Stats.IsDead} | {hps}");
            }
        });
        float endHp = baron?.Stats.CurrentHealth ?? 0f;
        bool ok = baron != null && (baron.Stats.IsDead || endHp < startHp * 0.55f);
        Console.WriteLine($"  Baron spawned={baron != null}, hp={startHp:0}->{endHp:0} (min={minHp:0}), dead={baron?.Stats.IsDead}");
        return (ok, $"baronHp={startHp:0}->{endHp:0} (min={minHp:0}), dead={baron?.Stats.IsDead}");
    }
}
