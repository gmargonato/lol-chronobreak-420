using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// Jungler ganks. Champion-agnostic. After the clear, the jungle evaluator (GenericBot.Jungle.cs) weighs a gank
/// on the best laner (low health, pushed away from its turret, an ally nearby) against its other options. A gank
/// walks to a brush beside the lane on the far side from the enemy turret (or straight at the target when there
/// is no brush), waits there until the target is in reach, then commits to that one champion (never minions)
/// until it dies, escapes, reaches its turret, or the jungler gets low.
/// </summary>
public partial class GenericBot
{
    internal sealed partial class Jungle
    {
        internal Vector2 LastKnownGank => _gankLastPosition;

        internal enum GankStage { None, Approach, Ambush, Engage }

        internal Champion? GankTarget { get; private set; }
        internal GankStage Stage { get; private set; } = GankStage.None;
        private Vector2? _ambushSpot;
        private float _gankStageStart;
        private float _gankLastSeen;
        private float _gankCooldownUntil;
        private Vector2 _gankLastPosition;
        private Champion? _previousGank;
        private float _previousGankAt;
        private float _ambushDelay;
        private int _ganks, _gankKills;

        // Only laners within this walking distance: further ganks arrive after the target has moved on.
        private const float GankSearchRange = 4800f;

        /// <summary>Runs a gank the jungle evaluator started. Returns true while ganking (it issued this tick's orders).</summary>
        internal bool GankTick(float now, List<Champion> enemiesNear)
        {
            if (bot.Owner.BotRole != BotRole.Jungle || GankTarget is null)
            {
                return false;
            }
            return ContinueGank(now);
        }

        /// <summary>The playstyle's bar for a gank: Cautious 1.1, Balanced 0.9, Aggressive 0.75.</summary>
        private float GankThreshold => 0.9f + bot.Style.EngageAdvantage;

        private bool CounterGank(Champion enemy) =>
            enemy.TargetUnit is Champion ally && ally.Team == bot.Owner.Team && ally != bot.Owner && !ally.Stats.IsDead
            && Vector2.Distance(enemy.Position, bot.Owner.Position) < 2800f
            && Vector2.Distance(enemy.Position, ally.Position) < 1100f;

        // Keep the best score dominant while allowing close alternatives.
        internal static int GankIndex(float[] scores, float roll)
        {
            float best = scores.Max();
            float Weight(float score) => Math.Max(0f, score - best + 0.3f);
            float remaining = roll * scores.Sum(Weight);
            for (int i = 0; i < scores.Length; i++)
                if ((remaining -= Weight(scores[i])) < 0f) return i;
            return Array.IndexOf(scores, best);
        }

        private Champion? PickGankTarget(out float bestScore, float extra = 0f)
        {
            bestScore = 0f;
            var candidates = new List<(Champion Enemy, float Score)>();
            float threshold = GankThreshold + extra;
            foreach (var enemy in Game.ObjectManager.GetAllChampions())
            {
                if (enemy.Team == bot.Owner.Team || enemy.Stats.IsDead || !enemy.IsTargetable || !enemy.IsVisibleByTeam(bot.Owner.Team))
                {
                    continue;
                }
                float dist = Vector2.Distance(enemy.Position, bot.Owner.Position);
                if (dist > GankSearchRange || Vector2.Distance(enemy.Position, enemy.GetSpawnPosition()) < 4000)
                {
                    continue; // too far, or at home
                }
                var (turret, turretDist) = NearestTurretOf(enemy.Team, enemy.Position);
                float turretRange = turret?.GetTotalAttackRange() ?? 775f;
                // It needs room to be caught before it gets back to its turret, and more room the longer our walk
                // (a laner 4000 away has time to walk back while we come).
                if (turret is not null && turretDist < turretRange + 350 + dist / 4f)
                {
                    continue; // too close to its turret: no gank
                }
                bool allyNear = Game.ObjectManager.GetAllChampions()
                    .Any(a => a.Team == bot.Owner.Team && a != bot.Owner && !a.Stats.IsDead && Vector2.Distance(a.Position, enemy.Position) < 1300);
                float pushed = Math.Clamp((turretDist - 1200f) / 3000f, 0f, 1f);
                float score = (1f - HealthRatio(enemy)) * 1.5f + (allyNear ? 0.8f : 0f) + pushed * 0.8f - dist / 8000f
                    - bot.ThreatGrid.NetDangerAt(enemy.Position) * 0.25f;
                if (CounterGank(enemy)) score += 0.55f;
                if (enemy == _previousGank && GameSeconds - _previousGankAt < 90f && HealthRatio(enemy) < 0.55f)
                    score += 0.18f;
                // Two against two, as it will be when we get there. A lost or endless fight is no gank, whoever is low.
                var fight = bot.EstimateFight(enemy, enemy.Position, 0.3f);
                if (fight.Margin < 0.05f || fight.Kill >= FightEstimate.Never && fight.Margin < 0.4f) continue;
                score += fight.Margin * 0.6f - 0.2f;
                int visits = VisitsTo(enemy);
                if (visits >= 2 && fight.Kill > 3f) continue;
                score -= visits * 0.3f;
                if (score >= threshold) candidates.Add((enemy, score));
            }
            if (candidates.Count == 0) return null;
            var choice = candidates[GankIndex(candidates.Select(c => c.Score).ToArray(), bot._jungleRng.NextSingle())];
            bestScore = choice.Score;
            return choice.Enemy;
        }

        private readonly List<(Champion Who, float At)> _visits = [];

        /// <summary>How often we came for this enemy in the last three minutes without getting it.</summary>
        private int VisitsTo(Champion enemy)
        {
            _visits.RemoveAll(v => GameSeconds - v.At > 180f);
            return _visits.Count(v => v.Who == enemy);
        }

        private void StartGank(Champion target, float score, float now)
        {
            _visits.Add((target, now));
            GankTarget = target;
            _gankLastSeen = now;
            _ganks++;
            _gankLastPosition = target.Position;
            _ambushDelay = 1.2f + bot._personality.Patience * 2f + bot._jungleRng.NextSingle();
            _ambushSpot = CounterGank(target) || bot._jungleRng.NextSingle() < 0.15f ? null : PickAmbushSpot(target);
            // No brush: still walk up to it (Approach, straight at it) instead of "engaging" from far away.
            SetGankStage(GankStage.Approach, now);
            bot.TraceEvent($"gank #{_ganks} on {target.Model} (score {score:0.00}, hp {HealthRatio(target):P0}, at ({target.Position.X:0},{target.Position.Y:0}) {AreaName(target.Position)}), " +
                       (_ambushSpot is { } s ? $"ambush brush ({s.X:0},{s.Y:0}) {AreaName(s)}" : "no brush, direct"));
        }

        /// <summary>
        /// A brush 350-1300 units from the target that is not further toward the target's turret than the target
        /// itself, so the approach comes from the side or from behind instead of down the lane in front of it.
        /// </summary>
        private Vector2? PickAmbushSpot(Champion target)
        {
            var (turret, turretDist) = NearestTurretOf(target.Team, target.Position);
            var candidates = JungleCamps.Brushes
                .Select(b => b.Center)
                .Where(c => Vector2.Distance(c, target.Position) is > 350 and < 1300)
                .Where(c => turret is null || Vector2.Distance(c, turret.Position) >= turretDist - 250)
                .Where(c => !bot.InEnemyTurretRange(c, 150) && Game.Map.NavigationGrid.IsWalkable(c, bot.Owner.PathfindingRadius))
                .OrderBy(c => Math.Abs(Vector2.Distance(c, target.Position) - 700f) + 0.35f * Vector2.Distance(c, bot.Owner.Position))
                .Take(3).ToList();
            return candidates.Count > 0 ? candidates[bot._jungleRng.Next(bot._jungleRng.Next(candidates.Count) + 1)] : null;
        }

        private bool ContinueGank(float now)
        {
            var target = GankTarget!;
            bool visible = !target.Stats.IsDead && target.IsVisibleByTeam(bot.Owner.Team);
            if (visible)
            {
                _gankLastSeen = now;
                _gankLastPosition = target.Position;
            }

            // Exit conditions, in priority order.
            if (target.Stats.IsDead)
            {
                _gankKills++;
                _visits.RemoveAll(v => v.Who == target);
                return EndGank($"KILL on {target.Model} ({_gankKills}/{_ganks} ganks)", now, cooldown: 20f);
            }
            if (now - _gankLastSeen > (Stage == GankStage.Engage ? 2f : 4f))
            {
                return EndGank($"lost sight of {target.Model}", now, cooldown: 30f);
            }
            var odds = !visible ? default : Stage == GankStage.Engage ? bot.Estimate(target) : bot.EstimateFight(target, target.Position, 0.3f);
            if (HealthRatio(bot.Owner) < 0.3f && !odds.Finishes)
            {
                return AbortGank("own health too low", now, cooldown: 45f);
            }
            if (!visible)
            {
                bot.ClearUnitAIAttackTarget();
                if (Vector2.Distance(bot.Owner.Position, _gankLastPosition) < 200f || bot.InEnemyTurretRange(_gankLastPosition, 100))
                    return EndGank("lost target at last sighting", now, 18f);
                bot._navigation.MoveVia(_gankLastPosition);
                return true;
            }
            if (odds.Losing && !(odds.Finishes && odds.Kill < 1.5f))
            {
                return AbortGank($"it turned ({odds.Margin:0.00}: {odds.Why[0]})", now, 18f);
            }
            if (CounterGank(target) && Stage != GankStage.Engage)
            {
                _ambushSpot = null;
                if (Stage == GankStage.Ambush) SetGankStage(GankStage.Approach, now);
            }
            var (turret, turretDist) = NearestTurretOf(target.Team, target.Position);
            if (turret is not null && turretDist < turret.GetTotalAttackRange() + 100
                && !(Stage == GankStage.Engage && bot.DiveWorks(target, turret, odds, now, out _)))
            {
                return AbortGank($"{target.Model} reached its turret", now, cooldown: 30f);
            }

            float dist = Vector2.Distance(target.Position, bot.Owner.Position) - target.CollisionRadius - bot.Owner.CollisionRadius;
            float engageRange = bot.Owner.GetTotalAttackRange() + 450f;
            bool seen = bot.Owner.IsVisibleByTeam(target.Team);

            switch (Stage)
            {
                case GankStage.Approach:
                    if (now - _gankStageStart > 30f)
                    {
                        return AbortGank("approach took too long", now, cooldown: 30f);
                    }
                    if (dist <= engageRange)
                    {
                        SetGankStage(GankStage.Engage, now);
                        break;
                    }
                    // Re-pick the brush if the target moved a lot.
                    if (_ambushSpot is { } spot && Vector2.Distance(spot, target.Position) > 1900)
                    {
                        _ambushSpot = PickAmbushSpot(target);
                    }
                    bot._mode = Mode.Gank;
                    if (_ambushSpot is not { } brush)
                    {
                        bot.Doing($"gank {target.Model}: approach directly {(seen ? "(SEEN)" : "(hidden)")}");
                        bot._navigation.MoveVia(target.Position);
                        return true;
                    }
                    if (Vector2.Distance(bot.Owner.Position, brush) <= 120 && Game.Map.NavigationGrid.IsBush(bot.Owner.Position))
                    {
                        SetGankStage(GankStage.Ambush, now);
                        return true; // wait in the brush from the next tick on
                    }
                    bot.Doing($"gank {target.Model}: approach brush {(seen ? "(SEEN)" : "(hidden)")}");
                    bot._navigation.MoveVia(brush);
                    return true;

                case GankStage.Ambush:
                    // Jump out when the target walks into reach; if it stays put (farming) go in after a few seconds,
                    // since its turret is far enough away (checked above) for the walk-in to land.
                    if (dist <= engageRange || ((seen || now - _gankStageStart > _ambushDelay) && dist <= 1700))
                    {
                        SetGankStage(GankStage.Engage, now);
                        break;
                    }
                    if (now - _gankStageStart > _ambushDelay + 3f || dist > 2200)
                    {
                        return AbortGank($"{target.Model} never came close to the brush", now, cooldown: 25f);
                    }
                    bot.Doing($"gank {target.Model}: waiting in brush, {dist:0} away {(seen ? "(SEEN)" : "(hidden)")}");
                    bot._mode = Mode.Gank;
                    bot.ClearUnitAIAttackTarget();
                    if (Vector2.Distance(bot.Owner.Position, _ambushSpot!.Value) > 60)
                    {
                        bot.IssueMoveToPositionOrder(_ambushSpot.Value);
                    }
                    return true;
            }

            // Engage: this champion only.
            if (now - _gankStageStart > 15f)
            {
                return AbortGank($"fight with {target.Model} dragged on", now, cooldown: 30f);
            }
            // Leaving the brush can start up to ~1700 away: only call it an escape once the chase had time to close.
            if (dist > 2000 || (dist > 1500 && now - _gankStageStart > 2.5f))
            {
                return AbortGank($"{target.Model} escaped", now, cooldown: 30f);
            }
            bot.Doing($"gank {target.Model}: engage ({HealthRatio(target):P0} hp, {dist:0} away)");
            bot._combat.Fight(target);
            bot._mode = Mode.Gank;
            return true;
        }

        private void SetGankStage(GankStage stage, float now)
        {
            if (stage != Stage)
            {
                bot.TraceEvent($"gank stage {Stage} -> {stage}" + (GankTarget is { } t
                    ? $" ({t.Model} {Vector2.Distance(t.Position, bot.Owner.Position):0} away, jungler {(bot.Owner.IsVisibleByTeam(t.Team) ? "SEEN" : "hidden")}, from {AreaName(bot.Owner.Position)})"
                    : ""));
            }
            Stage = stage;
            _gankStageStart = now;
        }

        // Consume the decision so generic combat cannot reacquire the target on this tick.
        private bool AbortGank(string why, float now, float cooldown)
        {
            EndGank(why, now, cooldown);
            bot._retreatUntil = now + 1.5f;
            bot.Retreat();
            return true;
        }

        internal bool EndGank(string why, float now, float cooldown)
        {
            bot.TraceEvent($"gank over: {why}");
            _previousGank = GankTarget;
            _previousGankAt = now;
            GankTarget = null;
            Stage = GankStage.None;
            _ambushSpot = null;
            _gankCooldownUntil = now + cooldown;
            bot.ClearUnitAIAttackTarget();
            ResetChoice();
            return false;
        }

        /// <summary>The nearest living turret of <paramref name="team"/> to a point.</summary>
        internal static (BaseTurret? Turret, float Distance) NearestTurretOf(TeamId team, Vector2 pos)
        {
            BaseTurret? best = null;
            float bestDist = float.MaxValue;
            foreach (var t in Game.ObjectManager.GetObjects().Values.OfType<BaseTurret>())
            {
                if (t.Team != team || t.Stats.IsDead)
                {
                    continue;
                }
                float d = Vector2.Distance(t.Position, pos);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = t;
                }
            }
            return (best, bestDist);
        }
    }
}
