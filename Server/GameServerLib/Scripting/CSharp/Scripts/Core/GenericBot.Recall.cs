using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using GameServerCore;
using GameServerCore.Enums;

namespace Chronobreak.GameServer.Scripting.CSharp;

public partial class GenericBot
{
    internal enum RecallUrgency { Voluntary, Emergency }
    internal enum RecallState { None, MovingToSpot, Channeling, Evading }
    internal enum RecallTier { WalkHome, InPlace, Turret1, Turret2, Brush, JunglePocket }

    /// <summary>
    /// Unified safe-recall planner and active channel monitor.
    /// Every recall (voluntary laner, low-HP emergency, support, roamer, jungler) uses the same logic,
    /// with strict fog-of-war fairness and rock-solid safety across all <see cref="BotSkill"/> tiers.
    /// </summary>
    internal sealed class Recall(GenericBot bot)
    {
        private const float ChannelSeconds = 8.0f;
        private const float ThreatScanRange = 3200f;
        private const float MinionScanRange = 2000f;
        private const float BrushScanRange = 1800f;
        private const float CompromisedLifetime = 15.0f;
        private const float ReplanInterval = 0.35f;
        private const float EvadeDuration = 1.2f;
        private const float AlmostDoneSeconds = 0.6f;

        private readonly List<(Vector2 Pos, float Until)> _compromised = [];
        private RecallState _state = RecallState.None;
        private RecallUrgency _urgency;
        private Vector2? _targetSpot;
        private RecallTier _targetTier;
        private BaseTurret? _targetTurret;
        private int _escalation;
        private float _replanAt;
        private float _evadeUntil;
        private float _lastChannelHp;

        internal RecallState State => _state;
        internal RecallTier TargetTier => _targetTier;
        internal Vector2? TargetSpot => _targetSpot;
        internal int EscalationLevel => _escalation;
        internal bool IsActive => _state != RecallState.None;
        internal bool IsEvading(float now) => _state == RecallState.Evading && now < _evadeUntil;

        internal void Reset()
        {
            _state = RecallState.None;
            _targetSpot = null;
            _targetTurret = null;
            _escalation = 0;
            _replanAt = 0;
            _evadeUntil = 0;
            _compromised.Clear();
        }

        private readonly record struct ThreatSnapshot(
            List<Champion> Enemies,
            List<(Champion Champ, Vector2 Pos, float Age)> Vanished,
            List<LaneMinion> Minions,
            List<BaseTurret> AllyTurrets,
            List<BaseTurret> EnemyTurrets,
            List<Champion> Allies);

        internal readonly record struct RecallCandidate(
            Vector2 Position,
            RecallTier Tier,
            float Score,
            BaseTurret? Turret = null,
            bool IsSafe = true);

        private float MoveSpeed => bot.Owner.Stats.MoveSpeed.Total > 10f ? bot.Owner.Stats.MoveSpeed.Total : 325f;

        private ThreatSnapshot GatherThreats(float now)
        {
            Vector2 me = bot.Owner.Position;
            var enemies = new List<Champion>();
            var allies = new List<Champion>();
            var vanished = new List<(Champion, Vector2, float)>();

            foreach (var c in Game.ObjectManager.GetAllChampions())
            {
                if (c == bot.Owner || c.Stats.IsDead) continue;
                if (c.Team == bot.Owner.Team)
                {
                    if (Vector2.Distance(c.Position, me) <= ThreatScanRange) allies.Add(c);
                    continue;
                }
                if (c.IsVisibleByTeam(bot.Owner.Team) && c.IsTargetable)
                {
                    if (Vector2.Distance(c.Position, me) <= ThreatScanRange) enemies.Add(c);
                }
                else if (bot._memory.Sightings.TryGetValue(c, out var seen))
                {
                    float age = now - seen.Time;
                    if (age >= 0f && age <= 8.0f && Vector2.Distance(seen.Pos, me) <= ThreatScanRange + age * 360f)
                    {
                        vanished.Add((c, seen.Pos, age));
                    }
                }
            }

            var minions = Game.ObjectManager.GetUnitsInRange(me, MinionScanRange, true)
                .OfType<LaneMinion>()
                .Where(m => m.Team != bot.Owner.Team && !m.Stats.IsDead && m.IsVisibleByTeam(bot.Owner.Team))
                .ToList();

            var allTurrets = Game.ObjectManager.GetObjects().Values.OfType<BaseTurret>()
                .Where(t => !t.Stats.IsDead).ToList();
            var allyTurrets = allTurrets.Where(t => t.Team == bot.Owner.Team).ToList();
            var enemyTurrets = allTurrets.Where(t => t.Team != bot.Owner.Team).ToList();

            return new ThreatSnapshot(enemies, vanished, minions, allyTurrets, enemyTurrets, allies);
        }

        private void PruneCompromised(float now) => _compromised.RemoveAll(c => now >= c.Until);

        private bool IsCompromised(Vector2 pos, float radius = 450f) =>
            _compromised.Any(c => Vector2.Distance(c.Pos, pos) <= radius);

        private void MarkCompromised(Vector2 pos, float now)
        {
            _compromised.Add((pos, now + CompromisedLifetime));
        }

        /// <summary>Starts the channel on the spot. For the one moment when hiding first costs more than being seen.</summary>
        internal bool RecallHere()
        {
            if (Support.IsChampionRecalling(bot.Owner)) return true;
            if (bot.EnemyChampions(1400f).Any() || bot.InEnemyTurretRange(bot.Owner.Position, 60f)
                || !bot.IssueTeleportToBaseOrder()) return false;
            _state = RecallState.Channeling;
            bot.Doing("recall at once: base in danger");
            return true;
        }

        /// <summary>Remaining channel time in seconds (0 if not channeling).</summary>
        private float RemainingChannelSeconds()
        {
            Spell? recall = bot.Owner.Spells[(int)SpellSlotType.BluePillSlot];
            if (recall?.State is not (SpellState.CASTING or SpellState.CHANNELING)) return 0f;
            float total = recall.ChannelDuration > 0f ? recall.ChannelDuration : ChannelSeconds;
            return Math.Max(0f, total - recall.CurrentChannelDuration);
        }

        /// <summary>Best-estimate intercept reach for an enemy champion (attacks + known offensive spell range).</summary>
        private static float EnemyReach(Champion enemy)
        {
            float reach = Math.Max(enemy.GetTotalAttackRange(), 550f);
            for (int slot = 0; slot < 4; slot++)
            {
                if (enemy.Spells[slot] is { Level: > 0, State: SpellState.READY } spell)
                {
                    var data = spell.SpellData;
                    if (data.TargetingType != TargetingType.Self && HarmsChampions(spell))
                    {
                        float r = SpellReach(spell);
                        if (r > reach && r <= 1400f) reach = r;
                    }
                }
            }
            return reach;
        }

        /// <summary>Estimated seconds for <paramref name="enemy"/> to reach strike range of <paramref name="spot"/>.</summary>
        private static float EnemyEta(Champion enemy, Vector2 spot)
        {
            float dist = Vector2.Distance(enemy.Position, spot);
            float gap = Math.Max(0f, dist - EnemyReach(enemy));
            float speed = enemy.Stats.MoveSpeed.Total > 10f ? enemy.Stats.MoveSpeed.Total : 350f;
            // Enemies actively moving toward the spot close slightly faster in practice (dashes/haste).
            if (IsHeadingToward(enemy, spot, 0.45f)) speed *= 1.15f;
            return gap / speed;
        }

        private static bool IsHeadingToward(Champion champ, Vector2 point, float dotThreshold)
        {
            if (champ.Waypoints is not { Count: > 0 }) return false;
            Vector2 heading = champ.Waypoints[^1] - champ.Position;
            Vector2 toPoint = point - champ.Position;
            if (heading.LengthSquared() < 1f || toPoint.LengthSquared() < 1f) return false;
            return Vector2.Dot(Vector2.Normalize(heading), Vector2.Normalize(toPoint)) >= dotThreshold;
        }

        private static bool HasClearLineOfSight(Vector2 from, Vector2 to)
        {
            var grid = Game.Map.NavigationGrid;
            // CastRay returns true if blocked.
            return !grid.CastRay(from, to, false, true);
        }

        private bool IsUnderEnemyTurret(Vector2 pos, List<BaseTurret> enemyTurrets, float margin = 60f) =>
            enemyTurrets.Any(t => Vector2.Distance(t.Position, pos) <= t.GetTotalAttackRange() + bot.Owner.CollisionRadius + margin);

        private bool IsBehindAllyTurret(Vector2 pos, BaseTurret turret, float maxDist = 900f)
        {
            Vector2 spawn = bot.Owner.GetSpawnPosition();
            float dTurret = Vector2.Distance(turret.Position, spawn);
            float dPos = Vector2.Distance(pos, spawn);
            return dPos < dTurret - 120f && Vector2.Distance(pos, turret.Position) <= maxDist;
        }

        private bool IsTurretDiveable(BaseTurret turret, ThreatSnapshot threats, float myHp)
        {
            if (HealthRatio(turret) < 0.15f) return true;
            float tRange = turret.GetTotalAttackRange();
            int enemyMinionsInRange = threats.Minions.Count(m => Vector2.Distance(m.Position, turret.Position) <= tRange + 250f);
            int enemiesNearTurret = threats.Enemies.Count(e => Vector2.Distance(e.Position, turret.Position) <= 1300f);
            int alliesNearTurret = threats.Allies.Count(a => Vector2.Distance(a.Position, turret.Position) <= 1300f) + 1;
            if (enemyMinionsInRange >= 2 && enemiesNearTurret > 0) return true;
            if (enemiesNearTurret > alliesNearTurret && enemiesNearTurret >= 2) return true;
            if (myHp < 0.25f && enemiesNearTurret >= 1) return true;
            return false;
        }

        private static bool EnemyFlankingTurret(Vector2 myPos, BaseTurret turret, ThreatSnapshot threats, Vector2 spawn)
        {
            float myDist = Vector2.Distance(myPos, spawn);
            float turretDist = Vector2.Distance(turret.Position, spawn);
            return threats.Enemies.Any(e =>
            {
                float eDist = Vector2.Distance(e.Position, spawn);
                return eDist < Math.Min(myDist, turretDist) + 250f && Vector2.Distance(e.Position, myPos) <= 1800f;
            });
        }

        private static bool SegmentCrossesTurret(Vector2 a, Vector2 b, List<BaseTurret> enemyTurrets, float margin = 60f)
        {
            Vector2 ab = b - a;
            float len2 = ab.LengthSquared();
            foreach (var t in enemyTurrets)
            {
                float r = t.GetTotalAttackRange() + margin;
                if (Vector2.Distance(a, t.Position) <= r) continue; // already inside, walking out is fine
                float u = len2 < 1f ? 0f : Math.Clamp(Vector2.Dot(t.Position - a, ab) / len2, 0f, 1f);
                if (Vector2.Distance(t.Position, a + ab * u) <= r) return true;
            }
            return false;
        }

        #region Fast-tick channel monitor

        /// <summary>
        /// Runs every engine tick while channeling recall.
        /// Rock-solid across all skill levels: compares incoming skillshot/global-ult impact ETA against
        /// remaining recall channel time, holds if recall finishes first, otherwise cancels and dodges immediately.
        /// </summary>
        internal bool FastTickMonitor(float now)
        {
            if (!Support.IsChampionRecalling(bot.Owner)) return false;
            float remaining = RemainingChannelSeconds();
            Vector2 me = bot.Owner.Position;

            // 1. Incoming line missiles (skillshots & global ultimates like Ezreal R, Ashe R, Jinx R).
            foreach (var obj in Game.ObjectManager.GetObjects().Values)
            {
                if (obj is not SpellLineMissile missile || missile.IsToRemove()) continue;
                var origin = missile.SpellOrigin;
                if (origin?.Caster is not Champion caster || caster.Team == bot.Owner.Team) continue;
                if (!origin.SpellData.Flags.HasFlag(SpellDataFlags.AffectEnemies)) continue;
                float dist = Vector2.Distance(missile.Position, me);
                if (dist > 3500f) continue;

                float width = Math.Clamp(origin.Data.LineWidth, 55f, 240f) + bot.Owner.CollisionRadius;
                if (Reactions.Sidestep(missile.Position, missile.Destination, me, width, line: true) is not { } spot)
                    continue;

                float speed = Math.Max(1f, missile.Speed);
                float impactTime = Math.Max(0f, dist - bot.Owner.CollisionRadius) / speed;
                if (remaining < impactTime - 0.15f)
                {
                    // Recall completes safely before the missile arrives — hold!
                    continue;
                }

                bot.TraceEvent($"recall fast-cancel: dodging {origin.SpellName} from {caster.Model} (impact {impactTime:F2}s <= rem {remaining:F2}s)");
                AbortAndDodge(spot, now, caster.Position);
                return true;
            }

            // 2. Visible enemy spell wind-ups (line/area/location casts about to release).
            foreach (var enemy in bot.EnemyChampions(1600f))
            {
                for (int slot = 0; slot < 4; slot++)
                {
                    if (enemy.Spells[slot] is not { State: SpellState.CASTING, CurrentCastInfo: { } cast } spell) continue;
                    var data = spell.SpellData;
                    if (data.TargetingType is not (TargetingType.Direction or TargetingType.Area or TargetingType.Location)
                        || !data.Flags.HasFlag(SpellDataFlags.AffectEnemies)) continue;

                    Vector2 start = enemy.Position;
                    Vector2 end = cast.TargetPosition.ToVector2();
                    bool line = data.TargetingType == TargetingType.Direction;
                    if (line && Vector2.DistanceSquared(start, end) > 1f)
                        end = start + Vector2.Normalize(end - start) * spell.CastRange;
                    float width = Math.Clamp(data.CastRadius.ElementAtOrDefault(Math.Max(0, spell.Level - 1)), 55f, 220f)
                        + bot.Owner.CollisionRadius;
                    if (Reactions.Sidestep(start, end, me, width, line) is not { } spot) continue;

                    float castDelay = data.OverrideCastTime > 0f ? data.OverrideCastTime : 0.25f;
                    float missileSpeed = Math.Max(600f, data.MissileSpeed);
                    float impactTime = castDelay + (line ? Vector2.Distance(start, me) / missileSpeed : 0.15f);
                    if (remaining < impactTime - 0.15f) continue;

                    bot.TraceEvent($"recall fast-cancel: dodging {spell.SpellName} cast from {enemy.Model} (impact {impactTime:F2}s <= rem {remaining:F2}s)");
                    AbortAndDodge(spot, now, enemy.Position);
                    return true;
                }
            }

            // 3. Periodic damage (e.g. Ignite/poison) doesn't break recall: pop a shield/heal if critical.
            if (HealthRatio(bot.Owner) <= 0.25f && bot.RecentDamageRatio(now, 0.8f) > 0.04f)
            {
                var threats = bot.EnemyChampions(1400f).ToList();
                bot._combat.UseDefensiveSummoners(threats);
            }

            return false;
        }

        private void AbortAndDodge(Vector2 dodgeSpot, float now, Vector2 threatPos)
        {
            bot.Owner.IssueOrDelayOrder(OrderType.Stop, null!, Vector2.Zero);
            bot.ResetOrderThrottle();
            MarkCompromised(bot.Owner.Position, now);
            _escalation = Math.Min(2, _escalation + 1);
            _state = RecallState.Evading;
            _evadeUntil = now + EvadeDuration;
            _replanAt = _evadeUntil;

            if (Game.Map.NavigationGrid.IsWalkable(dodgeSpot, bot.Owner.PathfindingRadius))
            {
                bot.IssueMoveFine(dodgeSpot);
            }
            else
            {
                Vector2 away = bot.Owner.Position - threatPos;
                away = away.LengthSquared() > 1f ? Vector2.Normalize(away) : Vector2.Normalize(bot.Owner.GetSpawnPosition() - bot.Owner.Position);
                bot.IssueMoveFine(bot._navigation.SafeWalkable(bot.Owner.Position + away * 300f));
            }
            bot.Doing("dodge during recall");
        }

        #endregion

        #region Main Tick

        internal void Tick(float now, RecallUrgency urgency)
        {
            bot._mode = Mode.Recall;
            bot.ClearUnitAIAttackTarget();
            _urgency = urgency;
            PruneCompromised(now);

            var threats = GatherThreats(now);
            bool recalling = Support.IsChampionRecalling(bot.Owner);

            // Detect unexpected channel break (e.g. non-periodic damage cancelled Recall in Recall.cs).
            if (_state == RecallState.Channeling && !recalling)
            {
                bool tookDamage = bot.Owner.Stats.CurrentHealth < _lastChannelHp - 1f;
                if (tookDamage || threats.Enemies.Any(e => Vector2.Distance(e.Position, bot.Owner.Position) < 1200f))
                {
                    bot.TraceEvent("recall interrupted by damage/threat, escalating");
                    AbortAndEscalate(now, threats, threats.Enemies.FirstOrDefault()?.Position);
                    return;
                }
                _state = RecallState.None;
            }

            // Active channel monitoring on decision tick.
            if (recalling)
            {
                _state = RecallState.Channeling;
                _lastChannelHp = bot.Owner.Stats.CurrentHealth;
                bot.Doing("recalling");
                if (ShouldAbortChannel(now, threats, out var threatPos, out var reason))
                {
                    bot.TraceEvent($"recall abort ({reason}), escalating to level {Math.Min(2, _escalation + 1)}");
                    AbortAndEscalate(now, threats, threatPos);
                }
                return;
            }

            // Brief evasion separation window immediately after an abort: keep moving to escalated spot.
            if (IsEvading(now))
            {
                if (_targetSpot is { } evadeDest)
                {
                    bot.Doing("evade recall threat");
                    MoveTo(evadeDest);
                }
                return;
            }

            // Always walk home if already on the doorstep or faster than recalling.
            Vector2 spawn = bot.Owner.GetSpawnPosition();
            float walkHomeTime = Vector2.Distance(bot.Owner.Position, spawn) / MoveSpeed;
            if (walkHomeTime <= ChannelSeconds + 1.0f)
            {
                _targetSpot = spawn;
                _targetTier = RecallTier.WalkHome;
                _state = RecallState.MovingToSpot;
                bot._combat.UseDefensiveSummoners(threats.Enemies);
                bot.Doing("walk home");
                bot.IssueMoveToPositionOrder(spawn);
                return;
            }

            // Re-plan candidate spot periodically (or when none is chosen).
            if (_targetSpot is null || now >= _replanAt || IsCompromised(_targetSpot.Value, 300f))
            {
                _replanAt = now + ReplanInterval;
                var best = SelectBestCandidate(now, urgency, threats);
                _targetSpot = best.Position;
                _targetTier = best.Tier;
                _targetTurret = best.Turret;

                if (best.Tier == RecallTier.WalkHome)
                {
                    _state = RecallState.MovingToSpot;
                    bot._combat.UseDefensiveSummoners(threats.Enemies);
                    bot.Doing("walk home");
                    bot.IssueMoveToPositionOrder(spawn);
                    return;
                }
            }

            Vector2 spot = _targetSpot.Value;
            float distToSpot = Vector2.Distance(bot.Owner.Position, spot);
            bool atSpot = distToSpot <= 190f || _targetTier == RecallTier.InPlace;

            if (atSpot)
            {
                // Final live safety gate right before pressing B.
                if (IsPositionSafeToStartChannel(bot.Owner.Position, threats, urgency))
                {
                    bot.Doing("recall");
                    if (bot.IssueTeleportToBaseOrder())
                    {
                        _state = RecallState.Channeling;
                        _lastChannelHp = bot.Owner.Stats.CurrentHealth;
                        return;
                    }
                }
                else
                {
                    // Spot became unsafe on arrival: mark compromised and escalate immediately.
                    bot.TraceEvent("recall spot unsafe on arrival, escalating");
                    AbortAndEscalate(now, threats, threats.Enemies.FirstOrDefault()?.Position);
                    return;
                }
            }

            _state = RecallState.MovingToSpot;
            bot.Doing(_targetTier == RecallTier.Brush ? "walk to recall brush" : "walk to recall spot");
            MoveTo(spot);
        }

        private void MoveTo(Vector2 destination)
        {
            if (bot._lane is not null && OffLane(bot._lane, bot.Owner.Position) < 1200f && OffLane(bot._lane, destination) < 1200f)
            {
                bot._navigation.TravelLane(destination);
            }
            else
            {
                bot._navigation.MoveVia(destination);
            }
        }

        private bool ShouldAbortChannel(float now, ThreatSnapshot threats, out Vector2? threatPos, out string reason)
        {
            threatPos = null;
            reason = "";
            Vector2 me = bot.Owner.Position;
            float remaining = RemainingChannelSeconds();

            // Always abort if someone is actively targeting/auto-attacking us.
            if (TestUnitUnderAttack(bot.Owner))
            {
                threatPos = threats.Enemies.FirstOrDefault()?.Position;
                reason = "under attack";
                return true;
            }

            // Almost-done guard: if recall completes in <= 0.6s and nobody is already in reach, hold and finish.
            bool inReachNow = threats.Enemies.Any(e => Vector2.Distance(e.Position, me) <= EnemyReach(e));
            if (remaining <= AlmostDoneSeconds && !inReachNow)
            {
                return false;
            }

            bool inBrush = Game.Map.NavigationGrid.IsBush(me);
            BaseTurret? guardingTurret = threats.AllyTurrets.FirstOrDefault(t => IsBehindAllyTurret(me, t));

            // 1. Inside an allied turret's protection: watch for dives and flanks.
            if (guardingTurret is not null)
            {
                bool flanked = EnemyFlankingTurret(me, guardingTurret, threats, bot.Owner.GetSpawnPosition());
                if (flanked)
                {
                    var flanker = threats.Enemies.MinBy(e => Vector2.Distance(e.Position, bot.Owner.GetSpawnPosition()));
                    threatPos = flanker?.Position;
                    reason = "flanked behind turret";
                    return true;
                }

                bool diveable = IsTurretDiveable(guardingTurret, threats, HealthRatio(bot.Owner));
                foreach (var enemy in threats.Enemies)
                {
                    float distToTurret = Vector2.Distance(enemy.Position, guardingTurret.Position);
                    float eta = EnemyEta(enemy, me);
                    if ((distToTurret <= guardingTurret.GetTotalAttackRange() + 100f || diveable)
                        && eta <= remaining + 0.8f)
                    {
                        threatPos = enemy.Position;
                        reason = $"turret dive by {enemy.Model}";
                        return true;
                    }
                }
                return false;
            }

            // 2. Inside a brush: stay calm if enemies pass outside; abort only if facechecked/approached.
            if (inBrush)
            {
                foreach (var enemy in threats.Enemies)
                {
                    float dist = Vector2.Distance(enemy.Position, me);
                    float eta = EnemyEta(enemy, me);
                    if (dist <= 500f || (IsHeadingToward(enemy, me, 0.5f) && eta <= remaining + 0.6f))
                    {
                        threatPos = enemy.Position;
                        reason = $"brush approached by {enemy.Model}";
                        return true;
                    }
                }
                return false;
            }

            // 3. Open ground: strict ETA check against enemies and nearby closing minions.
            foreach (var enemy in threats.Enemies)
            {
                float eta = EnemyEta(enemy, me);
                if (eta <= remaining + 1.0f)
                {
                    threatPos = enemy.Position;
                    reason = $"open ground threat {enemy.Model} (eta {eta:F1}s)";
                    return true;
                }
            }
            if (threats.Minions.Any(m => Vector2.Distance(m.Position, me) <= 650f))
            {
                reason = "enemy minion closing";
                return true;
            }
            return false;
        }

        private void AbortAndEscalate(float now, ThreatSnapshot threats, Vector2? threatPos)
        {
            if (Support.IsChampionRecalling(bot.Owner))
            {
                bot.Owner.IssueOrDelayOrder(OrderType.Stop, null!, Vector2.Zero);
                bot.ResetOrderThrottle();
            }
            MarkCompromised(bot.Owner.Position, now);
            _escalation = Math.Min(2, _escalation + 1);
            _state = RecallState.Evading;
            _evadeUntil = now + EvadeDuration;
            _replanAt = _evadeUntil;

            bot._combat.UseReactiveDefense(now);
            bot._combat.UseDefensiveSummoners(threats.Enemies);

            // Pick escalated fallback immediately on this same tick.
            var fallback = SelectBestCandidate(now, RecallUrgency.Emergency, threats);
            Vector2 dest = fallback.Position;

            // Flank-aware check: never run toward or straight through the closest threat/flanker.
            if (threatPos is { } tp)
            {
                Vector2 toDest = dest - bot.Owner.Position;
                Vector2 toThreat = tp - bot.Owner.Position;
                float threatDist = toThreat.Length();
                float destDist = toDest.Length();
                bool runsThroughThreat = threatDist > 1f && destDist > 1f && threatDist < destDist + 150f
                    && Vector2.Dot(toDest / destDist, toThreat / threatDist) > 0.35f;
                if (runsThroughThreat || Vector2.Distance(dest, tp) < threatDist - 100f)
                {
                    Vector2 away = threatDist > 1f ? -(toThreat / threatDist) : Vector2.Normalize(bot.Owner.GetSpawnPosition() - bot.Owner.Position);
                    dest = bot._navigation.SafeWalkable(bot.Owner.Position + away * 550f);
                }
            }

            _targetSpot = dest;
            _targetTier = fallback.Tier;
            _targetTurret = fallback.Turret;
            MoveTo(dest);
            bot.Doing("escalate recall");
        }

        #endregion

        #region Candidate Generation & Scoring

        /// <summary>Public query for modules (e.g. Support) that only need a safe fallback coordinate.</summary>
        internal Vector2 PickSafeSpot(float now, RecallUrgency urgency = RecallUrgency.Voluntary)
        {
            PruneCompromised(now);
            var threats = GatherThreats(now);
            return SelectBestCandidate(now, urgency, threats).Position;
        }

        private RecallCandidate SelectBestCandidate(float now, RecallUrgency urgency, ThreatSnapshot threats)
        {
            var candidates = GenerateCandidates(threats);
            RecallCandidate best = default;
            float bestScore = float.MinValue;

            // The spot it is walking to stays the goal unless another is clearly better. Without this the pocket
            // "a bit nearer to base" moves along with the bot and is never reached.
            if (_state == RecallState.MovingToSpot && _targetSpot is { } goal && _targetTier is not (RecallTier.WalkHome or RecallTier.InPlace)
                && !IsCompromised(goal, 300f))
            {
                candidates.Add(new RecallCandidate(goal, _targetTier, 0f, _targetTurret));
            }
            int kept = _state == RecallState.MovingToSpot && candidates[^1].Position == _targetSpot ? candidates.Count - 1 : -1;
            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                float score = ScoreCandidate(c, now, urgency, threats) + (i == kept ? 200f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c with { Score = score };
                }
            }

            // Dynamic walk-home comparison: if walking to fountain is about as fast (or faster), just walk.
            Vector2 spawn = bot.Owner.GetSpawnPosition();
            float walkHomeTime = Vector2.Distance(bot.Owner.Position, spawn) / MoveSpeed;
            float bestRecallTime = (Vector2.Distance(bot.Owner.Position, best.Position) / MoveSpeed) + ChannelSeconds;
            if (walkHomeTime <= bestRecallTime + 1.5f || (_escalation >= 2 && bestScore < -500f))
            {
                return new RecallCandidate(spawn, RecallTier.WalkHome, walkHomeTime, IsSafe: true);
            }

            return best.Score > float.MinValue ? best : new RecallCandidate(spawn, RecallTier.WalkHome, 0f, IsSafe: true);
        }

        private List<RecallCandidate> GenerateCandidates(ThreatSnapshot threats)
        {
            var list = new List<RecallCandidate>();
            Vector2 me = bot.Owner.Position;
            Vector2 spawn = bot.Owner.GetSpawnPosition();
            float myHp = HealthRatio(bot.Owner);

            // 1. In-place candidate (strictly gated in scoring; never wins in open lane near threats).
            list.Add(new RecallCandidate(me, RecallTier.InPlace, 0f));

            // 2. Allied turrets ordered from closest to deeper toward base (Tier 1 & Tier 2).
            var ownTurrets = threats.AllyTurrets
                .Where(t => Vector2.Distance(t.Position, spawn) <= Vector2.Distance(me, spawn) + 600f
                    || Vector2.Distance(t.Position, me) <= 1800f)
                .OrderBy(t => Vector2.Distance(t.Position, me))
                .ToList();

            // For laners, prefer their own lane's standing turrets in order (outer -> inner -> inhib).
            if (bot._lane is not null)
            {
                var laneTurrets = new[] { 3, 2, 1 }
                    .Select(idx => LaneTurret.GetTurret(bot.Owner.Team, bot.Owner.BotLane, idx))
                    .Where(t => t is not null && !t.Stats.IsDead)
                    .Cast<BaseTurret>()
                    .ToList();
                if (laneTurrets.Count > 0) ownTurrets = laneTurrets;
            }

            int turretTierCount = 0;
            foreach (var turret in ownTurrets)
            {
                if (turretTierCount >= 2) break;
                Vector2 spot = SpotBehindTurret(turret, spawn);
                var tier = turretTierCount == 0 ? RecallTier.Turret1 : RecallTier.Turret2;
                list.Add(new RecallCandidate(spot, tier, 0f, turret));
                turretTierCount++;
            }

            // 3. Defensive brush candidates (from NavigationGrid grass clusters).
            foreach (var (center, _) in JungleCamps.Brushes)
            {
                float d = Vector2.Distance(me, center);
                if (d > BrushScanRange) continue;
                Vector2 cell = PickInteriorBrushCell(center, threats);
                if (IsUnderEnemyTurret(cell, threats.EnemyTurrets, 120f)) continue;
                list.Add(new RecallCandidate(cell, RecallTier.Brush, 0f));
            }

            // 4. Own-jungle wall pocket fallback (especially for junglers or cut-off roamers).
            Vector2 towardBase = spawn - me;
            towardBase = towardBase.LengthSquared() > 1f ? Vector2.Normalize(towardBase) : new Vector2(-1, 0);
            Vector2 pocket = bot._navigation.SafeWalkable(me + towardBase * 650f);
            if (!IsUnderEnemyTurret(pocket, threats.EnemyTurrets, 120f))
            {
                list.Add(new RecallCandidate(pocket, RecallTier.JunglePocket, 0f));
            }

            // Keep low-HP dive logic visible even if lane turret list is empty.
            _ = myHp;
            return list;
        }

        private Vector2 SpotBehindTurret(BaseTurret turret, Vector2 spawn)
        {
            Vector2 toBase = spawn - turret.Position;
            Vector2 backDir = toBase.LengthSquared() > 1f ? Vector2.Normalize(toBase) : new Vector2(-1, 0);
            Vector2 side = new(-backDir.Y, backDir.X);
            float sideOffset = bot.Owner.BotRole == BotRole.Support ? 320f : 180f;
            Vector2 spot = turret.Position + backDir * 550f + side * sideOffset;
            return bot._navigation.SafeWalkable(spot);
        }

        private Vector2 PickInteriorBrushCell(Vector2 brushCenter, ThreatSnapshot threats)
        {
            var cells = JungleCamps.WardCells(brushCenter);
            if (cells.Count == 0) return bot._navigation.SafeWalkable(brushCenter);

            Vector2 spawn = bot.Owner.GetSpawnPosition();
            if (threats.Enemies.Count > 0)
            {
                var nearest = threats.Enemies.MinBy(e => Vector2.Distance(e.Position, brushCenter))!;
                return cells.OrderByDescending(c => Vector2.Distance(c, nearest.Position) - Vector2.Distance(c, spawn) * 0.1f).First();
            }
            return cells.OrderBy(c => Vector2.Distance(c, spawn)).First();
        }

        private float ScoreCandidate(RecallCandidate c, float now, RecallUrgency urgency, ThreatSnapshot threats)
        {
            Vector2 me = bot.Owner.Position;
            Vector2 spawn = bot.Owner.GetSpawnPosition();
            float myHp = HealthRatio(bot.Owner);
            float travelTime = Vector2.Distance(me, c.Position) / MoveSpeed;
            float exposureWindow = travelTime + ChannelSeconds;

            // Rock-solid baseline safety margin across ALL skill levels.
            float margin = urgency == RecallUrgency.Emergency ? 2.0f : 1.0f;
            // Personality caution can only add extra safety, never lower the floor.
            margin += bot._personality.Caution * 0.6f;

            float score = -bot.ThreatGrid.NetDangerAt(c.Position) * 140f;

            // Hard disqualifier: inside enemy turret range or path crosses an enemy turret.
            if (IsUnderEnemyTurret(c.Position, threats.EnemyTurrets, 120f)) return -10000f;
            if (SegmentCrossesTurret(me, c.Position, threats.EnemyTurrets, 80f)) return -5000f;

            // Hard penalty for recently compromised spots (prevents looping back).
            if (IsCompromised(c.Position, 450f)) score -= 2000f;

            // Escalation forces strictly safer tiers.
            if (_escalation >= 1 && c.Tier == RecallTier.InPlace) score -= 1200f;
            if (_escalation >= 1 && c.Tier == RecallTier.Turret1) score -= 450f;
            if (_escalation >= 2 && c.Tier is RecallTier.Brush or RecallTier.Turret1) score -= 400f;

            // Path safety: penalize walking closer to a visible enemy champion.
            foreach (var enemy in threats.Enemies)
            {
                float dNow = Vector2.Distance(me, enemy.Position);
                float dSpot = Vector2.Distance(c.Position, enemy.Position);
                if (dSpot < dNow - 120f && dNow < 1800f) score -= 700f;
            }

            // Enemy ETA vs exposure window.
            float minEta = float.MaxValue;
            foreach (var enemy in threats.Enemies)
            {
                float eta = EnemyEta(enemy, c.Position);
                if (eta < minEta) minEta = eta;
                if (eta < exposureWindow + margin)
                {
                    score -= (exposureWindow + margin - eta) * (urgency == RecallUrgency.Emergency ? 220f : 150f);
                }
            }

            // Vanished enemy uncertainty circles (expanding at 360 u/s).
            foreach (var (_, pos, age) in threats.Vanished)
            {
                float radius = age * 360f + 700f;
                float dist = Vector2.Distance(c.Position, pos);
                if (dist < radius) score -= (radius - dist) * 0.12f;
            }

            // Turret protection & diveability.
            if (c.Tier is RecallTier.Turret1 or RecallTier.Turret2 && c.Turret is not null)
            {
                bool diveable = IsTurretDiveable(c.Turret, threats, myHp);
                bool flanked = EnemyFlankingTurret(c.Position, c.Turret, threats, spawn);
                if (diveable || flanked)
                {
                    score -= 600f;
                }
                else
                {
                    score += c.Tier == RecallTier.Turret1 ? 420f : 380f;
                }
            }
            else if (c.Tier == RecallTier.InPlace)
            {
                bool behindTurret = threats.AllyTurrets.Any(t => IsBehindAllyTurret(me, t));
                bool inBrush = Game.Map.NavigationGrid.IsBush(me);
                if (!behindTurret && !inBrush)
                {
                    // Never recall in open ground in front of turrets when enemies or minions can reach it.
                    if (threats.Enemies.Count > 0 || threats.Minions.Count > 0) score -= 900f;
                    else if (threats.Vanished.Count > 0) score -= 250f;
                    // Nobody around at all: every step to a better place only costs time.
                }
            }

            // Minion vision & wave arrival penalty.
            int closeMinions = threats.Minions.Count(m => Vector2.Distance(m.Position, c.Position) <= 1100f);
            if (closeMinions > 0 && c.Tier != RecallTier.Brush)
            {
                score -= 550f + closeMinions * 80f;
            }

            // Brush concealment vs. "watched walking in".
            if (c.Tier == RecallTier.Brush || (c.Tier == RecallTier.InPlace && Game.Map.NavigationGrid.IsBush(c.Position)))
            {
                bool watched = threats.Enemies.Any(e => Vector2.Distance(e.Position, c.Position) < 1200f && HasClearLineOfSight(e.Position, c.Position));
                bool minionInside = threats.Minions.Any(m => Vector2.Distance(m.Position, c.Position) < 650f);
                if (watched || minionInside)
                {
                    score -= 800f;
                }
                else
                {
                    score += 240f;
                    // User preference: when pushed near the enemy tower with the enemy laner dead/missing,
                    // prefer ducking into a nearby safe brush over walking all the way back to outer turret.
                    bool pushedFar = bot._lane is { } lane && lane.MyProgress > lane.TotalLength * 0.50f && lane.Enemies.Count == 0;
                    bool isJungler = bot.Owner.BotRole == BotRole.Jungle;
                    if (pushedFar || isJungler) score += 260f;
                }
            }

            // Memory gank/approach risk.
            score -= bot._memory.ApproachRisk(c.Position, now) * 180f;

            // Travel cost (prefer nearby safe spots over distant redundant ones).
            score -= travelTime * 35f;

            return score;
        }

        private bool IsPositionSafeToStartChannel(Vector2 pos, ThreatSnapshot threats, RecallUrgency urgency)
        {
            if (TestUnitUnderAttack(bot.Owner)) return false;
            if (IsUnderEnemyTurret(pos, threats.EnemyTurrets, 120f)) return false;

            bool behindTurret = threats.AllyTurrets.Any(t => IsBehindAllyTurret(pos, t));
            bool inBrush = Game.Map.NavigationGrid.IsBush(pos);

            // Behind an un-diveable allied turret: safe if no flanker and nobody actively diving.
            if (behindTurret)
            {
                var turret = threats.AllyTurrets.First(t => IsBehindAllyTurret(pos, t));
                if (EnemyFlankingTurret(pos, turret, threats, bot.Owner.GetSpawnPosition())) return false;
                if (IsTurretDiveable(turret, threats, HealthRatio(bot.Owner)) && threats.Enemies.Any(e => EnemyEta(e, pos) < ChannelSeconds))
                    return false;
                return true;
            }

            // Inside an un-watched brush: safe if no enemy minion or close enemy champion is inside/entering.
            if (inBrush)
            {
                if (threats.Minions.Any(m => Vector2.Distance(m.Position, pos) <= 650f)) return false;
                if (threats.Enemies.Any(e => Vector2.Distance(e.Position, pos) <= 650f)) return false;
                if (threats.Enemies.Any(e => Vector2.Distance(e.Position, pos) < 1200f && HasClearLineOfSight(e.Position, pos))) return false;
                return true;
            }

            // Open ground: require no close enemy minions and generous ETA margin.
            if (threats.Minions.Any(m => Vector2.Distance(m.Position, pos) <= 1050f)) return false;
            float requiredEta = ChannelSeconds + (urgency == RecallUrgency.Emergency ? 1.5f : 0.8f);
            return threats.Enemies.All(e => EnemyEta(e, pos) >= requiredEta);
        }

        #endregion
    }
}
