using System.Numerics;
using System.Reflection;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;

namespace ChampionLab;

internal static partial class ScenarioRunner
{
    // ---- GROUP D: Mid Roaming (S22 - S24) ----

    // S22: No roam on crashing wave -- Killable side lane, BUT enemy wave crashing mid turret.
    // Expected: Stays and clears mid wave first; does NOT leave lane to roam.
    private static (bool, string) RunS22(string content)
    {
        var botLane = new Vector2(11400, 2200);
        var w = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 6, Pos: new Vector2(5800, 6200)),
            new("Caitlyn", "BLUE", "ADC", IsBot: true, Level: 6, Pos: botLane + new Vector2(-400, 0)),
            new("MissFortune", "RED", "ADC", IsBot: false, Level: 6, Pos: botLane, HpRatio: 0.30f),
        ]);
        var midTurret = LaneTurret.GetTurret(TeamId.TEAM_ORDER, Lane.LANE_C, 3)!;
        var annie = w.Champ("Annie");
        annie.TeleportTo(midTurret.Position + new Vector2(220, 220));
        w.SpawnWave(TeamId.TEAM_CHAOS, Lane.LANE_C, midTurret.Position + new Vector2(360, 360), melee: 3, ranged: 3);

        var teamPlayField = typeof(GenericBot).GetField("_teamPlay", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var teamPlay = (GenericBot.TeamPlay)teamPlayField.GetValue(w.BotOf(annie))!;

        bool everRoamed = false;
        w.StepSeconds(6f, t =>
        {
            if (teamPlay.CanMidRoam(t, out _)) everRoamed = true;
        });
        float distFromTurret = Vector2.Distance(annie.Position, midTurret.Position);
        Console.WriteLine($"  Annie everAllowedRoam={everRoamed}, distFromMidTurret={distFromTurret:0}, mode={w.ModeOf(annie)}");
        bool ok = !everRoamed && distFromTurret < 1200f;
        return (ok, $"everAllowedRoam={everRoamed}, distFromMidTurret={distFromTurret:0}");
    }

    // S23: Clean roam window -- Mid wave pushed/clear + enemy bot lane low HP -> leaves mid toward side lane!
    private static (bool, string) RunS23(string content)
    {
        var mid = new Vector2(7400, 7400);
        var botLane = new Vector2(11800, 1800);
        var w = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid, HpRatio: 1.0f),
            new("Caitlyn", "BLUE", "ADC", IsBot: false, Level: 6, Pos: botLane + new Vector2(-350, 0)),
            new("MissFortune", "RED", "ADC", IsBot: false, Level: 6, Pos: botLane, HpRatio: 0.35f),
        ]);
        var annie = w.Champ("Annie");
        // Friendly wave pushed up past mid, no crashing enemy wave
        w.SpawnWave(TeamId.TEAM_ORDER, Lane.LANE_C, mid + new Vector2(500, 500), melee: 3, ranged: 3);

        float startDistToBot = Vector2.Distance(annie.Position, botLane);
        var teamPlay = (GenericBot.TeamPlay)typeof(GenericBot).GetField("_teamPlay", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w.BotOf(annie))!;
        bool allowedRoam = false;
        w.StepSeconds(6f, t =>
        {
            if (teamPlay.CanMidRoam(t, out _)) allowedRoam = true;
        });
        float endDistToBot = Vector2.Distance(annie.Position, botLane);
        float movedTowardBot = startDistToBot - endDistToBot;
        Console.WriteLine($"  Annie allowedRoam={allowedRoam}, distToBot={startDistToBot:0}->{endDistToBot:0} (moved {movedTowardBot:0}u), mode={w.ModeOf(annie)}");
        bool ok = allowedRoam && movedTowardBot > 400f;
        return (ok, $"allowedRoam={allowedRoam}, movedTowardBot={movedTowardBot:0}u, mode={w.ModeOf(annie)}");
    }

    // S24: Abort bad roam -- Mid starts roaming; enemy lane resets to full HP + enemy JG appears -> aborts cleanly!
    private static (bool, string) RunS24(string content)
    {
        var mid = new Vector2(7400, 7400);
        var botLane = new Vector2(11800, 1800);
        var w = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid, HpRatio: 1.0f),
            new("Caitlyn", "BLUE", "ADC", IsBot: false, Level: 6, Pos: botLane + new Vector2(-350, 0)),
            new("MissFortune", "RED", "ADC", IsBot: false, Level: 6, Pos: botLane, HpRatio: 0.35f),
            new("Rammus", "RED", "JUNGLE", IsBot: false, Level: 6, Pos: new Vector2(13800, 13800)),
        ]);
        var annie = w.Champ("Annie");
        var mf = w.Champ("MissFortune");
        var rammus = w.Champ("Rammus");
        w.SpawnWave(TeamId.TEAM_ORDER, Lane.LANE_C, mid + new Vector2(500, 500), melee: 3, ranged: 3);

        var teamPlay = (GenericBot.TeamPlay)typeof(GenericBot).GetField("_teamPlay", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w.BotOf(annie))!;
        // Step 2.5s so Annie starts roaming toward Bot
        w.StepSeconds(2.5f);
        bool startedRoam = teamPlay.CanMidRoam(Game.Time.GameTime / 1000f, out _);
        float distToBotAtAbort = Vector2.Distance(annie.Position, botLane);

        // Enemy resets to full HP & enemy JG arrives near bot -> roam window closes!
        mf.Stats.CurrentHealth = mf.Stats.HealthPoints.Total;
        rammus.TeleportTo(botLane + new Vector2(-200, 200));
        w.StepSeconds(4f);
        bool stillWantsRoam = teamPlay.CanMidRoam(Game.Time.GameTime / 1000f, out _);
        float distToBotAfter = Vector2.Distance(annie.Position, botLane);
        string endMode = w.ModeOf(annie);
        Console.WriteLine($"  startedRoam={startedRoam} -> stillWantsRoam={stillWantsRoam}, distToBot={distToBotAtAbort:0}->{distToBotAfter:0}, mode={endMode}");
        bool ok = startedRoam && !stillWantsRoam && endMode == "Lane" && distToBotAfter >= distToBotAtAbort - 100f;
        return (ok, $"startedRoam={startedRoam}, aborted={!stillWantsRoam}, mode={endMode}, distToBot={distToBotAtAbort:0}->{distToBotAfter:0}");
    }

    // ---- GROUP E: Jungler (S25 - S29) ----

    /// <summary>Seconds Master Yi needed for six camps on main (--clear MasterYi, two seeds).</summary>
    private static float SixCampsOnMain => Conditions == "match" ? 150f : 233f;

    // S25: First clear health & speed -- Opening clear from fountain with live jungle camps.
    private static (bool, string) RunS25(string content)
    {
        var w = Boot(content, [
            new("MasterYi", "BLUE", "JUNGLE", IsBot: true, Level: 1, Summoner1: "SummonerFlash", Summoner2: "SummonerSmite"),
        ], firstBuffs: 2, firstSmall: 2);
        var yi = w.Champ("MasterYi");
        var jungleField = typeof(GenericBot).GetField("_jungle", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var jungle = jungleField.GetValue(w.BotOf(yi))!;
        var campsClearedProp = jungle.GetType().GetProperty("CampsCleared", BindingFlags.NonPublic | BindingFlags.Instance)!;

        float six = 0;
        w.StepSeconds(250f, t => { if (six == 0 && (int)campsClearedProp.GetValue(jungle)! >= 6) six = t; });
        float hpRatio = yi.Stats.CurrentHealth / yi.Stats.HealthPoints.Total;
        // The same clear on main is timed by "--clear MasterYi"; a full round must not take longer than it did there.
        bool ok = !yi.Stats.IsDead && six > 0 && six <= SixCampsOnMain * 1.05f;
        return (ok, $"six camps after {six:0}s (main {SixCampsOnMain:0}s), lvl={yi.Experience.Level}, hp={hpRatio:P0}, dead={yi.Stats.IsDead}");
    }

    // S27: Gold-threshold recall -- High unspent gold (1500g) post-clear -> recalls cleanly.
    private static (bool, string) RunS27(string content)
    {
        var w = Boot(content, [
            new("MasterYi", "BLUE", "JUNGLE", IsBot: true, Level: 5, Pos: new Vector2(7200, 5000), Gold: 1550f, Summoner1: "SummonerFlash", Summoner2: "SummonerSmite"),
        ], firstBuffs: 2, firstSmall: 2);
        var yi = w.Champ("MasterYi");
        var jungle = typeof(GenericBot).GetField("_jungle", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w.BotOf(yi))!;
        jungle.GetType().GetProperty("FirstClearDone", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(jungle, true);

        bool sawRecall = false;
        w.StepSeconds(15f, _ =>
        {
            string ch = jungle.GetType().GetProperty("Choice", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(jungle)?.ToString() ?? "";
            if (ch == "Recall" || w.ModeOf(yi) is "Recall" or "Shop" || GenericBot.Support.IsChampionRecalling(yi))
                sawRecall = true;
        });
        Console.WriteLine($"  MasterYi (1550g) sawRecall={sawRecall}, endMode={w.ModeOf(yi)}, gold={yi.GoldOwner.Gold:0}");
        return (sawRecall, $"sawRecall={sawRecall}, endMode={w.ModeOf(yi)}, gold={yi.GoldOwner.Gold:0}");
    }
}
