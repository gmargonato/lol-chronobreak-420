using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;

namespace ChampionLab;

internal static partial class ScenarioRunner
{
    // Verifies Phase 2 (InferIntent + IBotChampionGuide skill-max),
    // and Phase 4 (ThreatGrid ASCII debug dump + tick cost & mode-flip metrics).
    private static (bool, string) RunPhaseVerify(string content)
    {
        var mid = new Vector2(7400, 7400);
        var w = Boot(content, [
            new("Aatrox", "BLUE", "TOP", IsBot: true, Level: 6, Pos: mid + new Vector2(-400, 0)),
            new("Fizz", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid + new Vector2(-200, 0)),
            new("TwistedFate", "BLUE", "ADC", IsBot: true, Level: 6, Pos: mid + new Vector2(-300, -200)),
            new("Lux", "RED", "MID", IsBot: true, Level: 6, Pos: mid + new Vector2(300, 0)),
            new("Malphite", "RED", "TOP", IsBot: true, Level: 6, Pos: mid + new Vector2(200, 150)),
        ]);

        // 1. Phase 2: InferIntent (explicit always wins; unhinted Lux W -> Shield|Heal, Lux E -> Poke|WaveClear)
        var aatrox = w.Champ("Aatrox");
        var fizz = w.Champ("Fizz");
        var tf = w.Champ("TwistedFate");
        var lux = w.Champ("Lux");

        var explicitAatroxW = GenericBot.SafeIntent(aatrox.Spells[1]!);
        var inferredLuxW = GenericBot.SafeIntent(lux.Spells[1]!);
        var inferredLuxE = GenericBot.SafeIntent(lux.Spells[2]!);
        bool inferOk = explicitAatroxW == BotIntent.Stance
            && (inferredLuxW & BotIntent.Defensive) != 0
            && inferredLuxE.HasFlag(BotIntent.Poke);
        Console.WriteLine($"  P2 InferIntent: AatroxW(explicit)={explicitAatroxW}, LuxW(inferred)={inferredLuxW}, LuxE(inferred)={inferredLuxE}");

        // 2. Phase 2: IBotChampionGuide skill-max & combat style
        var aatroxKit = GenericBot.SafeChampionKit(aatrox);
        var fizzKit = GenericBot.SafeChampionKit(fizz);
        var tfKit = GenericBot.SafeChampionKit(tf);
        bool guidesOk = aatroxKit.Style == CombatStyle.Fighter && aatroxKit.Training.SequenceEqual([2, 0, 1])
            && fizzKit.Style == CombatStyle.Assassin && fizzKit.Training.SequenceEqual([2, 1, 0])
            && tfKit.Training.SequenceEqual([0, 1, 2]) && tfKit.Offense.SequenceEqual([1, 0]);
        Console.WriteLine($"  P2 Guides: Aatrox={aatroxKit.Style}/[{string.Join(",", aatroxKit.Training)}], Fizz={fizzKit.Style}/[{string.Join(",", fizzKit.Training)}], TF=[{string.Join(",", tfKit.Training)}]");

        // 4. Phase 4: ThreatGrid ASCII debug dump + live tick cost & mode flips
        w.StepSeconds(6f);
        var bot = w.BotOf(fizz);
        string gridDump = bot.ThreatGrid.FormatDebugGrid(fizz.Position);
        Console.WriteLine("  P4 ThreatGrid 12x12 ASCII dump:");
        foreach (var row in gridDump.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            Console.WriteLine($"    {row.TrimEnd()}");

        double avgUs = bot.DecisionTicks > 0 ? (bot.TotalDecisionMs * 1000.0) / bot.DecisionTicks : 0.0;
        Console.WriteLine($"  P4 Perf (Fizz, 6s cold-start): ticks={bot.DecisionTicks}, avg={avgUs:0.0}us/decision, modeFlips={bot.ModeFlips}");
        bool perfOk = gridDump.Contains('@') && bot.DecisionTicks > 20 && avgUs < 8000.0;

        bool allOk = inferOk && guidesOk && perfOk;
        return (allOk, $"infer={inferOk}, guides={guidesOk}, perf={perfOk} ({avgUs:0.0}us/tick, flips={bot.ModeFlips})");
    }

    // Full T3 5v5 smoke test using §6.6 Core 10 roster on Map 11 with live minions, jungle, Dragon, Baron, and Teleport.
    private static (bool, string) RunT3Smoke(string content, int seed)
    {
        Console.WriteLine($"  Starting T3 5v5 smoke (Core 10 roster, Map 11, seed={seed}, up to 600s sim)...");
        var w = Boot(content, [
            // Blue team (Core 10)
            new("Malphite", "BLUE", "TOP", IsBot: true, Level: 1, Summoner1: "SummonerFlash", Summoner2: "SummonerTeleport"),
            new("Rammus", "BLUE", "JUNGLE", IsBot: true, Level: 1, Summoner1: "SummonerFlash", Summoner2: "SummonerSmite"),
            new("Annie", "BLUE", "MID", IsBot: true, Level: 1, Summoner1: "SummonerFlash", Summoner2: "SummonerDot"),
            new("Caitlyn", "BLUE", "ADC", IsBot: true, Level: 1, Summoner1: "SummonerFlash", Summoner2: "SummonerHeal"),
            new("Janna", "BLUE", "SUP", IsBot: true, Level: 1, Summoner1: "SummonerFlash", Summoner2: "SummonerExhaust"),
            // Red team (Core 10)
            new("Maokai", "RED", "TOP", IsBot: true, Level: 1, Summoner1: "SummonerFlash", Summoner2: "SummonerTeleport"),
            new("MasterYi", "RED", "JUNGLE", IsBot: true, Level: 1, Summoner1: "SummonerFlash", Summoner2: "SummonerSmite"),
            new("Lux", "RED", "MID", IsBot: true, Level: 1, Summoner1: "SummonerFlash", Summoner2: "SummonerDot"),
            new("MissFortune", "RED", "ADC", IsBot: true, Level: 1, Summoner1: "SummonerFlash", Summoner2: "SummonerHeal"),
            new("Leona", "RED", "SUP", IsBot: true, Level: 1, Summoner1: "SummonerFlash", Summoner2: "SummonerExhaust"),
        ], minionSpawns: true, firstBuffs: 30, firstSmall: 30, firstDragon: 150, firstBaron: 540, seed: seed);

        int stuckEvents = 0;
        var lastPos = new Dictionary<Champion, Vector2>();
        var immobileSecs = new Dictionary<Champion, int>();
        int peakWards = 0;

        // Run 600 simulated seconds (10 minutes of real 5v5: covers opening clear, laning, Level 6+, Dragon, roams, TP, turrets)
        const float duration = 600f;
        w.StepSeconds(duration, t =>
        {
            int curWards = Game.ObjectManager.GetObjects().Values.OfType<Minion>().Count(m => m.IsWard && !m.Stats.IsDead);
            if (curWards > peakWards) peakWards = curWards;

            foreach (var c in Game.ObjectManager.GetAllChampions())
            {
                if (c.Stats.IsDead || c.ShopEnabled || c.TargetUnit != null || GenericBot.Support.IsChampionRecalling(c))
                {
                    immobileSecs[c] = 0;
                    lastPos[c] = c.Position;
                    continue;
                }
                if (lastPos.TryGetValue(c, out var prev) && Vector2.Distance(prev, c.Position) < 25f)
                {
                    immobileSecs[c] = immobileSecs.GetValueOrDefault(c) + 1;
                    if (immobileSecs[c] == 20) stuckEvents++;
                }
                else
                {
                    immobileSecs[c] = 0;
                }
                lastPos[c] = c.Position;
            }
        });

        var champs = Game.ObjectManager.GetAllChampions();
        int totalKills = champs.Sum(c => c.ChampionStatistics.Kills);
        int totalCs = champs.Sum(c => c.ChampionStatistics.MinionsKilled);
        int turretsDown = Game.ObjectManager.GetObjects().Values.OfType<BaseTurret>().Count(t => t.Stats.IsDead);
        int tpCasts = w.Casts.Count(c => c.Spell.Equals("SummonerTeleport", StringComparison.OrdinalIgnoreCase));
        int badUltDefense = w.Casts.Count(c => c.Reason == "defence" && c.Slot == 3);

        var bots = champs.Select(c => w.BotOf(c)).ToList();
        double avgDecisionUs = bots.Sum(b => b.DecisionTicks) > 0
            ? (bots.Sum(b => b.TotalDecisionMs) * 1000.0) / bots.Sum(b => b.DecisionTicks) : 0.0;
        double flipsPerMinPerBot = bots.Average(b => b.ModeFlips) / (duration / 60.0);

        Console.WriteLine($"  T3 seed={seed} @ {duration:0}s: kills={totalKills}, totalCS={totalCs}, turretsDown={turretsDown}, peakWards={peakWards}, tpCasts={tpCasts}, badUltDef={badUltDefense}, stuck={stuckEvents}");
        Console.WriteLine($"  T3 perf: avgDecision={avgDecisionUs:0.0}us/tick, modeFlips/min/bot={flipsPerMinPerBot:0.0}, totalSpellCasts={w.Casts.Count}");
        foreach (var c in champs)
        {
            var b = w.BotOf(c);
            Console.WriteLine($"    {c.Model,-12} ({c.Team.ToString()[5..],5} {c.BotRole,-7}) lvl={c.Experience.Level,2} K/D={c.ChampionStatistics.Kills}/{c.ChampionStatistics.Deaths} CS={c.ChampionStatistics.MinionsKilled,3} gold={c.GoldOwner.Gold,4:0} flips={b.ModeFlips,3}");
        }

        bool ok = badUltDefense == 0 && totalCs >= 150 && avgDecisionUs < 3000.0 && flipsPerMinPerBot < 40.0 && stuckEvents <= 2;
        return (ok, $"kills={totalKills}, cs={totalCs}, turrets={turretsDown}, wards={peakWards}, tp={tpCasts}, badUltDef={badUltDefense}, stuck={stuckEvents}, avg={avgDecisionUs:0.0}us, flips/m={flipsPerMinPerBot:0.0}");
    }
}
