using Chronobreak.GameServer.Scripting.CSharp;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Enums;
using log4net;
using Newtonsoft.Json.Linq;

namespace ChampionLab;

/// <summary>
/// Pacing, gold, XP and bot bonuses of a match. "match" copies only those two sections from the user's
/// GameInfo.json (never players or names); "neutral" has no bonuses.
/// </summary>
internal sealed record MatchConditions(string Name, JObject Pacing, JToken Buffs)
{
    public static string SettingsPath = "";

    public static MatchConditions Load(string name)
    {
        if (name == "neutral") return new(name, new JObject(), null);
        if (name != "match") throw new ScenarioError($"conditions match|neutral, not \"{name}\"");
        if (!File.Exists(SettingsPath)) throw new ScenarioError("match conditions need GameInfo.json (--settings <path>)");
        var data = JObject.Parse(File.ReadAllText(SettingsPath), new JsonLoadSettings { CommentHandling = CommentHandling.Ignore });
        return new(name, data["pacing"]?.DeepClone() as JObject ?? new JObject(), data["aiBuffs"]?.DeepClone());
    }
}

/// <summary>
/// A whole 5v5 bot match, measured from engine facts only (deaths, gold, turrets, positions), so the same file
/// measures any version of the AI. Prints one JSON summary.
/// </summary>
internal static class FullMatch
{
    private sealed record Death(float Time, Champion Victim, Champion Killer, Vector2 Pos, bool Alone, int Missing, bool Turret, bool Dive);
    private sealed record Taken(float Time, TeamId Team, string What);
    private sealed class Port { public Champion Who; public float At; public int Cs; public bool Helped, Placed; public string Why = ""; }

    private const string Red = "RED", Blue = "BLUE";

    private static readonly (string Champion, string Role, string S1, string S2)[] One =
    [
        ("Malphite", "TOP", "SummonerFlash", "SummonerTeleport"), ("Rammus", "JUNGLE", "SummonerFlash", "SummonerSmite"),
        ("Annie", "MID", "SummonerFlash", "SummonerDot"), ("Caitlyn", "ADC", "SummonerFlash", "SummonerHeal"),
        ("Janna", "SUP", "SummonerFlash", "SummonerExhaust")
    ];
    private static readonly (string Champion, string Role, string S1, string S2)[] Two =
    [
        ("Maokai", "TOP", "SummonerFlash", "SummonerTeleport"), ("MasterYi", "JUNGLE", "SummonerFlash", "SummonerSmite"),
        ("Lux", "MID", "SummonerFlash", "SummonerDot"), ("MissFortune", "ADC", "SummonerFlash", "SummonerHeal"),
        ("Leona", "SUP", "SummonerFlash", "SummonerExhaust")
    ];

    /// <summary>One jungler alone: when each camp was emptied, from engine facts only.</summary>
    public static int Clear(string content, string champion, int seed, string conditions)
    {
        var game = Start(content, seed, conditions, [((champion, "JUNGLE", "SummonerFlash", "SummonerSmite"), Blue, "JUNGLE")], 2);
        var me = Game.ObjectManager.GetAllChampions().First();
        var known = new HashSet<NeutralMinionCamp>();
        var times = new List<float>();
        float next = 0;
        while (Now < 240 && times.Count < 8)
        {
            Game.Step();
            if (Now < next) continue;
            next = Now + 0.5f;
            foreach (var camp in Game.ObjectManager.GetObjects().Values.OfType<NeutralMinion>().Where(m => m.Camp is not null).Select(m => m.Camp).Distinct().ToList()) known.Add(camp);
            foreach (var camp in known.ToList())
                if (camp.Minions.All(m => m.Stats.IsDead)) { known.Remove(camp); times.Add(Now); }
        }
        _realOut.WriteLine($"CLEAR {champion} seed {seed}: {string.Join(" ", times.Select(t => $"{t:0}"))} | level {me.Experience.Level} hp {me.Stats.CurrentHealth / me.Stats.HealthPoints.Total:P0} dead {me.ChampionStatistics.Deaths}");
        _realOut.Flush();
        return 0;
    }

    private static TextWriter _realOut = TextWriter.Null;

    public static int Run(string content, int seed, string conditions, string lineup, float minutes, string output)
    {
        bool swap = lineup == "swap";
        var seats = new List<((string, string, string, string), string, string)>();
        foreach (var p in One)
        {
            // x1: two tops and no jungler for the first team.
            if (lineup == "x1" && p.Role == "JUNGLE") seats.Add((("Garen", "TOP", "SummonerFlash", "SummonerTeleport"), Blue, "TOP"));
            else seats.Add((p, swap ? Red : Blue, p.Role));
        }
        foreach (var p in Two) seats.Add((p, swap ? Blue : Red, p.Role));

        Start(content, seed, conditions, seats, 0);
        Log.Loading = false;
        var champions = Game.ObjectManager.GetAllChampions().ToList();
        var watch = new Watch(champions);
        BotDecisions.Written += watch.Decided;

        float limit = minutes * 60;
        float next = 0;
        int crashes = 0;
        while (Now < limit && Game.StateHandler.State == GameState.GAMELOOP && watch.Winner == TeamId.TEAM_UNKNOWN)
        {
            try { Game.Step(); }
            catch (Exception e) { crashes++; Log.Exception("game loop: ", e); }
            if (Now < next) continue;
            next = Now + 1f;
            watch.Second(Now);
        }

        string json = JsonSerializer.Serialize(watch.Summary(seed, conditions, lineup, crashes));
        if (!string.IsNullOrEmpty(output)) File.WriteAllText(output, json);
        _realOut.WriteLine($"MATCH {json}");
        _realOut.WriteLine($"DECISIONS judged winning {BotDecisions.FightsJudgedWinning}, somebody died in {BotDecisions.JudgedWinningDecided}, of those lost {BotDecisions.JudgedWinningLost}, bad dives {BotDecisions.BadDives}, "
            + string.Join(" ", BotDecisions.DeathCauses.OrderByDescending(x => x.Value).Select(x => $"{x.Key}:{x.Value}")) + " | "
            + string.Join(" ", BotDecisions.Counts.Select(x => $"{x.Key}:{x.Value}")));
        watch.PrintTeleports();
        foreach (var (e, n) in Log.Exceptions.OrderByDescending(x => x.Value).Take(8)) _realOut.WriteLine($"  {n}x {e}");
        _realOut.Flush();
        return crashes > 0 ? 2 : 0;
    }

    private static void Diag(string line) => Console.Error.WriteLine(line);

    private static Game Start(string content, int seed, string conditions, List<((string Champion, string Role, string S1, string S2) Who, string Team, string Role)> seats, int camps)
    {
        _realOut = Log.Out;
        Log.Out = TextWriter.Null;
        SynchronizationContext.SetSynchronizationContext(new InlineContext());
        Environment.SetEnvironmentVariable("BOT_MATCH_SEED", seed.ToString());
        World.SeedRandom(seed);
        var settings = MatchConditions.Load(conditions);

        Chronobreak.GameServer.Logging.LoggerProvider.GetLogger();
        var repository = LogManager.GetRepository(Assembly.GetEntryAssembly());
        repository.ResetConfiguration();
        log4net.Config.BasicConfigurator.Configure(repository, new Log.Appender());

        var players = new JArray();
        void Add((string Champion, string Role, string S1, string S2) p, string team, string role) => players.Add(new JObject
        {
            ["name"] = $"{p.Champion}_{team}", ["champion"] = p.Champion, ["team"] = team, ["lane"] = role, ["bot"] = true,
            ["summoner1"] = p.S1, ["summoner2"] = p.S2, ["blowfishKey"] = "17BLOhi6KZsTtldTsizvHg=="
        });
        foreach (var seat in seats) Add(seat.Who, seat.Team, seat.Role);
        if (camps > 0) settings.Pacing["firstBuffsSeconds"] = settings.Pacing["firstSmallCampsSeconds"] = camps;

        var config = new Config(new JObject
        {
            ["gameId"] = 1,
            ["game"] = new JObject { ["map"] = 11, ["gameMode"] = "CLASSIC", ["mutators"] = new JArray(Enumerable.Repeat("", 8)) },
            ["gameInfo"] = new JObject
            {
                ["TICK_RATE"] = 30, ["USE_CACHE"] = false, ["SUPRESS_SCRIPT_NOT_FOUND_LOGS"] = true,
                ["MANACOSTS_ENABLED"] = true, ["COOLDOWNS_ENABLED"] = true, ["MINION_SPAWNS_ENABLED"] = true,
                ["DRAVEN_PASSIVE"] = "WickedBlades", ["CONTENT_PATH"] = content,
                ["scriptAssemblies"] = new JArray("ScriptsCore", "CBProject-Converted", "Chronobreak-Scripts")
            },
            ["pacing"] = settings.Pacing, ["aiBuffs"] = settings.Buffs, ["players"] = players
        }.ToString());

        var game = new Game(config, 0);
        game.StartHeadless();
        Game.Step();
        Log.Loading = false;
        return game;
    }

    private static float Now => Game.Time.GameTime / 1000f;

    private sealed class Watch
    {
        public TeamId Winner = TeamId.TEAM_UNKNOWN;
        private readonly List<Champion> _champions;
        private readonly List<Death> _deaths = [];
        private readonly List<Taken> _taken = [];
        private readonly List<Port> _ports = [];
        private readonly Dictionary<Champion, string> _portWhy = [];

        /// <summary>One line per Teleport: what for, whether it arrived and whether anything came of it.</summary>
        public void PrintTeleports()
        {
            foreach (var p in _ports)
                Console.WriteLine($"TP {p.At:0} {p.Who.Team} {p.Who.Model} {(p.Helped ? "helped" : p.Placed ? "nothing" : "never arrived")}: {p.Why}");
        }

        public void Decided(string kind, Champion? who, JObject line)
        {
            if (kind == "TELEPORT" && who is not null && line["phase"] is null) _portWhy[who] = $"{line["reason"]}";
        }
        private readonly Dictionary<Champion, float> _turretHit = [];
        private readonly Dictionary<Champion, int> _still = [];
        private readonly Dictionary<Champion, Vector2> _last = [];
        private readonly Dictionary<Champion, SpellState> _tp = [];
        private readonly Dictionary<Champion, Vector2> _channelAt = [];
        private readonly Dictionary<LaneTurret, (float Start, bool Met)> _sieges = [];
        private readonly Dictionary<Champion, int> _jungleAt180 = [];
        private readonly HashSet<uint> _known = [];
        private int _siegesMet, _siegesAlone, _stuck;
        private readonly Dictionary<int, float> _goldLead = [];
        private readonly Dictionary<int, int> _csAt10 = [];

        public Watch(List<Champion> champions)
        {
            _champions = champions;
            foreach (var c in champions)
            {
                ApiEventManager.OnDeath.AddListener(this, c, d => Died(c, d.Killer));
                ApiEventManager.OnTakeDamage.AddListener(this, c, d => { if (d.Attacker is BaseTurret) _turretHit[c] = Now; });
            }
            FindObjects();
        }

        private void FindObjects()
        {
            foreach (var o in Game.ObjectManager.GetObjects().Values.ToList())
            {
                if (o is not AttackableUnit unit || !_known.Add(o.NetId)) continue;
                string what = o switch
                {
                    LaneTurret => "turret", Inhibitor => "inhibitor", Nexus => "nexus",
                    NeutralMinion n when n.Model.Contains("Dragon", StringComparison.OrdinalIgnoreCase) => "dragon",
                    NeutralMinion n when n.Model.Equals("SRU_Baron", StringComparison.OrdinalIgnoreCase) => "baron",
                    _ => null
                };
                if (what is null) continue;
                ApiEventManager.OnDeath.AddListener(this, unit, d =>
                {
                    var team = unit.Team == TeamId.TEAM_ORDER ? TeamId.TEAM_CHAOS : unit.Team == TeamId.TEAM_CHAOS ? TeamId.TEAM_ORDER : d.Killer?.Team ?? TeamId.TEAM_UNKNOWN;
                    _taken.Add(new(Now, team, what));
                    if (Environment.GetEnvironmentVariable("LAB_DIAG") == "1") Diag($"TAKEN {Now:0} {what} {unit.Name} {unit.Model} team {unit.Team} by {d.Killer?.Model} hp {unit.Stats.HealthPoints.Total:0} at {unit.Position}");
                    if (what == "nexus") Winner = team;
                });
            }
        }

        private void Died(Champion victim, AttackableUnit by)
        {
            var killer = by as Champion ?? (by as Minion)?.Owner as Champion;
            var enemies = _champions.Where(c => c.Team != victim.Team && !c.Stats.IsDead).ToList();
            int missing = enemies.Count(e => !e.IsVisibleByTeam(victim.Team) || Vector2.Distance(e.Position, victim.Position) < 1500
                && !_seen.GetValueOrDefault((victim.Team, e)));
            bool alone = !_champions.Any(c => c.Team == victim.Team && c != victim && !c.Stats.IsDead && Vector2.Distance(c.Position, victim.Position) < 2000);
            bool inTurret = Turrets().Any(t => t.Team != victim.Team && Vector2.Distance(t.Position, victim.Position) < t.GetTotalAttackRange() + 150);
            bool hit = _turretHit.TryGetValue(victim, out var at) && Now - at < 4f;
            _deaths.Add(new(Now, victim, killer, victim.Position, alone, missing, hit, inTurret && hit));
            if (_moments.Remove(victim, out var lines)) Diag($"LAST {Now:0} {victim.Model} {victim.Team}\n    " + string.Join("\n    ", lines));
        }

        // LAB_DIAG=1: the last ten seconds of everybody who dies.
        private readonly Dictionary<Champion, Queue<string>> _moments = [];

        private static object Activity(Champion c) => c.IsBot ? typeof(GenericBot).GetField("_activity", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(typeof(Champion).GetField("BehaviourTree", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(c)) : "seat";

        private void Remember(Champion c, float now)
        {
            if (c.Stats.IsDead) return;
            if (!_moments.TryGetValue(c, out var lines)) _moments[c] = lines = new();
            var near = _champions.Where(e => e != c && !e.Stats.IsDead && Vector2.Distance(e.Position, c.Position) < 1800f)
                .Select(e => $"{(e.Team == c.Team ? "+" : "-")}{e.Model} {Vector2.Distance(e.Position, c.Position):0}{(e.IsVisibleByTeam(c.Team) ? "" : "?")} {100 * e.Stats.CurrentHealth / e.Stats.HealthPoints.Total:0}%");
            lines.Enqueue($"{now:0} {100 * c.Stats.CurrentHealth / c.Stats.HealthPoints.Total:0}% {Activity(c)} | {string.Join(", ", near)}");
            if (lines.Count > 10) lines.Dequeue();
        }

        // Whether each enemy was visible six seconds ago: someone who only just appeared was still a missing enemy.
        private readonly Dictionary<(TeamId, Champion), bool> _seen = [];
        private readonly Queue<Dictionary<(TeamId, Champion), bool>> _seenHistory = [];

        private static IEnumerable<LaneTurret> Turrets() =>
            Game.ObjectManager.GetObjects().Values.OfType<LaneTurret>().Where(t => !t.Stats.IsDead);

        private static float Gold(Champion c) => c.GoldOwner.Gold + c.ItemInventory.GetItems().Sum(i => i.ItemData.TotalPrice);

        private float Lead() => _champions.Sum(c => c.Team == TeamId.TEAM_ORDER ? Gold(c) : -Gold(c));

        public void Second(float now)
        {
            FindObjects();
            int minute = (int)(now / 60);
            if (Environment.GetEnvironmentVariable("LAB_DIAG") == "1" && (int)now % 60 == 0)
            {
                foreach (var c in _champions) Diag($"GOLD {now:0} {c.Model} gold {c.GoldOwner.Gold:0} items {string.Join(",", c.ItemInventory.GetItems().Select(i => $"{i.ItemData.Id}:{i.ItemData.TotalPrice}"))}");
                foreach (var n in Game.ObjectManager.GetObjects().Values.OfType<NeutralMinion>().Where(n => n.Stats.HealthPoints.Total > 2500)) Diag($"EPIC {now:0} {n.Model} {n.Stats.CurrentHealth:0}/{n.Stats.HealthPoints.Total:0}");
            }
            if (minute is 5 or 10 or 15 && !_goldLead.ContainsKey(minute)) _goldLead[minute] = Lead();
            if (minute == 10 && _csAt10.Count == 0)
                for (int i = 0; i < _champions.Count; i++) _csAt10[i] = _champions[i].ChampionStatistics.MinionsKilled;
            if (now >= 180 && _jungleAt180.Count == 0)
                foreach (var c in _champions) _jungleAt180[c] = c.ChampionStatistics.MinionsKilled;

            var snapshot = new Dictionary<(TeamId, Champion), bool>();
            foreach (var c in _champions)
                foreach (var team in new[] { TeamId.TEAM_ORDER, TeamId.TEAM_CHAOS })
                    snapshot[(team, c)] = c.IsVisibleByTeam(team);
            _seenHistory.Enqueue(snapshot);
            if (_seenHistory.Count > 6)
                foreach (var (k, v) in _seenHistory.Dequeue()) _seen[k] = v;

            if (Environment.GetEnvironmentVariable("LAB_DIAG") == "1") foreach (var c in _champions) Remember(c, now);
            foreach (var c in _champions) Stuck(c);
            Sieges(now);
            Ports(now);
        }

        private void Stuck(Champion c)
        {
            bool busy = Now < 45 || c.Stats.IsDead || c.ShopEnabled || c.TargetUnit != null || c.ChannelSpell != null
                || c.Spells.Any(s => s is { State: SpellState.CHANNELING });
            if (!busy && _last.TryGetValue(c, out var p) && Vector2.Distance(p, c.Position) < 25)
            {
                _still[c] = _still.GetValueOrDefault(c) + 1;
                if (_still[c] == 20)
                {
                    _stuck++;
                    var doing = Activity(c);
                    Console.WriteLine($"STUCK {Game.Time.GameTime / 1000f:0} {c.Team} {c.Model} ({c.Position.X:0},{c.Position.Y:0}) hp {c.Stats.CurrentHealth / Math.Max(1f, c.Stats.HealthPoints.Total):P0}: {doing}");
                }
            }
            else _still[c] = 0;
            _last[c] = c.Position;
        }

        private bool MapState()
        {
            int open = 0;
            foreach (var lane in new[] { Lane.LANE_L, Lane.LANE_C, Lane.LANE_R })
            {
                if (Down(TeamId.TEAM_ORDER, lane, 3) || Down(TeamId.TEAM_CHAOS, lane, 3)) open++;
                if (Down(TeamId.TEAM_ORDER, lane, 2) || Down(TeamId.TEAM_CHAOS, lane, 2)) return true;
            }
            return open >= 2;
        }

        private static bool Down(TeamId team, Lane lane, int index) => LaneTurret.GetTurret(team, lane, index) is not { Stats.IsDead: false };

        private void Sieges(float now)
        {
            bool map = MapState();
            foreach (var t in Turrets())
            {
                bool wave = Game.ObjectManager.GetUnitsInRange(t.Position, 900, true).OfType<LaneMinion>().Count(m => m.Team != t.Team && !m.Stats.IsDead) >= 3;
                if (wave && map)
                {
                    var siege = _sieges.GetValueOrDefault(t, (now, false));
                    bool met = siege.Item2 || _champions.Any(c => c.Team == t.Team && !c.Stats.IsDead && Vector2.Distance(c.Position, t.Position) < 1600);
                    _sieges[t] = (siege.Item1, met);
                    // What everybody was doing three seconds in, when nobody came.
                    if (!met && now - siege.Item1 is >= 3f and < 4f && Environment.GetEnvironmentVariable("LAB_DIAG") == "1")
                        Diag($"SIEGE {now:0} {t.Team} {t.Lane} {string.Join(" | ", _champions.Where(c => c.Team == t.Team).Select(c => $"{c.BotRole} {(c.Stats.IsDead ? "dead" : $"{100 * c.Stats.CurrentHealth / c.Stats.HealthPoints.Total:0}% {Vector2.Distance(c.Position, t.Position) / 1000:0.0}k {Activity(c)}")}"))}");
                }
                else if (_sieges.Remove(t, out var over) && now - over.Start >= 4)
                {
                    if (over.Met) _siegesMet++; else _siegesAlone++;
                }
            }
            foreach (var gone in _sieges.Keys.Where(t => t.Stats.IsDead).ToList())
            {
                if (_sieges[gone].Met) _siegesMet++; else _siegesAlone++;
                _sieges.Remove(gone);
            }
        }

        private void Ports(float now)
        {
            foreach (var c in _champions)
            {
                var spell = c.Spells[(int)SpellSlotType.SummonerSpellSlots] is { SpellName: "SummonerTeleport" } a ? a
                    : c.Spells[(int)SpellSlotType.SummonerSpellSlots + 1] is { SpellName: "SummonerTeleport" } b ? b : null;
                // The slot has another name while it channels: Teleport comes back on cooldown the moment it lands, or is broken off.
                if (spell is null) { _channelAt[c] = c.Position; continue; }
                if (_tp.TryGetValue(c, out var was) && was == SpellState.READY && spell.State != SpellState.READY)
                    _ports.Add(new Port { Who = c, At = now, Cs = c.ChampionStatistics.MinionsKilled, Why = _portWhy.GetValueOrDefault(c, "?"),
                        Placed = _channelAt.Remove(c, out var from) && Vector2.Distance(from, c.Position) > 1000 });
                _tp[c] = spell.State;
            }
            foreach (var p in _ports.Where(p => now - p.At < 26))
            {
                if (!p.Placed) continue;
                p.Helped |= p.Who.ChampionStatistics.MinionsKilled - p.Cs >= 4
                    || _deaths.Any(d => d.Time >= p.At && d.Victim.Team != p.Who.Team && Vector2.Distance(d.Pos, p.Who.Position) < 1800)
                    || _taken.Any(t => t.Time >= p.At && t.Team == p.Who.Team && t.What != "dragon");
            }
        }

        public object Summary(int seed, string conditions, string lineup, int crashes)
        {
            // Fights: champion deaths close together in time and place.
            int won = 0, turned = 0, fights = 0;
            var used = new HashSet<Death>();
            foreach (var first in _deaths)
            {
                if (!used.Add(first)) continue;
                var fight = new List<Death> { first };
                foreach (var d in _deaths.Where(d => !used.Contains(d) && d.Time >= first.Time))
                    if (d.Time - fight[^1].Time <= 12 && Vector2.Distance(d.Pos, first.Pos) < 3500) { fight.Add(d); used.Add(d); }
                int orderDead = fight.Count(d => d.Victim.Team == TeamId.TEAM_ORDER), chaosDead = fight.Count - orderDead;
                if (fight.Count >= 2) fights++;
                if (Math.Abs(orderDead - chaosDead) < 2) continue;
                won++;
                var winner = orderDead < chaosDead ? TeamId.TEAM_ORDER : TeamId.TEAM_CHAOS;
                if (_taken.Any(t => t.Team == winner && t.Time >= first.Time && t.Time <= fight[^1].Time + 30)) turned++;
            }
            int Bad(TeamId team) => _deaths.Count(d => d.Dive && d.Victim.Team == team
                && !_deaths.Any(k => k.Victim.Team != team && Math.Abs(k.Time - d.Time) < 6 && Vector2.Distance(k.Pos, d.Pos) < 1500));
            string Side(TeamId t) => t == TeamId.TEAM_ORDER ? Blue : t == TeamId.TEAM_CHAOS ? Red : "-";
            Taken FirstOf(string what) => _taken.FirstOrDefault(t => t.What == what);
            int CountOf(TeamId team, string what) => _taken.Count(t => t.Team == team && t.What == what);
            return new
            {
                seed, conditions, lineup, minutes = MathF.Round(Now / 60, 1), winner = Side(Winner),
                kills = $"{_deaths.Count(d => d.Victim.Team == TeamId.TEAM_CHAOS)}-{_deaths.Count(d => d.Victim.Team == TeamId.TEAM_ORDER)}",
                goldLead = _goldLead.ToDictionary(x => $"m{x.Key}", x => (int)x.Value),
                firstBlood = _deaths.Count > 0 ? (int)_deaths[0].Time : -1,
                firstTurret = FirstOf("turret") is { } ft ? $"{Side(ft.Team)}@{ft.Time:0}" : "-",
                firstDragon = FirstOf("dragon") is { } fd ? $"{Side(fd.Team)}@{fd.Time:0}" : "-",
                turrets = $"{CountOf(TeamId.TEAM_ORDER, "turret")}-{CountOf(TeamId.TEAM_CHAOS, "turret")}",
                inhibitors = $"{CountOf(TeamId.TEAM_ORDER, "inhibitor")}-{CountOf(TeamId.TEAM_CHAOS, "inhibitor")}",
                dragons = $"{CountOf(TeamId.TEAM_ORDER, "dragon")}-{CountOf(TeamId.TEAM_CHAOS, "dragon")}",
                barons = $"{CountOf(TeamId.TEAM_ORDER, "baron")}-{CountOf(TeamId.TEAM_CHAOS, "baron")}",
                deaths = _deaths.Count, deathsAloneMissing = _deaths.Count(d => d.Alone && d.Missing >= 2),
                turretDeaths = _deaths.Count(d => d.Dive), badDives = $"{Bad(TeamId.TEAM_ORDER)}-{Bad(TeamId.TEAM_CHAOS)}",
                fights, wonFights = won, wonFightsTurned = turned,
                sieges = _siegesMet + _siegesAlone, siegesAlone = _siegesAlone,
                teleports = _ports.Count, teleportsHelped = _ports.Count(p => p.Helped),
                stuck = _stuck, crashes, exceptions = Log.Exceptions.Values.Sum(),
                players = _champions.Select((c, i) => new
                {
                    who = $"{c.Model}/{Side(c.Team)[0]}/{c.BotRole}", lvl = c.Experience.Level,
                    kda = $"{c.ChampionStatistics.Kills}/{c.ChampionStatistics.Deaths}/{c.ChampionStatistics.Assists}",
                    boots = c.ItemInventory.GetItems().Select(x => x.ItemData.Id).FirstOrDefault(id => id is 3006 or 3009 or 3020 or 3047 or 3111 or 3117 or 3158),
                    cs = c.ChampionStatistics.MinionsKilled, cs10 = _csAt10.GetValueOrDefault(i), cs3 = _jungleAt180.GetValueOrDefault(c)
                })
            };
        }
    }
}
