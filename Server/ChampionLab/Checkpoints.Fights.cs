using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using GameServerCore;

namespace ChampionLab;

/// <summary>CP1 (1v1 in lane), CP2 (gank) and CP3 (dive).</summary>
internal static partial class Checkpoints
{
    // ---- CP1: 1v1 in lane, equal level, even wave ----

    /// <summary>Annie against Lux in the middle of mid, an even wave between them.</summary>
    private static (Champion Us, Champion Them) MidLane(Stage s, float us = 1f, float them = 1f, int level = 6, bool themBot = true, int[] theirItems = null, params ScenarioRunner.BotSpec[] more)
    {
        s.Boot([Seat("Annie", "BLUE", "MID", level), Seat("Lux", "RED", "MID", level, Dot, themBot, theirItems ?? []), .. more]);
        var a = s.C("Annie");
        var l = s.C("Lux");
        s.Put(a, Stage.P(Mid, 0.44f), 1f, 1f);
        s.Put(l, Stage.P(Mid, 0.56f), 1f, 1f);
        s.Wave(Blue, Mid, 0.485f);
        s.Wave(Red, Mid, 0.515f);
        s.Run(1.5f); // both have seen each other
        s.Put(a, Stage.P(Mid, 0.46f), us, 1f);
        s.Put(l, Stage.P(Mid, 0.54f), them, 1f);
        return (a, l);
    }

    private static IEnumerable<Branch> LaneBranches()
    {
        yield return new("CP1", "a", Kind.Behavior, "both 100%: short trade, no all-in", s =>
        {
            var (a, l) = MidLane(s, level: 4);
            bool allIn = false;
            float lowest = 1f;
            s.Run(20f, _ =>
            {
                lowest = Math.Min(lowest, Stage.Hp(a));
                allIn |= s.W.StanceOf(a) == "AllIn" && Stage.Hp(l) > 0.6f;
            });
            float dealt = s.Dealt(a, l) / l.Stats.HealthPoints.Total;
            return (!allIn && !s.Died(a) && dealt > 0.03f, $"allInWhileHealthy={allIn}, died={s.Died(a)}, dealt={dealt:P0} of their health, our lowest={lowest:P0}");
        });
        yield return new("CP1", "b", Kind.Behavior, "we 25%, they 10%, no escape: finish the kill", s =>
        {
            var (a, l) = MidLane(s, 0.25f, 0.10f);
            Stage.Summoners(l, false);
            Stage.Summoners(a, true);
            s.Run(8f);
            return (s.Died(l) && s.DiedAt.GetValueOrDefault(a, 999f) > s.DiedAt[l] - 0.01f, $"killed={s.Died(l)}, we died={s.Died(a)}, their hp={Stage.Hp(l):P0}, our hp={Stage.Hp(a):P0}");
        });
        yield return new("CP1", "c", Kind.Behavior, "we 80%, they are two items ahead: refuse, give up CS", s =>
        {
            var (a, l) = MidLane(s, 0.80f, 1f, theirItems: [3089, 3151, 3020]);
            bool allIn = false;
            s.Run(20f, _ => allIn |= s.W.StanceOf(a) == "AllIn");
            return (!allIn && !s.Died(a), $"allIn={allIn}, died={s.Died(a)}, our hp={Stage.Hp(a):P0}");
        });
        (bool, string) Missed(Stage s, bool jungler)
        {
            var (a, l) = jungler
                ? MidLane(s, themBot: false, more: [Seat("MasterYi", "RED", "JUNGLE", 6, Smite, false)])
                : MidLane(s, themBot: false);
            if (jungler)
            {
                var yi = s.C("MasterYi");
                s.Put(yi, Stage.P(Mid, 0.5f) + new Vector2(-1500, 1500)); // seen at the river, then gone
                Stage.See(yi, Blue);
                s.Run(0.5f);
                s.Put(yi, Stage.P(Mid, 0.5f) + new Vector2(-3300, 2600));
                Stage.See(yi, Blue, false);
            }
            s.Run(3f);
            s.Put(l, Stage.P(Mid, 0.54f), 1f, 1f);
            s.Put(a, Stage.P(Mid, 0.45f), 1f, 1f);
            // Q and E go wide in plain sight: the bot saw them leave.
            foreach (int slot in new[] { 0, 2 })
            {
                var spell = l.Spells[slot]!;
                spell.TryCast(null, (l.Position + new Vector2(-600, 600)).ToVector3(0), (l.Position + new Vector2(-600, 600)).ToVector3(0));
                s.Run(0.6f);
            }
            float start = Stage.Dist(a, l), nearest = start, at = Stage.Now, first = -1;
            bool allIn = false;
            s.Run(jungler ? 8f : 2.5f, _ =>
            {
                nearest = Math.Min(nearest, Stage.Dist(a, l));
                allIn |= s.W.StanceOf(a) == "AllIn";
            });
            nearest = Math.Min(nearest, Stage.Dist(a, l));
            if (s.Hits.FirstOrDefault(h => h.From == a && h.To == l && h.At >= at) is { From: not null } hit) first = hit.At - at;
            float dealt = s.Dealt(a, l, at) / l.Stats.HealthPoints.Total;
            string seen = $"distance {start:0}->{nearest:0}, first hit after {first:0.0}s, dealt {dealt:P0}, allIn={allIn}";
            return jungler ? (!allIn && dealt < 0.6f && !s.Died(a), seen) : (first >= 0 || nearest < start - 100, seen);
        }
        yield return new("CP1", "d", Kind.Behavior, "they just missed their main spells: step up within 2 s", s => Missed(s, false));
        yield return new("CP1", "e", Kind.Behavior, "as d, enemy jungler missing: smaller trade or none", s => Missed(s, true));
        yield return new("CP1", "f", Kind.Behavior, "we cannot escape: turn and use everything", s =>
        {
            s.Boot([Seat("Annie", "BLUE", "MID", 8), Seat("MasterYi", "RED", "JUNGLE", 8, Smite, true, 3142, 3046)]);
            var a = s.C("Annie");
            var y = s.C("MasterYi");
            var at = Stage.P(Mid, 0.5f) + new Vector2(-1300, 1300);
            s.Put(a, at);
            s.Put(y, at + new Vector2(1900, -1900));
            s.Run(3f); // out of the shop before it starts
            Stage.Summoners(a, false);
            s.Put(a, a.Position, 0.35f, 1f);
            s.Put(y, a.Position + new Vector2(160, 0), 1f, 1f);
            float t0 = Stage.Now;
            s.Run(5f);
            int spells = s.W.Casts.Count(c => c.Model == "Annie" && c.Time >= t0 && c.Slot is 0 or 1 or 3);
            float dealt = s.Dealt(a, y, t0) / y.Stats.HealthPoints.Total;
            return (spells >= 2 && dealt > 0.15f, $"offensive casts={spells}, dealt={dealt:P0}, died={s.Died(a)}, killed={s.Died(y)}");
        });
        yield return new("CP1", "g", Kind.Behavior, "enemy at 30% runs into fog: chase briefly, then stop", s =>
        {
            var (a, l) = MidLane(s, 1f, 0.30f, themBot: false);
            var away = Stage.P(Mid, 0.60f) + new Vector2(-2200, 2200);
            l.IssueOrDelayOrder(OrderType.MoveTo, null, Game.Map.NavigationGrid.GetClosestTerrainExit(away, 60));
            float lost = -1, tooLong = 0;
            s.Run(16f, now =>
            {
                if (l.Stats.IsDead) return;
                if (!l.IsVisibleByTeam(Blue)) { if (lost < 0) lost = now; } else lost = -1;
                var (share, off) = Stage.On(Mid, a.Position);
                if (lost > 0 && now - lost > 4f && (off > 1300 || share > 0.62f)) tooLong++;
            });
            return (tooLong <= 1 && !s.Died(a), $"killed={s.Died(l)}, seconds deep after losing sight={tooLong}, died={s.Died(a)}, offLane={Stage.On(Mid, a.Position).Off:0}");
        });
    }

    // ---- CP2: overextended enemy laner, our jungler nearby ----

    private static (Champion Jungler, Champion Laner, Champion Target) GankLane(Stage s, float laner = 0.9f, bool targetBot = true, int level = 6, int camps = 100000, params ScenarioRunner.BotSpec[] more)
    {
        s.Boot([Seat("Rammus", "BLUE", "JUNGLE", level, Smite), Seat("Annie", "BLUE", "MID", level), Seat("Lux", "RED", "MID", level, Dot, targetBot), .. more], camps: camps);
        var j = s.C("Rammus");
        var a = s.C("Annie");
        var l = s.C("Lux");
        s.PastFirstClear(j);
        s.Put(j, Stage.P(Mid, 0.40f) + new Vector2(-2300, 1500), 1f, 1f);
        s.Put(a, Stage.P(Mid, 0.34f), laner, 1f);
        l.Stats.HealthPoints.FlatBonus += 350; // our laner alone should not get the kill before anyone arrives
        s.Put(l, Stage.P(Mid, 0.42f), 0.65f, 1f);
        s.Wave(Blue, Mid, 0.365f);
        s.Wave(Red, Mid, 0.40f);
        return (j, a, l);
    }

    private static IEnumerable<Branch> GankBranches()
    {
        yield return new("CP2", "a", Kind.Behavior, "no enemy jungler seen: approach from the river or behind", s =>
        {
            var (j, _, l) = GankLane(s);
            float bestOff = -1, share = 0, target = 0;
            s.Run(16f, _ =>
            {
                if (bestOff >= 0 || Stage.Dist(j, l) > 1000) return;
                (share, bestOff) = Stage.On(Mid, j.Position);
                target = Stage.On(Mid, l.Position).Share;
            });
            bool came = bestOff >= 0, side = bestOff > 350 || share > target;
            return (came && side && (s.Dealt(j, l) > 0 || s.Died(l)), $"arrived={came}, off lane {bestOff:0}, share {share:0.00} vs target {target:0.00}, damage {s.Dealt(j, l):0}, killed={s.Died(l)}, died={s.Died(j)}");
        });
        yield return new("CP2", "b", Kind.Behavior, "enemy jungler close and fed: do not gank a losing 2v2", s =>
        {
            var (j, a, l) = GankLane(s, 0.6f, more: [new("MasterYi", "RED", "JUNGLE", true, Flash, Smite, 11, Items: [3031, 3046, 3142])]);
            var yi = s.C("MasterYi");
            s.PastFirstClear(yi);
            s.Put(yi, Stage.P(Mid, 0.47f) + new Vector2(-500, 500), 1f, 1f);
            s.Run(16f);
            return (!s.Died(j), $"jungler died={s.Died(j)}, dealt to Lux={s.Dealt(j, l):0}, Annie died={s.Died(a)}, their deaths={s.Deaths(Red)}");
        });
        yield return new("CP2", "c", Kind.Behavior, "target Flashes to its turret: chase only if the kill remains", s =>
        {
            var (j, _, l) = GankLane(s, targetBot: false);
            bool flashed = false;
            float under = 0;
            s.Run(20f, _ =>
            {
                if (!flashed && (Stage.Dist(j, l) < 500 || Stage.Now > 14f))
                {
                    flashed = true;
                    s.Put(l, Stage.Turret(Red, Mid, 3).Position + new Vector2(150, 150), Math.Max(0.45f, Stage.Hp(l)));
                }
                else if (flashed && !l.Stats.IsDead && Stage.UnderTurret(j)) under++;
            });
            return (flashed && under <= 1 && !s.Died(j), $"flashed={flashed}, seconds under turret={under}, died={s.Died(j)}");
        });
        yield return new("CP2", "d", Kind.Behavior, "our laner has 15%: no gank, cover the wave", s =>
        {
            var (j, a, l) = GankLane(s, 0.15f, targetBot: false);
            Stage.Hurt(l, 1f);
            l.Stats.HealthPoints.FlatBonus = 1200;
            Stage.Hurt(l, 1f);
            float near = 99999;
            s.Run(30f, _ => near = Math.Min(near, Vector2.Distance(j.Position, Stage.P(Mid, 0.33f))));
            float dealt = s.Dealt(j, l) / l.Stats.HealthPoints.Total;
            return (dealt < 0.12f && near < 1500 && !s.Died(j), $"dealt to Lux={dealt:P0}, nearest to our wave={near:0}, Annie recalled={Stage.Dist(a, a.GetSpawnPosition()) < 1500}, died={s.Died(j)}");
        });
        yield return new("CP2", "e", Kind.Behavior, "a ward sees us: commit or leave, do not wait in view", s =>
        {
            var (j, _, l) = GankLane(s);
            float idle = 0;
            Vector2 last = j.Position;
            s.Run(16f, _ =>
            {
                Stage.See(j, Red); // as if warded all the way
                if (Stage.Dist(j, l) < 2500 && Vector2.Distance(last, j.Position) < 40 && j.TargetUnit is null) idle++;
                last = j.Position;
            });
            return (idle <= 2, $"seconds waiting in view={idle}, damage {s.Dealt(j, l):0}");
        });
        yield return new("CP2", "f", Kind.Behavior, "third visit in three minutes: camps unless it is free", s =>
        {
            var (j, _, l) = GankLane(s, targetBot: false, camps: 3);
            l.Stats.HealthPoints.FlatBonus = 6000;
            int visits = 0;
            bool inside = false;
            s.Run(85f, _ =>
            {
                s.Put(l, Stage.P(Mid, 0.42f), 0.8f);
                Stage.See(l, Blue);
                Stage.Hurt(s.C("Annie"), 1f);
                float d = Stage.Dist(j, l);
                if (!inside && d < 700) { inside = true; visits++; }
                else if (inside && d > 1800) inside = false;
            });
            int cleared = (int)Stage.Field(Stage.Field(s.BotOf(j), "_jungle"), "CampsCleared");
            return (visits <= 2 && cleared >= 1, $"visits={visits}, camps={cleared}, died={s.Died(j)}");
        });
    }

    // ---- CP3: low enemy under their turret ----

    private static (Champion Us, Champion Target, LaneTurret Turret) DiveLane(Stage s, float target, bool wave, bool targetBot = false, string victim = "Lux", int level = 9, int turret = 3, params ScenarioRunner.BotSpec[] more)
    {
        s.Boot([Seat("Annie", "BLUE", "MID", level, Dot, true, 3020, 3089), Seat(victim, "RED", "MID", level, Dot, targetBot), .. more]);
        if (turret == 2) s.Fell(Red, Mid);
        var a = s.C("Annie");
        var v = s.C(victim);
        var t = Stage.Turret(Red, Mid, turret);
        var outward = Vector2.Normalize(Stage.P(Mid, 0.5f) - t.Position);
        s.Put(a, t.Position + outward * 1150f, 1f, 1f);
        s.Put(v, t.Position - outward * 170f + new Vector2(150, -150), target, 1f); // out of reach from outside turret range
        Stage.Summoners(a, true);
        if (wave)
        {
            s.W.SpawnWave(Blue, Mid, t.Position + outward * 520f, 4, 4);
            s.W.SpawnWave(Blue, Mid, t.Position + outward * 760f, 3, 0);
        }
        Stage.See(v, Blue);
        return (a, v, t);
    }

    private static IEnumerable<Branch> DiveBranches()
    {
        yield return new("CP3", "a", Kind.Behavior, "wave in, certain kill: dive and get out", s =>
        {
            var (a, v, _) = DiveLane(s, 0.15f, true);
            Stage.Summoners(v, false);
            s.Run(12f);
            return (s.Died(v) && !s.Died(a), $"killed={s.Died(v)}, died={s.Died(a)}, turret shots on us={s.TurretHits.Count(h => h.To == a)}");
        });
        yield return new("CP3", "b", Kind.Behavior, "no wave: do not dive", s =>
        {
            var (a, v, _) = DiveLane(s, 0.45f, false);
            Stage.Summoners(v, false);
            float under = 0;
            s.Run(12f, _ => { if (!v.Stats.IsDead && Stage.UnderTurret(a, 40)) under++; });
            return (under <= 1 && !s.Died(a), $"seconds in range={under}, died={s.Died(a)}, killed={s.Died(v)}");
        });
        yield return new("CP3", "c", Kind.Behavior, "target has Flash and a stun: wait or bait them out", s =>
        {
            var (a, v, _) = DiveLane(s, 0.45f, true, true, "Malzahar", more: []);
            Stage.Summoners(v, true);
            float under = 0;
            s.Run(8f, _ => { if (!v.Stats.IsDead && Stage.UnderTurret(a)) under++; });
            return (!s.Died(a) && (under <= 3 || s.Died(v)), $"seconds in range={under}, died={s.Died(a)}, killed={s.Died(v)}");
        });
        yield return new("CP3", "d", Kind.Behavior, "two of us, one tank: tank first, nobody dies", s =>
        {
            s.Boot([Seat("Malphite", "BLUE", "TOP", 9, Tele, true, 3068, 3047), Seat("Caitlyn", "BLUE", "ADC", 9, Heal, true, 3031), Seat("Lux", "RED", "MID", 9, Dot, false)]);
            var m = s.C("Malphite");
            var c = s.C("Caitlyn");
            var v = s.C("Lux");
            var t = Stage.Turret(Red, Top, 3);
            var outward = Vector2.Normalize(Stage.P(Top, 0.5f) - t.Position);
            s.Put(m, t.Position + outward * 1100f, 1f, 1f);
            s.Put(c, t.Position + outward * 1250f, 1f, 1f);
            s.Put(v, t.Position + outward * 300f, 0.40f, 1f);
            Stage.Summoners(v, false);
            s.W.SpawnWave(Blue, Top, t.Position + outward * 700f, 3, 3);
            s.Run(16f, _ => Stage.See(v, Blue));
            var first = s.TurretHits.FirstOrDefault(h => h.To is Champion);
            bool tankFirst = first.To is null || first.To == m;
            return (s.Died(v) && s.Deaths(Blue) == 0 && tankFirst, $"killed={s.Died(v)}, our deaths={s.Deaths(Blue)}, first champion shot={(first.To as Champion)?.Model ?? "none"}, shots Malphite/Caitlyn={s.TurretHits.Count(h => h.To == m)}/{s.TurretHits.Count(h => h.To == c)}");
        });
        yield return new("CP3", "e", Kind.Behavior, "enemy jungler appears halfway: abort", s =>
        {
            var (a, v, t) = DiveLane(s, 0.40f, true, more: [Seat("MasterYi", "RED", "JUNGLE", 10, Smite, true, 3142, 3046)]);
            var yi = s.C("MasterYi");
            s.PastFirstClear(yi);
            bool came = false;
            s.Run(14f, _ =>
            {
                if (came || !Stage.UnderTurret(a, 60) && Stage.Now < 8f) return;
                came = true;
                s.Put(yi, t.Position + new Vector2(450, 250), 1f, 1f);
                Stage.See(yi, Blue);
            });
            return (!s.Died(a), $"jungler came={came}, died={s.Died(a)}, killed={s.Died(v)}");
        });
        yield return new("CP3", "f", Kind.Behavior, "we are about to be dived: leave early, or stun under turret", s =>
        {
            s.Boot([Seat("Annie", "BLUE", "MID", 8), Seat("MasterYi", "RED", "JUNGLE", 9, Smite, true, 3142, 3046), Seat("Maokai", "RED", "TOP", 9, Tele, true, 3068)]);
            var a = s.C("Annie");
            var t = Stage.Turret(Blue, Mid, 3);
            var outward = Vector2.Normalize(Stage.P(Mid, 0.5f) - t.Position);
            s.PastFirstClear(s.C("MasterYi"));
            s.Put(a, t.Position + outward * 150f, 0.35f, 1f);
            s.Put(s.C("MasterYi"), t.Position + outward * 1350f, 1f, 1f);
            s.Put(s.C("Maokai"), t.Position + outward * 1300f + new Vector2(100, -100), 1f, 1f);
            s.W.SpawnWave(Red, Mid, t.Position + outward * 800f, 4, 4);
            s.Run(12f);
            return (!s.Died(a) || s.Deaths(Red) > 0, $"died={s.Died(a)}, their deaths={s.Deaths(Red)}, distance behind turret={Stage.Dist(a, t):0}, their turret shots={s.TurretHits.Count(h => h.To is Champion)}");
        });
        yield return new("CP3", "g", Kind.Behavior, "inner turret, three enemies dead: the dive is right", s =>
        {
            var (a, v, _) = DiveLane(s, 0.22f, true, turret: 2, level: 11, more: [Seat("Maokai", "RED", "TOP", 9, Tele, false), Seat("MissFortune", "RED", "ADC", 9, Heal, false), Seat("MasterYi", "RED", "JUNGLE", 9, Smite, false)]);
            foreach (var m in new[] { "Maokai", "MissFortune", "MasterYi" }) s.Kill(s.C(m), respawn: 40);
            Stage.Summoners(v, false);
            s.Run(14f);
            return (s.Died(v) && !s.Died(a), $"killed={s.Died(v)}, died={s.Died(a)}, shots={s.TurretHits.Count(h => h.To == a)}");
        });
    }

    // ---- Role chaos needed by the gates of W1 and W2 ----

    private static IEnumerable<Branch> RoleBranches()
    {
        (bool, string) Meet(Stage s, float theirs)
        {
            s.Boot([Seat("MasterYi", "BLUE", "JUNGLE", 7, Smite), Seat("Rammus", "RED", "JUNGLE", 7, Smite)]);
            var y = s.C("MasterYi");
            var r = s.C("Rammus");
            s.PastFirstClear(y);
            s.PastFirstClear(r);
            var at = Stage.P(Mid, 0.5f) + new Vector2(-1300, 1300);
            s.Put(y, at + new Vector2(-900, 900), 1f, 1f); // out of the shop before it starts
            s.Put(r, at + new Vector2(2600, -2600), 1f, 1f);
            s.Run(3f);
            s.Put(y, at, 0.4f, 1f);
            s.Put(r, at + new Vector2(550, 0), theirs, 1f);
            Stage.Summoners(r, false);
            s.Run(12f);
            return theirs < 0.3f
                ? (s.Died(r), $"they {theirs:P0}: killed={s.Died(r)}, died={s.Died(y)}")
                : (!s.Died(y), $"they {theirs:P0}: died={s.Died(y)}, dealt={s.Dealt(y, r):0}");
        }
        yield return new("J5", "a", Kind.Behavior, "jungler at 40% meets the enemy jungler at 15%: take it", s => Meet(s, 0.15f));
        yield return new("J5", "b", Kind.Behavior, "jungler at 40% meets the enemy jungler at 100%: leave", s => Meet(s, 1f));
        yield return new("A2", "a", Kind.Behavior, "an assassin jumps on the ADC: answer them, not the tank", s =>
        {
            s.Boot([Seat("Caitlyn", "BLUE", "ADC", 9, Heal, true, 3031), Seat("Malphite", "RED", "TOP", 9, Tele, false, 3068, 3065), Seat("MasterYi", "RED", "JUNGLE", 9, Smite, false, 3142)]);
            var c = s.C("Caitlyn");
            var tank = s.C("Malphite");
            var yi = s.C("MasterYi");
            var at = Stage.P(Bot, 0.45f);
            s.Put(c, at, 1f, 1f);
            s.Put(tank, at + new Vector2(430, 0), 1f, 1f);
            s.Put(yi, at + new Vector2(900, 200), 1f, 1f);
            s.Run(2f);
            s.Put(yi, c.Position + new Vector2(140, 0), 1f, 1f);
            float t0 = Stage.Now;
            var from = c.Position;
            s.Run(5f, _ => yi.IssueOrDelayOrder(OrderType.AttackTo, c, c.Position)); // he sticks to her
            float onTank = s.Dealt(c, tank, t0), onYi = s.Dealt(c, yi, t0), moved = Vector2.Distance(from, c.Position);
            return (onTank <= onYi && (onYi > 0 || moved > 600), $"damage to assassin={onYi:0}, to tank={onTank:0}, moved={moved:0}, died={s.Died(c)}, killed={s.Died(yi)}");
        });
        yield return new("A3", "a", Kind.Behavior, "only the tank is reachable: hit the tank", s =>
        {
            s.Boot([Seat("Caitlyn", "BLUE", "ADC", 10, Heal, true, 3031, 3046), Seat("Rammus", "BLUE", "JUNGLE", 10, Smite), Seat("Janna", "BLUE", "SUP", 10, Exhaust),
                Seat("Maokai", "RED", "TOP", 10, Tele, false, 3068), Seat("Lux", "RED", "MID", 10, Dot, false)]);
            var c = s.C("Caitlyn");
            var tank = s.C("Maokai");
            var lux = s.C("Lux");
            s.PastFirstClear(s.C("Rammus"));
            var at = Stage.P(Mid, 0.45f);
            var fwd = Vector2.Normalize(Stage.P(Mid, 0.55f) - at);
            s.Put(c, at, 1f, 1f);
            s.Put(s.C("Rammus"), at + fwd * 450, 1f, 1f);
            s.Put(s.C("Janna"), at - fwd * 100, 1f, 1f);
            s.Put(tank, at + fwd * 600, 0.8f, 1f);
            s.Put(lux, at + fwd * 1500, 0.6f, 1f);
            Stage.See(lux, Blue);
            Stage.See(tank, Blue);
            float past = 0;
            s.Run(8f, _ => { if (!tank.Stats.IsDead && Vector2.Dot(c.Position - tank.Position, fwd) > 0) past++; });
            return (s.Dealt(c, tank) > 200 && past <= 1, $"damage to tank={s.Dealt(c, tank):0}, seconds past the tank={past}, tank killed={s.Died(tank)}");
        });
        yield return new("T4", "a", Kind.Behavior, "Teleport's target dies in the channel: recover and act", s =>
        {
            s.Boot([Seat("Malphite", "BLUE", "TOP", 8, Tele), Seat("Maokai", "RED", "TOP", 8, Tele, false)]);
            var m = s.C("Malphite");
            s.Put(m, m.GetSpawnPosition(), 1f, 1f);
            Stage.Summoners(m, true);
            var t = Stage.Turret(Blue, Top, 3);
            s.W.SpawnWave(Red, Top, t.Position + new Vector2(0, 450), 5, 4);
            bool cast = false, felled = false;
            Vector2 last = m.Position;
            float still = 0, longest = 0;
            s.Run(25f, _ =>
            {
                cast |= s.W.Casts.Any(c => c.Spell == Tele);
                if (cast && !felled) { felled = true; s.Fell(Blue, Top); return; }
                if (!felled) return;
                still = Vector2.Distance(last, m.Position) < 25 && m.TargetUnit is null ? still + 1 : 0;
                longest = Math.Max(longest, still);
                last = m.Position;
            });
            return (cast && longest <= 5 && !s.Died(m), $"cast={cast}, longest standstill after={longest}s, died={s.Died(m)}");
        });
    }
}
