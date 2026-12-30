using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// Vision: grabbing the free Warding Totem trinket (3340) and placing it at the lane's key river/jungle-entrance spots
/// at the right moments. No bot (including Support) buys Vision Wards, Stealth Wards, or Sightstone. Wards never drive any
/// decision here (fair play: the bot only uses what its team can already see).
/// </summary>
public partial class GenericBot
{
    internal sealed partial class Vision(GenericBot bot)
    {
        internal void Propose(float now)
        {
            if (BotTeamCoordinator.GetRally(bot.Owner.Team, now) is not null)
                return; // never leave an active Dragon/Baron rally to place a routine ward
            if (!PreparingObjective && now >= _wardRetryAt && !bot._farming.LastHitCommitted && bot._farming.Reserved is null
                && (bot.InLaningPhase || AnyOuterTurretDown)
                && (Destination.HasValue || bot._farming.Wave != WaveIntent.Siege))
                bot._actions.Offer(new(BotAction.Ward, 0.45f, "vision gap", Point: Destination,
                    Rule: Destination.HasValue ? Interruption.Commit : Interruption.Flexible,
                    BucketOverride: Destination.HasValue ? ActionBucket.Committed : ActionBucket.Default));
        }

        internal void Reconsider(float now)
        {
            if (!Destination.HasValue) return;
            if (PreparingObjective ? now >= _wardAttemptUntil : now > _wardAttemptUntil)
            {
                _wardRetryAt = now + 5f;
            }
            else if (_objectivePit is { } pit)
            {
                if (ObjectiveWardSafe(pit) && CanWardAt(Destination.Value)) return;
            }
            else if (bot.Owner.BotRole == BotRole.Jungle)
            {
                if (!bot.EnemyChampions(1000f).Any() && CanWardAt(Destination.Value)) return;
            }
            else if ((bot.InLaningPhase || AnyOuterTurretDown) && bot._trading.Stance is not (LaneStance.AllIn or LaneStance.Flee)
                && !bot._voluntaryRecall) return;
            CancelWard();
        }

        // All roles (including Support and Jungler) use only the free Warding Totem trinket (3340).
        // Purchased wards (2043 Vision Ward, 2044 Stealth Ward) and Sightstone (2049/2045) are intentionally excluded.
        private static readonly int[] _trinketItems = { 3340 };

        private List<(Vector2 Center, bool Primary)>? _wardPool;
        private Vector2? _wardBrush;
        private Vector2? _lastWardBrush;
        // The brushes used before that one, newest last: a bot that keeps warding the same place wards nothing.
        private readonly Queue<Vector2> _olderWardBrushes = new();
        private float _riverWardUntil;

        // Current attempt bookkeeping (per-bot, not shared/cached across bots).
        internal Vector2? Destination { get; private set; }
        private float _wardRetryAt;
        private Vector2? _objectivePit;
        internal bool PreparingObjective => _objectivePit.HasValue;

        internal void CancelWard()
        {
            _objectivePit = null;
            if (!Destination.HasValue) return;
            BotTeamCoordinator.ReleaseWard(bot.Owner);
            Destination = null;
        }
        private float _wardAttemptUntil;
        private int _wardItemInUse;

        /// <summary>Grabs the free Warding Totem trinket at the first shop (all roles including Support and Jungler [S17]).
        /// Never buys Vision Wards, Stealth Wards, or Sightstone. Returns true once it bought something this visit.</summary>
        internal bool BuyVision()
        {
            if (!bot.Owner.ItemInventory.HasItem(3340) && bot.TestUnitAICanBuyItem(3340) && bot.UnitAIBuyItem(3340))
            {
                bot.TraceEvent("bought Warding Totem");
                return true;
            }
            return false;
        }

        /// <summary>Walks to and places a ward at the current best spot, when it is a good, safe moment. Returns true
        /// while actively walking to / placing a ward (nothing else should act this tick).</summary>
        internal bool WardTick(float now)
        {
            if (PreparingObjective) return false;
            if (bot._lane is null || (!bot.InLaningPhase && !AnyOuterTurretDown))
            {
                CancelWard();
                return false;
            }

            if (now < _wardRetryAt || bot._navigation.IsWindingUp || bot._farming.LastHitCommitted) return false;

            int itemId = Destination is not null ? _wardItemInUse : _trinketItems.FirstOrDefault(bot.TestUnitAICanUseItemAt);
            if (itemId == 0)
            {
                CancelWard();
                return false; // nothing to ward with right now
            }

            float enemyClearance = Destination.HasValue ? 950f : 1200f;
            if (bot._trading.Stance is LaneStance.Flee or LaneStance.AllIn
                || (!Destination.HasValue && bot._farming.Wave == WaveIntent.Siege)
                || bot._lane.Enemies.Any(e => Vector2.Distance(e.Position, bot.Owner.Position) < enemyClearance)
                || (bot._lane.WaveBalance < -1.5f && bot._lane.AllyTurret is { } ownTurret
                    && Vector2.Distance(ownTurret.Position, bot.Owner.Position) < 900))
            {
                if (Destination.HasValue) _wardRetryAt = now + WardGiveUp;
                CancelWard();
                return false;
            }

            if (Destination is { } pending && (!CanWardAt(pending) || !bot.TestUnitAICanUseItemAt(itemId)))
            {
                _wardRetryAt = now + WardGiveUp;
                CancelWard();
                return false;
            }

            if (Destination is null)
            {
                if (PickWardSpot(now) is not { } choice)
                {
                    _wardRetryAt = now + 0.6f;
                    return false;
                }
                StartWard(choice.Center, choice.Target, itemId, now);
            }

            return ExecuteWard(now);
        }

        /// <summary>
        /// Allows Junglers (who have no lane) to place their Warding Totem in nearby river/objective brushes [S17].
        /// </summary>
        internal bool JungleWardTick(float now)
        {
            if (bot.Owner.BotRole != BotRole.Jungle || now < _wardRetryAt || bot._navigation.IsWindingUp)
                return false;
            if (bot.EnemyChampions(1100f).Any() || HealthRatio(bot.Owner) < 0.55f)
            {
                CancelWard();
                return false;
            }
            int itemId = Destination.HasValue ? _wardItemInUse : (bot.TestUnitAICanUseItemAt(3340) ? 3340 : 0);
            if (itemId == 0 || !bot.TestUnitAICanUseItemAt(itemId))
            {
                CancelWard();
                return false;
            }
            if (Destination.HasValue)
            {
                return ExecuteWard(now);
            }

            // Pick a nearby unwarded river or epic-objective brush within walking range.
            Vector2? pit = bot.PreparingPit(now);
            Vector2 anchor = pit ?? bot.Owner.Position;
            foreach (var brush in JungleCamps.Brushes.Select(b => b.Center)
                .Where(p => Vector2.Distance(p, anchor) <= 1600f && Vector2.Distance(p, bot.Owner.Position) <= 1800f)
                .OrderBy(p => Vector2.DistanceSquared(p, anchor)))
            {
                if (!CanWardAt(brush) || WardPoint(brush) is not { } target) continue;
                if (AlreadyWardedNear(brush, 1200f)) continue;
                if (bot.ThreatGrid.NetDangerAt(target) > 1.2f) continue;
                StartWard(brush, target, itemId, now);
                return ExecuteWard(now);
            }
            _wardRetryAt = now + 4f;
            return false;
        }

        /// <summary>Places vision near the assigned pit while the objective plan is active.</summary>
        internal bool PrepareObjective(Vector2 pit, float now)
        {
            if (_objectivePit is { } current)
            {
                if (current != pit)
                {
                    CancelWard();
                }
                else
                {
                    Reconsider(now);
                    if (!PreparingObjective) return false;
                    if (!bot.TestUnitAICanUseItemAt(_wardItemInUse))
                    {
                        CancelWard();
                        return false;
                    }
                }
            }
            else if (Destination.HasValue)
            {
                return false;
            }

            if (now < _wardRetryAt || bot._navigation.IsWindingUp || bot._farming.LastHitCommitted || bot._combat.TickChannel())
                return false;

            if (!PreparingObjective)
            {
                if (!ObjectiveWardSafe(pit) || BotTeamCoordinator.WardClaimed(bot.Owner, pit, now)) return false;
                int itemId = _trinketItems.FirstOrDefault(bot.TestUnitAICanUseItemAt);
                if (itemId == 0) return false;

                foreach (var brush in JungleCamps.Brushes.Select(b => b.Center)
                    .Where(p => Vector2.Distance(p, pit) <= 1200f)
                    .OrderBy(p => Vector2.DistanceSquared(p, pit)))
                {
                    if (!CanWardAt(brush) || WardPoint(brush) is not { } target) continue;
                    _objectivePit = pit;
                    StartWard(brush, target, itemId, now);
                    return ExecuteWard(now);
                }
                return false;
            }

            return ExecuteWard(now);
        }

        private bool ObjectiveWardSafe(Vector2 pit) =>
            !bot.Owner.Stats.IsDead && HealthRatio(bot.Owner) >= 0.55f
            && !bot._voluntaryRecall && !Support.IsChampionRecalling(bot.Owner)
            && bot._trading.Stance is not (LaneStance.AllIn or LaneStance.Flee)
            && bot._trading.Danger < BotSettings.Current.DangerLimit
            && !bot.InEnemyTurretRange(bot.Owner.Position, 60)
            && !bot.EnemyChampions(1000f).Any() && !bot.Units(pit, 1400f, true).OfType<Champion>().Any()
            && !AlreadyWardedNear(pit, 1500f);

        private void StartWard(Vector2 brush, Vector2 target, int itemId, float now)
        {
            _wardBrush = brush;
            Destination = target;
            _wardItemInUse = itemId;
            _wardAttemptUntil = now + BotSettings.Current.WardTripSeconds;
            BotTeamCoordinator.ReserveWard(bot.Owner, target, _wardAttemptUntil);
        }

        private bool ExecuteWard(float now)
        {
            Vector2 target = Destination!.Value;
            float dist = Vector2.Distance(bot.Owner.Position, target);
            Spell? spell = bot.GetItemSpell(_wardItemInUse, out _);
            float range = spell is { CastRange: > 0 } ? spell.CastRange : 550f;

            if (dist <= range)
            {
                if (bot.IssueUseItemAtPosition(_wardItemInUse, target))
                {
                    if (_lastWardBrush is { } previous && previous != _wardBrush) _olderWardBrushes.Enqueue(previous);
                    while (_olderWardBrushes.Count > 2) _olderWardBrushes.Dequeue();
                    _lastWardBrush = _wardBrush;
                    _riverWardUntil = 0;
                    bot.TraceEvent($"warded at ({target.X:0},{target.Y:0}) objective={PreparingObjective}");
                    CancelWard();
                    return true;
                }
                _wardRetryAt = now + 2f;
                // Couldn't place it (out of charges, interrupted): stop trying this tick.
                CancelWard();
                return false;
            }

            Vector2 destination = bot._navigation.SafeWalkable(target);
            if (PreparingObjective)
            {
                bot.Doing("ward objective approach");
                bot._navigation.MoveVia(destination);
            }
            else
            {
                bot.Doing("place ward");
                bot.IssueMoveFine(destination);
            }
            return true;
        }

        private const float WardReach = 2700f;
        /// <summary>Pause after a trip had to be dropped, so the bot does not start the same one again next tick.</summary>
        private const float WardGiveUp = 10f;

        private bool CanWardAt(Vector2 point) =>
            Vector2.Distance(bot.Owner.Position, point) <= WardReach
            && Game.Map.NavigationGrid.IsBush(point) && Game.Map.NavigationGrid.IsWalkable(point)
            && !BotTeamCoordinator.WardClaimed(bot.Owner, point, GameSeconds)
            && !bot.InEnemyTurretRange(point) && !AlreadyWardedNear(point)
            && !bot.Units(point, 1000f, true).OfType<Champion>().Any();

        // Only geometry is cached. Coverage, danger and the random draw belong to this attempt.
        private List<(Vector2 Center, bool Primary)> BuildWardPool(LaneView lane)
        {
            Vector2 middle = Game.Map.NavigationGrid.MiddleOfMap;
            float RiverOffset(Vector2 p) => Math.Abs(p.X + p.Y - middle.X - middle.Y);
            Vector2 crossing = lane.Path[0];
            for (float progress = 0; progress <= lane.TotalLength; progress += 100f)
            {
                var point = PointAt(lane, progress);
                if (RiverOffset(point) < RiverOffset(crossing)) crossing = point;
            }

            var nearby = JungleCamps.Brushes.Select(b => b.Center)
                .Where(c => Vector2.Distance(c, crossing) < 2600f)
                .OrderBy(c => Vector2.DistanceSquared(c, crossing)).ToList();
            var pool = new List<(Vector2, bool)>();
            bool mid = bot.Owner.BotLane == Lane.LANE_C;
            // Nearest river brush on each side of mid, or one at a side lane's river mouth.
            // On a side lane the river is on the inner side: the brush in the outer corner watches the lane, not a gank.
            bool Inner(Vector2 c) => mid || Vector2.Distance(c, middle) < Vector2.Distance(crossing, middle);
            var river = nearby.Where(c => RiverOffset(c) < 1400f && OffLane(lane, c) > 350f && Inner(c)
                && Vector2.Distance(c, crossing) > 250f);
            foreach (var side in river.GroupBy(c => mid && c.X > c.Y))
                foreach (var brush in side.Take(2))
                    pool.Add((brush, true));

            foreach (var c in nearby.Where(c => RiverOffset(c) < 1400f && OffLane(lane, c) > 350f && !Inner(c)).Take(2))
                pool.Add((c, false));

            // Entrance and tri-brush candidates sit just inland, beside the lane.
            foreach (var c in nearby.Where(c => RiverOffset(c) >= 1400f && OffLane(lane, c) is > 350f and < 1600f).Take(3))
                pool.Add((c, false));
            if (bot.Owner.BotLane == Lane.LANE_R)
                foreach (var c in nearby.Where(c => OffLane(lane, c) <= 350f).Take(3))
                    pool.Add((c, false));
            return pool;
        }

        private Vector2? WardPoint(Vector2 center)
        {
            var cells = JungleCamps.WardCells(center);
            if (cells.Count == 0) return null;
            // Cells are sorted from the interior out. Bias toward the inner half.
            int start = bot._random.Next(bot._random.Next(2) == 0 ? cells.Count : (cells.Count + 1) / 2);
            for (int i = 0; i < cells.Count; i++)
            {
                var point = cells[(start + i) % cells.Count];
                if (point != center && CanWardAt(point)) return point;
            }
            return cells.Contains(center) && CanWardAt(center) ? center : null;
        }

        internal static float WardWeight(bool primary, int groupSize, bool repeated, bool threatened) =>
            (primary ? 0.7f : 0.3f) / groupSize * (repeated ? 0.12f : 1f) * (threatened ? 2f : 1f);

        private (Vector2 Center, Vector2 Target)? PickWardSpot(float now)
        {
            if (_wardPool is null)
            {
                _wardPool = BuildWardPool(bot._lane!);
                bot.TraceEvent("ward pool " + string.Join(" ", _wardPool.Select(b => $"({b.Center.X:0},{b.Center.Y:0}){(b.Primary ? "river" : "")}")));
            }
            var options = _wardPool.Where(b => CanWardAt(b.Center)).ToList();
            var jungler = bot._memory.Sightings.Where(kv => now - kv.Value.Time <= 12f && HasSmite(kv.Key))
                .OrderByDescending(kv => kv.Value.Time).Select(kv => (Vector2?)kv.Value.Pos).FirstOrDefault();

            // Straight out of base only the lane's own brushes are in reach, which is how the same one got warded every
            // time. Walk up first, and settle for those only when the river stays out of reach for a while.
            if (_wardPool.Any(b => b.Primary) && !options.Any(b => b.Primary))
            {
                if (_riverWardUntil <= 0) _riverWardUntil = now + 40f;
                if (now < _riverWardUntil) return null;
            }

            while (options.Count > 0)
            {
                int primaryCount = options.Count(b => b.Primary);
                float Weight((Vector2 Center, bool Primary) b) => WardWeight(b.Primary,
                    b.Primary ? primaryCount : options.Count - primaryCount, b.Center == _lastWardBrush,
                    jungler is { } pos && Vector2.Distance(pos, b.Center) < 2200f)
                    * (_olderWardBrushes.Contains(b.Center) ? 0.4f : 1f)
                    * (1 + bot._memory.ApproachRisk(b.Center, now));
                float roll = bot._random.NextSingle() * options.Sum(Weight);
                int index = 0;
                while (index < options.Count - 1 && (roll -= Weight(options[index])) >= 0f) index++;
                var center = options[index].Center;
                if (WardPoint(center) is { } target) return (center, target);
                options.RemoveAt(index);
            }
            return null;
        }

        /// <summary>True if one of our wards (or trinket) already sits near <paramref name="spot"/>.</summary>
        internal bool AlreadyWardedNear(Vector2 spot, float range = 900f) =>
            Game.ObjectManager.GetUnitsInRange(spot, range, true)
                .Any(u => u.Team == bot.Owner.Team && (u.Model.Contains("Ward", StringComparison.OrdinalIgnoreCase)
                    || u.Model.Contains("Trinket", StringComparison.OrdinalIgnoreCase)));
    }
}
