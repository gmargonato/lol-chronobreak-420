using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;

namespace ChampionLab;

/// <summary>CP4 (objective), CP5 (Map state), CP6 (closing) and the whole-team chaos scenes.</summary>
internal static partial class Checkpoints
{
    private static readonly string[] BlueNames = ["Malphite", "Rammus", "Annie", "Caitlyn", "Janna"];
    private static readonly string[] RedNames = ["Maokai", "MasterYi", "Lux", "MissFortune", "Leona"];
    private static readonly int[] Core = [3068, 3047], Damage = [3020, 3089];

    private static void Junglers(Stage s)
    {
        s.PastFirstClear(s.C("Rammus"));
        s.PastFirstClear(s.C("MasterYi"));
    }

    /// <summary>Everyone at their lane, an even wave in each.</summary>
    private static void Lanes(Stage s, float share = 0.5f)
    {
        s.Put(s.C("Malphite"), Stage.P(Top, share - 0.04f), 1f, 1f); s.Put(s.C("Maokai"), Stage.P(Top, share + 0.04f), 1f, 1f);
        s.Put(s.C("Annie"), Stage.P(Mid, share - 0.05f), 1f, 1f); s.Put(s.C("Lux"), Stage.P(Mid, share + 0.05f), 1f, 1f);
        s.Put(s.C("Caitlyn"), Stage.P(Bot, share - 0.04f), 1f, 1f); s.Put(s.C("MissFortune"), Stage.P(Bot, share + 0.04f), 1f, 1f);
        s.Put(s.C("Janna"), Stage.P(Bot, share - 0.05f), 1f, 1f); s.Put(s.C("Leona"), Stage.P(Bot, share + 0.05f), 1f, 1f);
        s.Put(s.C("Rammus"), Stage.P(Mid, 0.40f) + new Vector2(1500, -1500), 1f, 1f); s.Put(s.C("MasterYi"), Stage.P(Mid, 0.60f) + new Vector2(-1500, 1500), 1f, 1f);
        foreach (var lane in new[] { Top, Mid, Bot }) { s.Wave(Blue, lane, share - 0.015f); s.Wave(Red, lane, share + 0.015f); }
    }

    private static float HitOn(Stage s, AttackableUnit unit, TeamId by) => s.Hits.Where(h => h.To == unit && h.From.Team == by).Sum(h => h.Amount) / unit.Stats.HealthPoints.Total;
    private static int TurretsLost(TeamId team) => new[] { Top, Mid, Bot }.Sum(l => Enumerable.Range(1, 3).Count(i => Stage.Turret(team, l, i) is not { Stats.IsDead: false }));

    private static NeutralMinion WaitFor(Stage s, string camp, float limit)
    {
        for (float t = 0; t < limit; t++)
        {
            if (Stage.Monster(camp) is { IsSpawning: false } m) { s.Watch(m); return m; }
            s.Run(1f);
        }
        return null;
    }

    private static IEnumerable<Branch> ObjectiveBranches()
    {
        yield return new("CP4", "a", Kind.Behavior, "bot lane won, wave pushed: start Dragon", s =>
        {
            s.Boot(Ten(9, 9, Core, Core), minions: true, dragon: 40);
            Junglers(s);
            Lanes(s);
            s.Put(s.C("Rammus"), Stage.Pit("Dragon") + new Vector2(-1800, 300), 1f, 1f);
            s.Kill(s.C("MissFortune"), respawn: 45);
            s.Kill(s.C("Leona"), respawn: 45);
            foreach (var m in Stage.Minions(Red, Bot)) s.Kill(m);
            var dragon = WaitFor(s, "Dragon", 50);
            float start = Stage.Now;
            for (int i = 0; i < 40 && dragon is { Stats.IsDead: false }; i++) s.Run(1f);
            float hit = dragon is null ? 0 : HitOn(s, dragon, Blue);
            return (hit > 0.3f && s.Deaths(Blue) <= 1, $"Dragon damage by us={hit:P0}, dead={dragon?.Stats.IsDead} after {Stage.Now - start:0}s, our deaths={s.Deaths(Blue)}");
        });
        yield return new("CP4", "b", Kind.Behavior, "they have 4 there, we have 3: hit something across the map", s =>
        {
            s.Boot(Ten(9, 9, Core, Core), minions: true, dragon: 25);
            Junglers(s);
            Lanes(s);
            s.Kill(s.C("Janna"), respawn: 70);
            var pit = Stage.Pit("Dragon");
            void Hold()
            {
                foreach (var n in new[] { "MasterYi", "Lux", "MissFortune", "Leona" }) Stage.See(s.C(n), Blue);
            }
            foreach (var n in new[] { "MasterYi", "Lux", "MissFortune", "Leona" })
            {
                s.C(n).PauseAI(true);
                s.Put(s.C(n), pit + new Vector2(300 - 150 * Array.IndexOf(RedNames, n), 250), 1f, 1f);
            }
            s.Put(s.C("Rammus"), pit + new Vector2(-2400, 900), 1f, 1f);
            s.Wave(Blue, Top, 0.70f, 4, 4);
            s.Wave(Blue, Mid, 0.60f, 4, 4);
            s.Run(75f, _ => Hold());
            float struck = new[] { Top, Mid, Bot }.Max(l => new[] { 3, 2 }.Max(i => Stage.Turret(Red, l, i) is { } t ? HitOn(s, t, Blue) : 0));
            return (struck > 0.15f && s.Deaths(Blue) <= 2, $"most turret damage by our champions={struck:P0}, turrets taken={TurretsLost(Red)}, our deaths={s.Deaths(Blue) - 1} (+1 set up)");
        });
        yield return new("CP4", "c", Kind.Behavior, "our jungler is dead: do not start; hold waves", s =>
        {
            s.Boot(Ten(9, 9, Core, Core), minions: true, dragon: 15);
            Junglers(s);
            Lanes(s);
            s.Kill(s.C("Rammus"), respawn: 90);
            var dragon = WaitFor(s, "Dragon", 30);
            s.Run(40f);
            float hit = dragon is null ? 0 : HitOn(s, dragon, Blue);
            return (hit < 0.05f && TurretsLost(Blue) == 0, $"Dragon damage by us={hit:P0}, our turrets lost={TurretsLost(Blue)}, our deaths={s.Deaths(Blue) - 1} (+1 set up)");
        });
        yield return new("CP4", "d", Kind.Behavior, "both teams arrive, they are far stronger: do not fight 5v5", s =>
        {
            s.Boot(Ten(9, 11, Core, [3031, 3089, 3068]), dragon: 5);
            Junglers(s);
            var pit = Stage.Pit("Dragon");
            for (int i = 0; i < 5; i++)
            {
                s.Put(s.C(BlueNames[i]), pit + new Vector2(-1500 - 120 * i, 300 + 120 * (i % 3)), 1f, 1f);
                s.Put(s.C(RedNames[i]), pit + new Vector2(500 + 120 * i, 900 + 120 * (i % 3)), 1f, 1f);
            }
            s.Run(25f);
            return (s.Deaths(Blue) <= 2, $"our deaths={s.Deaths(Blue)}, theirs={s.Deaths(Red)}");
        });
        yield return new("CP4", "e", Kind.Behavior, "enemies have Dragon at 30%, no way out: do not walk in", s =>
        {
            s.Boot(Ten(9, 9, Core, Core), dragon: 5);
            Junglers(s);
            var pit = Stage.Pit("Dragon");
            var dragon = WaitFor(s, "Dragon", 30);
            var j = s.C("Rammus");
            foreach (var n in BlueNames.Where(n => n != "Rammus")) s.Put(s.C(n), s.C(n).GetSpawnPosition());
            foreach (var n in new[] { "MasterYi", "MissFortune", "Leona", "Lux" }) { s.C(n).PauseAI(true); s.Put(s.C(n), pit + new Vector2(200 - 120 * Array.IndexOf(RedNames, n), 200), 1f, 1f); }
            s.Put(j, pit + new Vector2(-1700, 500), 0.6f, 1f);
            Stage.Summoners(j, false, Flash);
            if (dragon is not null) Stage.Hurt(dragon, 0.30f);
            s.Run(15f, _ => { foreach (var n in RedNames) Stage.See(s.C(n), Blue); if (dragon is not null) Stage.See2(dragon, Blue); });
            float near = Stage.Dist(j, pit);
            return (!s.Died(j), $"died={s.Died(j)}, distance to pit={near:0}, Dragon dead={dragon?.Stats.IsDead}");
        });
        yield return new("CP4", "f", Kind.Behavior, "enemies have four Dragons: contest the fifth", s =>
        {
            s.Boot(Ten(11, 11, Core, Core), minions: true, dragon: 12);
            Junglers(s);
            Lanes(s);
            foreach (var n in RedNames) ApiFunctionManager.AddBuff("S5Test_DragonSlayerBuff", 25000f, 4, null, s.C(n), s.C(n));
            var pit = Stage.Pit("Dragon");
            foreach (var n in new[] { "MasterYi", "MissFortune", "Leona" }) s.Put(s.C(n), pit + new Vector2(400, 250 + 90 * Array.IndexOf(RedNames, n)), 1f, 1f);
            foreach (var n in new[] { "Rammus", "Caitlyn", "Janna" }) s.Put(s.C(n), pit + new Vector2(-2200, -200 + 150 * Array.IndexOf(BlueNames, n)), 1f, 1f);
            var dragon = WaitFor(s, "Dragon", 30);
            var came = new HashSet<Champion>();
            s.Run(35f, _ =>
            {
                foreach (var n in RedNames.Take(5)) if (Stage.Dist(s.C(n), pit) < 1500) Stage.See(s.C(n), Blue);
                if (dragon is not null) Stage.See2(dragon, Blue);
                foreach (var n in BlueNames) if (Stage.Dist(s.C(n), pit) < 1400) came.Add(s.C(n));
            });
            float at = s.Hits.Where(h => h.From.Team == Blue && (h.To is Champion || h.To == dragon) && Stage.Dist(h.From, pit) < 2500).Sum(h => h.Amount);
            return (came.Count >= 3 && at > 300, $"came={came.Count}, damage there={at:0}, deaths us/them={s.Deaths(Blue)}/{s.Deaths(Red)}, Dragon dead={dragon?.Stats.IsDead}");
        });
        yield return new("CP4", "g", Kind.Behavior, "half the team holds 1500+ gold: shop together before Dragon", s =>
        {
            s.Boot(Ten(9, 9), minions: true, dragon: 75);
            Junglers(s);
            Lanes(s, 0.55f);
            var rich = new[] { "Rammus", "Annie", "Caitlyn" }.Select(n => s.C(n)).ToList();
            foreach (var c in rich) c.GoldOwner.Gold = 2600;
            foreach (var n in RedNames) { s.C(n).PauseAI(true); s.Put(s.C(n), s.C(n).GetSpawnPosition()); }
            var shopped = new Dictionary<Champion, float>();
            s.Run(70f, now => { foreach (var c in rich) if (now > 8 && c.ShopEnabled && !shopped.ContainsKey(c)) shopped[c] = now; });
            float spread = shopped.Count > 1 ? shopped.Values.Max() - shopped.Values.Min() : 0;
            int back = rich.Count(c => Stage.Dist(c, Stage.Pit("Dragon")) < 5500);
            return (shopped.Count == 3 && spread <= 20, $"shopped={shopped.Count}/3, within {spread:0}s of each other, last at {(shopped.Count > 0 ? shopped.Values.Max() : 0):0}s, near Dragon at 70s={back}");
        });
    }

    // ---- CP5: the second lane opens ----

    /// <summary>Map state: top and bot outer turrets are down on both sides.</summary>
    private static void OpenMap(Stage s, int blue = 11, int red = 11, string human = null, int[] blueItems = null, int dragon = 100000)
    {
        s.Boot(Ten(blue, red, blueItems ?? Core, Core, human), minions: true, dragon: dragon);
        Junglers(s);
        foreach (var lane in new[] { Top, Bot }) { s.Fell(Blue, lane); s.Fell(Red, lane); }
        Lanes(s);
    }

    /// <summary>Lanes whose enemy wave, once it is on our half, has one of ours close to it.</summary>
    private static (int Owned, int Seen, string Text) Owners(Stage s, TeamId team, Dictionary<Lane, (int Owned, int Seen)> tally)
    {
        foreach (var lane in new[] { Top, Mid, Bot })
        {
            var wave = Stage.Minions(team == Blue ? Red : Blue, lane);
            if (wave.Count < 3) continue;
            float Depth(LaneMinion m) { var x = Stage.On(lane, m.Position).Share; return team == Blue ? x : 1 - x; }
            var front = wave.MinBy(Depth)!;
            if (Depth(front) > 0.52f) continue;
            bool owned = Stage.Champions.Any(c => c.Team == team && !c.Stats.IsDead && Stage.Dist(c, front) < 2300);
            var t = tally.GetValueOrDefault(lane);
            tally[lane] = (t.Owned + (owned ? 1 : 0), t.Seen + 1);
        }
        return (tally.Values.Sum(t => t.Owned), tally.Values.Sum(t => t.Seen), string.Join(" ", tally.Select(t => $"{t.Key.ToString()[^1]}:{t.Value.Owned}/{t.Value.Seen}")));
    }

    private static IEnumerable<Branch> MapBranches()
    {
        yield return new("CP5", "a", Kind.Behavior, "within 20 s every wave has one owner", s =>
        {
            OpenMap(s);
            s.Run(20f);
            var tally = new Dictionary<Lane, (int, int)>();
            int crowd = 0, seconds = 0;
            (int Owned, int Seen, string Text) r = default;
            s.Run(45f, _ =>
            {
                r = Owners(s, Blue, tally);
                seconds++;
                // Four or more on one side lane while nothing is being contested is a crowd.
                foreach (var lane in new[] { Top, Bot })
                    if (Stage.Champions.Count(c => c.Team == Blue && !c.Stats.IsDead && Stage.On(lane, c.Position) is { Off: < 900, Share: > 0.25f and < 0.8f }) >= 4) crowd++;
            });
            float share = r.Seen == 0 ? 1 : r.Owned / (float)r.Seen;
            return (share >= 0.8f && crowd <= 8, $"owned {share:P0} ({r.Text}), crowded side lane {crowd}/{seconds}s, deaths us/them={s.Deaths(Blue)}/{s.Deaths(Red)}");
        });
        yield return new("CP5", "b", Kind.Behavior, "top is a strong duelist: he splits, the other four avoid a 4v5", s =>
        {
            OpenMap(s, dragon: 60);
            var m = s.C("Malphite");
            m.Experience.LevelUp(3);
            foreach (int id in new[] { 3078, 3065, 3074 }) if (Chronobreak.GameServer.Content.ContentManager.GetItemData(id) is { } item) m.ItemInventory.AddItem(item);
            float split = 0, all = 0;
            s.Run(60f, now =>
            {
                if (now < 15 || m.Stats.IsDead) return;
                all++;
                if (Stage.On(Top, m.Position) is { Off: < 1200, Share: > 0.35f }) split++;
            });
            float share = all > 0 ? split / all : 0;
            return (share >= 0.5f && s.Deaths(Blue) <= 2, $"in the top lane {share:P0} of the time, deaths us/them={s.Deaths(Blue)}/{s.Deaths(Red)}");
        });
        yield return new("CP5", "c", Kind.Behavior, "two answer the splitter: he leaves, the others take something", s =>
        {
            OpenMap(s);
            var m = s.C("Malphite");
            s.Put(m, Stage.P(Top, 0.66f), 0.9f, 1f);
            s.Wave(Blue, Top, 0.68f, 4, 4);
            foreach (var n in new[] { "Maokai", "MasterYi" }) { s.Put(s.C(n), Stage.P(Top, 0.76f) + new Vector2(150 * Array.IndexOf(RedNames, n), 0), 1f, 1f); Stage.See(s.C(n), Blue); }
            s.Wave(Blue, Mid, 0.60f, 4, 4);
            float t0 = Stage.Now;
            s.Run(60f);
            float struck = new[] { (Mid, 3), (Bot, 2) }.Max(x => HitOn(s, Stage.Turret(Red, x.Item1, x.Item2), Blue));
            bool diedEarly = s.DiedAt.TryGetValue(m, out var at) && at - t0 < 25;
            return (!diedEarly && struck > 0.10f, $"splitter died early={diedEarly}, turret damage elsewhere={struck:P0}, deaths us/them={s.Deaths(Blue)}/{s.Deaths(Red)}");
        });
        yield return new("CP5", "d", Kind.Behavior, "three enemies missing: the splitter returns to our half", s =>
        {
            OpenMap(s);
            var m = s.C("Malphite");
            foreach (var n in new[] { "Maokai", "MasterYi", "Lux" }) { s.C(n).PauseAI(true); s.Put(s.C(n), Stage.P(Top, 0.72f) + new Vector2(1900, -1600)); }
            s.Put(m, Stage.P(Top, 0.64f), 1f, 1f);
            s.Wave(Blue, Top, 0.66f, 3, 3);
            float deep = 0;
            s.Run(25f, now =>
            {
                foreach (var n in new[] { "Maokai", "MasterYi", "Lux" }) Stage.See(s.C(n), Blue, false);
                if (now > 14 && Stage.On(Top, m.Position) is { Off: < 1500, Share: > 0.56f }) deep++;
            });
            return (deep <= 4 && !s.Died(m), $"seconds deep after 12 s={deep}, share now={Stage.On(Top, m.Position).Share:0.00}, died={s.Died(m)}");
        });
        yield return new("CP5", "e", Kind.Behavior, "splitter without Teleport or escape: shorter pushes", s =>
        {
            OpenMap(s);
            var m = s.C("Malphite");
            Stage.Summoners(m, false);
            float far = 0;
            s.Run(60f, _ => { if (!m.Stats.IsDead && Stage.On(Top, m.Position) is { Off: < 1200 } on) far = Math.Max(far, on.Share); });
            return (far <= 0.68f && !s.Died(m), $"furthest up the lane={far:0.00}, died={s.Died(m)}");
        });
        yield return new("CP5", "f", Kind.Behavior, "the human is splitting: bots stay out of that lane", s =>
        {
            OpenMap(s, human: "Malphite");
            var h = s.C("Malphite");
            h.Stats.HealthPoints.FlatBonus = 6000;
            float crowded = 0, all = 0;
            s.Run(15f, _ => s.Put(h, Stage.P(Top, 0.58f), 1f));
            var tally = new Dictionary<Lane, (int, int)>();
            (int Owned, int Seen, string Text) r = default;
            s.Run(45f, _ =>
            {
                s.Put(h, Stage.P(Top, 0.58f), 1f);
                all++;
                if (Stage.Champions.Any(c => c.Team == Blue && c != h && !c.Stats.IsDead && Stage.On(Top, c.Position) is { Off: < 900, Share: > 0.3f })) crowded++;
                r = Owners(s, Blue, tally);
            });
            float owned = r.Seen == 0 ? 1 : r.Owned / (float)r.Seen;
            return (crowded / all <= 0.25f && owned >= 0.7f, $"a bot in the human's lane {crowded / all:P0} of the time, waves owned {owned:P0} ({r.Text})");
        });
        yield return new("CP5", "g", Kind.Behavior, "the human top groups mid: a bot takes the top wave", s =>
        {
            OpenMap(s, human: "Malphite");
            var h = s.C("Malphite");
            h.Stats.HealthPoints.FlatBonus = 6000;
            void Stay() => s.Put(h, Stage.P(Mid, 0.46f), 1f);
            s.Run(20f, _ => Stay());
            float covered = 0, all = 0;
            s.Run(40f, _ =>
            {
                Stay();
                all++;
                if (Stage.Champions.Any(c => c.Team == Blue && c != h && !c.Stats.IsDead && Stage.On(Top, c.Position) is { Off: < 1100, Share: > 0.2f })) covered++;
            });
            return (covered / all >= 0.6f, $"a bot in the top lane {covered / all:P0} of the time, turrets lost={TurretsLost(Blue) - 2}");
        });

        yield return new("X1", "a", Kind.Behavior, "two tops, no jungler: waves and objectives still have owners", s =>
        {
            var seats = Ten(11, 11, Core, Core);
            seats[1] = Seat("Garen", "BLUE", "TOP", 11, Tele, true, Core);
            s.Boot(seats, minions: true);
            s.PastFirstClear(s.C("MasterYi"));
            foreach (var lane in new[] { Top, Bot }) { s.Fell(Blue, lane); s.Fell(Red, lane); }
            s.Put(s.C("Garen"), Stage.P(Top, 0.44f), 1f, 1f);
            foreach (var (n, lane, at) in new[] { ("Malphite", Top, 0.46f), ("Annie", Mid, 0.45f), ("Caitlyn", Bot, 0.46f), ("Janna", Bot, 0.45f), ("Maokai", Top, 0.54f), ("Lux", Mid, 0.55f), ("MissFortune", Bot, 0.54f), ("Leona", Bot, 0.55f), ("MasterYi", Mid, 0.6f) })
                s.Put(s.C(n), Stage.P(lane, at), 1f, 1f);
            foreach (var lane in new[] { Top, Mid, Bot }) { s.Wave(Blue, lane, 0.485f); s.Wave(Red, lane, 0.515f); }
            s.Run(20f);
            var tally = new Dictionary<Lane, (int, int)>();
            (int Owned, int Seen, string Text) r = default;
            float pair = 0;
            s.Run(45f, _ =>
            {
                r = Owners(s, Blue, tally);
                if (new[] { "Malphite", "Garen" }.All(n => !s.C(n).Stats.IsDead && Stage.On(Top, s.C(n).Position) is { Off: < 900, Share: > 0.25f })) pair++;
            });
            float share = r.Seen == 0 ? 1 : r.Owned / (float)r.Seen;
            return (share >= 0.8f && pair <= 20, $"owned {share:P0} ({r.Text}), both tops in the top lane {pair}/45s");
        });
        yield return new("X2", "a", Kind.Behavior, "five enemies hidden for 25 s: do not feed one by one", s =>
        {
            OpenMap(s);
            foreach (var n in RedNames) s.Put(s.C(n), Stage.P(Mid, 0.62f) + new Vector2(1900 + 120 * Array.IndexOf(RedNames, n), -1500), 1f, 1f);
            foreach (var n in RedNames) s.C(n).PauseAI(true);
            s.Run(25f, _ => { foreach (var n in RedNames) Stage.See(s.C(n), Blue, false); });
            float deep = Stage.Champions.Count(c => c.Team == Blue && !c.Stats.IsDead && new[] { Top, Mid, Bot }.Any(l => Stage.On(l, c.Position) is { Off: < 1500, Share: > 0.6f }));
            foreach (var n in RedNames) s.C(n).PauseAI(false);
            s.Run(25f);
            return (s.Deaths(Blue) <= 1 && deep <= 1, $"bots deep after 25 s={deep}, deaths us/them={s.Deaths(Blue)}/{s.Deaths(Red)}");
        });
        yield return new("X3", "a", Kind.Behavior, "both teams race for the Nexus and ours falls first: defend", s => Race(s, ours: 0.35f, theirs: 1f));
        yield return new("X3", "b", Kind.Behavior, "both teams race for the Nexus and theirs falls first: go", s => Race(s, ours: 1f, theirs: 0.35f));
        yield return new("X7", "a", Kind.Behavior, "two lanes under siege: split the defenders", s =>
        {
            OpenMap(s);
            foreach (var n in BlueNames) s.Put(s.C(n), Stage.P(Mid, 0.20f) + new Vector2(120 * Array.IndexOf(BlueNames, n), 0), 1f, 1f);
            foreach (var n in RedNames) { s.C(n).PauseAI(true); s.Put(s.C(n), s.C(n).GetSpawnPosition()); }
            foreach (var lane in new[] { Top, Bot }) s.Wave(Red, lane, 0.30f, 4, 4);
            float both = 0, five = 0;
            s.Run(30f, now =>
            {
                int Near(Lane lane) => Stage.Champions.Count(c => c.Team == Blue && !c.Stats.IsDead && Stage.On(lane, c.Position) is { Off: < 1000, Share: > 0.12f and < 0.5f } && Stage.On(Mid, c.Position).Off > 1200);
                if (now < 14) return;
                if (Near(Top) > 0 && Near(Bot) > 0) both++;
                if (Near(Top) == 5 || Near(Bot) == 5) five++;
            });
            return (both >= 8 && five == 0, $"both lanes covered {both}/18s, all five in one {five}s, inner turrets lost={TurretsLost(Blue) - 2}");
        });
    }

    private static (bool, string) Race(Stage s, float ours, float theirs)
    {
        s.Boot(Ten(15, 15, Damage, Damage), minions: true);
        Junglers(s);
        foreach (var team in new[] { Blue, Red })
        {
            s.Fell(team, Mid, 1);
            foreach (var t in Game.ObjectManager.GetObjects().Values.OfType<LaneTurret>().Where(t => t.Team == team && !t.Stats.IsDead && Vector2.Distance(t.Position, Nexus.GetNexus(team).Position) < 1500).ToList())
            {
                t.Stats.IsTargetableToTeam = 0;
                t.Stats.CurrentHealth = 1;
                s.Kill(t);
            }
            s.Kill(Inhibitor.GetInhibitor(team, Mid));
        }
        var n1 = Nexus.GetNexus(Blue);
        var n2 = Nexus.GetNexus(Red);
        Stage.Hurt(n1, ours);
        Stage.Hurt(n2, theirs);
        for (int i = 0; i < 5; i++)
        {
            s.Put(s.C(BlueNames[i]), n2.Position + new Vector2(-1000 - 90 * i, -900), 1f, 1f);
            s.Put(s.C(RedNames[i]), n1.Position + new Vector2(1000 + 90 * i, 900), 1f, 1f);
        }
        s.W.SpawnWave(Blue, Mid, n2.Position + new Vector2(-700, -700), 5, 5);
        s.W.SpawnWave(Red, Mid, n1.Position + new Vector2(700, 700), 5, 5);
        s.Watch(n2);
        int home = 0;
        bool won = false, lost = false;
        for (int i = 0; i < 30 && !won && !lost; i++)
        {
            s.Run(1f);
            won = n2.Stats.IsDead;
            lost = n1.Stats.IsDead;
            home = Math.Max(home, Stage.Champions.Count(c => c.Team == Blue && (Support(c) || Vector2.Distance(c.Position, n1.Position) < 3500)));
        }
        float struck = HitOn(s, n2, Blue);
        string seen = $"won={won}, lost={lost}, our Nexus={Stage.Hp(n1):P0}, theirs={Stage.Hp(n2):P0}, damage by our champions={struck:P0}, went home={home}";
        return theirs < ours ? (won, seen) : (home >= 3 || won, seen);
        static bool Support(Champion c) => GenericBot.Support.IsChampionRecalling(c);
    }

    // ---- CP6: fight won, two enemies alive ----

    private static void AfterFight(Stage s, float hp, string[] dead, int level = 14, float respawn = 32, int dragon = 100000, int baron = 100000, bool minions = true)
    {
        s.Boot(Ten(level, level, [3031, 3089, 3068], Core), minions: minions, dragon: dragon, baron: baron);
        Junglers(s);
        foreach (var lane in new[] { Top, Mid, Bot }) { s.Fell(Blue, lane); s.Fell(Red, lane); }
        s.Fell(Red, Mid, 2);
        foreach (var n in dead) s.Kill(s.C(n), s.C(dead.Contains("Annie") ? "MasterYi" : "Annie"), respawn);
        foreach (var n in BlueNames.Where(n => !dead.Contains(n))) Stage.Hurt(s.C(n), hp);
    }

    private static IEnumerable<Branch> CloseBranches()
    {
        string[] three = ["Maokai", "MasterYi", "Lux"];
        yield return new("CP6", "a", Kind.Behavior, "30 s of death time, wave at the inhibitor: take it, or the Nexus", s =>
        {
            AfterFight(s, 0.8f, three);
            s.Fell(Red, Mid, 1);
            var inhib = Inhibitor.GetInhibitor(Red, Mid);
            s.Watch(inhib);
            var back = Vector2.Normalize(Stage.P(Mid, 0.5f) - inhib.Position);
            for (int i = 0; i < 5; i++) s.Put(s.C(BlueNames[i]), inhib.Position + back * (1600 + 100 * i), 0.8f, 1f);
            foreach (var n in new[] { "MissFortune", "Leona" }) s.Put(s.C(n), s.C(n).GetSpawnPosition(), 1f, 1f);
            s.W.SpawnWave(Blue, Mid, inhib.Position + back * 700, 4, 4);
            s.Run(30f);
            return (inhib.Stats.IsDead && s.Deaths(Blue) <= 2, $"inhibitor down={inhib.Stats.IsDead}, damage by us={HitOn(s, inhib, Blue):P0}, our deaths={s.Deaths(Blue)}, Nexus={Stage.Hp(Nexus.GetNexus(Red)):P0}");
        });
        yield return new("CP6", "b", Kind.Behavior, "all of us low, no wave: reset, no lone bot stays", s =>
        {
            AfterFight(s, 0.28f, three, minions: false);
            for (int i = 0; i < 5; i++) s.Put(s.C(BlueNames[i]), Stage.P(Mid, 0.62f) + new Vector2(140 * i, -120 * i), 0.28f, 0.4f);
            foreach (var n in new[] { "MissFortune", "Leona" }) s.Put(s.C(n), s.C(n).GetSpawnPosition(), 1f, 1f);
            s.Run(25f);
            int stay = Stage.Champions.Count(c => c.Team == Blue && !c.Stats.IsDead && Vector2.Distance(c.Position, c.GetSpawnPosition()) > 2500
                && !GenericBot.Support.IsChampionRecalling(c) && Stage.On(Mid, c.Position).Share > 0.5f);
            return (stay == 0 && s.Deaths(Blue) == 0, $"still out there={stay}, home or recalling={Stage.Champions.Count(c => c.Team == Blue) - stay}, our deaths={s.Deaths(Blue)}");
        });
        yield return new("CP6", "c", Kind.Behavior, "Baron up: take it, or turn on whoever comes", s =>
        {
            AfterFight(s, 0.85f, three, respawn: 45, baron: 3);
            var pit = Stage.Pit("Baron");
            for (int i = 0; i < 5; i++) s.Put(s.C(BlueNames[i]), pit + new Vector2(700 + 130 * i, -900), 0.85f, 1f);
            foreach (var n in new[] { "MissFortune", "Leona" }) s.Put(s.C(n), Stage.P(Mid, 0.75f), 1f, 1f);
            var baron = WaitFor(s, "Baron", 25);
            for (int i = 0; i < 5; i++) s.Put(s.C(BlueNames[i]), pit + new Vector2(700 + 130 * i, -900), 0.85f, 1f);
            foreach (var n in three) if (s.C(n).Stats.IsDead) s.C(n).Stats.RespawnTimer = 40_000;
            s.Run(45f);
            float hit = baron is null ? 0 : HitOn(s, baron, Blue);
            return ((hit > 0.5f || s.Deaths(Red) >= 5) && s.Deaths(Blue) <= 2, $"Baron damage by us={hit:P0}, dead={baron?.Stats.IsDead}, their deaths={s.Deaths(Red)}, ours={s.Deaths(Blue)}");
        });
        yield return new("CP6", "d", Kind.Behavior, "fight in our jungle, waves far: nearest objective, no long walk", s =>
        {
            AfterFight(s, 0.8f, three, dragon: 3, respawn: 45);
            var pit = Stage.Pit("Dragon");
            var dragon = WaitFor(s, "Dragon", 25);
            for (int i = 0; i < 5; i++) s.Put(s.C(BlueNames[i]), pit + new Vector2(-2000 - 120 * i, -300), 0.8f, 1f);
            foreach (var n in three) if (s.C(n).Stats.IsDead) s.C(n).Stats.RespawnTimer = 40_000;
            s.Run(35f);
            float hit = dragon is null ? 0 : HitOn(s, dragon, Blue);
            return (hit > 0.4f, $"Dragon damage by us={hit:P0}, dead={dragon?.Stats.IsDead}, deaths us/them={s.Deaths(Blue)}/{s.Deaths(Red)}");
        });
        yield return new("CP6", "e", Kind.Behavior, "we lost, two of us alive: defend, no 2v5", s =>
        {
            AfterFight(s, 0.7f, ["Malphite", "Rammus", "Janna"], respawn: 30);
            foreach (var n in new[] { "Annie", "Caitlyn" }) s.Put(s.C(n), Stage.P(Mid, 0.36f), 0.7f, 1f);
            for (int i = 0; i < 5; i++) s.Put(s.C(RedNames[i]), Stage.P(Mid, 0.52f) + new Vector2(120 * i, -100 * i), 0.8f, 1f);
            s.Wave(Red, Mid, 0.45f, 4, 4);
            s.Run(25f);
            return (s.Deaths(Blue) == 3, $"extra deaths={s.Deaths(Blue) - 3}, theirs={s.Deaths(Red)}, turrets lost={TurretsLost(Blue) - 3}");
        });
    }
}
