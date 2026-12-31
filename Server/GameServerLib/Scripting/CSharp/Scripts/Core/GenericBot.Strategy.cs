using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using GameServerCore.Enums;

namespace Chronobreak.GameServer.Scripting.CSharp;

internal enum TeamJob { Lane, Hold, Cover, Split, Group, Take, Defend, Reset }

/// <summary>What the team asks of one bot. <paramref name="Lane"/> replaces its own lane while it lasts.</summary>
internal sealed record TeamOrder(TeamJob Job, Lane? Lane, AttackableUnit? Target, Vector2 Point, string Why, bool Contest = false, bool AtAnyPrice = false, bool Push = false);

/// <summary>
/// One plan per team, looked at every second: race or defend the Nexus, use a won fight, reset, take or trade an objective,
/// and otherwise give every wave one owner. It reads only what the team may know: what is in sight, who is dead and for how
/// long, and the public first-spawn and witnessed respawn times. People are never ordered: the plan fills in around them.
/// </summary>
internal sealed class TeamPlan(TeamId team)
{
    private static readonly Dictionary<TeamId, TeamPlan> Plans = [];
    internal static void Reset() => Plans.Clear();
    internal static TeamPlan For(TeamId team) => Plans.TryGetValue(team, out var p) ? p : Plans[team] = new(team);

    private readonly TeamId _enemy = team == TeamId.TEAM_ORDER ? TeamId.TEAM_CHAOS : TeamId.TEAM_ORDER;
    private readonly Dictionary<Champion, TeamOrder> _orders = [];
    private readonly Dictionary<Champion, Lane> _lanes = [];
    /// <summary>Gold left over after the last visit: only what came in since is worth another.</summary>
    private readonly Dictionary<Champion, float> _leftOver = [];
    private readonly Dictionary<Champion, float> _seen = [];
    /// <summary>Junglers with no camp to clear and nobody to gank.</summary>
    private readonly HashSet<Champion> _idle = [];
    private readonly Dictionary<Champion, Vector2> _seenAt = [];
    private readonly Dictionary<Champion, (Lane Lane, float Since)> _cover = [];
    private readonly Dictionary<int, float> _emptyUntil = [];
    /// <summary>Health of everybody we can see over the last seconds.</summary>
    private readonly Dictionary<Champion, List<(float At, float Hp)>> _health = [];
    private readonly HashSet<Champion> _resetting = [];
    private float _next = -1f, _laneReview = -1f, _closeUntil = -1f;
    private string _laneKey = "";
    private TeamOrder? _close;

    private List<Champion> _ours = [], _theirs = [];
    private List<LaneMinion> _minions = [];
    private Vector2 _home, _away;

    internal TeamOrder? OrderFor(GenericBot bot, Champion owner, float now)
    {
        if (bot.NothingToClear) _idle.Add(owner); else _idle.Remove(owner);
        if (now >= _next || now < _next - 5f)
        {
            _next = now + 1f;
            Refresh(bot, now);
        }
        return _orders.GetValueOrDefault(owner);
    }

    /// <summary>Somebody stood at the pit and nothing was there: do not walk back for a while.</summary>
    internal void PitIsEmpty(int camp, float now) => _emptyUntil[camp] = now + 60f;

    /// <summary>Two more of them than of us could walk up here: everybody alive who was not just seen somewhere far away.</summary>
    internal bool TooManyMayCome(Vector2 at, float now) => _theirs.Count(e => !e.Stats.IsDead
        && !(now - _seen.GetValueOrDefault(e, -99f) < 8f && Vector2.Distance(_seenAt[e], at) > 5000f)) >= _ours.Count + 2;

    /// <summary>Somebody here just lost a fifth of their health: a fight, not two laners poking each other.</summary>
    internal bool RealFight(Vector2 at, float now) => _health.Any(h => !h.Key.Stats.IsDead && Vector2.Distance(h.Key.Position, at) < 1300f
        && h.Value.Where(x => now - x.At <= 3.5f).Select(x => x.Hp).DefaultIfEmpty(0f).Max() - Hp(h.Key) >= 0.2f);

    private void Refresh(GenericBot bot, float now)
    {
        _orders.Clear();
        var all = Game.ObjectManager.GetAllChampions();
        foreach (var c in all)
        {
            if (!_health.TryGetValue(c, out var past)) _health[c] = past = [];
            past.RemoveAll(x => now - x.At > 4f || x.At > now);
            if (c.Stats.IsDead || c.Team != team && !c.IsVisibleByTeam(team)) past.Clear();
            else past.Add((now, Hp(c)));
        }
        _ours = all.Where(c => c.Team == team && !c.Stats.IsDead).ToList();
        _theirs = all.Where(c => c.Team == _enemy).ToList();
        if (_ours.Count == 0 || _theirs.Count == 0 || Nexus.GetNexus(team) is not { } own || Nexus.GetNexus(_enemy) is not { } other) return;
        _home = own.Position;
        _away = other.Position;
        _minions = Game.ObjectManager.GetUnitsInRange(Game.Map.NavigationGrid.MiddleOfMap, 12000f, true).OfType<LaneMinion>()
            .Where(m => m.Team == team || m.IsVisibleByTeam(team)).ToList();
        foreach (var c in _ours) if (c.ShopEnabled) _leftOver[c] = c.GoldOwner.Gold;
        foreach (var e in _theirs)
            if (!e.Stats.IsDead && e.IsVisibleByTeam(team)) { _seen[e] = now; _seenAt[e] = e.Position; }

        if (Base(own, other)) return;
        if (Close(bot, now)) return;
        if (HoldTogether()) return;
        ResetTogether(now);
        Objectives(bot, now);
        if (MapPhase.Map) { Press(now); Waves(now); }
        else CoverLanes(now);
    }

    #region Facts

    private IEnumerable<Champion> Bots => _ours.Where(c => c.IsBot);
    private IEnumerable<Champion> Free => Bots.Where(c => !_orders.ContainsKey(c));
    private float Share(Vector2 p)
    {
        float a = Vector2.Distance(p, _home), b = Vector2.Distance(p, _away);
        return a / Math.Max(1f, a + b);
    }
    private static float Hp(AttackableUnit u) => u.Stats.CurrentHealth / Math.Max(1f, u.Stats.HealthPoints.Total);
    private static float Speed(Champion c) => Math.Max(300f, c.Stats.MoveSpeed.Total);
    private static float Dps(AttackableUnit target, IEnumerable<ObjAIBase> by) =>
        by.Sum(a => GenericBot.Navigation.AutoDamage(a, target) / Math.Max(0.35f, GenericBot.Navigation.AttackPeriod(a)));
    private bool Alone(Champion c, float range = 1300f) => !_theirs.Any(e => !e.Stats.IsDead && e.IsVisibleByTeam(team) && Vector2.Distance(e.Position, c.Position) < range);
    private List<LaneMinion> Wave(TeamId side, Lane lane) => _minions.Where(m => m.Team == side && m.BarrackSpawn?.Lane == lane).ToList();
    private bool Gone(Lane lane, TeamId side) => Inhibitor.GetInhibitor(side, lane) is { Stats.IsDead: true };

    /// <summary>The next thing standing in this lane: turrets from the outside in, then the inhibitor.</summary>
    private AttackableUnit? Front(Lane lane)
    {
        for (int i = 3; i >= 1; i--)
            if (LaneTurret.GetTurret(_enemy, lane, i) is { Stats.IsDead: false } t) return t;
        return Gone(lane, _enemy) ? null : Inhibitor.GetInhibitor(_enemy, lane);
    }

    private List<BaseTurret> NexusTurrets(TeamId side) => Game.ObjectManager.GetUnitsInRange(side == team ? _home : _away, 1500f, true)
        .OfType<BaseTurret>().Where(t => t.Team == side && t is LaneTurret && !t.Stats.IsDead).ToList();

    private static Lane? LaneOf(Champion c)
    {
        Lane? best = null;
        float nearest = 1700f;
        foreach (var lane in MapPhase.Lanes)
        {
            if (!Game.Map.NavigationPoints.TryGetValue(lane, out var points)) continue;
            foreach (var p in points)
            {
                float d = Vector2.Distance(new Vector2(p.Position.X, p.Position.Y), c.Position);
                if (d < nearest) { nearest = d; best = lane; }
            }
        }
        return best;
    }

    /// <summary>How well this champion holds a lane alone.</summary>
    private static float Duel(Champion c) =>
        MathF.Sqrt(Math.Max(1f, c.Stats.HealthPoints.Total * (1f + c.Stats.Armor.Total / 100f)
            * (c.Stats.AttackDamage.Total * Math.Max(0.5f, c.Stats.AttackSpeedMultiplier.Total) + c.Stats.AbilityPower.Total * 0.6f)));

    private static bool Carries(Champion c, string summoner)
    {
        for (int i = 0; i < 2; i++)
            if (c.Spells[(int)SpellSlotType.SummonerSpellSlots + i] is { } s && s.SpellName == summoner && s.State == SpellState.READY) return true;
        return false;
    }

    #endregion

    #region Nexus

    private bool Base(Nexus own, Nexus other)
    {
        var foesHome = _theirs.Where(e => !e.Stats.IsDead && e.IsVisibleByTeam(team) && Vector2.Distance(e.Position, _home) < 2600f).ToList();
        var creepsHome = _minions.Where(m => m.Team == _enemy && Vector2.Distance(m.Position, _home) < 1700f).ToList();
        bool open = NexusTurrets(team).Count == 0 && MapPhase.Lanes.Any(l => Gone(l, team));
        bool danger = open && (foesHome.Count > 0 && creepsHome.Count > 0 || creepsHome.Count >= 3 || foesHome.Count >= 2);

        var pushing = _ours.Where(c => Vector2.Distance(c.Position, _away) < 3200f && Hp(c) > 0.15f).ToList();
        bool theirsOpen = NexusTurrets(_enemy).Count == 0 && MapPhase.Lanes.Any(l => Gone(l, _enemy));
        var creepsAway = _minions.Where(m => m.Team == team && Vector2.Distance(m.Position, _away) < 1700f);
        if (theirsOpen && pushing.Count > 0)
        {
            float reach = pushing.Average(c => Math.Max(0f, Vector2.Distance(c.Position, _away) - 500f) / Speed(c));
            float win = reach + other.Stats.CurrentHealth / Math.Max(1f, Dps(other, [.. pushing, .. creepsAway]));
            float lose = danger ? 1f + own.Stats.CurrentHealth / Math.Max(1f, Dps(own, [.. foesHome, .. creepsHome])) : 99f;
            int defenders = _theirs.Count(e => !e.Stats.IsDead && e.IsVisibleByTeam(team) && Vector2.Distance(e.Position, _away) < 2600f);
            if (win < lose && (defenders <= pushing.Count || win < 6f) && win < 40f)
            {
                foreach (var c in pushing.Where(c => c.IsBot)) _orders[c] = new(TeamJob.Take, Lane.LANE_C, other, _away, danger ? "race: theirs falls first" : "end it", true);
                if (danger) foreach (var c in Free.ToList()) _orders[c] = new(TeamJob.Defend, Lane.LANE_C, own, _home, "hold while they race");
                return true;
            }
        }
        if (!danger) return false;
        foreach (var c in Bots) _orders[c] = new(TeamJob.Defend, Lane.LANE_C, own, _home, "our Nexus is open");
        return true;
    }

    #endregion

    #region After a won fight, and going home

    private bool Close(GenericBot bot, float now)
    {
        var dead = _theirs.Where(e => e.Stats.IsDead).Select(e => e.Stats.RespawnTimer / 1000f).OrderBy(t => t).ToList();
        int alive = _theirs.Count - dead.Count;
        bool won = dead.Count >= 3 || dead.Count >= 2 && _ours.Count > alive;
        if (!won || dead.Count == 0) { _close = null; return false; }
        // How long until enough of them are back to matter.
        float window = dead[Math.Max(0, dead.Count - 3)];
        var fit = _ours.Where(c => Hp(c) >= 0.35f && !GenericBot.Support.IsChampionRecalling(c)).ToList();
        if (fit.Count < 2 || _ours.Average(Hp) < 0.38f)
        {
            _close = null;
            foreach (var c in Bots) if (Alone(c)) _orders[c] = new(TeamJob.Reset, null, null, _home, "won, but too hurt to use it");
            return true;
        }
        var center = fit.OrderBy(c => fit.Sum(o => Vector2.Distance(o.Position, c.Position))).First();
        var group = fit.Where(c => Vector2.Distance(c.Position, center.Position) < 4500f).ToList();
        float speed = group.Min(Speed);
        TeamOrder? best = null;
        float value = 0f;

        void Consider(float worth, AttackableUnit target, Lane? lane, string why, float health, float extra = 0f)
        {
            float time = Math.Max(0f, Vector2.Distance(center.Position, target.Position) - 600f) / speed
                + health / Math.Max(1f, Dps(target, group)) + extra;
            if (time > window + 6f) return;
            worth -= time / Math.Max(8f, window) * 0.9f;
            if (_close is not null && _close.Target == target) worth += 0.6f;
            if (worth <= value) return;
            value = worth;
            best = new(target is NeutralMinion ? TeamJob.Group : TeamJob.Take, lane, target, target.Position, $"{why} ({time:0}s of {window:0}s)");
        }

        foreach (var lane in MapPhase.Lanes)
        {
            if (Front(lane) is not { } front) continue;
            // The wave does not have to be there yet, only to arrive while they are dead.
            var way = Wave(team, lane).Select(m => Vector2.Distance(m.Position, front.Position)).Order().ToList();
            if (front is BaseTurret && way.Count < 2) continue;
            float walk = Math.Max(0f, Vector2.Distance(center.Position, front.Position) - 600f) / speed;
            float wait = front is BaseTurret ? Math.Max(0f, (way[1] - 900f) / 340f - walk) : 0f;
            if (front is Inhibitor) Consider(4.2f, front, lane, "inhibitor", front.Stats.CurrentHealth);
            else Consider(front == LaneTurret.GetTurret(_enemy, lane, 1) ? 3.3f : 2.3f, front, lane, "turret", front.Stats.CurrentHealth, wait);
        }
        if (MapPhase.Lanes.Any(l => Gone(l, _enemy)))
        {
            var guards = NexusTurrets(_enemy);
            var nexus = Nexus.GetNexus(_enemy);
            bool wave = _minions.Count(m => m.Team == team && Vector2.Distance(m.Position, _away) < 3000f) >= 2;
            if (guards.Count == 0) Consider(5.5f, nexus, Lane.LANE_C, "Nexus", nexus.Stats.CurrentHealth);
            else if (wave) Consider(4.6f, guards[0], Lane.LANE_C, "Nexus turret", guards[0].Stats.CurrentHealth);
        }
        foreach (var (index, pit) in Pits(now, 5f))
        {
            var monster = Monster(pit);
            bool baron = index == 12;
            if (baron && (group.Count < 3 || group.Average(c => c.Experience.Level) < 12f || group.Average(Hp) < 0.5f)) continue;
            // Nothing in sight yet: walk there on the public timer.
            float health = monster?.Stats.CurrentHealth ?? (baron ? 9000f : 4000f);
            float time = Math.Max(0f, Vector2.Distance(center.Position, pit.Position) - 600f) / speed + health / Math.Max(1f, group.Sum(c => c.Stats.AttackDamage.Total * 0.9f));
            float worth = (baron ? 3.6f : 2.0f) - time / Math.Max(8f, window) * 0.9f + (_close?.Point == pit.Position ? 0.6f : 0f);
            if (time > window + 12f || worth <= value) continue;
            value = worth;
            best = new(TeamJob.Group, null, null, pit.Position, $"{(baron ? "Baron" : "Dragon")} ({time:0}s of {window:0}s)", true);
        }
        _close = best;
        if (best is null)
        {
            // Nothing in reach: spend the gold and come back whole.
            foreach (var c in Bots) if (Alone(c) && (Hp(c) < 0.45f || dead.Count >= 3 && Rich(c) && !Crashing(LaneOf(c) ?? c.BotLane))) _orders[c] = new(TeamJob.Reset, null, null, _home, "nothing to take");
            return false;
        }
        foreach (var c in Bots)
        {
            if (Hp(c) < 0.35f) { if (Alone(c)) _orders[c] = new(TeamJob.Reset, null, null, _home, "too hurt to follow"); }
            else if (Vector2.Distance(c.Position, best.Point) / Speed(c) < window) _orders[c] = best;
        }
        return false; // whoever is left still gets a wave
    }

    private (Lane Lane, float Until)? _press;

    /// <summary>What the scoreboard shows of a champion: levels and items, whatever kind of champion it is.</summary>
    private static float Wealth(Champion c) => c.Experience.Level * 350f + c.ItemInventory.GetItems().Sum(i => (float)i.ItemData.TotalPrice);

    /// <summary>
    /// Clearly stronger with everybody alive on both sides: a lead is worth nothing in three lanes. Four go down one lane
    /// together and break it, the one who holds a lane best alone keeps the waves away.
    /// </summary>
    private void Press(float now)
    {
        var fit = Free.Where(c => Hp(c) >= 0.5f && !c.ShopEnabled && !GenericBot.Support.IsChampionRecalling(c) && !_resetting.Contains(c)).ToList();
        var alive = _theirs.Where(e => !e.Stats.IsDead).ToList();
        // A little less is enough to go on than to begin.
        // Whole teams, the dead included: one kill between equals is no lead. With their base open it is: whoever is missing cannot defend it.
        bool open = MapPhase.Lanes.Any(l => Gone(l, _enemy));
        float lead = open ? _ours.Sum(Wealth) / Math.Max(1f, alive.Sum(Wealth))
            : Game.ObjectManager.GetAllChampions().Where(c => c.Team == team).Sum(Wealth) / Math.Max(1f, _theirs.Sum(Wealth));
        if (fit.Count < 3 || _ours.Count < alive.Count || lead < (_press is null ? 1.2f : 1.1f)) { _press = null; return; }
        (Lane Lane, AttackableUnit Front)? best = null;
        float value = float.MinValue;
        foreach (var lane in MapPhase.Lanes)
        {
            AttackableUnit? front = Front(lane);
            if (front is null) front = NexusTurrets(_enemy).FirstOrDefault();
            if (front is null) continue;
            var wave = Wave(team, lane);
            float gap = wave.Count == 0 ? 9000f : wave.Min(m => Vector2.Distance(m.Position, front.Position));
            // The deeper the lane already is, the more its next building is worth.
            float worth = 1.2f * Enumerable.Range(1, 3).Count(i => LaneTurret.GetTurret(_enemy, lane, i) is not { Stats.IsDead: false })
                - gap / 4000f - fit.Average(c => Vector2.Distance(c.Position, front.Position)) / 9000f
                // Once two of them stand in front of it, they do not walk to another lane.
                + (_press is { } on && on.Lane == lane && (now < on.Until || fit.Count(c => Vector2.Distance(c.Position, front.Position) < 4500f) >= 2) ? 2f : 0f);
            if (worth <= value) continue;
            value = worth;
            best = (lane, front);
        }
        if (best is not { } go) return;
        if (_press?.Lane != go.Lane || now >= _press.Value.Until) _press = (go.Lane, now + 45f);
        var group = fit.OrderBy(c => c.BotRole == BotRole.Top ? 1 : 0).ToList();
        // One bot always stays out for the other waves; a person does what they like.
        if (group.Count == Bots.Count() && group.Count > 3) group.RemoveAt(group.Count - 1);
        foreach (var c in group)
        {
            // Together means arriving together: nobody waits for the others deep on the enemy half.
            var mate = _ours.Where(o => o != c && !o.Stats.IsDead && !o.ShopEnabled).OrderBy(o => Vector2.Distance(o.Position, c.Position)).FirstOrDefault();
            bool early = Share(c.Position) > 0.5f && mate is not null && Vector2.Distance(mate.Position, c.Position) > 2200f;
            _orders[c] = early
                ? new(TeamJob.Group, null, null, mate!.Position, "we are far ahead: meet the others first")
                : new(TeamJob.Take, go.Lane, go.Front, go.Front.Position, "we are far ahead: together");
        }
    }

    /// <summary>Two or more short: nobody goes out alone. Everyone waits at the turret their biggest wave is coming for.</summary>
    private bool HoldTogether()
    {
        int foes = _theirs.Count(e => !e.Stats.IsDead);
        if (_ours.Count > foes - 2 || !MapPhase.Lanes.Any(MapPhase.LaneOpen)) return false;
        var lane = MapPhase.Lanes.OrderByDescending(l => Wave(_enemy, l).Sum(m => Math.Max(0f, 0.62f - Share(m.Position)))
            + _theirs.Count(e => !e.Stats.IsDead && e.IsVisibleByTeam(team) && LaneOf(e) == l) * 0.4f).First();
        foreach (var c in Bots) _orders[c] = new(TeamJob.Hold, lane, null, default, "outnumbered: hold the turret");
        return true;
    }

    private bool Rich(Champion c) => !c.ShopEnabled && c.GoldOwner.Gold >= 1500f && c.GoldOwner.Gold - _leftOver.GetValueOrDefault(c) >= 900f;

    /// <summary>With an objective about a minute away and a full purse, the team shops at the same time.</summary>
    private void ResetTogether(float now)
    {
        _resetting.RemoveWhere(c => c.Stats.IsDead || c.ShopEnabled || !Rich(c));
        bool soon = SpawnsIn(6, now) is > 32f and < 80f || SpawnsIn(12, now) is > 32f and < 80f;
        var rich = Bots.Where(Rich).ToList();
        if (soon && rich.Count >= 2)
            foreach (var c in rich)
                if (Alone(c, 700f) && (MapPhase.Map || c.BotRole == BotRole.Jungle || !Contested(c.BotLane))) _resetting.Add(c);
        foreach (var c in _resetting) _orders[c] = new(TeamJob.Reset, null, null, _home, "shop together before the objective");
    }

    #endregion

    #region Objectives

    private static float? SpawnsIn(int index, float now) => ObjectiveSchedule.SpawnAt(index, now) is { } at ? at - now : null;

    private IEnumerable<(int Index, NeutralMinionCamp Pit)> Pits(float now, float ahead)
    {
        if (Game.Map.Id != 11) yield break;
        foreach (var camp in JungleCamps.AllCamps())
        {
            if (JungleCamps.Name(camp) is not ("Dragon" or "Baron")) continue;
            if (Monster(camp) is null)
            {
                if (ObjectiveSchedule.SpawnAt(team, camp.CampIndex) is not { } at || at - now > ahead) continue;
                if (_emptyUntil.GetValueOrDefault(camp.CampIndex, -1f) > now) continue;
            }
            if (WaitedInVain(camp, now)) continue;
            yield return (camp.CampIndex, camp);
        }
    }

    private NeutralMinion? Monster(NeutralMinionCamp camp) =>
        camp.Minions.OfType<NeutralMinion>().FirstOrDefault(m => !m.Stats.IsDead && m.IsVisibleByTeam(team) && m.IsTargetable);

    private void Objectives(GenericBot bot, float now)
    {
        foreach (var (index, pit) in Pits(now, 22f))
        {
            bool baron = index == 12;
            string name = baron ? "Baron" : "Dragon";
            var smiter = _ours.FirstOrDefault(c => c.BotRole == BotRole.Jungle || GenericBot.HasSmite(c));
            var fit = _ours.Where(c => Hp(c) >= 0.5f && !GenericBot.Support.IsChampionRecalling(c) && Vector2.Distance(c.Position, pit.Position) < (MapPhase.Map ? 9000f : 5500f)
                && (MapPhase.Map || c.BotRole != BotRole.Top || Vector2.Distance(c.Position, pit.Position) < 3000f)).ToList();
            var there = _theirs.Where(e => !e.Stats.IsDead && e.IsVisibleByTeam(team) && Vector2.Distance(e.Position, pit.Position) < 1800f).ToList();
            int near = _theirs.Count(e => !e.Stats.IsDead && _seenAt.TryGetValue(e, out var p) && Vector2.Distance(p, pit.Position) < (MapPhase.Map ? 6500f : 4800f));
            bool last = !baron && _theirs.Any(e => DragonStacks(e) >= 4);
            var team5 = fit.Where(c => !baron || c.Experience.Level >= 12).ToList(); // the level at which the leader starts it
            int needed = baron ? 4 : 2;

            float margin = 1f;
            if (there.Count > 0)
            {
                var foe = there.OrderBy(e => Vector2.Distance(e.Position, pit.Position)).First();
                margin = bot.EstimateFight(foe, pit.Position, 0f, 5500f).Margin;
            }
            bool strong = team5.Count >= needed && (there.Count == 0 ? team5.Count >= near + (MapPhase.Map ? 0 : 1) || team5.Count >= 4 : margin >= (last ? -0.35f : 0.2f));
            // Levels and items are on the scoreboard: whoever could be there and is far stronger is not met five on five.
            float might = _theirs.Where(e => !e.Stats.IsDead && (MapPhase.Map || e.BotRole == BotRole.Jungle || team5.Any(c => c.BotLane == e.BotLane) || there.Contains(e)) && !(now - _seen.GetValueOrDefault(e, -99f) < 10f && Vector2.Distance(_seenAt[e], pit.Position) > 6500f)).Sum(Duel);
            if (might > team5.Sum(Duel) * 1.2f) strong = false;
            if (last && team5.Count >= 3 && margin >= -0.5f) strong = true;
            bool go = strong && (smiter is not null || last) && (baron ? _ours.Count >= 4 : _ours.Max(c => c.Experience.Level) >= 6);
            if (go)
            {
                foreach (var c in team5.Where(c => c.IsBot && !_orders.ContainsKey(c)))
                {
                    // Nobody leaves a wave that is about to take a turret, and the far side keeps its owner.
                    if (!last && !baron && c.BotRole == BotRole.Top && Vector2.Distance(c.Position, pit.Position) > 3500f) continue;
                    if (!last && MapPhase.Map is false && Contested(c.BotLane) && c.BotRole != BotRole.Jungle) continue;
                    _orders[c] = new(TeamJob.Group, null, null, pit.Position, last ? $"{name}: their last one" : there.Count > 0 ? $"contest {name} ({margin:0.00})" : name, there.Count > 0 || last, last);
                }
                return;
            }
            // Theirs: be somewhere they are not. Whoever was seen there and nowhere else since is still there, in fog or not.
            var held = _theirs.Where(e => !e.Stats.IsDead && now - _seen.GetValueOrDefault(e, -99f) < 25f && Vector2.Distance(_seenAt[e], pit.Position) < 2200f).ToList();
            if (GenericBot.TeamPlay.ShouldCrossMapTrade(fit.Count(c => Vector2.Distance(c.Position, pit.Position) < 4500f), held.Count) || there.Count >= 2 && margin < -0.1f) Trade(pit.Position, held, $"trade for {name}", now);
        }
    }

    private readonly Dictionary<int, float> _waitingAt = [], _leftUntil = [];

    /// <summary>
    /// We stand at a monster that is up, nobody contests it and still nobody hits it: too few came. Everyone goes
    /// back to work for a while instead of waiting there for the rest.
    /// </summary>
    private bool WaitedInVain(NeutralMinionCamp pit, float now)
    {
        int index = pit.CampIndex;
        if (_leftUntil.GetValueOrDefault(index, -1f) > now) return true;
        var monster = pit.Minions.OfType<NeutralMinion>().FirstOrDefault(m => !m.Stats.IsDead && m.IsVisibleByTeam(team));
        bool contested = _theirs.Any(e => !e.Stats.IsDead && e.IsVisibleByTeam(team) && Vector2.Distance(e.Position, pit.Position) < 1800f);
        bool waiting = !contested && monster is not null && Hp(monster) > 0.99f
            && _ours.Any(c => c.IsBot && !c.Stats.IsDead && Vector2.Distance(c.Position, pit.Position) < 1300f);
        if (!waiting) { _waitingAt.Remove(index); return false; }
        if (!_waitingAt.TryGetValue(index, out var since)) { _waitingAt[index] = now; return false; }
        if (now - since < 12f) return false;
        _waitingAt.Remove(index);
        _leftUntil[index] = now + 40f;
        return true;
    }

    /// <summary>There is a wave to farm on our half: a laner who leaves now gives it away.</summary>
    private bool Contested(Lane lane) => Wave(_enemy, lane).Count(m => Share(m.Position) < 0.5f) >= 3;

    private bool Crashing(Lane lane) => Wave(_enemy, lane).Count(m => Share(m.Position) < 0.36f) >= 3;

    private static int DragonStacks(Champion e) => Lua.Functions_BBB_and_CS.GetBuffCountFromAll(e, "S5Test_DragonSlayerBuff");

    /// <summary>Where each of us went when we gave something up, when that order was last given, and when a wave was last there.</summary>
    private readonly Dictionary<Champion, (Lane Lane, float Given, float Wave)> _tradeLane = [];

    /// <summary>Everyone who can reach it hits the turret with the best wave, away from where the enemies are.</summary>
    private void Trade(Vector2 where, List<Champion> busy, string why, float now)
    {
        var options = MapPhase.Lanes.Select(l => (Lane: l, Front: Front(l), Wave: Wave(team, l)))
            .Where(x => x.Front is not null && x.Wave.Count(m => Vector2.Distance(m.Position, x.Front!.Position) < 4500f) >= 2 && Vector2.Distance(x.Front!.Position, where) > 4000f
                && !busy.Any(e => Vector2.Distance(e.Position, x.Front.Position) < 3000f))
            .Select(x => (x.Lane, Front: x.Front!, Gap: x.Wave.Min(m => Vector2.Distance(m.Position, x.Front!.Position))))
            .OrderBy(x => x.Gap).ToList();
        if (options.Count == 0)
        {
            // No wave is ready: make one, in every lane they are not in.
            foreach (var c in Free.Where(c => c.BotRole is not (BotRole.Jungle or BotRole.Support) && Hp(c) > 0.4f).ToList())
            {
                var lane = _lanes.TryGetValue(c, out var given) ? given : c.BotLane;
                if (Front(lane) is { } front && Vector2.Distance(front.Position, where) > 4000f) _orders[c] = new(TeamJob.Lane, lane, null, default, why, Push: true);
            }
            return;
        }
        foreach (var c in Free.ToList())
        {
            var (lane, front, _) = options.OrderBy(o => o.Gap + Vector2.Distance(c.Position, o.Front.Position)).First();
            // Stay with the lane it is walking to: the best wave changes every few seconds, and the way there is long.
            float wave = now;
            if (_tradeLane.TryGetValue(c, out var was) && now - was.Given < 3f && was.Lane != lane && Front(was.Lane) is { } kept
                && Vector2.Distance(kept.Position, where) > 4000f && !busy.Any(e => Vector2.Distance(e.Position, kept.Position) < 3000f))
            {
                bool ready = options.Any(o => o.Lane == was.Lane);
                if (ready || now - was.Wave < 12f) (lane, front, wave) = (was.Lane, kept, ready ? now : was.Wave);
            }
            if (Hp(c) < 0.4f || Vector2.Distance(c.Position, front.Position) > 9000f) continue;
            _orders[c] = new(TeamJob.Take, lane, front, front.Position, why);
            _tradeLane[c] = (lane, now, wave);
        }
    }

    #endregion

    #region Waves

    /// <summary>Lane phase: the jungler looks after a wave whose owner is dead, home or leaving.</summary>
    private void CoverLanes(float now)
    {
        var jungler = Free.FirstOrDefault(c => c.BotRole == BotRole.Jungle && Hp(c) > 0.5f);
        if (jungler is null) return;
        if (_cover.TryGetValue(jungler, out var doing) && now - doing.Since < 28f && NeedsCover(doing.Lane, 1))
        {
            _orders[jungler] = new(TeamJob.Cover, doing.Lane, null, default, "cover the wave");
            return;
        }
        _cover.Remove(jungler);
        foreach (var lane in MapPhase.Lanes)
        {
            if (!NeedsCover(lane, 3)) continue;
            var wave = Wave(_enemy, lane);
            var front = wave.MinBy(m => Share(m.Position))!;
            if (Vector2.Distance(front.Position, jungler.Position) > 5200f) continue;
            _cover[jungler] = (lane, now);
            _orders[jungler] = new(TeamJob.Cover, lane, null, default, "cover the wave");
            return;
        }
    }

    private bool NeedsCover(Lane lane, int least)
    {
        var wave = Wave(_enemy, lane);
        if (wave.Count(m => Share(m.Position) < 0.48f) < least) return false;
        return !_ours.Any(c => c.BotLane == lane && c.BotRole != BotRole.Jungle && c.BotRole != BotRole.Support && Hp(c) > 0.25f
            && !GenericBot.Support.IsChampionRecalling(c) && wave.Min(m => Vector2.Distance(m.Position, c.Position)) < 3000f);
    }

    /// <summary>Map phase: far side to the best duelist, the middle to the carries, the near side to whoever is left.</summary>
    /// <summary>A wave this far down is ours to answer. A little past the middle: waves stop at the corner of a side lane.</summary>
    private const float OurSide = 0.52f;

    private void Waves(float now)
    {
        var people = _ours.Where(c => !c.IsBot).Select(LaneOf).Where(l => l is not null).Select(l => l!.Value).ToHashSet();
        var bots = Bots.Where(c => !_resetting.Contains(c)).ToList();
        string key = string.Join(",", bots.Select(c => c.NetId).Order()) + "|" + string.Join(",", people.Order());
        if (now >= _laneReview || key != _laneKey)
        {
            _laneReview = now + 10f;
            _laneKey = key;
            Assign(bots, people, now);
        }
        int missing = _theirs.Count(e => !e.Stats.IsDead && now - _seen.GetValueOrDefault(e, -99f) > 5f);
        Lane middle = MapPhase.Lanes.Where(l => Gone(l, _enemy)).Cast<Lane?>().FirstOrDefault() ?? Lane.LANE_C;
        foreach (var c in Free.ToList())
        {
            if (!_lanes.TryGetValue(c, out var lane)) continue;
            // The jungler keeps its camps until a wave actually needs somebody.
            if (c.BotRole == BotRole.Jungle && Wave(_enemy, lane).Count(m => Share(m.Position) < OurSide) < 3) continue;
            bool side = lane != Lane.LANE_C && lane != middle && c.BotRole is not (BotRole.Adc or BotRole.Support);
            _orders[c] = new(side ? TeamJob.Split : TeamJob.Lane, lane, null, default, side ? $"split, {missing} missing" : "wave");
        }
        // A wave deep on our side with nobody coming: the closest one goes, whoever that is.
        foreach (var lane in MapPhase.Lanes)
        {
            var deep = Wave(_enemy, lane).Where(m => Share(m.Position) < OurSide).ToList();
            float Way(Champion c) => deep.Min(m => Vector2.Distance(m.Position, c.Position));
            if (deep.Count < 3 || people.Contains(lane)) { _covering.Remove(lane); continue; }
            // Whoever is on the way keeps going: from the base everyone is equally close, and "the closest" changes every second.
            if (_covering.TryGetValue(lane, out var sent) && now - sent.Since < 30f && _ours.Contains(sent.Who) && Hp(sent.Who) > 0.35f
                && !GenericBot.Support.IsChampionRecalling(sent.Who) && (!_orders.TryGetValue(sent.Who, out var has) || has.Job is TeamJob.Lane or TeamJob.Split or TeamJob.Cover))
            {
                _orders[sent.Who] = new(TeamJob.Cover, lane, null, default, "nobody else is there");
                continue;
            }
            _covering.Remove(lane);
            float owner = _orders.Where(o => o.Value.Lane == lane && o.Value.Job is not TeamJob.Take && Hp(o.Key) > 0.3f && !GenericBot.Support.IsChampionRecalling(o.Key))
                .Select(o => Way(o.Key)).DefaultIfEmpty(float.MaxValue).Min();
            if (owner < 4500f) continue;
            var closest = Bots.Where(c => !_orders.TryGetValue(c, out var o) || o.Job is TeamJob.Lane or TeamJob.Split && _orders.Count(x => x.Value.Lane == o.Lane) >= 2)
                .Where(c => Hp(c) > 0.35f && c.BotRole != BotRole.Support && !_covering.Values.Any(v => v.Who == c) && Way(c) < owner - 3000f).OrderBy(Way).FirstOrDefault();
            if (closest is null) continue;
            _orders[closest] = new(TeamJob.Cover, lane, null, default, "nobody else is there");
            _covering[lane] = (closest, now);
        }
        // Its owner went home, is dead or is far off: a jungler with nothing to clear is there before the next wave, not after it.
        if (Bots.FirstOrDefault(c => Hp(c) > 0.5f && _idle.Contains(c) && (!_orders.TryGetValue(c, out var o) || o.Job == TeamJob.Lane)) is { } idle)
        {
            var left = MapPhase.Lanes.Where(l => !people.Contains(l) && !_ours.Any(c => c != idle && !GenericBot.Support.IsChampionRecalling(c) && Hp(c) > 0.3f
                    && c.BotRole != BotRole.Support && Vector2.Distance(c.Position, Middle(l)) < 5500f && (!_orders.TryGetValue(c, out var o) || o.Lane is null || o.Lane == l)))
                .OrderBy(l => Vector2.Distance(idle.Position, Middle(l))).Cast<Lane?>().FirstOrDefault();
            if (left is { } empty) _orders[idle] = new(TeamJob.Cover, empty, null, default, "its owner is away");
            // Everything is covered and one of us is far ahead: walk with them, that is where the next fight is won.
            else if (_ours.Where(c => c != idle && !c.Stats.IsDead && c.BotRole != BotRole.Support && Hp(c) > 0.4f && !GenericBot.Support.IsChampionRecalling(c)).MaxBy(Duel) is { } star
                && _theirs.Count > 0 && Duel(star) > 1.3f * _theirs.Max(Duel) && LaneOf(star) is { } with)
                _orders[idle] = new(TeamJob.Lane, with, null, default, $"next to {star.Model}, who is far ahead");
        }
        // Two of them on our split pusher, who is alone: the rest are ahead somewhere else, for as long as it takes to use it.
        foreach (var splitter in _orders.Where(o => o.Value.Job == TeamJob.Split).Select(o => o.Key).ToList())
        {
            if (_answered is { } old && now >= old.Until) _answered = null;
            if (_answered is { } a && now < a.Until && a.Splitter != splitter) continue;
            if (_ours.Count(c => Vector2.Distance(c.Position, splitter.Position) < 2500f) > 1) continue;
            var on = _theirs.Where(e => !e.Stats.IsDead && e.IsVisibleByTeam(team) && Vector2.Distance(e.Position, splitter.Position) < 3000f).ToList();
            if (on.Count >= 2) _answered = (splitter, now + 25f);
            if (on.Count < 2 && _answered?.Splitter != splitter) continue;
            foreach (var c in _ours.Where(c => c.IsBot && c != splitter && _orders.TryGetValue(c, out var o) && o.Job == TeamJob.Lane).ToList()) _orders.Remove(c);
            Trade(splitter.Position, on, "they are two on our splitter", now);
            foreach (var c in Free.ToList()) if (_lanes.TryGetValue(c, out var lane) && c.BotRole != BotRole.Jungle) _orders[c] = new(TeamJob.Lane, lane, null, default, "wave");
        }
    }

    private readonly Dictionary<Lane, (Champion Who, float Since)> _covering = [];
    private (Champion Splitter, float Until)? _answered;

    internal float SplitLimit(Champion c, float now)
    {
        int missing = _theirs.Count(e => !e.Stats.IsDead && now - _seen.GetValueOrDefault(e, -99f) > 5f);
        if (missing >= 3) return 0.50f;
        bool out_ = Carries(c, "SummonerTeleport") || Carries(c, "SummonerFlash");
        return !out_ ? 0.60f : missing == 2 ? 0.62f : 0.95f;
    }

    /// <summary>
    /// Tries every way to spread the bots over the lanes and keeps the best: every wave has an owner, the best duelist is
    /// alone on the far side, the carry and its support share the middle, nobody crowds a person, and walking costs. Because
    /// of that last one, people swap sides when they come from the base, not in the middle of a wave.
    /// </summary>
    private void Assign(List<Champion> bots, HashSet<Lane> people, float now)
    {
        var before = new Dictionary<Champion, Lane>();
        foreach (var c in bots)
            if (!c.ShopEnabled && (_lanes.TryGetValue(c, out var was) ? was : LaneOf(c)) is { } at) before[c] = at;
        _lanes.Clear();
        if (bots.Count == 0) return;
        float dragon = SpawnsIn(6, now) ?? 999f, baron = SpawnsIn(12, now) ?? 999f;
        Lane? far = baron < 90f && baron < dragon ? Lane.LANE_R : dragon < 90f ? Lane.LANE_L : null;
        float top = bots.Max(Duel);
        int[] waves = MapPhase.Lanes.Select(l => Wave(_enemy, l).Count(m => Share(m.Position) < OurSide)).ToArray();
        float best = float.MinValue;
        int combos = (int)Math.Pow(3, bots.Count), pick = 0;
        for (int combo = 0; combo < combos; combo++)
        {
            float score = 0f;
            for (int l = 0; l < 3; l++)
            {
                var lane = MapPhase.Lanes[l];
                bool side = lane != Lane.LANE_C, person = people.Contains(lane);
                int count = 0, owners = 0, solos = 0;
                float duel = 0f;
                for (int i = 0, rest = combo; i < bots.Count; i++, rest /= 3)
                {
                    if (rest % 3 != l) continue;
                    var c = bots[i];
                    count++;
                    if (c.BotRole != BotRole.Support) owners++;
                    if (side && c.BotRole is BotRole.Top or BotRole.Mid && ++solos > 1) score -= 0.8f;
                    if (c.BotRole == BotRole.Jungle) score -= side ? 0.45f : 0.1f; // camps are its wave
                    else duel = Math.Max(duel, Duel(c) / top + (Carries(c, "SummonerTeleport") ? 0.2f : 0f));
                    if (c.BotRole is BotRole.Adc or BotRole.Support && side) score -= 0.25f;
                    if (c.BotRole == BotRole.Support && !bots.Where((o, k) => o.BotRole == BotRole.Adc && combo / (int)Math.Pow(3, k) % 3 == l).Any()) score -= 0.5f;
                    if (person) score -= side ? 1.2f : 0.15f;
                    if (before.TryGetValue(c, out var held) && held == lane) score += 0.35f;
                    score -= Vector2.Distance(c.Position, Middle(lane)) / 12000f;
                }
                if (owners == 0 && !person) score -= 2f + 0.3f * Math.Min(waves[l], 6);
                if (side && !person) score += duel * (far is null ? 0.4f : far == lane ? 0.8f : 0.2f);
                if (side && count > 2) score -= 0.8f * (count - 2);
            }
            if (score <= best) continue;
            best = score;
            pick = combo;
        }
        foreach (var c in bots) { _lanes[c] = MapPhase.Lanes[pick % 3]; pick /= 3; }
    }

    private static Vector2 Middle(Lane lane) => lane switch
    {
        Lane.LANE_L => new(2200f, 12700f),
        Lane.LANE_R => new(12700f, 2200f),
        _ => Game.Map.NavigationGrid.MiddleOfMap
    };

    #endregion
}

public partial class GenericBot
{
    private TeamOrder? _order;

    /// <summary>Extra margin the team accepts for a fight it has to take.</summary>
    internal float FightBias => _order is { AtAnyPrice: true } o && Vector2.Distance(Owner.Position, o.Point) < 3000f ? 0.25f : 0f;

    /// <summary>Reads the team's plan before the lane is built: the order names the lane.</summary>
    internal bool NothingToClear => _jungle.IsIdle;

    private void ReadOrder(float now)
    {
        _order = TeamPlan.For(Owner.Team).OrderFor(this, Owner, now);
        // Camps, a gank and the first clear are finished first; only the base comes before them.
        if (_order is { } o && Owner.BotRole == BotRole.Jungle && o.Job is not (TeamJob.Defend or TeamJob.Take)
            && (!_jungle.FirstClearDone || _jungle.CurrentCampEngaged || _jungle.GankTarget != null)) _order = null;
        _assignedLane = _order?.Lane;
        NoteMacro(_order is null ? "own lane or camps" : $"{_order.Job} {_order.Lane?.ToString() ?? _order.Target?.Model ?? ""}: {_order.Why}".Split(" (")[0]);
    }

    internal sealed partial class TeamPlay
    {
        internal void ProposeOrder(List<Champion> enemies)
        {
            if (bot._order is not { } o || bot._farming.LastHitCommitted && !o.Contest) return;
            if (o.Job == TeamJob.Reset)
            {
                if (!bot.Owner.ShopEnabled && !enemies.Any(e => Vector2.Distance(e.Position, bot.Owner.Position) < 900f))
                    bot._actions.Offer(new(BotAction.Recall, 90, o.Why, Point: bot.Owner.GetSpawnPosition(), Rule: Interruption.Commit));
                return;
            }
            // Too far up with several of them missing is as urgent as a building about to fall.
            bool now = o.Job is TeamJob.Take or TeamJob.Defend || o.Contest || o.Job is TeamJob.Split or TeamJob.Hold or TeamJob.Lane or TeamJob.Cover
                && bot._lane is { } lane && lane.MyProgress > LimitOf(o, lane, GameSeconds) + 300f;
            bot._actions.Offer(new(BotAction.Order, 82, o.Why, o.Target, o.Point, BucketOverride: now ? ActionBucket.Committed : ActionBucket.Opportunity));
        }

        /// <summary>Does the order's next step. False when the normal lane, camp or fight logic should do the rest.</summary>
        internal bool OrderTick(float now, List<Champion> enemies)
        {
            if (bot._order is not { } o) return false;
            var me = bot.Owner;
            float distance = Vector2.Distance(me.Position, o.Point);
            bool nexus = o.Target is Nexus;
            if (!nexus && (bot._trading.Stance is LaneStance.Flee or LaneStance.AllIn && bot._lane is not null || HealthRatio(me) < 0.3f)) return false;
            // Somebody is on us: the fight comes first, unless the building ends the game.
            if (!nexus && enemies.Any(e => Vector2.Distance(e.Position, me.Position) < Math.Max(600f, e.GetTotalAttackRange() + 100f)
                && (e.TargetUnit == me || bot.Estimate(e).Losing))) return false;
            switch (o.Job)
            {
                case TeamJob.Take: return TakeTick(o, distance, enemies);
                case TeamJob.Group: return GroupTick(o, distance, now, enemies);
                case TeamJob.Defend:
                    if (distance > 5000f && !bot.CloseToHome && enemies.Count == 0)
                    {
                        bot.Doing($"back to base: {o.Why}");
                        bot._voluntaryRecall = true;
                        // Every second counts: right here, not from the nearest hiding place.
                        if (bot._recall.RecallHere()) return true;
                        bot._recall.Tick(now, RecallUrgency.Voluntary);
                        return true;
                    }
                    if (distance < 1100f || enemies.Count > 0) return false;
                    bot.Doing(o.Why);
                    bot._navigation.MoveVia(o.Point);
                    return true;
                default: return WaveTick(o, now);
            }
        }

        private bool TakeTick(TeamOrder o, float distance, List<Champion> enemies)
        {
            if (o.Target is not { Stats.IsDead: false } target) return false;
            var me = bot.Owner;
            float reach = bot._navigation.MyAttackReach(target);
            if (target is BaseTurret turret)
            {
                float range = turret.GetTotalAttackRange() + me.CollisionRadius;
                bool covered = _tanked(turret) || bot.Storming(turret);
                if (!covered)
                {
                    // The wave does the tanking: help it get there instead of waiting ahead of it.
                    var lead = bot._lane?.AllyMinions.OrderBy(m => Vector2.Distance(m.Position, turret.Position)).FirstOrDefault();
                    if (lead is null || Vector2.Distance(lead.Position, turret.Position) > range + 500f)
                    {
                        // The next wave is far behind a group that is already here: it comes to them, they do not walk home for it.
                        bool behind = lead is null || Vector2.Distance(lead.Position, turret.Position) > distance + 2500f;
                        if (behind && enemies.Count == 0 && distance < 9000f && Game.ObjectManager.GetAllChampions().Count(a => a.Team == me.Team && !a.Stats.IsDead && Vector2.Distance(a.Position, me.Position) < 2200f) >= 3)
                        {
                            bot.Doing($"wait in front of it: {o.Why}");
                            if (distance <= range + 1500f) return Math.Abs(distance - range) > 900f ? bot._navigation.HoldPosition() : false;
                            bot._navigation.MoveVia(Outside(turret.Position, range + 1200f));
                            return true;
                        }
                        if (lead is null || Vector2.Distance(lead.Position, me.Position) < 1300f) return false;
                        bot.Doing($"join the wave: {o.Why}");
                        bot._navigation.MoveVia(lead.Position);
                        return true;
                    }
                    if (distance > range + 450f) { bot.Doing(o.Why); bot._navigation.MoveVia(Outside(turret.Position, range + 200f)); return true; }
                    if (distance < range + 60f) { bot.Doing("wait for the wave"); bot.IssueMoveFine(Outside(turret.Position, range + 200f)); return true; }
                    return false; // clear the wave in front of it
                }
            }
            else if (bot.InEnemyTurretRange(target.Position, -100f)
                && bot.EnemyTurretCovering(target.Position) is { } guard && !_tanked(guard) && o.Target is not Nexus) return false;
            if (enemies.Count > 0 && o.Target is not Nexus && enemies.Any(e => bot.Estimate(e).Margin < -0.15f)) return false;
            bot.Doing(o.Why);
            if (distance > reach + 500f) bot._navigation.MoveVia(target.Position);
            else return bot._navigation.AttackUnit(target);
            return true;

            bool _tanked(BaseTurret t) => t.TargetUnit != me && Vector2.Distance(t.Position, me.Position) < 2200f && bot.TurretIsTanked(t);
        }

        private Vector2 Outside(Vector2 of, float range)
        {
            var back = bot.Owner.Position - of;
            return bot._navigation.SafeWalkable(of + (back.LengthSquared() > 1f ? Vector2.Normalize(back) : Vector2.UnitX) * range);
        }

        private bool GroupTick(TeamOrder o, float distance, float now, List<Champion> enemies)
        {
            var me = bot.Owner;
            if (me.BotRole == BotRole.Jungle || !Game.ObjectManager.GetAllChampions().Any(a => a.Team == me.Team && a.BotRole == BotRole.Jungle && !a.Stats.IsDead && a.IsBot))
                ConsiderObjective(now);
            if (enemies.Count == 0 || _engaged) { if (JoinObjective(now)) return true; }
            if (enemies.Count > 0 && !_engaged && bot._combat.PickChampionTarget(enemies) is { } foe)
            {
                bot.Doing($"fight {foe.Model} for {o.Why}");
                bot._combat.Fight(foe);
                return true;
            }
            if (distance > 650f)
            {
                // Wait for the others instead of arriving one by one.
                int close = Game.ObjectManager.GetAllChampions().Count(a => a.Team == me.Team && !a.Stats.IsDead && Vector2.Distance(a.Position, o.Point) < 2600f);
                int foes = Game.ObjectManager.GetAllChampions().Count(a => a.Team != me.Team && !a.Stats.IsDead && a.IsVisibleByTeam(me.Team) && Vector2.Distance(a.Position, o.Point) < 1800f);
                if (distance < 2300f && (foes > close || close < 2)) { bot.Doing("wait for the team"); return bot._navigation.HoldPosition(); }
                bot.Doing($"go to {o.Why}");
                bot._navigation.MoveVia(o.Point);
                return true;
            }
            foreach (var camp in JungleCamps.AllCamps())
                if (Vector2.Distance(camp.Position, o.Point) < 100f && ObjectiveSchedule.SpawnAt(me.Team, camp.CampIndex) is { } at && now > at + 3f
                    && !camp.Minions.OfType<NeutralMinion>().Any(m => !m.Stats.IsDead && m.IsVisibleByTeam(me.Team)))
                    TeamPlan.For(me.Team).PitIsEmpty(camp.CampIndex, now);
            bot.Doing($"hold {o.Why}");
            return bot._navigation.HoldPosition();
        }

        /// <summary>How far up the lane is safe. Whoever is alone on a side is a split pusher, whatever the order calls it.</summary>
        private float LimitOf(TeamOrder o, LaneView lane, float now)
        {
            if (o.Job == TeamJob.Hold) return Math.Max(lane.AllyTurretProgress + 200f, lane.TotalLength * 0.1f);
            bool alone = o.Job == TeamJob.Split || o.Lane is Lane.LANE_L or Lane.LANE_R && !bot.InLaningPhase
                && !lane.Allies.Any(a => a != bot.Owner && a.BotRole != BotRole.Support && Vector2.Distance(a.Position, bot.Owner.Position) < 2500f);
            return alone ? TeamPlan.For(bot.Owner.Team).SplitLimit(bot.Owner, now) * lane.TotalLength : lane.TotalLength;
        }

        /// <summary>Gets the bot to its wave, and no further up a side lane than is safe. The lane logic plays it from there.</summary>
        private bool WaveTick(TeamOrder o, float now)
        {
            if (bot._lane is not { } lane) return false;
            var me = bot.Owner;
            if (me.BotRole == BotRole.Support && bot._support.FindAdc() is { Stats.IsDead: false }) return false; // follows the carry
            float front = lane.EnemyFront >= 0 ? lane.EnemyFront - 700f : lane.AllyFront >= 0 ? lane.AllyFront - 300f : lane.TotalLength * 0.46f;
            front = Math.Clamp(front, lane.TotalLength * 0.12f, lane.TotalLength * 0.8f);
            float limit = LimitOf(o, lane, now);
            if (lane.MyProgress > limit && OffLane(lane, me.Position) < 1800f)
            {
                bot.Doing(o.Job == TeamJob.Hold ? o.Why : "not further up: too many missing");
                bot._navigation.TravelLane(PointAt(lane, Math.Max(0f, limit - 400f)));
                return true;
            }
            if (OffLane(lane, me.Position) < 1500f && Math.Abs(lane.MyProgress - front) < 5000f) return false;
            bot.Doing($"{o.Job.ToString().ToLowerInvariant()} {o.Lane}: {o.Why}");
            bot._navigation.MoveVia(PointAt(lane, Math.Min(front, limit - 300f)));
            return true;
        }
    }
}
