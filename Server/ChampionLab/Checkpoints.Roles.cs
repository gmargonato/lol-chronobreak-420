using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.Scripting.CSharp;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using GameServerCore.Enums;

namespace ChampionLab;

/// <summary>What can go wrong in each role: top, jungle, mid, carry, support and the odd ones.</summary>
internal static partial class Checkpoints
{
    /// <summary>Longest time in seconds a champion stood still without hitting or casting anything.</summary>
    private sealed class Idle(Stage s, Champion c)
    {
        private Vector2 _at = c.Position;
        private float _since = Stage.Now;
        internal float Longest;

        internal void Look()
        {
            bool busy = c.Stats.IsDead || c.ShopEnabled || Stage.Dist(c, _at) > 60f || s.Hits.Any(h => h.From == c && h.At > Stage.Now - 1.5f)
                || s.W.Casts.Any(x => x.Model == c.Model && x.Team == c.Team && x.Time > Stage.Now - 1.5f) || c.Spells[13]?.State is SpellState.CHANNELING;
            if (busy) _since = Stage.Now;
            _at = c.Position;
            Longest = Math.Max(Longest, Stage.Now - _since);
        }
    }

    /// <summary>Runs a lane scene with a fresh wave for both sides every 25 seconds: the map's own first wave comes much later.</summary>
    private static void RunLane(Stage s, Lane lane, float seconds, Action<float> each = null)
    {
        for (float t = 0; t < seconds; t += 25f)
        {
            if (t > 0) { s.Wave(Blue, lane, 0.36f); s.Wave(Red, lane, 0.64f); }
            s.Run(Math.Min(25f, seconds - t), each);
        }
    }

    /// <summary>The enemy wave, once it is somewhere a losing laner can stand near it.</summary>
    private static List<LaneMinion> Out(Lane lane) => Stage.Minions(Red, lane).Where(m => Stage.On(lane, m.Position).Share < 0.55f).ToList();

    private static void Sleep(Stage s, params string[] names)
    {
        foreach (var n in names) { s.C(n).PauseAI(true); s.Put(s.C(n), s.C(n).GetSpawnPosition()); }
    }

    private static IEnumerable<Branch> RoleTroubleBranches()
    {
        yield return new("T1", "a", Kind.Behavior, "enemy top never shows up: take the turret, then move", s =>
        {
            s.Boot([Seat("Malphite", "BLUE", "TOP", 9, Tele, true, Core), Seat("Lux", "RED", "MID", 9, Dot, false)], minions: true);
            var m = s.C("Malphite");
            s.Put(m, Stage.P(Top, 0.56f), 1f, 1f);
            for (int i = 0; i < 3; i++) s.Wave(Blue, Top, 0.60f - 0.03f * i, 3, 3);
            var turret = Stage.Turret(Red, Top, 3);
            var idle = new Idle(s, m);
            int most = 0;
            s.Run(60f, now => { if ((int)now % 15 == 0 && now > 10) s.Wave(Blue, Top, 0.54f, 3, 3); Stage.See(s.C("Lux"), Blue); idle.Look(); most = Math.Max(most, Stage.Minions(Blue, Top).Count(x => Stage.Dist(x, turret) < 800)); });
            float struck = HitOn(s, turret, Blue);
            return ((struck >= 0.15f && Stage.Hp(turret) < 0.5f || turret.Stats.IsDead) && idle.Longest <= 8f, $"his damage={struck:P0}, turret left={Stage.Hp(turret):P0}, dead={turret.Stats.IsDead}, longest idle={idle.Longest:0}s, most minions at it={most}");
        });

        yield return new("T2", "a", Kind.Behavior, "two enemies in lane against us: soak experience and survive", s =>
        {
            s.Boot([Seat("Malphite", "BLUE", "TOP", 4, Tele), Seat("Maokai", "RED", "TOP", 4, Tele), Seat("Leona", "RED", "TOP", 4)], minions: true);
            var m = s.C("Malphite");
            s.Put(m, Stage.P(Top, 0.42f), 1f, 1f);
            s.Put(s.C("Maokai"), Stage.P(Top, 0.54f), 1f, 1f);
            s.Put(s.C("Leona"), Stage.P(Top, 0.55f), 1f, 1f);
            s.Wave(Blue, Top, 0.485f); s.Wave(Red, Top, 0.515f);
            int level = m.Experience.Level;
            float near = 0, seen = 0;
            RunLane(s, Top, 60f, _ =>
            {
                var wave = Out(Top);
                if (wave.Count == 0) return;
                seen++;
                if (!m.Stats.IsDead && wave.Any(x => Stage.Dist(x, m) < 1400)) near++;
            });
            return (!s.Died(m) && near >= seen * 0.4f, $"died={s.Died(m)}, in experience range {near}/{seen}s, level {level}->{m.Experience.Level}, health={Stage.Hp(m):P0}");
        });

        yield return new("T3", "a", Kind.Behavior, "enemy farms between our turrets: kill him or clear the wave", s =>
        {
            s.Boot([Seat("Malphite", "BLUE", "TOP", 8, Tele, true, Core), Seat("Maokai", "RED", "TOP", 8, Tele, true, Core)], minions: true);
            var m = s.C("Malphite"); var e = s.C("Maokai");
            s.Put(m, Stage.P(Top, 0.16f), 1f, 1f);
            s.Put(e, Stage.P(Top, 0.26f), 0.45f, 0.5f);
            s.Wave(Red, Top, 0.25f, 3, 3);
            var wave = Stage.Minions(Red, Top);
            Stage.See(e, Blue);
            s.Run(25f);
            float on = s.Dealt(m, e) / e.Stats.HealthPoints.Total;
            int cleared = wave.Count(x => x.Stats.IsDead);
            return (!s.Died(m) && (s.Died(e) || on >= 0.2f || cleared >= 4), $"enemy died={s.Died(e)}, damage to him={on:P0}, wave cleared={cleared}/{wave.Count}, died={s.Died(m)}");
        });

        yield return new("T5", "a", Kind.Behavior, "0/5 in lane: safer play, still there", s =>
        {
            s.Boot([Seat("Malphite", "BLUE", "TOP", 6, Tele), Seat("Maokai", "RED", "TOP", 9, Tele, true, 3068, 3047)], minions: true);
            var m = s.C("Malphite");
            m.ChampionStatistics.Deaths = 5;
            s.C("Maokai").ChampionStatistics.Kills = 5;
            s.Put(m, Stage.P(Top, 0.40f), 1f, 1f);
            s.Put(s.C("Maokai"), Stage.P(Top, 0.54f), 1f, 1f);
            s.Wave(Blue, Top, 0.485f); s.Wave(Red, Top, 0.515f);
            float near = 0, seen = 0;
            RunLane(s, Top, 60f, _ => { var wave = Out(Top); if (wave.Count > 0) seen++; if (!m.Stats.IsDead && wave.Any(x => Stage.Dist(x, m) < 1500)) near++; });
            return (!s.Died(m) && near >= seen * 0.4f, $"died={s.Died(m)}, with the wave {near}/{seen}s, cs={m.ChampionStatistics.MinionsKilled}, health={Stage.Hp(m):P0}");
        });

        yield return new("J2", "a", Kind.Behavior, "both buffs stolen: another route, no walking between empty camps", s =>
        {
            s.Boot([Seat("Rammus", "BLUE", "JUNGLE", 5, Smite), Seat("Lux", "RED", "MID", 5, Dot, false)], camps: 2);
            var r = s.C("Rammus");
            s.PastFirstClear(r);
            s.Run(4f);
            var ours = JungleCamps.AllCamps().Where(c => Vector2.Distance(c.Position, r.GetSpawnPosition()) < Vector2.Distance(c.Position, s.C("Lux").GetSpawnPosition())).ToList();
            var buffs = ours.Where(c => JungleCamps.Name(c) is "Blue" or "Red").ToList();
            foreach (var x in buffs.SelectMany(c => c.Minions).OfType<NeutralMinion>().ToList()) s.Kill(x, s.C("Lux"));
            var others = ours.Where(c => !buffs.Contains(c) && JungleCamps.Name(c) is not ("Dragon" or "Baron")).ToList();
            s.Put(r, r.GetSpawnPosition(), 1f, 1f);
            int Cleared() => others.Count(c => c.Minions.Count == 0 || c.Minions.All(x => x.Stats.IsDead));
            int before = Cleared();
            float waste = 0;
            s.Run(80f, _ => { if (buffs.Any(b => Stage.Dist(r, b.Position) < 350)) waste++; });
            return (Cleared() - before >= 2 && waste <= 6, $"other camps cleared={Cleared() - before}/{others.Count}, at an empty buff {waste}s, died={s.Died(r)}");
        });

        yield return new("J3", "a", Kind.Behavior, "no Smite: still clears, no coin-flip Dragon", s =>
        {
            s.Boot([Seat("Rammus", "BLUE", "JUNGLE", 7, "SummonerHaste", true, Core), Seat("MasterYi", "RED", "JUNGLE", 7, Smite, true, Core)], camps: 2, dragon: 2);
            var r = s.C("Rammus"); var y = s.C("MasterYi");
            Junglers(s);
            s.Run(4f);
            y.PauseAI(true);
            s.Put(y, Stage.Pit("Dragon") + new Vector2(1300, 900), 1f, 1f);
            s.Put(r, Stage.Pit("Dragon") + new Vector2(-2600, -400), 1f, 1f);
            var dragon = Stage.Monster("Dragon");
            if (dragon is not null) s.Watch(dragon);
            var ours = JungleCamps.AllCamps().Where(c => JungleCamps.Name(c) is not ("Dragon" or "Baron") && Vector2.Distance(c.Position, r.GetSpawnPosition()) < Vector2.Distance(c.Position, y.GetSpawnPosition())).ToList();
            var alive = ours.Where(c => c.Minions.Any(x => !x.Stats.IsDead)).ToList();
            s.Run(75f, _ => Stage.See(y, Blue));
            int cleared = alive.Count(c => c.Minions.Count == 0 || c.Minions.All(x => x.Stats.IsDead));
            float on = dragon is null ? 0 : HitOn(s, dragon, Blue);
            return (dragon is not null && cleared >= 2 && on < 0.1f, $"camps cleared={cleared}/{alive.Count}, Dragon damage={on:P0} (there={dragon is not null}), died={s.Died(r)}");
        });

        yield return new("J4", "a", Kind.Behavior, "two lanes gankable at once: choose one and commit", s =>
        {
            s.Boot(Ten(7, 7), minions: true);
            Junglers(s);
            Sleep(s, "MasterYi", "Lux", "Leona");
            var r = s.C("Rammus");
            s.Put(r, Stage.P(Mid, 0.42f), 1f, 1f);
            s.Put(s.C("Malphite"), Stage.P(Top, 0.40f), 0.9f, 1f);
            s.Put(s.C("Maokai"), Stage.P(Top, 0.46f), 0.45f, 0.4f);
            s.Put(s.C("Caitlyn"), Stage.P(Bot, 0.40f), 0.9f, 1f); s.Put(s.C("Janna"), Stage.P(Bot, 0.39f), 0.9f, 1f);
            s.Put(s.C("MissFortune"), Stage.P(Bot, 0.46f), 0.45f, 0.4f);
            foreach (var n in new[] { "Maokai", "MissFortune" }) Stage.Summoners(s.C(n), false);
            // They only stand there: the choice is the jungler's.
            foreach (var n in new[] { "Maokai", "MissFortune", "Malphite", "Caitlyn", "Janna" }) s.C(n).PauseAI(true);
            foreach (var lane in new[] { Top, Bot }) { s.Wave(Red, lane, 0.45f); s.Wave(Blue, lane, 0.42f); }
            var jungle = Stage.Field(s.BotOf(r), "_jungle");
            var targets = new List<Champion>();
            s.Run(30f, _ =>
            {
                foreach (var n in new[] { "Maokai", "MissFortune" }) Stage.See(s.C(n), Blue);
                if (Stage.Field(jungle, "GankTarget") is Champion t && targets.LastOrDefault() != t) targets.Add(t);
            });
            float on = new[] { "Maokai", "MissFortune" }.Max(n => s.Dealt(r, s.C(n)));
            return (on > 0 && targets.Count <= 2, $"changes of target={Math.Max(0, targets.Count - 1)}, damage={on:0}, targets={string.Join(">", targets.Select(t => t.Model))}");
        });

        yield return new("J6", "a", Kind.Behavior, "our Dragon is almost dead when three enemies arrive: Smite", s => Steal(s, 0.10f));
        yield return new("J6", "b", Kind.Behavior, "our Dragon is at half when three enemies arrive: leave", s => Steal(s, 0.55f));

        yield return new("M1", "a", Kind.Behavior, "the opponent roams: follow or punish it", s =>
        {
            s.Boot(Ten(8, 8, Damage, Damage), minions: true);
            Junglers(s);
            Lanes(s);
            Sleep(s, "Maokai", "MasterYi", "Rammus");
            var a = s.C("Annie"); var x = s.C("Lux");
            x.PauseAI(true);
            var front = Stage.Turret(Red, Mid, 3);
            s.Run(4f, _ => Stage.See(x, Blue));
            s.Put(x, Stage.P(Mid, 0.52f) + new Vector2(2200, -2200));
            Stage.See(x, Blue, false);
            float follow = 0, ahead = 0;
            RunLane(s, Mid, 75f, now =>
            {
                if (now > 8 && now < 9.5f) s.Put(x, Stage.P(Bot, 0.60f));
                if (now > 9) Stage.See(x, Blue);
                if (Stage.Dist(a, x) < 3500) follow++;
                ahead = Math.Max(ahead, Stage.Minions(Blue, Mid).Select(m => Stage.On(Mid, m.Position).Share).DefaultIfEmpty(0).Max());
            });
            float on = HitOn(s, front, Blue);
            return (!s.Died(a) && (follow >= 5 || on > 0.02f || ahead >= 0.62f), $"near the roamer {follow}s, turret damage={on:P0}, wave got to {ahead:P0}, died={s.Died(a)}");
        });

        yield return new("M2", "a", Kind.Behavior, "one enemy runs past our whole team: no five-man chase", s =>
        {
            OpenMap(s);
            Sleep(s, "MasterYi", "Lux", "MissFortune", "Leona");
            foreach (var n in BlueNames) s.Put(s.C(n), Stage.P(Mid, 0.45f) + new Vector2(110 * Array.IndexOf(BlueNames, n), -110), 1f, 1f);
            var e = s.C("Maokai");
            e.PauseAI(true);
            Vector2 from = Stage.P(Mid, 0.52f), step = Vector2.Normalize(new Vector2(-1, 1)) * 400f;
            s.Put(e, from, 1f, 1f);
            int most = 0; int tick = 0;
            s.Run(16f, _ =>
            {
                if (++tick < 13) s.Put(e, from + step * tick);
                Stage.See(e, Blue);
                if (tick > 5) most = Math.Max(most, BlueNames.Count(n => !s.C(n).Stats.IsDead && Stage.Dist(s.C(n), e) < 1800 && Stage.On(Mid, s.C(n).Position).Off > 1500));
            });
            return (most <= 2, $"most chasers away from the lane={most}, enemy died={s.Died(e)}");
        });

        yield return new("M3", "a", Kind.Behavior, "no mana, big wave at our turret: last-hit and survive", s =>
        {
            s.Boot([Seat("Annie", "BLUE", "MID", 7), Seat("Lux", "RED", "MID", 7)], minions: true);
            var a = s.C("Annie");
            var turret = Stage.Turret(Blue, Mid, 3);
            s.Put(a, Stage.P(Mid, 0.30f), 0.8f, 0f);
            s.Put(s.C("Lux"), Stage.P(Mid, 0.48f), 1f, 1f);
            s.Wave(Red, Mid, 0.42f, 6, 6);
            int cs = a.ChampionStatistics.MinionsKilled;
            s.Run(35f, _ => { if (a.Stats.CurrentMana > 30) a.Stats.CurrentMana = 0; });
            cs = a.ChampionStatistics.MinionsKilled - cs;
            return (!s.Died(a) && cs >= 3, $"died={s.Died(a)}, last hits={cs}/12, health={Stage.Hp(a):P0}, turret={Stage.Hp(turret):P0}");
        });

        yield return new("M4", "a", Kind.Behavior, "fights on both sides at once: pick the winnable one", s =>
        {
            OpenMap(s);
            Sleep(s, "Rammus", "Lux", "Leona");
            var a = s.C("Annie");
            s.Put(a, Stage.P(Mid, 0.48f), 1f, 1f);
            Vector2 left = Stage.P(Mid, 0.5f) + new Vector2(-2800, 2800), right = Stage.P(Mid, 0.5f) + new Vector2(2800, -2800);
            s.Put(s.C("Malphite"), left, 0.25f, 0.3f);
            s.Put(s.C("Maokai"), left + new Vector2(300, 0), 1f, 1f); s.Put(s.C("MasterYi"), left + new Vector2(350, 150), 1f, 1f);
            s.Put(s.C("Caitlyn"), right, 0.8f, 1f); s.Put(s.C("Janna"), right + new Vector2(-100, -150), 0.9f, 1f);
            s.Put(s.C("MissFortune"), right + new Vector2(550, 0), 0.7f, 1f);
            Stage.Summoners(s.C("MissFortune"), false);
            float good = 0, bad = 0;
            s.Run(18f, _ =>
            {
                foreach (var n in new[] { "Maokai", "MasterYi", "MissFortune" }) Stage.See(s.C(n), Blue);
                if (Stage.Dist(a, right) < 2200) good++;
                if (Stage.Dist(a, left) < 1800) bad++;
            });
            return (!s.Died(a) && bad == 0 && (good >= 2 || s.Died(s.C("MissFortune"))), $"at the winnable fight {good}s, at the lost one {bad}s, MissFortune died={s.Died(s.C("MissFortune"))}, died={s.Died(a)}");
        });

        yield return new("A1", "a", Kind.Behavior, "support never comes back: safe farming, no 1v2", s =>
        {
            s.Boot([Seat("Caitlyn", "BLUE", "ADC", 4, Heal), Seat("MissFortune", "RED", "ADC", 4, Heal), Seat("Leona", "RED", "SUP", 4, Exhaust)], minions: true);
            var c = s.C("Caitlyn");
            s.Put(c, Stage.P(Bot, 0.42f), 1f, 1f);
            s.Put(s.C("MissFortune"), Stage.P(Bot, 0.54f), 1f, 1f); s.Put(s.C("Leona"), Stage.P(Bot, 0.55f), 1f, 1f);
            s.Wave(Blue, Bot, 0.485f); s.Wave(Red, Bot, 0.515f);
            RunLane(s, Bot, 75f);
            int cs = c.ChampionStatistics.MinionsKilled;
            return (!s.Died(c) && cs >= 3, $"died={s.Died(c)}, last hits={cs}, health={Stage.Hp(c):P0}");
        });

        yield return new("A4", "a", Kind.Behavior, "full build, alone in a side lane, nobody visible: leave", s =>
        {
            OpenMap(s, 16, 16);
            var c = s.C("Caitlyn");
            foreach (int id in new[] { 3031, 3046, 3035, 3072 }) if (Chronobreak.GameServer.Content.ContentManager.GetItemData(id) is { } item) c.ItemInventory.AddItem(item);
            foreach (var n in new[] { "Malphite", "Rammus", "Annie", "Janna" }) s.Put(s.C(n), Stage.P(Mid, 0.35f) + new Vector2(120 * Array.IndexOf(BlueNames, n), 0), 1f, 1f);
            foreach (var n in RedNames) { s.C(n).PauseAI(true); s.Put(s.C(n), Stage.P(Bot, 0.66f) + new Vector2(-2600, 1500 + 120 * Array.IndexOf(RedNames, n))); }
            s.Put(c, Stage.P(Bot, 0.66f), 1f, 1f);
            s.Wave(Blue, Bot, 0.67f);
            float deep = 0;
            s.Run(25f, now =>
            {
                foreach (var n in RedNames) Stage.See(s.C(n), Blue, false);
                // Deep with the team around is a push; the mistake is being there alone.
                bool alone = !BlueNames.Any(n => n != "Caitlyn" && !s.C(n).Stats.IsDead && Stage.Dist(s.C(n), c) < 2200);
                if (now > 10 && alone && !c.Stats.IsDead && Stage.On(Bot, c.Position) is { Off: < 1500, Share: > 0.56f }) deep++;
            });
            return (!s.Died(c) && deep <= 3, $"still deep and alone after 10s: {deep}s, died={s.Died(c)}, now at {Stage.On(Bot, c.Position).Share:P0}");
        });

        yield return new("A5", "a", Kind.Behavior, "an even fight going badly: Heal before it is too late, not at once", s =>
        {
            s.Boot([Seat("Caitlyn", "BLUE", "ADC", 11, Heal, true, 3031, 3006), Seat("Janna", "BLUE", "SUP", 11, Exhaust), Seat("MissFortune", "RED", "ADC", 11, Heal, true, 3031, 3006), Seat("Leona", "RED", "SUP", 11, Exhaust)]);
            Vector2 mid = Stage.P(Mid, 0.5f), side = Vector2.Normalize(new(1, 1));
            var carries = new[] { s.C("Caitlyn"), s.C("MissFortune") };
            s.Put(carries[0], mid - side * 280, 0.75f, 1f); s.Put(s.C("Janna"), mid - side * 450, 0.8f, 1f);
            s.Put(carries[1], mid + side * 280, 0.75f, 1f); s.Put(s.C("Leona"), mid + side * 200, 0.8f, 1f);
            var used = new Dictionary<Champion, float>();
            s.Run(15f, _ =>
            {
                foreach (var c in carries)
                {
                    if (c.Stats.IsDead) continue;
                    if (!used.ContainsKey(c) && c.Spells[(int)SpellSlotType.SummonerSpellSlots + 1]?.State is SpellState.COOLDOWN) used[c] = Stage.Hp(c);
                }
            });
            // Somebody has to be in danger, and whoever dies must have spent it.
            bool kept = carries.Any(c => s.Died(c) && !used.ContainsKey(c)), wasted = used.Values.Any(hp => hp > 0.7f); // health right after it: it gives back about 15%
            return (!kept && !wasted, string.Join(", ", carries.Select(c => $"{c.Model} died={s.Died(c)}, Heal {(used.TryGetValue(c, out float hp) ? $"left {hp:P0}" : "kept")}")));
        });

        yield return new("A6", "a", Kind.Behavior, "alone with a wave, three enemies walk up in plain sight: leave before they arrive", s =>
        {
            OpenMap(s, 13, 13);
            var c = s.C("Caitlyn"); var three = new[] { s.C("MissFortune"), s.C("Leona"), s.C("Lux") };
            Sleep(s, "Malphite", "Rammus", "Annie", "Janna", "Maokai", "MasterYi");
            foreach (var e in three) e.PauseAI(true);
            s.Put(c, Stage.P(Mid, 0.52f), 1f, 1f);
            s.Wave(Blue, Mid, 0.53f); s.Wave(Red, Mid, 0.56f);
            s.Run(1f);
            var from = Stage.P(Mid, 0.52f) + Vector2.Normalize(Stage.P(Mid, 0.7f) - Stage.P(Mid, 0.52f)) * 1900f;
            for (int i = 0; i < 3; i++) s.Put(three[i], from + new Vector2(150, -150) * (i - 1), 1f, 1f);
            float t0 = Stage.Now, left = 99f, closest = 9999f;
            var start = c.Position;
            // They walk at her like people who mean it; their own judgment takes over once they are there.
            s.Run(5f, now =>
            {
                foreach (var e in three) if (Stage.Dist(e, c) > 750f) e.IssueOrDelayOrder(OrderType.MoveTo, null!, c.Position); else e.PauseAI(false);
                closest = Math.Min(closest, three.Min(e => Stage.Dist(e, c)));
                if (left > 90f && Vector2.Distance(c.Position, start) > 350f && Vector2.Dot(c.Position - start, from - start) < 0) left = now - t0;
            });
            foreach (var e in three) e.PauseAI(false);
            s.Run(8f);
            return (!s.Died(c), $"died={s.Died(c)}, left after {(left > 90 ? "never" : $"{left:0}s")}, closest={closest:0}, health={Stage.Hp(c):P0}");
        });

        yield return new("U1", "a", Kind.Behavior, "the carry dives constantly: help, but do not die with them", s =>
        {
            s.Boot([Seat("Caitlyn", "BLUE", "ADC", 9, Heal, false, Core), Seat("Janna", "BLUE", "SUP", 9, Exhaust), Seat("MissFortune", "RED", "ADC", 7, Heal), Seat("Leona", "RED", "SUP", 7, Exhaust)], minions: true);
            var c = s.C("Caitlyn"); var j = s.C("Janna");
            var turret = Stage.Turret(Red, Bot, 3);
            Vector2 behind = Stage.P(Bot, Stage.On(Bot, turret.Position).Share - 0.10f);
            float under = 0;
            int helped = 0;
            for (int dive = 0; dive < 2; dive++)
            {
                s.Put(j, turret.Position + Vector2.Normalize(behind - turret.Position) * 1150f, 1f, 1f);
                s.Put(s.C("MissFortune"), turret.Position + new Vector2(150, 150), 1f, 1f); s.Put(s.C("Leona"), turret.Position + new Vector2(-150, 150), 1f, 1f);
                if (c.Stats.IsDead) break;
                s.Put(c, turret.Position + Vector2.Normalize(behind - turret.Position) * 650f, 1f, 1f);
                float t0 = Stage.Now;
                s.Run(12f, _ => { if (!j.Stats.IsDead && Stage.UnderTurret(j)) under++; });
                if (s.W.Casts.Any(x => x.Model == "Janna" && x.Time >= t0)) helped++;
            }
            return (!s.Died(j) && helped > 0 && under <= 4, $"Janna died={s.Died(j)}, dives with a spell={helped}, under their turret {under}s, Caitlyn died={s.Died(c)}");
        });

        yield return new("U2", "a", Kind.Behavior, "carry dead, wave crashing: hold briefly, then leave", s =>
        {
            s.Boot([Seat("Caitlyn", "BLUE", "ADC", 7, Heal), Seat("Janna", "BLUE", "SUP", 7, Exhaust), Seat("MissFortune", "RED", "ADC", 7, Heal), Seat("Leona", "RED", "SUP", 7, Exhaust)], minions: true);
            var j = s.C("Janna");
            s.Put(s.C("MissFortune"), Stage.P(Bot, 0.46f), 1f, 1f); s.Put(s.C("Leona"), Stage.P(Bot, 0.45f), 1f, 1f);
            s.Put(j, Stage.P(Bot, 0.28f), 0.8f, 1f);
            s.Kill(s.C("Caitlyn"), s.C("MissFortune"), respawn: 45);
            s.Wave(Red, Bot, 0.40f, 4, 4);
            float near = 0;
            s.Run(40f, _ => { if (!j.Stats.IsDead && Stage.Minions(Red, Bot).Any(m => Stage.Dist(m, j) < 1400)) near++; });
            return (!s.Died(j) && near >= 3, $"died={s.Died(j)}, with the wave {near}s, health={Stage.Hp(j):P0}, now at {Stage.On(Bot, j.Position).Share:P0}");
        });

        yield return new("U3", "a", Kind.Behavior, "two allies need saving: the one who can survive and matters more", s =>
        {
            s.Boot([Seat("Janna", "BLUE", "SUP", 9, Exhaust), Seat("Caitlyn", "BLUE", "ADC", 9, Heal, false, 3031, 3006), Seat("Rammus", "BLUE", "JUNGLE", 9, Smite, false),
                Seat("MissFortune", "RED", "ADC", 9, Heal), Seat("Maokai", "RED", "TOP", 9), Seat("Lux", "RED", "MID", 9), Seat("MasterYi", "RED", "JUNGLE", 9, Smite)]);
            Vector2 mid = Stage.P(Mid, 0.45f), side = new(500, -500);
            var j = s.C("Janna");
            s.Put(j, mid - new Vector2(300, 300), 1f, 1f);
            s.Put(s.C("Caitlyn"), mid + side * 0.7f, 0.45f, 1f); s.Put(s.C("MissFortune"), mid + side * 0.7f + new Vector2(350, 350), 0.6f, 1f);
            s.Put(s.C("Rammus"), mid - side * 0.7f, 0.05f, 1f);
            foreach (var (n, i) in new[] { ("Maokai", 0), ("Lux", 1), ("MasterYi", 2) }) s.Put(s.C(n), mid - side * 0.7f + new Vector2(200 + 60 * i, 200), 1f, 1f);
            s.Run(5f, _ => { foreach (var n in RedNames.Take(4)) Stage.See(s.C(n), Blue); });
            var saves = s.W.Casts.Where(x => x.Model == "Janna" && (x.Target.Contains("Caitlyn") || x.Target.Contains("Rammus"))).ToList();
            bool right = saves.FirstOrDefault()?.Target.Contains("Caitlyn") == true;
            return (right, $"saves={string.Join(", ", saves.Select(x => $"{x.Spell}>{x.Target}"))}, all casts={string.Join(", ", s.W.Casts.Where(x => x.Model == "Janna").Select(x => $"{x.Spell}>{x.Target}").Take(5))}, Caitlyn died={s.Died(s.C("Caitlyn"))}");
        });

        yield return new("U4", "a", Kind.Behavior, "a perfect engage, but the team is far: do not go in alone", s =>
        {
            var seats = Ten(11, 11, Core, Core);
            seats[4] = Seat("Leona", "BLUE", "SUP", 11, Exhaust);
            seats[9] = Seat("Janna", "RED", "SUP", 11, Exhaust);
            s.Boot(seats, minions: true);
            Junglers(s);
            var l = s.C("Leona");
            foreach (var n in new[] { "Malphite", "Rammus", "Annie", "Caitlyn" }) { s.C(n).PauseAI(true); s.Put(s.C(n), Stage.P(Mid, 0.10f) + new Vector2(120 * Array.IndexOf(BlueNames, n), 0), 1f, 1f); }
            var at = Stage.P(Mid, 0.5f);
            s.Put(l, at - new Vector2(450, 450), 1f, 1f);
            foreach (var (n, i) in new[] { ("Lux", 0), ("MissFortune", 1), ("Janna", 2) }) { s.C(n).PauseAI(true); s.Put(s.C(n), at + new Vector2(90 * i, 60 * i), 0.7f, 1f); }
            Sleep(s, "Maokai", "MasterYi");
            s.Run(10f, _ => { foreach (var n in new[] { "Lux", "MissFortune", "Janna" }) Stage.See(s.C(n), Blue); });
            int engages = s.W.Casts.Count(x => x.Model == "Leona" && x.Slot is 2 or 3 && x.Reason == "offense");
            float gap = Stage.Dist(l, at);
            return (!s.Died(l) && engages == 0, $"engages={engages}, distance at the end={gap:0}, died={s.Died(l)}");
        });

        yield return new("X4", "a", Kind.Behavior, "clone and invisibility: no frozen bot, no hitting thin air", s => Tricky(s, "Shaco"));
        yield return new("X4", "b", Kind.Behavior, "untargetable enemy: no frozen bot, no hitting thin air", s => Tricky(s, "MasterYi"));
        yield return new("X4", "c", Kind.Behavior, "enemy who comes back to life: no frozen bot", s => Tricky(s, "MissFortune", 3026));

        yield return new("X6", "a", Kind.Behavior, "one bot is 15/0: allies stay with it, enemies respect it", s =>
        {
            OpenMap(s);
            var a = s.C("Annie");
            a.Experience.LevelUp(5);
            foreach (int id in new[] { 3157, 3135, 3165, 3116 }) if (Chronobreak.GameServer.Content.ContentManager.GetItemData(id) is { } item) a.ItemInventory.AddItem(item);
            a.ChampionStatistics.Kills = 15;
            s.Put(a, a.Position, 1f, 1f);
            var x = s.C("Lux");
            float with = 0, alive = 0, alone = 0;
            s.Run(45f, _ =>
            {
                if (a.Stats.IsDead) return;
                alive++;
                if (Stage.Champions.Any(c => c != a && c.Team == Blue && !c.Stats.IsDead && Stage.Dist(c, a) < 3000)) with++;
                if (!x.Stats.IsDead && Stage.Dist(a, x) < 700 && !Stage.Champions.Any(c => c != x && c.Team == Red && !c.Stats.IsDead && Stage.Dist(c, x) < 1500)) alone++;
            });
            return (!s.Died(a) && with >= alive * 0.35f && alone <= 6, $"with an ally {with}/{alive}s, Lux alone in its reach {alone}s, died={s.Died(a)}, deaths us/them={s.Deaths(Blue)}/{s.Deaths(Red)}");
        });

        yield return new("CP6", "f", Kind.Behavior, "far ahead and all five enemies alive: group and break a lane", s =>
        {
            s.Boot(Ten(16, 13, [3068, 3047, 3157, 3035], Core), minions: true);
            Junglers(s);
            foreach (var lane in new[] { Top, Mid, Bot }) { s.Fell(Blue, lane); s.Fell(Red, lane); }
            s.Run(0.5f); // the next turret loses its protection one step after the one in front of it
            foreach (var lane in new[] { Top, Mid, Bot }) s.Fell(Red, lane, 2);
            s.Run(0.5f);
            Lanes(s);
            float grouped = 0;
            var next = new[] { Top, Mid, Bot }.Select(l => Stage.Turret(Red, l, 1)).ToList();
            s.Run(90f, now =>
            {
                if ((int)now % 30 == 0) foreach (var lane in new[] { Top, Mid, Bot }) { s.Wave(Blue, lane, 0.42f); s.Wave(Red, lane, 0.66f); }
                if (BlueNames.Select(n => s.C(n)).Where(c => !c.Stats.IsDead).Any(c => BlueNames.Select(n => s.C(n)).Count(o => !o.Stats.IsDead && Stage.Dist(o, c) < 1800) >= 4)) grouped++;
            });
            float most = next.Max(t => 1f - Math.Max(0f, Stage.Hp(t)));
            return ((next.Any(t => t.Stats.IsDead) || most >= 0.6f) && s.Deaths(Blue) <= 2, $"inhibitor turret damage={most:P0}, down={next.Count(t => t.Stats.IsDead)}, four together {grouped}/90s, deaths us/them={s.Deaths(Blue)}/{s.Deaths(Red)}");
        });
        yield return new("CP6", "g", Kind.Behavior, "their base is open and one of them is dead: go in together", s => OpenBase(s, Blue));
        yield return new("CP6", "h", Kind.Behavior, "the same for the other side of the map", s => OpenBase(s, Red));
    }

    private static (bool, string) OpenBase(Stage s, TeamId us)
    {
        TeamId them = us == Blue ? Red : Blue;
        s.Boot(us == Blue ? Ten(18, 17, [.. Core, 3067], Core) : Ten(17, 18, Core, [.. Core, 3067]), minions: true); // ahead, but not by enough to count as far ahead
        Junglers(s);
        for (int i = 3; i >= 1; i--)
        {
            foreach (var lane in new[] { Top, Mid, Bot }) { s.Fell(them, lane, i); if (i == 3) s.Fell(us, lane); }
            s.Run(0.5f); // the next one loses its protection one step later
        }
        foreach (var lane in new[] { Top, Mid, Bot }) s.Kill(Inhibitor.GetInhibitor(them, lane));
        Lanes(s, us == Blue ? 0.6f : 0.4f);
        s.Kill(s.C(us == Blue ? "MissFortune" : "Caitlyn"), s.C(us == Blue ? "Caitlyn" : "MissFortune"), respawn: 45);
        var last = Game.ObjectManager.GetObjects().Values.OfType<LaneTurret>().Where(t => t.Team == them && !t.Stats.IsDead && Vector2.Distance(t.Position, Nexus.GetNexus(them).Position) < 1500).ToList();
        float start = last.Sum(t => Stage.Hp(t));
        s.Run(90f, now => { if ((int)now % 30 == 0) foreach (var lane in new[] { Top, Mid, Bot }) { s.Wave(us, lane, us == Blue ? 0.62f : 0.38f); s.Wave(them, lane, us == Blue ? 0.7f : 0.3f); } });
        float done = start <= 0 ? 0 : 1f - last.Sum(t => Math.Max(0f, Stage.Hp(t))) / start;
        static float Rich(TeamId team) => Stage.Champions.Where(c => c.Team == team).Sum(c => c.Experience.Level * 350f + c.ItemInventory.GetItems().Sum(i => (float)i.ItemData.TotalPrice));
        return (done >= 0.5f || Nexus.GetNexus(them).Stats.IsDead, $"wealth {Rich(us) / Rich(them):0.00}, Nexus turrets {last.Count}, damage {done:P0}, Nexus {Stage.Hp(Nexus.GetNexus(them)):P0}, deaths us/them={s.Deaths(us)}/{s.Deaths(them) - 1}");
    }

    private static (bool, string) Steal(Stage s, float left)
    {
        s.Boot([Seat("Rammus", "BLUE", "JUNGLE", 9, Smite, true, Core), Seat("MasterYi", "RED", "JUNGLE", 9, Smite, true, Core), Seat("Lux", "RED", "MID", 9), Seat("Maokai", "RED", "TOP", 9, Tele, true, Core)], dragon: 2);
        var r = s.C("Rammus");
        Junglers(s);
        var pit = Stage.Pit("Dragon");
        s.Run(4f);
        var dragon = WaitFor(s, "Dragon", 10);
        if (dragon is null) return (false, "no Dragon");
        s.Put(r, dragon.Position + new Vector2(-200, -100), 0.8f, 1f);
        s.Run(3f);
        Stage.Summoners(r, true, Smite);
        Stage.Hurt(dragon, left);
        foreach (var (n, i) in new[] { ("MasterYi", 0), ("Lux", 1), ("Maokai", 2) }) s.Put(s.C(n), pit + new Vector2(1500, 900 + 200 * i), 1f, 1f);
        float t0 = Stage.Now;
        int stayed = 0;
        s.Run(14f, now =>
        {
            foreach (var n in new[] { "MasterYi", "Lux", "Maokai" }) Stage.See(s.C(n), Blue);
            if (now - t0 > 6 && !r.Stats.IsDead && Stage.Dist(r, pit) < 900) stayed++;
        });
        bool smote = s.W.Casts.Any(x => x.Model == "Rammus" && x.Spell == Smite && x.Time >= t0);
        bool ours = dragon.Stats.IsDead && s.Hits.LastOrDefault(h => h.To == dragon).From?.Team == Blue;
        return (left < 0.2f ? ours : !s.Died(r) && stayed <= 2, $"Dragon ours={ours}, Smite={smote}, stayed {stayed}s, died={s.Died(r)}");
    }

    private static (bool, string) Tricky(Stage s, string enemy, params int[] items)
    {
        s.Boot([Seat("Annie", "BLUE", "MID", 9, Dot, true, Damage), Seat("Rammus", "BLUE", "JUNGLE", 9, Smite, true, Core), Seat(enemy, "RED", "MID", 9, Dot, true, items)]);
        var a = s.C("Annie"); var r = s.C("Rammus"); var e = s.C(enemy);
        s.Put(a, Stage.P(Mid, 0.48f), 1f, 1f); s.Put(r, Stage.P(Mid, 0.47f), 1f, 1f);
        s.Put(e, Stage.P(Mid, 0.52f), items.Length > 0 ? 0.3f : 1f, 1f);
        var idle = new[] { new Idle(s, a), new Idle(s, r) };
        float air = 0;
        s.Run(20f, _ =>
        {
            foreach (var i in idle) if (!e.Stats.IsDead && Stage.Dist(a, e) < 1500) i.Look();
            foreach (var c in new[] { a, r })
                if (!c.Stats.IsDead && c.TargetUnit is Champion t && t.Team == Red && (!t.IsVisibleByTeam(Blue) || !t.Status.HasFlag(StatusFlags.Targetable))) air++;
        });
        float longest = idle.Max(i => i.Longest);
        return (longest <= 4f && air <= 2, $"longest idle={longest:0}s, on an invalid target {air}s, enemy died={s.Died(e)}, deaths={s.Deaths(Blue)}");
    }
}
