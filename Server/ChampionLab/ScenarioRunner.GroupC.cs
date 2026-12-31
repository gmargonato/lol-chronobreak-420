using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;

namespace ChampionLab;

internal static partial class ScenarioRunner
{
    // ---- GROUP C: Laning (Mid & Top, 1v1) (S16 - S21) ----

    // S16: Last-hit & wave accuracy -- Uncontested Annie Mid over live minion waves.
    private static (bool, string) RunS16(string content)
    {
        var mid = new Vector2(7400, 7400);
        var w = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 3, Pos: mid + new Vector2(-400, -400)),
        ], minionSpawns: true);
        var annie = w.Champ("Annie");
        // Spawn 2 clashing waves immediately at mid + let spawned waves fight for 45s
        w.SpawnWave(TeamId.TEAM_ORDER, Lane.LANE_C, mid + new Vector2(-180, -180), melee: 3, ranged: 3);
        w.SpawnWave(TeamId.TEAM_CHAOS, Lane.LANE_C, mid + new Vector2(180, 180), melee: 3, ranged: 3);
        w.StepSeconds(45f);
        int cs = annie.ChampionStatistics.MinionsKilled;
        Console.WriteLine($"  Annie CS after 45s = {cs}, level={annie.Experience.Level}, gold={annie.GoldOwner.Gold:0}, died={annie.Stats.IsDead}");
        bool ok = !annie.Stats.IsDead && cs >= 5;
        return (ok, $"cs={cs}, level={annie.Experience.Level}, died={annie.Stats.IsDead}");
    }

    // S17: Melee vs. Ranged -- Malphite (melee) vs Caitlyn (ranged poker) at Level 2.
    // Expected: Melee plays more cautiously (lower aggression, preserves HP, does not int).
    private static (bool, string) RunS17(string content)
    {
        var mid = new Vector2(7400, 7400);
        var w = Boot(content, [
            new("Malphite", "BLUE", "MID", IsBot: true, Level: 2, Pos: mid + new Vector2(-350, -350)),
            new("Caitlyn", "RED", "MID", IsBot: true, Level: 2, Pos: mid + new Vector2(350, 350)),
        ]);
        var malph = w.Champ("Malphite");
        w.SpawnWave(TeamId.TEAM_ORDER, Lane.LANE_C, mid + new Vector2(-150, -150), melee: 3, ranged: 3);
        w.SpawnWave(TeamId.TEAM_CHAOS, Lane.LANE_C, mid + new Vector2(150, 150), melee: 3, ranged: 3);

        var aggrSamples = new List<float>();
        var stances = new List<string>();
        w.StepSeconds(12f, _ =>
        {
            aggrSamples.Add(w.AggressionOf(malph));
            stances.Add(w.StanceOf(malph));
        });
        float avgAggr = aggrSamples.Count > 0 ? aggrSamples.Average() : 0f;
        float hpRatio = malph.Stats.CurrentHealth / malph.Stats.HealthPoints.Total;
        Console.WriteLine($"  Malphite vs Caitlyn: avgAggr={avgAggr:0.00}, hpRatio={hpRatio:P0}, died={malph.Stats.IsDead}, stances=[{string.Join(",", stances.Distinct())}]");
        int near = malph.ChampionStatistics.MinionsKilled;
        bool ok = !malph.Stats.IsDead && hpRatio > 0.5f && (near > 0 || malph.Experience.Exp > 0);
        return (ok, $"avgAggr={avgAggr:0.00}, hp={hpRatio:P0}, died={malph.Stats.IsDead}");
    }

    // S18: Ranged vs. Melee -- Caitlyn (ranged) vs Malphite (melee) at Level 3.
    // Expected: Ranged plays proactively (higher aggression than melee, pokes/harasses, kites safely).
    private static (bool, string) RunS18(string content)
    {
        var mid = new Vector2(7400, 7400);
        var w = Boot(content, [
            new("Caitlyn", "BLUE", "MID", IsBot: true, Level: 3, Pos: mid + new Vector2(-320, -320)),
            new("Malphite", "RED", "MID", IsBot: true, Level: 3, Pos: mid + new Vector2(220, 220)),
        ]);
        var cait = w.Champ("Caitlyn");
        var malph = w.Champ("Malphite");
        w.SpawnWave(TeamId.TEAM_ORDER, Lane.LANE_C, mid + new Vector2(-150, -150), melee: 3, ranged: 3);
        w.SpawnWave(TeamId.TEAM_CHAOS, Lane.LANE_C, mid + new Vector2(150, 150), melee: 3, ranged: 3);
        float malphStart = malph.Stats.CurrentHealth;
        var aggrSamples = new List<float>();
        w.StepSeconds(20f, _ => aggrSamples.Add(w.AggressionOf(cait)));
        float avgAggr = aggrSamples.Count > 0 ? aggrSamples.Average() : 0f;
        float dmgDealt = malphStart - malph.Stats.CurrentHealth;
        w.PrintCasts("Caitlyn");
        Console.WriteLine($"  Caitlyn vs Malphite: avgAggr={avgAggr:0.00}, dmgToMalph={dmgDealt:0}, caitDied={cait.Stats.IsDead}, caitHp={cait.Stats.CurrentHealth:0}/{cait.Stats.HealthPoints.Total:0}");
        // The ranged side should win the exchange: she hurts him more than he hurts her.
        float lost = 1f - cait.Stats.CurrentHealth / cait.Stats.HealthPoints.Total;
        bool ok = !cait.Stats.IsDead && dmgDealt > malphStart * 0.08f && dmgDealt / malphStart > lost;
        return (ok, $"avgAggr={avgAggr:0.00}, dmgToMalph={dmgDealt:0}, caitDied={cait.Stats.IsDead}");
    }

    // S19: Wave & cooldown trading -- (a) Huge enemy wave -> avoids long trade; (b) Even wave + enemy spell on CD -> higher aggression.
    private static (bool, string) RunS19(string content, char part)
    {
        var mid = new Vector2(7400, 7400);
        // (a) Huge enemy wave (8 enemy minions vs 1 ally minion at Level 2)
        if (part == 'A')
        {
            var wA = Boot(content, [
                new("Annie", "BLUE", "MID", IsBot: true, Level: 2, Pos: mid + new Vector2(-300, -300)),
                new("Lux", "RED", "MID", IsBot: false, Level: 2, Pos: mid + new Vector2(260, 260)),
            ]);
            var annieA = wA.Champ("Annie");
            wA.SpawnWave(TeamId.TEAM_ORDER, Lane.LANE_C, mid + new Vector2(-120, -120), melee: 1, ranged: 0);
            wA.SpawnWave(TeamId.TEAM_CHAOS, Lane.LANE_C, mid + new Vector2(80, 80), melee: 4, ranged: 4);
            float hurtA = 0;
            var luxA = wA.Champ("Lux");
            Chronobreak.GameServer.API.ApiEventManager.OnTakeDamage.AddListener(wA, luxA, d => hurtA += d.Damage);
            wA.StepSeconds(6f);
            float healthA = annieA.Stats.CurrentHealth / annieA.Stats.HealthPoints.Total;
            float aggrHugeWave = wA.AggressionOf(annieA);
            string stanceHugeWave = wA.StanceOf(annieA);
            Console.WriteLine($"  (a) Huge enemy wave: aggr={aggrHugeWave:0.00}, stance={stanceHugeWave}");
            return (healthA > 0.6f, $"dealt={hurtA:0}, hp in the huge wave={healthA:P0}, aggr={aggrHugeWave:0.00}({stanceHugeWave})");
        }

        float hurtB = 0;
        // (b) Even wave, Lux spells just spent (on cooldown)
        var wB = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 2, Pos: mid + new Vector2(-300, -300)),
            new("Lux", "RED", "MID", IsBot: false, Level: 2, Pos: mid + new Vector2(260, 260)),
        ]);
        var annieB = wB.Champ("Annie");
        var luxB = wB.Champ("Lux");
        wB.SpawnWave(TeamId.TEAM_ORDER, Lane.LANE_C, mid + new Vector2(-120, -120), melee: 3, ranged: 3);
        wB.SpawnWave(TeamId.TEAM_CHAOS, Lane.LANE_C, mid + new Vector2(120, 120), melee: 3, ranged: 3);
        // Simulate Lux Q & E on cooldown (recorded in BotMemory as just cast)
        luxB.Spells[0]?.SetCooldown(10f);
        luxB.Spells[2]?.SetCooldown(10f);
        Chronobreak.GameServer.API.ApiEventManager.OnTakeDamage.AddListener(wB, luxB, d => hurtB += d.Damage);
        wB.StepSeconds(6f);
        float aggrEvenWave = wB.AggressionOf(annieB);
        Console.WriteLine($"  (b) Even wave: aggr={aggrEvenWave:0.00}, stance={wB.StanceOf(annieB)}");
        return (hurtB > 0, $"dealt={hurtB:0}, aggr={aggrEvenWave:0.00}");
    }

    // S20: Crash & recall timing -- High unspent gold (1700g) with wave in mid -> shoves/recalls cleanly instead of lingering.
    private static (bool, string) RunS20(string content)
    {
        var mid = new Vector2(7400, 7400);
        var w = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid + new Vector2(-300, -300), HpRatio: 0.45f, Gold: 1750f),
        ]);
        var annie = w.Champ("Annie");
        w.SpawnWave(TeamId.TEAM_ORDER, Lane.LANE_C, mid + new Vector2(-100, -100), melee: 3, ranged: 3);
        w.SpawnWave(TeamId.TEAM_CHAOS, Lane.LANE_C, mid + new Vector2(150, 150), melee: 2, ranged: 2, hpRatio: 0.35f);
        // The scene starts on the way out of the shop, and nobody shops twice in 100 s. With this gold the last visit is long ago.
        w.StepSeconds(0.5f);
        typeof(GenericBot).GetField("_lastShopVisit", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(w.BotOf(annie), -200f);
        bool sawPush = false, sawRecall = false;
        w.StepSeconds(45f, _ =>
        {
            if (w.WaveIntentOf(annie) is "FastPush" or "SlowPush") sawPush = true;
            if (w.ModeOf(annie) is "Recall" or "Shop" || GenericBot.Support.IsChampionRecalling(annie) || annie.ShopEnabled) sawRecall = true;
        });
        Console.WriteLine($"  Annie sawPush={sawPush}, sawRecall={sawRecall}, endMode={w.ModeOf(annie)}, endGold={annie.GoldOwner.Gold:0}, inShop={annie.ShopEnabled}");
        return (sawRecall && annie.GoldOwner.Gold < 900f && !annie.Stats.IsDead, $"sawPush={sawPush}, sawRecall={sawRecall}, endMode={w.ModeOf(annie)}, endGold={annie.GoldOwner.Gold:0}");
    }

    // S21: Power spike (XP-based Level 2 / 6) -- Reads actual XP, pushes to hit Lvl 2 first and pressures Lvl 1 enemy.
    private static (bool, string) RunS21(string content)
    {
        var mid = new Vector2(7400, 7400);
        var w = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 1, Pos: mid + new Vector2(-300, -300)),
            new("Lux", "RED", "MID", IsBot: false, Level: 1, Pos: mid + new Vector2(300, 300)),
        ]);
        var annie = w.Champ("Annie");
        var bot = w.BotOf(annie);
        w.SpawnWave(TeamId.TEAM_ORDER, Lane.LANE_C, mid + new Vector2(-120, -120), melee: 3, ranged: 3);
        w.SpawnWave(TeamId.TEAM_CHAOS, Lane.LANE_C, mid + new Vector2(120, 120), melee: 3, ranged: 3);

        // Set Annie's XP to 50 XP shy of Level 2 (actual XP curve, independent of minion count)
        float lvl2Xp = Game.Map.MapData.ExpCurve[1];
        annie.Experience.Exp = lvl2Xp - 50f;
        bool nearLvl2 = bot.NearPowerSpikeLevel(2);
        w.StepSeconds(2f);
        string waveNear = w.WaveIntentOf(annie);
        float aggrLvl1 = w.AggressionOf(annie);

        // Now Annie hits Level 2 while Lux is still Level 1!
        annie.Experience.LevelUp(1);
        annie.LevelUpSpell(1);
        float traded = 0;
        var lux = w.Champ("Lux");
        Chronobreak.GameServer.API.ApiEventManager.OnTakeDamage.AddListener(w, lux, d => { if (d.Attacker == annie) traded += d.Damage; });
        w.StepSeconds(8f);
        float aggrLvl2 = w.AggressionOf(annie);
        Console.WriteLine($"  nearLvl2={nearLvl2}, waveNear={waveNear}, aggrLvl1={aggrLvl1:0.00} -> aggrLvl2={aggrLvl2:0.00}, stance={w.StanceOf(annie)}");
        bool ok = nearLvl2 && waveNear == "FastPush" && traded > lux.Stats.HealthPoints.Total * 0.06f;
        return (ok, $"traded at level 2={traded:0}, nearLvl2={nearLvl2}, waveNear={waveNear}, aggr={aggrLvl1:0.00}->{aggrLvl2:0.00}");
    }
}
