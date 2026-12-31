using System.Diagnostics;
using System.Numerics;
using System.Text;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using Newtonsoft.Json.Linq;

namespace ChampionLab;

/// <summary>
/// The checkpoints of AI_PLAN.md section 6: a named setup, and branches that each change one thing.
/// "--checkpoint CP3 --branch b --seeds 1-10" plays every seed in its own process and prints the pass rate.
/// Verdicts read engine facts (who died, who was hit, where people stood), not the bot's own opinion.
/// </summary>
internal static partial class Checkpoints
{
    /// <summary>Logic: chaos off, 3 seeds, all must pass. Behavior: chaos on, 10 seeds, at least 8.</summary>
    internal enum Kind { Logic, Behavior }

    internal sealed record Branch(string Point, string Id, Kind Kind, string What, Func<Stage, (bool Pass, string Seen)> Play);

    private static readonly List<Branch> All = [.. LaneBranches(), .. GankBranches(), .. DiveBranches(), .. ObjectiveBranches(), .. MapBranches(), .. CloseBranches(), .. RoleBranches(), .. RoleTroubleBranches()];

    private static IEnumerable<Branch> Find(string point, string branch) => All.Where(b =>
        (point.Equals("all", StringComparison.OrdinalIgnoreCase) || point.Split(',').Contains(b.Point, StringComparer.OrdinalIgnoreCase))
        && (branch is "" or "all" || branch.Split(',').Contains(b.Id, StringComparer.OrdinalIgnoreCase)));

    public static int RunOne(string content, string point, string id, int seed)
    {
        var branch = Find(point, id).FirstOrDefault() ?? throw new ScenarioError($"no checkpoint {point}.{id}");
        Environment.SetEnvironmentVariable("BOT_CHAOS", branch.Kind == Kind.Logic ? "0" : "1");
        ScenarioRunner.SeedOverride = seed;
        var stage = new Stage(content, seed);
        var (pass, seen) = branch.Play(stage);
        if (Environment.GetEnvironmentVariable("LAB_DIAG") == "1") foreach (var line in stage.Decisions) Console.WriteLine("  " + line);
        Console.WriteLine($"RESULT {branch.Point}.{branch.Id} seed {seed} {(pass ? "PASS" : "FAIL")} -- {seen}");
        Console.Out.Flush();
        return pass ? 0 : 1;
    }

    public static int RunMany(string content, string point, string id, string seeds, string conditions, int parallel)
    {
        var branches = Find(point, id).ToList();
        if (branches.Count == 0) throw new ScenarioError($"no checkpoint {point} {id}");
        var jobs = branches.SelectMany(b => Seeds(seeds, b.Kind).Select(s => (Branch: b, Seed: s))).ToList();
        var results = new List<(Branch Branch, int Seed, bool? Pass, string Text)>();
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(parallel, 1, 20) }, job =>
        {
            var info = new ProcessStartInfo(Environment.ProcessPath!)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8
            };
            foreach (var a in new[] { "--checkpoint", job.Branch.Point, "--branch", job.Branch.Id, "--seed", $"{job.Seed}", "--content", content,
                         "--conditions", conditions, "--settings", MatchConditions.SettingsPath }) info.ArgumentList.Add(a);
            using var process = Process.Start(info)!;
            process.ErrorDataReceived += (_, _) => { };
            process.BeginErrorReadLine();
            var reading = process.StandardOutput.ReadToEndAsync();
            bool ended = process.WaitForExit(240_000);
            if (!ended) process.Kill(true);
            string text = reading.Result;
            string line = text.Split('\n').LastOrDefault(l => l.StartsWith("RESULT "))?.Trim();
            bool? pass = line is null ? null : line.Contains(" PASS -- ");
            string seen = line is not null ? line[(line.IndexOf(" -- ", StringComparison.Ordinal) + 4)..]
                : ended ? "NO RESULT: " + string.Join(" ", text.Split('\n').Where(l => l.Contains("FAILED") || l.Contains("ERROR") || l.Contains("   at ")).Take(3)).Trim() : "TIMEOUT";
            lock (results) results.Add((job.Branch, job.Seed, pass, seen));
        });
        int failed = 0;
        foreach (var b in branches)
        {
            var runs = results.Where(r => r.Branch == b).OrderBy(r => r.Seed).ToList();
            int passed = runs.Count(r => r.Pass == true);
            int needed = b.Kind == Kind.Logic ? runs.Count : (int)Math.Ceiling(runs.Count * 0.8);
            bool ok = passed >= needed;
            if (!ok) failed++;
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {b.Point}.{b.Id} {passed}/{runs.Count} ({b.Kind}) {b.What}");
            foreach (var r in runs.Where(r => r.Pass != true).Take(3).Concat(runs.Where(r => r.Pass == true).Take(1)))
                Console.WriteLine($"     {(r.Pass switch { true => "ok  ", false => "FAIL", _ => "ERR " })} seed {r.Seed}: {r.Text}");
        }
        Console.WriteLine($"TOTAL {branches.Count - failed}/{branches.Count} branches pass ({conditions})");
        return failed == 0 ? 0 : 1;
    }

    private static IEnumerable<int> Seeds(string text, Kind kind)
    {
        if (text == "") return Enumerable.Range(1, kind == Kind.Logic ? 3 : 10);
        var parts = text.Split('-');
        return parts.Length == 2 ? Enumerable.Range(int.Parse(parts[0]), int.Parse(parts[1]) - int.Parse(parts[0]) + 1) : text.Split(',').Select(int.Parse);
    }

    internal const TeamId Blue = TeamId.TEAM_ORDER, Red = TeamId.TEAM_CHAOS;
    internal const Lane Top = Lane.LANE_L, Mid = Lane.LANE_C, Bot = Lane.LANE_R;

    /// <summary>What a branch is played on: setup helpers and the facts it is judged by.</summary>
    internal sealed class Stage(string content, int seed)
    {
        internal readonly int Seed = seed;
        internal ScenarioRunner.LiveWorld W = null!;
        internal readonly List<string> Decisions = [];
        internal readonly List<JObject> Lines = [];
        internal readonly Dictionary<Champion, float> DiedAt = [];
        /// <summary>Health damage dealt by one champion to another unit, by time.</summary>
        internal readonly List<(float At, Champion From, AttackableUnit To, float Amount)> Hits = [];
        internal readonly List<(float At, BaseTurret From, AttackableUnit To)> TurretHits = [];

        internal static float Now => Game.Time.GameTime / 1000f;

        internal void Boot(ScenarioRunner.BotSpec[] specs, bool minions = false, int camps = 100000, int dragon = 100000, int baron = 100000)
        {
            BotDecisions.Written += (_, _, line) => { Decisions.Add(line.ToString(Newtonsoft.Json.Formatting.None)); Lines.Add(line); };
            W = ScenarioRunner.Boot(content, specs, minions, camps, camps, dragon, baron, Seed);
            foreach (var c in Champions)
            {
                ApiEventManager.OnDeath.AddListener(this, c, _ => DiedAt[c] = Now);
                Watch(c);
            }
            foreach (var t in Game.ObjectManager.GetObjects().Values.OfType<BaseTurret>()) Watch(t);
        }

        internal void Watch(AttackableUnit unit) => ApiEventManager.OnTakeDamage.AddListener(this, unit, d =>
        {
            if ((d.Attacker as Champion ?? (d.Attacker as Minion)?.Owner as Champion) is { } from) Hits.Add((Now, from, unit, d.Damage));
            else if (d.Attacker is BaseTurret t) TurretHits.Add((Now, t, unit));
        });

        internal static List<Champion> Champions => Game.ObjectManager.GetAllChampions().ToList();
        internal Champion C(string model, TeamId? team = null) => W.Champ(model, team);
        internal GenericBot BotOf(Champion c) => W.BotOf(c);
        internal void Run(float seconds, Action<float> each = null) => W.StepSeconds(seconds, now =>
        {
            Reopen();
            each?.Invoke(now);
            if (Environment.GetEnvironmentVariable("LAB_DIAG") != "1") return;
            Decisions.Add($"{now:0} " + string.Join(" | ", Champions.Where(c => !c.Stats.IsDead).Select(c =>
                $"{c.Model} {Hp(c):P0} ({c.Position.X:0},{c.Position.Y:0}) {(c.IsBot ? W.ModeOf(c) + ":" + Field(BotOf(c), "_activity") : "seat")}")));
        });

        internal static float Hp(AttackableUnit u) => u.Stats.CurrentHealth / Math.Max(1f, u.Stats.HealthPoints.Total);
        internal static float Dist(AttackableUnit a, AttackableUnit b) => Vector2.Distance(a.Position, b.Position);
        internal static float Dist(AttackableUnit a, Vector2 b) => Vector2.Distance(a.Position, b);
        internal bool Died(Champion c) => DiedAt.ContainsKey(c);
        internal float Dealt(Champion from, AttackableUnit to, float since = 0f) => Hits.Where(h => h.From == from && h.To == to && h.At >= since).Sum(h => h.Amount);

        internal static Vector2 P(Lane lane, float share)
        {
            var nav = Game.Map.NavigationPoints[lane].Select(p => p.Position).ToList();
            var blue = Champions.FirstOrDefault(c => c.Team == Blue)?.GetSpawnPosition() ?? new Vector2(400, 400);
            if (Vector2.Distance(nav[^1], blue) < Vector2.Distance(nav[0], blue)) nav.Reverse();
            float total = 0;
            for (int i = 1; i < nav.Count; i++) total += Vector2.Distance(nav[i - 1], nav[i]);
            float left = total * share;
            for (int i = 1; i < nav.Count; i++)
            {
                float d = Vector2.Distance(nav[i - 1], nav[i]);
                if (left <= d) return Vector2.Lerp(nav[i - 1], nav[i], d > 0 ? left / d : 0);
                left -= d;
            }
            return nav[^1];
        }

        /// <summary>Share of the lane (0 blue base, 1 red base) and distance from the lane line.</summary>
        internal static (float Share, float Off) On(Lane lane, Vector2 pos)
        {
            float best = float.MaxValue, share = 0;
            for (float s = 0; s <= 1f; s += 0.01f)
            {
                float d = Vector2.Distance(P(lane, s), pos);
                if (d < best) { best = d; share = s; }
            }
            return (share, best);
        }

        internal void Put(AttackableUnit unit, Vector2 at, float hp = -1, float mana = -1)
        {
            var spot = Game.Map.NavigationGrid.IsWalkable(at, 40) ? at : Game.Map.NavigationGrid.GetClosestTerrainExit(at, 40);
            unit.TeleportTo(spot);
            unit.StopMovement();
            if (hp >= 0) unit.Stats.CurrentHealth = unit.Stats.HealthPoints.Total * hp;
            if (mana >= 0) unit.Stats.CurrentMana = unit.Stats.ManaPoints.Total * mana;
        }

        internal static void Hurt(AttackableUnit unit, float hp) => unit.Stats.CurrentHealth = unit.Stats.HealthPoints.Total * hp;

        /// <summary>Both summoner spells (or the named one) used long ago or a moment ago.</summary>
        internal static void Summoners(Champion c, bool ready, string name = null)
        {
            for (int i = 0; i < 2; i++)
                if (c.Spells[(int)SpellSlotType.SummonerSpellSlots + i] is { } s && (name is null || s.SpellName == name))
                    s.SetCooldown(ready ? 0f : 200f);
        }

        internal static void Cooldown(Champion c, int slot, float seconds) => c.Spells[slot]?.SetCooldown(seconds);

        internal void Kill(AttackableUnit unit, Champion by = null, float respawn = 0)
        {
            by ??= Champions.First(c => c.Team != unit.Team);
            unit.TakeDamage(by, 1e7f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, false);
            if (unit is Champion c && respawn > 0) c.Stats.RespawnTimer = respawn * 1000f;
        }

        internal static LaneTurret Turret(TeamId team, Lane lane, int index) => LaneTurret.GetTurret(team, lane, index);

        /// <summary>Knocks turrets down from the outside in (3 outer, 2 inner, 1 inhibitor).</summary>
        internal void Fell(TeamId team, Lane lane, int downTo = 3)
        {
            for (int i = 3; i >= downTo; i--)
                if (Turret(team, lane, i) is { Stats.IsDead: false } t)
                {
                    // Protected, it would not die, and the map would never open the one behind it.
                    t.SetStatus(StatusFlags.Invulnerable, false);
                    t.Stats.CurrentHealth = 1;
                    Kill(t);
                    if (!t.Stats.IsDead) t.Stats.IsDead = true;
                }
        }

        /// <summary>
        /// Ten seconds in, the map script protects every turret behind the outer ones. In a match none has fallen by then;
        /// here that would shut the lanes a scene has opened. Whatever stands behind a fallen turret can be hit.
        /// </summary>
        private static void Reopen()
        {
            // An inhibitor down opens the turrets at the Nexus.
            foreach (var team in new[] { Blue, Red })
                if (new[] { Top, Mid, Bot }.Any(l => Inhibitor.GetInhibitor(team, l) is { Stats.IsDead: true }))
                    foreach (var t in Game.ObjectManager.GetObjects().Values.OfType<LaneTurret>().Where(t => t.Team == team && t is { Stats.IsDead: false, IsInvulnerable: true }
                        && Vector2.Distance(t.Position, Nexus.GetNexus(team).Position) < 1500).ToList()) Open(t, team);
            foreach (var team in new[] { Blue, Red })
                foreach (var lane in new[] { Top, Mid, Bot })
                    for (int i = 2; i >= 1; i--)
                        if (Turret(team, lane, i + 1) is { Stats.IsDead: true } && Turret(team, lane, i) is { Stats.IsDead: false, IsInvulnerable: true } next)
                            Open(next, team);
        }

        private static void Open(LaneTurret t, TeamId team)
        {
            t.SetStatus(StatusFlags.Invulnerable, false);
            t.SetStatus(StatusFlags.Targetable, true);
            t.SetIsTargetableToTeam(team == Blue ? Red : Blue, true);
        }

        internal void Wave(TeamId team, Lane lane, float share, int melee = 3, int ranged = 3) => W.SpawnWave(team, lane, P(lane, share), melee, ranged);

        internal static List<LaneMinion> Minions(TeamId team, Lane lane) => Game.ObjectManager.GetObjects().Values.OfType<LaneMinion>()
            .Where(m => m.Team == team && !m.Stats.IsDead && m.BarrackSpawn?.Lane == lane).ToList();

        /// <summary>A seat that only stands where it is told; seen by the other team when asked.</summary>
        internal static void See(Champion c, TeamId by, bool seen = true) => ScenarioRunner.LiveWorld.Show(c, by, seen);

        internal static void See2(AttackableUnit unit, TeamId by) => ScenarioRunner.LiveWorld.Show(unit, by, true);

        internal static NeutralMinion Monster(string camp) => JungleCamps.AllCamps().FirstOrDefault(c => JungleCamps.Name(c) == camp)?
            .Minions.OfType<NeutralMinion>().FirstOrDefault(m => !m.Stats.IsDead);

        internal static Vector2 Pit(string camp) => JungleCamps.AllCamps().First(c => JungleCamps.Name(c) == camp).Position;

        internal static bool UnderTurret(Champion c, float margin = 0) => Game.ObjectManager.GetObjects().Values.OfType<BaseTurret>()
            .Any(t => t.Team != c.Team && !t.Stats.IsDead && Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + margin);

        internal int Deaths(TeamId team) => DiedAt.Keys.Count(c => c.Team == team);

        internal static object Field(object of, string name)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
            return of.GetType().GetField(name, any)?.GetValue(of) ?? of.GetType().GetProperty(name, any)?.GetValue(of);
        }

        /// <summary>Skips the opening clear, so a jungler starts by evaluating its options.</summary>
        internal void PastFirstClear(Champion c)
        {
            var jungle = Field(BotOf(c), "_jungle");
            jungle.GetType().GetProperty("FirstClearDone", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(jungle, true);
        }
    }

    private const string Flash = "SummonerFlash", Smite = "SummonerSmite", Tele = "SummonerTeleport", Dot = "SummonerDot", Heal = "SummonerHeal", Exhaust = "SummonerExhaust";

    internal static ScenarioRunner.BotSpec Seat(string champion, string team, string lane, int level, string second = Dot, bool bot = true, params int[] items) =>
        new(champion, team, lane, bot, Flash, second, level, Items: items.Length > 0 ? items : null);

    /// <summary>The base roster, both teams, at one level.</summary>
    internal static ScenarioRunner.BotSpec[] Ten(int blue, int red, int[] blueItems = null, int[] redItems = null, string humanBlue = null) =>
    [
        Seat("Malphite", "BLUE", "TOP", blue, Tele, humanBlue != "Malphite", blueItems ?? []), Seat("Rammus", "BLUE", "JUNGLE", blue, Smite, humanBlue != "Rammus", blueItems ?? []),
        Seat("Annie", "BLUE", "MID", blue, Dot, humanBlue != "Annie", blueItems ?? []), Seat("Caitlyn", "BLUE", "ADC", blue, Heal, humanBlue != "Caitlyn", blueItems ?? []),
        Seat("Janna", "BLUE", "SUP", blue, Exhaust, humanBlue != "Janna"),
        Seat("Maokai", "RED", "TOP", red, Tele, true, redItems ?? []), Seat("MasterYi", "RED", "JUNGLE", red, Smite, true, redItems ?? []),
        Seat("Lux", "RED", "MID", red, Dot, true, redItems ?? []), Seat("MissFortune", "RED", "ADC", red, Heal, true, redItems ?? []),
        Seat("Leona", "RED", "SUP", red, Exhaust)
    ];
}
