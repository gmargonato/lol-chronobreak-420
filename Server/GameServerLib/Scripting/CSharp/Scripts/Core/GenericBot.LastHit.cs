using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// The last-hit reservation: every engine tick a laner works out on which ticks its hit would kill each nearby minion,
/// plans the next two or three, and keeps its attack free for them. One roll per minion fumbles some on purpose.
/// </summary>
public partial class GenericBot
{
    internal sealed partial class Farming
    {
        /// <summary>Health our hit must have to spare: the prediction's remaining error.</summary>
        internal const float SafetyMargin = 4f;
        /// <summary>A minion this close to its window holds the bot: no other order may take it away.</summary>
        private const float HoldSeconds = 0.45f;
        private const float PlanSeconds = 2.5f;
        private const int PlanDepth = 3;
        /// <summary>How long a "late" mistake dithers over a minion nothing else is killing.</summary>
        private const float LateHesitation = 2.5f;

        /// <summary>Impact ticks, counted from now, on which our hit kills.</summary>
        internal readonly record struct Window(int First, int Last);

        /// <summary>A minion and the timing of our hit on it, all in ticks.</summary>
        internal readonly record struct Planned(LaneMinion Minion, Window Window, int Walk, int Swing, int Priority)
        {
            /// <summary>Seconds until the hit lands if started now.</summary>
            internal float Eta => EtaTicks * Navigation.TickSeconds;
            internal int EtaTicks { get; init; }
            /// <summary>The last tick the swing can still be started on.</summary>
            internal int LatestStart => Window.Last - Swing - Walk;
        }

        internal enum Mistake { None, Early, Late }

        private sealed class Fumble
        {
            public Mistake Kind;
            /// <summary>The mistake changed what the bot did: a death it did not get is intentional.</summary>
            public bool Done;
            public float OpenSince = -1f, FiredAt = -1f;
        }

        private readonly Dictionary<LaneMinion, Fumble> _fumbles = [];
        private readonly List<Planned> _plan = [];
        private readonly List<Planned> _late = [];

        /// <summary>The next minion the bot keeps its attack for.</summary>
        internal Planned? Reserved => _plan.Count > 0 ? _plan[0] : null;

        private void ForgetLastHits()
        {
            _plan.Clear();
            _late.Clear();
        }

        private bool InPlan(LaneMinion m) => _plan.Any(p => p.Minion == m);
        /// <summary>A minion the bot has already got wrong: it does not correct itself at once.</summary>
        private bool Fumbled(LaneMinion m) => _fumbles.TryGetValue(m, out var f) && f.Done;
        internal bool MadeMistake(LaneMinion m) => Fumbled(m);

        /// <summary>True when nothing that outranks a last hit owns the bot's orders.</summary>
        internal bool MayLastHit() =>
            bot._trading.Stance is not (LaneStance.Flee or LaneStance.AllIn)
            && bot._trading.Danger <= 0.75f // a gank may be coming: positioning backs us off
            && bot._mode is not (Mode.Retreat or Mode.Shop)
            && !bot._recall.IsEvading(GameSeconds)
            && (bot._mode != Mode.Recall || bot._voluntaryRecall);

        /// <summary>
        /// The impact ticks on which a hit of <paramref name="damage"/> kills: the minion is still alive even if every
        /// hit of that tick lands first, and low enough once all earlier ones have. When no tick is that certain, a tick
        /// shared with the hit that would kill it will do.
        /// </summary>
        internal static Window? KillWindow(float health, float damage, IReadOnlyList<Navigation.Hit> hits, int horizon)
        {
            for (int strict = 1; strict >= 0; strict--)
            {
                float before = health; // after every hit of an earlier tick
                int next = 0, first = -1;
                for (int tick = 0; tick <= horizon; tick++)
                {
                    float after = before;
                    while (next < hits.Count && hits[next].Tick <= tick) after -= hits[next++].Damage;
                    bool kills = before > 0 && before <= damage && (strict == 0 || after > 0);
                    if (kills && first < 0) first = tick;
                    else if (!kills && first >= 0) return new(first, tick - 1);
                    before = after;
                    if (before <= 0 && first < 0) break;
                }
                if (first >= 0) return new(first, horizon);
            }
            return null;
        }

        private Window? WindowFor(LaneMinion m, int horizon) =>
            KillWindow(m.Stats.CurrentHealth, bot._navigation.MyAutoDamage(m) - SafetyMargin,
                bot._navigation.IncomingHits(m, horizon), horizon);

        internal bool KillableAt(LaneMinion m, int tick) =>
            WindowFor(m, tick + 1) is { } w && w.First <= tick && tick <= w.Last;

        /// <summary>
        /// Rebuilds the plan: the order of up to three reachable minions that gets the most of them, given that each
        /// swing puts the attack on cooldown.
        /// </summary>
        internal void PlanLastHits(float now)
        {
            ForgetLastHits();
            var lane = bot._lane;
            if (lane is null || bot.Owner.BotRole == BotRole.Support || !MayLastHit()) return;
            float walk = bot.SteppingAside ? 0 : LastHitReachBeyondRange();
            bool turretFarming = Wave is WaveIntent.UnderTurret or WaveIntent.Siege;
            int horizon = Navigation.Ticks(PlanSeconds);
            int windup = Navigation.WindupTicks(bot.Owner);
            var candidates = new List<Planned>();
            foreach (var m in lane.EnemyMinions)
            {
                if (m.Stats.IsDead || !m.IsVisibleByTeam(bot.Owner.Team)
                    || m == _spellTarget && now <= _spellTargetUntil // already dying to our own spell
                    || Vector2.Distance(bot.Owner.Position, m.Position) > bot._navigation.MyAttackReach(m) + walk) continue;
                Vector2 spot = AttackSpotFor(m);
                if (!turretFarming && bot.InEnemyTurretRange(spot, 60) || !SafeToTake(spot)) continue;
                if (_fumbles.TryGetValue(m, out var fumble))
                {
                    // Still alive well after a botched swing: notice it again.
                    if (fumble.FiredAt >= 0 && now - fumble.FiredAt > 1.5f) { fumble.Done = false; fumble.Kind = Mistake.None; fumble.FiredAt = -1f; }
                    else if (fumble.FiredAt >= 0) continue;
                }
                int eta = Navigation.Ticks(bot._navigation.MyHitTime(m));
                if (WindowFor(m, eta + horizon) is not { } window) continue;
                int approach = Math.Max(0, eta - Navigation.Ticks(bot._navigation.MyAttackCooldown)
                    - windup - Navigation.Ticks(FlightSeconds(m, spot)));
                var planned = new Planned(m, window, approach, eta - approach - Navigation.Ticks(bot._navigation.MyAttackCooldown),
                    MinionPriority(m)) { EtaTicks = eta };
                if (fumble is { Kind: Mistake.Late }) _late.Add(planned);
                else if (window.Last >= eta) candidates.Add(planned);
            }
            if (candidates.Count == 0) return;
            int cooldown = Navigation.Ticks(bot._navigation.MyAttackCooldown);
            int period = Math.Max(1, Navigation.Ticks(Navigation.AttackPeriod(bot.Owner)));
            _plan.AddRange(BestOrder(candidates.OrderBy(c => c.Window.First).Take(5).ToList(), cooldown, period));
            // One roll per minion, on the minion the bot is about to take.
            if (Reserved is { } next && !_fumbles.ContainsKey(next.Minion)) _fumbles[next.Minion] = new Fumble { Kind = RollMistake() };
            if (_fumbles.Count > 24)
            {
                foreach (var dead in _fumbles.Keys.Where(m => m.Stats.IsDead && !lane.EnemyMinions.Contains(m)).Take(8).ToList())
                    _fumbles.Remove(dead);
            }
        }

        private float FlightSeconds(LaneMinion m, Vector2 from)
        {
            float speed = bot.Owner.IsMelee ? 0 : bot.Owner.AutoAttackSpell?.SpellData?.MissileSpeed ?? 0;
            return Navigation.FlightTicks(Vector2.Distance(from, m.Position), speed) * Navigation.TickSeconds;
        }

        /// <summary>A minion in range with no kill window that one hit of ours now would give one for our next swing.</summary>
        internal LaneMinion? PrepTarget()
        {
            int horizon = Navigation.Ticks(PlanSeconds) + Navigation.Ticks(Navigation.AttackPeriod(bot.Owner));
            int period = Math.Max(1, Navigation.Ticks(Navigation.AttackPeriod(bot.Owner)));
            foreach (var m in bot._lane!.EnemyMinions.OrderByDescending(MinionPriority))
            {
                if (m.Stats.IsDead || !m.IsVisibleByTeam(bot.Owner.Team) || Fumbled(m)
                    || !bot._navigation.InAttackRange(m, slack: 10f) || !SafeToTake(bot.Owner.Position)) continue;
                var hits = bot._navigation.IncomingHits(m, horizon);
                if (hits.Count == 0) continue;
                float damage = bot._navigation.MyAutoDamage(m), health = m.Stats.CurrentHealth;
                if (KillWindow(health, damage - SafetyMargin, hits, horizon) is not null) continue;
                int mine = Navigation.Ticks(bot._navigation.MyHitTime(m));
                if (health - hits.Where(h => h.Tick <= mine).Sum(h => h.Damage) <= damage) continue;
                hits.Add(new(mine, damage));
                hits.Sort(static (a, b) => a.Tick.CompareTo(b.Tick));
                if (KillWindow(health, damage - SafetyMargin, hits, horizon) is { } window && window.Last >= mine + period) return m;
            }
            return null;
        }

        /// <summary>Why a minion our hit would kill right now is not the one being swung at (telemetry only).</summary>
        internal string? Passed(LaneMinion m)
        {
            if (!SafeToTake(AttackSpotFor(m))) return "UNSAFE(exposure)";
            if (m == _spellTarget && GameSeconds <= _spellTargetUntil) return "BLOCKED_BY_GATE(spell)";
            return Reserved is { } next && next.Minion != m ? "OTHER(other-minion-first)" : null;
        }

        /// <summary>The sequence of up to <see cref="PlanDepth"/> hits worth the most, cannons first among equals.</summary>
        internal static List<Planned> BestOrder(IReadOnlyList<Planned> candidates, int cooldown, int period)
        {
            var best = new List<Planned>();
            var current = new List<Planned>();
            float bestScore = 0;
            void Extend(int ready, float score)
            {
                if (score > bestScore) { bestScore = score; best.Clear(); best.AddRange(current); }
                if (current.Count >= PlanDepth) return;
                foreach (var c in candidates)
                {
                    if (current.Any(p => ReferenceEquals(p.Minion, c.Minion))) continue;
                    int start = Math.Max(ready, c.Window.First - c.Swing - c.Walk);
                    if (start > c.LatestStart) continue;
                    current.Add(c);
                    // Sooner and dearer count for more, so a tie goes to the cannon and then to the hit that is due.
                    Extend(start + c.Walk + period, score + (1f + 0.3f * c.Priority - 0.0005f * start) * (1f - 0.05f * (current.Count - 1)));
                    current.RemoveAt(current.Count - 1);
                }
            }
            Extend(cooldown, 0);
            return best;
        }

        /// <summary>The minion to swing at on this tick, honouring the deliberate mistake rolled for it.</summary>
        private Planned? NextFire()
        {
            float now = GameSeconds;
            foreach (var late in _late)
            {
                var fumble = _fumbles[late.Minion];
                bool open = late.EtaTicks >= late.Window.First;
                if (open && fumble.OpenSince < 0) fumble.OpenSince = now;
                if (fumble.OpenSince >= 0) fumble.Done = true;
                // Swings as the minion dies to someone else; with nothing else on it, only hesitates for a long moment.
                if (late.EtaTicks > late.Window.Last && late.EtaTicks <= late.Window.Last + 8
                    || fumble.OpenSince >= 0 && now - fumble.OpenSince > LateHesitation && late.EtaTicks <= late.Window.Last) return late;
            }
            foreach (var planned in _plan)
            {
                var fumble = _fumbles.GetValueOrDefault(planned.Minion);
                if (fumble is { Kind: Mistake.Early })
                {
                    float damage = bot._navigation.MyAutoDamage(planned.Minion);
                    float left = bot._navigation.PredictHealth(planned.Minion, Math.Max(0, planned.Eta - Navigation.TickSeconds));
                    if (left > damage + SafetyMargin && left <= damage * 1.35f && bot._navigation.CanAttackNow)
                    {
                        fumble.Done = true;
                        return planned;
                    }
                    // The health jumped past the band: too late to be early, so be late.
                    if (planned.EtaTicks >= planned.Window.First) fumble.Kind = Mistake.Late;
                    continue;
                }
                if (planned.EtaTicks >= planned.Window.First
                    && bot._navigation.MyAttackCooldown <= Navigation.TickSeconds * 0.5f) return planned;
                return null; // the first in line is not due yet: nothing may jump the queue and spend the attack
            }
            return null;
        }

        private void MarkFired(LaneMinion m, float now)
        {
            if (_fumbles.TryGetValue(m, out var fumble) && fumble.Kind != Mistake.None) fumble.FiredAt = now;
        }

        internal Mistake RollMistake()
        {
            double roll = bot._lastHitRandom.NextDouble();
            double chance = bot._skill.LastHitMistakeChance;
            return roll >= chance ? Mistake.None : roll < chance * 0.6 ? Mistake.Early : Mistake.Late;
        }

        /// <summary>
        /// Low risk: walking to <paramref name="spot"/> and hitting from there costs under a tenth of our health, counting
        /// the minions on us and the enemy champions we would step into reach of.
        /// </summary>
        private bool SafeToTake(Vector2 spot)
        {
            float damage = bot._navigation.IncomingDps(bot.Owner, a => a is LaneMinion) * 1f;
            foreach (var enemy in bot._lane!.Enemies)
            {
                if (enemy.Stats.IsDead) continue;
                float reach = enemy.GetTotalAttackRange() + 50f;
                if (Vector2.Distance(enemy.Position, spot) <= reach && Vector2.Distance(enemy.Position, bot.Owner.Position) > reach)
                {
                    damage += Navigation.AutoDamage(enemy, bot.Owner);
                }
            }
            return damage <= bot.Owner.Stats.HealthPoints.Total * 0.1f;
        }

        /// <summary>
        /// False if a swing at <paramref name="target"/> would still have the attack on cooldown when the reserved minion
        /// has to be hit. All-ins and finishing off a champion are worth more than the minion.
        /// </summary>
        internal bool AllowsAttack(AttackableUnit target)
        {
            if (Reserved is not { } next || target == next.Minion || next.Minion.Stats.IsDead) return true;
            if (bot._trading.Stance == LaneStance.AllIn
                || target is Champion c && c.Stats.CurrentHealth <= bot._navigation.MyAutoDamage(c) * 2f) return true;
            int start = Navigation.Ticks(bot._navigation.MyAttackCooldown);
            return start > next.LatestStart // missed either way
                || start + Math.Max(1, Navigation.Ticks(Navigation.AttackPeriod(bot.Owner))) <= next.LatestStart;
        }

        /// <summary>
        /// Called by the decision tick: when the reserved hit is nearly due, stay on it (walking into range if needed)
        /// instead of letting a trade, a push or a trip take the bot elsewhere.
        /// </summary>
        internal bool HoldForLastHit()
        {
            if (Reserved is not { } next || next.Minion.Stats.IsDead
                || next.Window.First - next.EtaTicks > Navigation.Ticks(HoldSeconds)) return false;
            if (LastHitCommitted) return true;
            var m = next.Minion;
            bot.Doing($"wait for {MinionKindName(m)}");
            if (bot._mode != Mode.Recall) bot._mode = Mode.Lane;
            Vector2 away = bot.Owner.Position - m.Position;
            float reach = bot._navigation.MyAttackReach(m) - 20f;
            Vector2? spot = away.Length() > reach
                ? bot._navigation.SafeWalkable(m.Position + Vector2.Normalize(away) * reach) : null;
            bot._navigation.Orbwalk(null, spot);
            return true;
        }
    }
}
