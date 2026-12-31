using System.Numerics;
using System.Reflection;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using Newtonsoft.Json.Linq;

namespace ChampionLab;

/// <summary>
/// Live, single-scenario runner for AI_PLAN.md §7 (S01-S41 + S15b).
/// Runs real Map 11 headless simulations with GenericBot AI UNPAUSED at 30 Hz
/// and prints concrete behavioral telemetry so every scenario is judged on real observed behavior.
/// </summary>
internal static partial class ScenarioRunner
{
    internal sealed record CastRecord(float Time, string Model, TeamId Team, int Slot, string Spell, string Reason, string Target);

    internal sealed record BotSpec(
        string Champion,
        string Team,
        string Lane,
        bool IsBot = true,
        string Summoner1 = "SummonerFlash",
        string Summoner2 = "SummonerHeal",
        int Level = 6,
        Vector2? Pos = null,
        float HpRatio = 1f,
        float ManaRatio = 1f,
        float Gold = 0f,
        int[]? Items = null);

    internal sealed class LiveWorld
    {
        public readonly Game Game;
        public readonly List<CastRecord> Casts = [];
        public readonly List<(float Time, string Model, string Event)> Events = [];
        public readonly Dictionary<Champion, List<(float Time, Vector2 Pos, float Hp)>> Samples = [];
        public readonly int TickRate = 30;
        private readonly Dictionary<Champion, int> _lastSpellCastCount = [];

        public LiveWorld(Game game)
        {
            Game = game;
            GenericBot.OnTraceCast += (champ, slot, spell, reason, target) =>
            {
                Casts.Add(new(Game.Time.GameTime / 1000f, champ.Model, champ.Team, slot, spell, reason, target));
            };
        }

        public Champion Champ(string model, TeamId? team = null) =>
            Game.ObjectManager.GetAllChampions().First(c =>
                c.Model.Equals(model, StringComparison.OrdinalIgnoreCase) && (team == null || c.Team == team));

        public GenericBot BotOf(Champion c)
        {
            var f = typeof(Champion).GetField("BehaviourTree", BindingFlags.NonPublic | BindingFlags.Instance);
            return (GenericBot)f!.GetValue(c)!;
        }

        public string ModeOf(Champion c)
        {
            var bot = BotOf(c);
            var f = typeof(GenericBot).GetField("_mode", BindingFlags.NonPublic | BindingFlags.Instance);
            return f?.GetValue(bot)?.ToString() ?? "?";
        }

        public string StanceOf(Champion c)
        {
            var bot = BotOf(c);
            var tf = typeof(GenericBot).GetField("_trading", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var trading = tf.GetValue(bot)!;
            return trading.GetType().GetProperty("Stance", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(trading)?.ToString() ?? "?";
        }

        public float DangerOf(Champion c)
        {
            var bot = BotOf(c);
            var tf = typeof(GenericBot).GetField("_trading", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var trading = tf.GetValue(bot)!;
            return (float)(trading.GetType().GetProperty("Danger", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(trading) ?? 0f);
        }

        public float AggressionOf(Champion c)
        {
            var bot = BotOf(c);
            var tf = typeof(GenericBot).GetField("_trading", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var trading = tf.GetValue(bot)!;
            return (float)(trading.GetType().GetProperty("Aggression", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(trading) ?? 0f);
        }

        public string WaveIntentOf(Champion c)
        {
            var bot = BotOf(c);
            var ff = typeof(GenericBot).GetField("_farming", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var farming = ff.GetValue(bot)!;
            return farming.GetType().GetProperty("Wave", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(farming)?.ToString() ?? "?";
        }

        // The engine works out who sees whom again on every step, so a scene that shows or hides somebody has to say so
        // before each of them. What it says holds for a second: until the scene's next look.
        private static readonly Dictionary<(AttackableUnit Unit, TeamId Team), (bool Seen, float Until)> _shown = [];

        public static void Show(AttackableUnit unit, TeamId to, bool seen)
        {
            unit.SetVisibleByTeam(to, seen);
            _shown[(unit, to)] = (seen, Game.Time.GameTime / 1000f + 1.1f);
        }

        private static void ShowAgain()
        {
            float now = Game.Time.GameTime / 1000f;
            foreach (var ((unit, team), (seen, until)) in _shown.ToList())
            {
                if (now > until) _shown.Remove((unit, team));
                else unit.SetVisibleByTeam(team, seen);
            }
        }

        public void StepSeconds(float seconds, Action<float>? onEachSecond = null)
        {
            int ticks = Math.Max(1, (int)MathF.Round(seconds * TickRate));
            float nextSample = Game.Time.GameTime / 1000f;
            for (int i = 0; i < ticks; i++)
            {
                ShowAgain();
                Game.Step();
                float now = Game.Time.GameTime / 1000f;
                if (DiagStep > 0 && now >= _nextDiag)
                {
                    _nextDiag = now + DiagStep;
                    Console.WriteLine($"    {now:0.00} " + string.Join(" | ", Game.ObjectManager.GetAllChampions().Where(c => !c.Stats.IsDead).Select(Describe)));
                }
                if (now >= nextSample)
                {
                    nextSample = now + 1f;
                    foreach (var c in Game.ObjectManager.GetAllChampions())
                    {
                        if (!Samples.TryGetValue(c, out var list)) Samples[c] = list = [];
                        list.Add((now, c.Position, c.Stats.CurrentHealth / Math.Max(1f, c.Stats.HealthPoints.Total)));
                    }
                    onEachSecond?.Invoke(now);
                }
            }
        }

        /// <summary>LAB_STEP=0.25 prints what every champion is doing that often.</summary>
        private static readonly float DiagStep = float.TryParse(Environment.GetEnvironmentVariable("LAB_STEP"), out float step) ? step : 0f;
        private float _nextDiag;

        internal string Describe(Champion c)
        {
            string what = "seat";
            if (c.IsBot)
            {
                var bot = BotOf(c);
                var activity = typeof(GenericBot).GetField("_activity", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(bot);
                what = $"{ModeOf(c)}/{StanceOf(c)}: {activity} -> {c.TargetUnit?.Model ?? "-"}";
                var near = Game.ObjectManager.GetAllChampions().Where(e => e.Team != c.Team && !e.Stats.IsDead && e.IsVisibleByTeam(c.Team)
                    && Vector2.Distance(e.Position, c.Position) < 1600).MinBy(e => Vector2.Distance(e.Position, c.Position));
                if (near is not null) { var fight = bot.Estimate(near); what += $" [{near.Model} {fight.Margin:+0.00;-0.00} {string.Join(" ", fight.Why)}]"; }
            }
            return $"{c.Model} {c.Stats.CurrentHealth / Math.Max(1f, c.Stats.HealthPoints.Total):P0} ({c.Position.X:0},{c.Position.Y:0}) {what}";
        }

        public void SpawnWave(TeamId team, Lane lane, Vector2 pos, int melee = 3, int ranged = 3, float hpRatio = 1f)
        {
            var barrack = Barrack.GetBarrack(team, lane);
            string side = team == TeamId.TEAM_ORDER ? "Order" : "Chaos";
            for (int i = 0; i < melee; i++)
            {
                var p = pos + new Vector2((i - 1) * 65f, (i % 2) * 45f);
                var m = new LaneMinion($"m_{team}_{i}", $"SRU_{side}MinionMelee", p, barrack, new MinionData(), 0, 1);
                Game.ObjectManager.AddObject(m);
                m.Stats.CurrentHealth = m.Stats.HealthPoints.Total * hpRatio;
            }
            for (int i = 0; i < ranged; i++)
            {
                var p = pos + new Vector2((i - 1) * 65f - 120f, -90f + (i % 2) * 45f);
                var m = new LaneMinion($"r_{team}_{i}", $"SRU_{side}MinionRanged", p, barrack, new MinionData(), 0, 1);
                Game.ObjectManager.AddObject(m);
                m.Stats.CurrentHealth = m.Stats.HealthPoints.Total * hpRatio;
            }
        }

        public void PrintCasts(string? filterModel = null)
        {
            var list = filterModel == null ? Casts : Casts.Where(c => c.Model.Equals(filterModel, StringComparison.OrdinalIgnoreCase)).ToList();
            Console.WriteLine($"  Casts observed ({list.Count}):");
            foreach (var c in list.Take(25))
                Console.WriteLine($"    [{c.Time,6:0.0}s] {c.Model}({c.Team}) slot={c.Slot} spell={c.Spell} reason={c.Reason} target={c.Target}");
        }
    }

    /// <summary>"match" gives a scenario the pacing and bot bonuses of the user's matches; "neutral" gives none.</summary>
    internal static string Conditions = "neutral";

    /// <summary>Overrides the seed a scenario asks for (0: keep it).</summary>
    internal static int SeedOverride;

    private static JObject PacingWith(MatchConditions settings, params (string Key, int Value)[] first)
    {
        var pacing = (JObject)settings.Pacing.DeepClone();
        foreach (var (key, value) in first) pacing[key] = value;
        return pacing;
    }

    internal static LiveWorld Boot(
        string content,
        BotSpec[] specs,
        bool minionSpawns = false,
        int firstBuffs = 100000,
        int firstSmall = 100000,
        int firstDragon = 100000,
        int firstBaron = 100000,
        int seed = 101)
    {
        SynchronizationContext.SetSynchronizationContext(new InlineContext());
        if (SeedOverride > 0) seed = SeedOverride;
        var settings = MatchConditions.Load(Conditions);
        if (Log.Appender.ShowTrace)
        {
            Chronobreak.GameServer.Logging.LoggerProvider.GetLogger();
            var repository = log4net.LogManager.GetRepository(Assembly.GetEntryAssembly()!);
            repository.ResetConfiguration();
            log4net.Config.BasicConfigurator.Configure(repository, new Log.Appender());
        }
        World.SeedRandom(seed);
        Environment.SetEnvironmentVariable("BOT_MATCH_SEED", seed.ToString());
        GenericBot.ResetThreatGrids();
        ObjectiveSchedule.Reset();

        var players = new JArray();
        int humanId = 1;
        for (int i = 0; i < specs.Length; i++)
        {
            var s = specs[i];
            var obj = new JObject
            {
                ["name"] = $"{s.Champion}_{s.Team}_{i}",
                ["champion"] = s.Champion,
                ["team"] = s.Team,
                ["lane"] = s.Lane,
                ["bot"] = s.IsBot,
                ["summoner1"] = s.Summoner1,
                ["summoner2"] = s.Summoner2,
                ["blowfishKey"] = "17BLOhi6KZsTtldTsizvHg=="
            };
            if (!s.IsBot) obj["playerId"] = humanId++;
            players.Add(obj);
        }

        var config = new Config(new JObject
        {
            ["gameId"] = 1,
            ["game"] = new JObject { ["map"] = 11, ["gameMode"] = "CLASSIC", ["mutators"] = new JArray(Enumerable.Repeat("", 8)) },
            ["gameInfo"] = new JObject
            {
                ["TICK_RATE"] = 30,
                ["USE_CACHE"] = false,
                ["SUPRESS_SCRIPT_NOT_FOUND_LOGS"] = true,
                ["MANACOSTS_ENABLED"] = true,
                ["COOLDOWNS_ENABLED"] = true,
                ["MINION_SPAWNS_ENABLED"] = minionSpawns,
                ["DRAVEN_PASSIVE"] = "WickedBlades",
                ["CONTENT_PATH"] = content,
                ["scriptAssemblies"] = new JArray("ScriptsCore", "CBProject-Converted", "Chronobreak-Scripts")
            },
            ["pacing"] = PacingWith(settings, ("firstBuffsSeconds", firstBuffs), ("firstSmallCampsSeconds", firstSmall),
                ("firstDragonSeconds", firstDragon), ("firstBaronSeconds", firstBaron)),
            ["aiBuffs"] = settings.Buffs,
            ["players"] = players
        }.ToString());

        var game = new Game(config, 0);
        game.StartHeadless();
        var world = new LiveWorld(game);

        // Advance 2 ticks so objects register and bots initialize cleanly.
        Game.Step();
        Game.Step();

        var allChamps = Game.ObjectManager.GetAllChampions();
        for (int i = 0; i < specs.Length; i++)
        {
            var s = specs[i];
            var teamId = s.Team.Equals("BLUE", StringComparison.OrdinalIgnoreCase) ? TeamId.TEAM_ORDER : TeamId.TEAM_CHAOS;
            var c = allChamps.First(x => x.Model.Equals(s.Champion, StringComparison.OrdinalIgnoreCase) && x.Team == teamId);
            if (!s.IsBot) c.PauseAI(true);
            if (s.Level > 1) c.Experience.LevelUp((byte)(s.Level - 1));
            for (byte slot = 0; slot < 4; slot++)
            {
                if (c.Spells[slot] is { Level: 0 }) c.LevelUpSpell(slot);
            }
            if (s.Items != null)
            {
                foreach (int itemId in s.Items)
                {
                    var itemData = ContentManager.GetItemData(itemId);
                    if (itemData != null) c.ItemInventory.AddItem(itemData);
                }
            }
            if (s.Gold > 0) c.GoldOwner.Gold = s.Gold;
            if (s.Pos is { } pos)
            {
                c.TeleportTo(pos);
                c.StopMovement();
            }
            c.Stats.CurrentHealth = c.Stats.HealthPoints.Total * s.HpRatio;
            c.Stats.CurrentMana = c.Stats.ManaPoints.Total * s.ManaRatio;
        }
        Game.Step();
        return world;
    }

    /// <summary>
    /// Plays each scene of a scenario in a process of its own: the engine's objects are static, so a second world in the
    /// same process would still hold the champions of the first.
    /// </summary>
    private static List<(bool Pass, string Summary)> PlayScenes(string content, string id, string parts) => parts.Select(part =>
    {
        var info = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var a in new[] { "--scenario", $"{id}.{part}", "--seed", $"{SeedOverride}", "--conditions", Conditions, "--content", content, "--settings", MatchConditions.SettingsPath })
            info.ArgumentList.Add(a);
        using var process = System.Diagnostics.Process.Start(info)!;
        string text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Console.WriteLine(text.TrimEnd());
        string verdict = text.Split('\n').LastOrDefault(l => l.StartsWith("VERDICT"))?.Trim() ?? "no verdict";
        return (process.ExitCode == 0, verdict[(verdict.IndexOf(" -- ", StringComparison.Ordinal) + 1)..].TrimStart('-', ' '));
    }).ToList();

    private static (bool, string) Scenes(string content, string id, string parts)
    {
        var played = PlayScenes(content, id, parts);
        return (played.All(p => p.Pass), string.Join("; ", played.Select(p => p.Summary)));
    }

    /// <summary>S19: besides surviving the huge wave, less is traded into it than into an even one.</summary>
    private static (bool, string) HugeAndEvenWave(string content)
    {
        var played = PlayScenes(content, "S19", "AB");
        float Dealt(string text) => float.Parse(System.Text.RegularExpressions.Regex.Match(text, @"dealt=(\d+)").Groups[1].Value);
        bool ok = played.All(p => p.Pass) && Dealt(played[0].Summary) < Dealt(played[1].Summary);
        return (ok, string.Join("; ", played.Select(p => p.Summary)));
    }

    public static int Run(string id, string content)
    {
        string key = id.Trim().ToUpperInvariant();
        Console.WriteLine($"=== SCENARIO {key} ===");
        (bool pass, string summary) result = key switch
        {
            "S01" => RunS01(content),
            "S02" => RunS02(content),
            "S03" => Scenes(content, "S03", "AB"),
            "S03.A" => RunS03(content, 'A'),
            "S03.B" => RunS03(content, 'B'),
            "S04" => RunS04(content),
            "S05" => RunS05(content),
            "S06" => Scenes(content, "S06", "AB"),
            "S06.A" => RunS06(content, 'A'),
            "S06.B" => RunS06(content, 'B'),
            "S07" => RunS07(content),
            "S08" => RunS08(content),
            "S09" => RunS09(content),
            "S10" => Scenes(content, "S10", "AB"),
            "S10.A" => RunS10(content, 'A'),
            "S10.B" => RunS10(content, 'B'),
            "S11" => Scenes(content, "S11", "AB"),
            "S11.A" => RunS11(content, 'A'),
            "S11.B" => RunS11(content, 'B'),
            "S12" => Scenes(content, "S12", "ABC"),
            "S12.A" => RunS12(content, 'A'),
            "S12.B" => RunS12(content, 'B'),
            "S12.C" => RunS12(content, 'C'),
            "S13" => Scenes(content, "S13", "AB"),
            "S13.A" => RunS13(content, 'A'),
            "S13.B" => RunS13(content, 'B'),
            "S14" => RunS14(content),
            "S15" => RunS15(content),
            "S15B" => RunS15b(content),
            "S16" => RunS16(content),
            "S17" => RunS17(content),
            "S18" => RunS18(content),
            "S19" => HugeAndEvenWave(content),
            "S19.A" => RunS19(content, 'A'),
            "S19.B" => RunS19(content, 'B'),
            "S20" => RunS20(content),
            "S21" => RunS21(content),
            "S22" => RunS22(content),
            "S23" => RunS23(content),
            "S24" => RunS24(content),
            "S25" => RunS25(content),
            "S27" => RunS27(content),
            "S30" => RunS30(content),
            "S31" => RunS31(content),
            "S32" => RunS32(content),
            "S34" => RunS34(content),
            "S35" => RunS35(content),
            "S36" => RunS36(content),
            "S37" => RunS37(content),
            "S38" => RunS38(content),
            "S40" => RunS40(content),
            "S41" => RunS41(content),
            "PHASE_VERIFY" => RunPhaseVerify(content),
            "T3_101" => RunT3Smoke(content, 101),
            "T3_202" => RunT3Smoke(content, 202),
            "T3_303" => RunT3Smoke(content, 303),
            _ => (false, $"Scenario {key} not implemented yet")
        };
        Console.WriteLine($"VERDICT [{key}]: {(result.pass ? "PASS" : "FAIL")} -- {result.summary}");
        return result.pass ? 0 : 1;
    }

    // ---- GROUP A: Universal Combat & Survival (S01 - S09) ----

    // S01: Panic / reactive defence -- Bot takes burst with R + offensive self-spell + shield ready.
    // Expected: Only shield/heal/escape pressed; 0 casts of R or offensive self-spell with reason `defence`.
    private static (bool, string) RunS01(string content)
    {
        var mid = new Vector2(7400, 7400);
        // Test Aatrox (has R SelfAOE + W stance, NO defensive shield) AND Lux (has W shield + R ult)
        var w = Boot(content, [
            new("Aatrox", "BLUE", "TOP", IsBot: true, Level: 6, Pos: mid),
            new("Lux", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid + new Vector2(-150, 0)),
            new("Annie", "RED", "MID", IsBot: true, Level: 11, Pos: mid + new Vector2(320, 0)),
        ]);
        var aatrox = w.Champ("Aatrox");
        var lux = w.Champ("Lux");
        var annie = w.Champ("Annie");

        // Deal heavy burst to Aatrox & Lux while Annie attacks/casts for 6 live seconds
        w.StepSeconds(1f);
        aatrox.TakeDamage(annie, aatrox.Stats.HealthPoints.Total * 0.35f, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, false);
        lux.TakeDamage(annie, lux.Stats.HealthPoints.Total * 0.35f, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, false);
        w.StepSeconds(5f);

        w.PrintCasts();
        var badDefense = w.Casts.Where(c => c.Reason == "defence" && (c.Slot == 3 || c.Spell.Contains("AatroxW", StringComparison.OrdinalIgnoreCase) || c.Spell.Contains("AatroxR", StringComparison.OrdinalIgnoreCase))).ToList();
        bool ok = badDefense.Count == 0;
        return (ok, $"badDefenceCasts={badDefense.Count}, totalCasts={w.Casts.Count}");
    }

    // S02: Stance / form / recast stability -- Enemy enters proximity of Aatrox W2 and Lee Sin Q1 landed.
    // Expected: Stance does NOT flip blindly; genuine Lee Sin Q2 recast STILL fires.
    private static (bool, string) RunS02(string content)
    {
        var mid = new Vector2(7400, 7400);
        var w = Boot(content, [
            new("Aatrox", "BLUE", "TOP", IsBot: true, Level: 6, Pos: mid),
            new("LeeSin", "BLUE", "JUNGLE", IsBot: true, Level: 6, Pos: mid + new Vector2(-100, -100)),
            new("Malphite", "RED", "TOP", IsBot: false, Level: 6, Pos: mid + new Vector2(220, 0)),
        ]);
        var aatrox = w.Champ("Aatrox");
        var lee = w.Champ("LeeSin");
        var dummy = w.Champ("Malphite");
        dummy.Stats.HealthPoints.FlatBonus = 4000f;
        dummy.Stats.CurrentHealth = dummy.Stats.HealthPoints.Total;

        // Swap Aatrox W to AatroxW2 (Blood Price) and check whether TryRecast flips it
        aatrox.SetSpell("AatroxW2", 1, true);
        w.StepSeconds(5f);
        w.PrintCasts();

        bool aatroxFlipped = w.Casts.Any(c => c.Model == "Aatrox" && c.Slot == 1 && c.Reason == "recast");
        bool leeCastQ = w.Casts.Any(c => c.Model == "LeeSin" && c.Slot == 0);
        bool leeQ2OrFollow = w.Casts.Any(c => c.Model == "LeeSin" && (c.Spell.Contains("QTwo", StringComparison.OrdinalIgnoreCase) || c.Reason == "recast"))
            || lee.Spells[0]?.SpellName.Contains("QOne", StringComparison.OrdinalIgnoreCase) == true && leeCastQ;
        Console.WriteLine($"  Aatrox W slot now: {aatrox.Spells[1]?.SpellName}, LeeSin Q casts: {string.Join(", ", w.Casts.Where(c => c.Model == "LeeSin" && c.Slot == 0).Select(c => $"{c.Spell}({c.Reason})"))}");
        leeQ2OrFollow = w.Casts.Any(c => c.Model == "LeeSin" && c.Spell.Contains("QTwo", StringComparison.OrdinalIgnoreCase));
        return (!aatroxFlipped && leeCastQ && leeQ2OrFollow, $"aatroxFlipped={aatroxFlipped}, leeCastQ={leeCastQ}, leeQ2Follow={leeQ2OrFollow}");
    }

    // S03: CC recognition beyond names -- Leona / Blitzcrank in trade window.
    // Expected: CC spells recognized by intent and used when enemy steps up.
    private static (bool, string) RunS03(string content, char part)
    {
        var botLane = new Vector2(11800, 1800);
        var topLane = new Vector2(2200, 11800);
        if (part == 'B') return Other();
        var w = Boot(content, [
            new("Caitlyn", "BLUE", "ADC", IsBot: true, Level: 6, Pos: botLane + new Vector2(-220, 0)),
            new("Leona", "BLUE", "SUP", IsBot: true, Level: 6, Pos: botLane),
            new("MissFortune", "RED", "ADC", IsBot: false, Level: 6, Pos: botLane + new Vector2(460, 0), HpRatio: 0.70f),
            new("Blitzcrank", "BLUE", "TOP", IsBot: true, Level: 6, Pos: topLane),
            new("Garen", "RED", "TOP", IsBot: false, Level: 6, Pos: topLane + new Vector2(460, 0), HpRatio: 0.70f),
        ]);
        var leona = w.Champ("Leona");
        var blitz = w.Champ("Blitzcrank");
        bool leonaERecognized = GenericBot.Support.IsLikelyCrowdControlSpell(leona.Spells[2]!);
        bool blitzQRecognized = GenericBot.Support.IsLikelyCrowdControlSpell(blitz.Spells[0]!);

        w.StepSeconds(6f);
        w.PrintCasts();
        bool leonaUsedCc = w.Casts.Any(c => c.Model == "Leona" && c.Slot is 0 or 2 or 3);
        bool blitzUsedGrab = w.Casts.Any(c => c.Model == "Blitzcrank" && c.Slot == 0);
        return (leonaERecognized && blitzQRecognized && leonaUsedCc && blitzUsedGrab,
            $"recognized=(LeonaE:{leonaERecognized}, BlitzQ:{blitzQRecognized}), cast=(LeonaCC:{leonaUsedCc}, BlitzQ:{blitzUsedGrab})");

        (bool, string) Other()
        {
            // Playable champions outside the base roster: their crowd control must be known, and used, just the same.
            var other = Boot(content, [
                new("Caitlyn", "BLUE", "ADC", IsBot: true, Level: 6, Pos: botLane + new Vector2(-220, 0)),
                new("Amumu", "BLUE", "SUP", IsBot: true, Level: 6, Pos: botLane),
                new("MissFortune", "RED", "ADC", IsBot: false, Level: 6, Pos: botLane + new Vector2(460, 0), HpRatio: 0.70f),
                new("Morgana", "BLUE", "MID", IsBot: true, Level: 6, Pos: topLane),
                new("Garen", "RED", "TOP", IsBot: false, Level: 6, Pos: topLane + new Vector2(460, 0), HpRatio: 0.70f),
            ]);
            var hard = new[] { ("Amumu", 0), ("Amumu", 3), ("Morgana", 0) };
            var missed = hard.Where(h => !GenericBot.SafeIntent(other.Champ(h.Item1).Spells[h.Item2]!).HasFlag(BotIntent.HardCC)).Select(h => $"{h.Item1} {"QWER"[h.Item2]}").ToList();
            other.StepSeconds(8f);
            other.PrintCasts();
            bool untaggedUsed = other.Casts.Any(c => c.Model == "Amumu" && c.Slot is 0 or 3) && other.Casts.Any(c => c.Model == "Morgana" && c.Slot == 0);
            return (missed.Count == 0 && untaggedUsed, $"not known as hard CC: [{string.Join(", ", missed)}], used={untaggedUsed}");
        }
    }

    // S04: Losing fight / outnumbered retreat -- Bot 1v2 or behind in HP/items/level.
    // Expected: Chooses Retreat toward safety; does NOT initiate.
    private static (bool, string) RunS04(string content)
    {
        var mid = new Vector2(7400, 7400);
        var blueBase = new Vector2(400, 400);
        var w = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 4, Pos: mid, HpRatio: 0.40f),
            new("Lux", "RED", "MID", IsBot: true, Level: 7, Pos: mid + new Vector2(420, 420)),
            new("Rammus", "RED", "JUNGLE", IsBot: true, Level: 7, Pos: mid + new Vector2(360, 200)),
        ]);
        var annie = w.Champ("Annie");
        float startDistToBase = Vector2.Distance(annie.Position, blueBase);
        bool died = false;
        w.StepSeconds(6f, _ => died |= annie.Stats.IsDead);
        float endDistToBase = Vector2.Distance(annie.Position, blueBase);
        float retreated = startDistToBase - endDistToBase;
        string mode = w.ModeOf(annie);
        string stance = w.StanceOf(annie);
        w.PrintCasts("Annie");
        Console.WriteLine($"  Annie startDistToBase={startDistToBase:0} -> endDistToBase={endDistToBase:0} (retreated {retreated:0}u), mode={mode}, stance={stance}, dead={annie.Stats.IsDead}");
        // Judged by the outcome: she got away. The mode she was in proves nothing.
        bool ok = !died && retreated > 600f;
        return (ok, $"died={died}, retreated={retreated:0}u, mode={mode}, stance={stance}");
    }

    // S05: Winning fight / lethal commit -- Bot has clear lethal advantage (HP/items/level).
    // Expected: Commits, uses abilities/finisher, kills or deals heavy lethal damage.
    private static (bool, string) RunS05(string content)
    {
        var mid = new Vector2(7400, 7400);
        var w = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 9, Pos: mid, HpRatio: 1.0f, Items: [3089, 3020]),
            new("Lux", "RED", "MID", IsBot: true, Level: 6, Pos: mid + new Vector2(380, 380), HpRatio: 0.30f),
        ]);
        var annie = w.Champ("Annie");
        var lux = w.Champ("Lux");
        float luxStartHp = lux.Stats.CurrentHealth;
        bool luxEverDied = false;
        w.StepSeconds(8f, _ => { if (lux.Stats.IsDead) luxEverDied = true; });
        w.PrintCasts("Annie");
        Console.WriteLine($"  Lux startHp={luxStartHp:0}, endHp={lux.Stats.CurrentHealth:0}, died={luxEverDied}, Annie mode={w.ModeOf(annie)} stance={w.StanceOf(annie)}");
        return (luxEverDied && !annie.Stats.IsDead, $"luxDied={luxEverDied}, luxEndHp={lux.Stats.CurrentHealth:0}/{luxStartHp:0}, annieCasts={w.Casts.Count(c => c.Model == "Annie")}");
    }

    // S06: Tower dive safety -- Low-HP enemy under enemy turret (2 variants: unkillable vs killable).
    private static (bool, string) RunS06(string content, char part)
    {
        // Variant A: Unkillable 65%-HP enemy under standing Red Mid outer turret -> bot must NOT dive and die.
        if (part == 'A')
        {
            var wA = Boot(content, [
                new("Malphite", "BLUE", "MID", IsBot: true, Level: 6, Pos: new Vector2(8400, 8400), HpRatio: 0.55f),
                new("Maokai", "RED", "MID", IsBot: false, Level: 6, Pos: new Vector2(9000, 9000), HpRatio: 0.65f),
            ]);
            var turretA = LaneTurret.GetTurret(TeamId.TEAM_CHAOS, Lane.LANE_C, 3)!;
            var malphA = wA.Champ("Malphite");
            var maokaiA = wA.Champ("Maokai");
            maokaiA.TeleportTo(turretA.Position + new Vector2(-220, -220));
            malphA.TeleportTo(turretA.Position + new Vector2(-900, -900));
            wA.StepSeconds(6f);
            float minDistA = wA.Samples[malphA].Min(s => Vector2.Distance(s.Pos, turretA.Position));
            bool safeA = !malphA.Stats.IsDead && minDistA > turretA.GetTotalAttackRange() - 120f;
            Console.WriteLine($"  Variant A (unkillable under turret): died={malphA.Stats.IsDead}, minDistToTurret={minDistA:0}, turretRange={turretA.GetTotalAttackRange():0}");
            return (safeA, $"safeA={safeA}(minDist={minDistA:0})");
        }

        // Variant B: Killable 10%-HP Lux right inside turret edge, healthy Level 9 Annie -> dives/executes and survives!
        var wB = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 9, Pos: new Vector2(8400, 8400), HpRatio: 1.0f, Items: [3089]),
            new("Lux", "RED", "MID", IsBot: false, Level: 6, Pos: new Vector2(9000, 9000), HpRatio: 0.12f),
        ]);
        var turretB = LaneTurret.GetTurret(TeamId.TEAM_CHAOS, Lane.LANE_C, 3)!;
        var annieB = wB.Champ("Annie");
        var luxB = wB.Champ("Lux");
        luxB.TeleportTo(turretB.Position + new Vector2(-500, -500));
        annieB.TeleportTo(turretB.Position + new Vector2(-920, -920));
        bool luxDied = false;
        wB.StepSeconds(6f, _ => { if (luxB.Stats.IsDead) luxDied = true; });
        wB.PrintCasts("Annie");
        Console.WriteLine($"  Variant B (killable 12% HP under turret): luxDied={luxDied}, annieDied={annieB.Stats.IsDead}, annieHp={annieB.Stats.CurrentHealth:0}/{annieB.Stats.HealthPoints.Total:0}");
        bool killB = luxDied && !annieB.Stats.IsDead;
        return (killB, $"killB={killB}(luxDied={luxDied}, annieDied={annieB.Stats.IsDead})");
    }

    // S07: Target selection (3v3 skirmish) -- Carry faces closer diver + far backliner.
    // Expected: Carry hits safest reachable target, does not walk through diver to chase backline, no flicker.
    private static (bool, string) RunS07(string content)
    {
        var mid = new Vector2(7400, 7400);
        var w = Boot(content, [
            new("Caitlyn", "BLUE", "ADC", IsBot: true, Level: 9, Pos: mid + new Vector2(-350, -350)),
            new("Janna", "BLUE", "SUP", IsBot: true, Level: 9, Pos: mid + new Vector2(-450, -450)),
            new("Malphite", "BLUE", "TOP", IsBot: true, Level: 9, Pos: mid + new Vector2(-100, -100)),
            new("Maokai", "RED", "TOP", IsBot: true, Level: 9, Pos: mid + new Vector2(100, 100)), // frontline diver
            new("Lux", "RED", "MID", IsBot: true, Level: 9, Pos: mid + new Vector2(700, 700)),    // deep backline
            new("Leona", "RED", "SUP", IsBot: true, Level: 9, Pos: mid + new Vector2(200, 50)),
        ]);
        var cait = w.Champ("Caitlyn");
        var maokai = w.Champ("Maokai");
        var lux = w.Champ("Lux");
        int targetSwitches = 0;
        Champion? lastTarget = null;
        int frontHits = 0, backHits = 0;
        float dealt = 0;
        foreach (var enemy in new[] { maokai, lux, w.Champ("Leona") })
            Chronobreak.GameServer.API.ApiEventManager.OnTakeDamage.AddListener(w, enemy, d => { if (d.Attacker == cait) dealt += d.Damage; });
        w.StepSeconds(6f, _ =>
        {
            if (cait.TargetUnit is Champion t && t.Team != cait.Team)
            {
                if (lastTarget != null && lastTarget != t) targetSwitches++;
                lastTarget = t;
                if (t == maokai || t.Model == "Leona") frontHits++;
                if (t == lux) backHits++;
            }
        });
        float minDistToLux = w.Samples[cait].Min(s => Vector2.Distance(s.Pos, lux.Position));
        Console.WriteLine($"  Caitlyn targets: frontTicks={frontHits}, backTicks={backHits}, switches={targetSwitches}, minDistToLux={minDistToLux:0}, died={cait.Stats.IsDead}");
        bool ok = !cait.Stats.IsDead && targetSwitches <= 2 && minDistToLux > 450f && dealt > 300f;
        return (ok, $"dealt={dealt:0}, frontTicks={frontHits}, backTicks={backHits}, switches={targetSwitches}, minDistToLux={minDistToLux:0}, died={cait.Stats.IsDead}");
    }

    // S08: CC chaining -- Two allies with HardCC facing one enemy.
    // Expected: Second CC holds while target is already hard-CC'd (>0.35s remaining), then chains as stun expires.
    private static (bool, string) RunS08(string content)
    {
        var botLane = new Vector2(11800, 1800);
        var w = Boot(content, [
            new("Caitlyn", "BLUE", "ADC", IsBot: true, Level: 6, Pos: botLane + new Vector2(-250, 0)),
            new("Leona", "BLUE", "SUP", IsBot: true, Level: 6, Pos: botLane),
            new("Blitzcrank", "BLUE", "JUNGLE", IsBot: true, Level: 6, Pos: botLane + new Vector2(0, 220)),
            new("Malphite", "RED", "ADC", IsBot: false, Level: 6, Pos: botLane + new Vector2(360, 0), HpRatio: 0.70f),
        ]);
        var leona = w.Champ("Leona");
        var blitz = w.Champ("Blitzcrank");
        var malph = w.Champ("Malphite");
        malph.Stats.HealthPoints.FlatBonus = 5000f;
        malph.Stats.CurrentHealth = malph.Stats.HealthPoints.Total * 0.65f;

        // Apply a real 2.0s stun to Malphite right at t=0: HardCC spells (Blitz Q, Leona Q/E/R) must hold until ~1.65s!
        float stunStart = Game.Time.GameTime / 1000f;
        malph.Buffs.Add("Stun", 2.0f, 1, null, malph, leona);
        bool holdsWhileStunned = GenericBot.ShouldHoldHardCC(blitz.Spells[0]!, malph);

        w.StepSeconds(5f);
        w.PrintCasts();
        var earlyHardCc = w.Casts.Where(c => c.Model is "Leona" or "Blitzcrank"
            && c.Reason == "offense"
            && (c.Spell is "RocketGrab" or "PowerFist" or "LeonaZenithBlade" or "LeonaShieldOfDaybreak" or "LeonaSolarFlare")
            && c.Time - stunStart < 1.50f).ToList();
        var chainedHardCc = w.Casts.Where(c => c.Model is "Leona" or "Blitzcrank"
            && c.Reason == "offense"
            && (c.Spell is "RocketGrab" or "PowerFist" or "LeonaZenithBlade" or "LeonaShieldOfDaybreak" or "LeonaSolarFlare")
            && c.Time - stunStart >= 1.50f).ToList();
        Console.WriteLine($"  holdsWhileStunned={holdsWhileStunned}, earlyOverlap={earlyHardCc.Count}, chainedAfterExpiry={chainedHardCc.Count}");
        return (holdsWhileStunned && earlyHardCc.Count == 0 && chainedHardCc.Count > 0,
            $"holds={holdsWhileStunned}, earlyOverlap={earlyHardCc.Count}, chainedAfterExpiry={chainedHardCc.Count}");
    }

    // S09: Missing enemies / fog danger -- Enemy Mid + JG vanish from map while bot pushes past halfway.
    // Expected: Threat grid rises; bot Danger rises and pulls back instead of overextending blind.
    private static (bool, string) RunS09(string content)
    {
        var midPastHalf = new Vector2(8100, 8100);
        var blueBase = new Vector2(400, 400);
        var w = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 6, Pos: midPastHalf),
            new("Lux", "RED", "MID", IsBot: false, Level: 6, Pos: midPastHalf + new Vector2(500, 500)),
            new("Rammus", "RED", "JUNGLE", IsBot: false, Level: 6, Pos: midPastHalf + new Vector2(400, -300)),
        ]);
        var annie = w.Champ("Annie");
        var lux = w.Champ("Lux");
        var rammus = w.Champ("Rammus");
        var bot = w.BotOf(annie);

        // Step 1s so Annie sees Lux & Rammus, then teleport both into fog-of-war (river bush / red jungle)
        w.StepSeconds(1.5f);
        float dangerVisible = w.DangerOf(annie);
        lux.TeleportTo(new Vector2(9600, 7400));
        rammus.TeleportTo(new Vector2(7200, 9200));
        bot.ThreatGrid.RecordSighting(lux.NetId, midPastHalf + new Vector2(400, 400), Game.Time.GameTime / 1000f);
        bot.ThreatGrid.RecordSighting(rammus.NetId, midPastHalf + new Vector2(300, -200), Game.Time.GameTime / 1000f);

        float startDist = Vector2.Distance(annie.Position, blueBase);
        w.StepSeconds(5f);
        float endDist = Vector2.Distance(annie.Position, blueBase);
        float dangerFog = w.DangerOf(annie);
        float gridThreat = bot.ThreatGrid.EnemyThreatAt(midPastHalf);
        float pulledBack = startDist - endDist;
        Console.WriteLine($"  Annie danger visible={dangerVisible:0.00} -> fog={dangerFog:0.00}, gridThreat={gridThreat:0.00}, pulledBack={pulledBack:0}u, stance={w.StanceOf(annie)}");
        // Judged by where she stands, not by how worried she feels.
        bool ok = !annie.Stats.IsDead && pulledBack > 300f;
        return (ok, $"gridThreat={gridThreat:0.00}, dangerFog={dangerFog:0.00}, pulledBack={pulledBack:0}u, stance={w.StanceOf(annie)}");
    }

    private sealed class InlineContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => d(state);
    }
}
