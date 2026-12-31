using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// The attack model: exact auto-attack timing and damage for any unit (champion, minion, turret), the basic attacks
/// in progress or in flight around the bot (seen every engine tick), health prediction from them, and the bot's own
/// orbwalker (attack, then move during the gap between attacks without cancelling the hit).
/// Fair play: only attacks by units the bot's team can see are tracked.
/// </summary>
public partial class GenericBot
{
    internal sealed partial class Navigation
    {
        internal void OnDeath()
        {
            _attackers.Clear();
            _pendingHits.Clear();
            _viaPoints.Clear();
            _viaDest = new(float.NaN, float.NaN);
            _aggressors.Clear();
            bot.ClearUnitAIAttackTarget();
            bot.ResetOrderThrottle();
        }

        /// <summary>A basic attack that will (or already did start to) hit <see cref="Target"/> at <see cref="LandTime"/>.</summary>
        private sealed class PendingHit
        {
            public required ObjAIBase Attacker;
            public required AttackableUnit Target;
            public float CastStart;
            public float ReleaseTime; // wind-up end: melee damage lands here, a ranged missile leaves here
            public float LandTime;
            public float Damage;
            public Spell? Swing;
            /// <summary>The engine's missile for this swing: it says exactly how far the hit still has to fly.</summary>
            public SpellMissile? Missile;
            public float Speed;
        }

        /// <summary>A hit due in <see cref="Tick"/> engine ticks (0: later this tick).</summary>
        internal readonly record struct Hit(int Tick, float Damage);

        /// <summary>What an attacker was last seen doing, for predicting its next attacks on the same target.</summary>
        private sealed class AttackerState
        {
            public required AttackableUnit Target;
            public float CastStart;
        }

        private const float TrackRadius = 2200f;
        private readonly List<PendingHit> _pendingHits = [];
        private readonly Dictionary<ObjAIBase, AttackerState> _attackers = [];
        /// <summary>Visible units that have a target, attacking it now or about to.</summary>
        private readonly List<ObjAIBase> _aggressors = [];
        internal float LastTrackTime { get; private set; }

        #region Timing and damage

        /// <summary>Seconds from the start of a basic attack to its release (the engine's <see cref="Spell.GetCastTime"/>).</summary>
        internal static float AttackWindup(ObjAIBase unit) =>
            unit.AutoAttackSpell is { } aa ? Math.Max(0.05f, aa.GetCastTime(true)) : 0.3f;

        /// <summary>Seconds between the starts of two basic attacks.</summary>
        internal static float AttackPeriod(ObjAIBase unit)
        {
            float aps = unit.Stats.GetTotalAttackSpeed();
            return aps > 0.01f ? 1f / aps : 2f;
        }

        /// <summary>Seconds per engine tick. Every hit happens on a tick, so hit times are counted in ticks.</summary>
        internal static float TickSeconds => Game.Time.DeltaTime > 0 ? Game.Time.DeltaTime / 1000f : 1f / 30f;

        /// <summary>Ticks it takes for <paramref name="seconds"/> to pass.</summary>
        internal static int Ticks(float seconds) => Math.Max(0, (int)MathF.Ceiling(seconds / TickSeconds - 0.01f));

        /// <summary>Ticks from the start of a swing to its release.</summary>
        internal static int WindupTicks(ObjAIBase unit) => Math.Max(1, Ticks(AttackWindup(unit)));

        /// <summary>Ticks a missile needs after its release; it flies to the target's centre.</summary>
        internal static int FlightTicks(float distance, float speed) => speed > 0 ? Math.Max(1, Ticks(distance / speed)) : 0;

        /// <summary>Basic-attack missile speed (0 for melee units, whose hit lands at the end of the wind-up).</summary>
        private static float AttackMissileSpeed(ObjAIBase unit)
        {
            if (unit.IsMelee || unit.AutoAttackSpell is null
                || unit.AutoAttackSpell.Data?.CastType == CastType.CAST_Instant && unit.AutoAttackSpell.Script is not IBasicAttackProjectile)
            {
                return 0f;
            }
            float speed = unit.AutoAttackSpell.SpellData.MissileSpeed;
            return speed > 0 ? speed : 0f;
        }

        /// <summary>Missile flight time from <paramref name="from"/> to <paramref name="target"/> (0 for melee).</summary>
        private static float AttackTravelTime(ObjAIBase attacker, AttackableUnit target, Vector2? from = null)
        {
            float speed = AttackMissileSpeed(attacker);
            if (speed <= 0)
            {
                return 0f;
            }
            return FlightTicks(Vector2.Distance(from ?? attacker.Position, target.Position), speed) * TickSeconds;
        }

        /// <summary>
        /// Damage one basic attack from <paramref name="attacker"/> deals to <paramref name="target"/>, computed the way the
        /// engine applies it: unit-type ratio, armor mitigation, then the bot handicap multiplier. Crits are not counted.
        /// </summary>
        internal static float AutoDamage(ObjAIBase attacker, AttackableUnit target)
        {
            float raw = attacker.Stats.AttackDamage.Total * target.GetAttackRatio(attacker);
            float damage = target.GetPostMitigationDamage(raw, DamageType.DAMAGE_TYPE_PHYSICAL, attacker);
            return damage * Game.Config.BotBuffs.DamageMultiplier(attacker, target);
        }

        /// <summary>
        /// Damage an ability of <paramref name="attacker"/> would deal, as the engine would apply it, for a raw amount and type.
        /// </summary>
        internal static float SpellDamage(ObjAIBase attacker, AttackableUnit target, float raw, DamageType type)
        {
            float damage = target.GetPostMitigationDamage(raw * target.GetAttackRatio(attacker), type, attacker);
            return damage * Game.Config.BotBuffs.DamageMultiplier(attacker, target);
        }

        /// <summary>The bot's own range for a basic attack against <paramref name="target"/>, centre to centre, as the engine checks it.</summary>
        internal float MyAttackReach(AttackableUnit target) => bot.Owner.GetTotalAttackRange();

        /// <summary>True if <paramref name="target"/> is in the bot's basic-attack range from <paramref name="from"/>.</summary>
        internal bool InAttackRange(AttackableUnit target, Vector2? from = null, float slack = 0f) =>
            Vector2.Distance(from ?? bot.Owner.Position, target.Position) <= MyAttackReach(target) - slack;

        #endregion

        #region Tracking (every engine tick)

        /// <summary>
        /// Called from <see cref="Update"/> every engine tick. Records every visible basic attack that starts within
        /// <see cref="TrackRadius"/>, drops cancelled ones, and forgets hits that have landed.
        /// </summary>
        internal void TrackAttacks(float now)
        {
            LastTrackTime = now;

            _aggressors.Clear();
            foreach (var unit in Game.ObjectManager.GetUnitsInRange(bot.Owner.Position, TrackRadius, true))
            {
                if (unit is not ObjAIBase ai || ai.Stats.IsDead || ai.AutoAttackSpell is null)
                {
                    continue;
                }
                var aa = ai.AutoAttackSpell;
                if (ai.TargetUnit is not { } target || target.Stats.IsDead)
                {
                    continue;
                }
                if (ai.Team != bot.Owner.Team && !ai.IsVisibleByTeam(bot.Owner.Team))
                {
                    continue; // fair play: an attacker in the fog is unknown to us
                }
                _aggressors.Add(ai);
                if (aa.State != SpellState.CASTING)
                {
                    continue;
                }
                float castStart = now - aa.CurrentCastTime;
                if (_attackers.TryGetValue(ai, out var known) && known.Target == target && Math.Abs(known.CastStart - castStart) < 0.02f)
                {
                    continue; // already recorded this swing
                }
                float windup = WindupTicks(ai) * TickSeconds;
                var missile = aa.CurrentCastInfo?.Missile as SpellMissile;
                float speed = missile?.Speed ?? AttackMissileSpeed(ai);
                _attackers[ai] = new AttackerState { Target = target, CastStart = castStart };
                _pendingHits.Add(new PendingHit
                {
                    Attacker = ai,
                    Target = target,
                    CastStart = castStart,
                    ReleaseTime = castStart + windup,
                    LandTime = castStart + windup + AttackTravelTime(ai, target),
                    Damage = AutoDamage(ai, target),
                    Swing = aa,
                    Missile = missile,
                    Speed = speed
                });
            }

            // Drop hits that landed, whose target died, or whose swing was cancelled before release.
            _pendingHits.RemoveAll(h =>
            {
                if (h.Target.Stats.IsDead || now > h.LandTime + 0.5f || TicksUntil(h, now) is null)
                {
                    return true;
                }
                // A swing stopped before its release never hits.
                return now < h.ReleaseTime - 0.034f && Visible(h.Attacker)
                    && (h.Attacker.Stats.IsDead || !StillSwinging(h) || h.Attacker.TargetUnit != h.Target);
            });

            // Forget attackers that died or stopped attacking a while ago.
            foreach (var key in _attackers.Where(kv => kv.Key.Stats.IsDead || kv.Value.Target.Stats.IsDead
                         || now - kv.Value.CastStart > AttackPeriod(kv.Key) * 2.5f + 0.5f).Select(kv => kv.Key).ToList())
            {
                _attackers.Remove(key);
            }
        }

        #endregion

        #region Health prediction

        private static bool StillSwinging(PendingHit hit) =>
            hit.Swing is { State: SpellState.CASTING } swing && Math.Abs(Game.Time.GameTime / 1000f - swing.CurrentCastTime - hit.CastStart) < 0.02f;

        /// <summary>Ticks until a swing already under way hits; null once it has, so no hit is counted twice.</summary>
        private static int? TicksUntil(PendingHit hit, float now)
        {
            bool swinging = StillSwinging(hit);
            int release = swinging ? Math.Max(0, Ticks(hit.ReleaseTime - hit.CastStart - hit.Swing!.CurrentCastTime)) : 0;
            if (hit.Missile is { } missile)
            {
                if (missile.IsToRemove()) return null;
                return release + FlightTicks(Vector2.Distance(missile.Position, hit.Target.Position), hit.Speed);
            }
            if (hit.Speed <= 0)
            {
                return swinging ? release : null; // melee damage lands at the release
            }
            if (swinging) return release + FlightTicks(Vector2.Distance(hit.Attacker.Position, hit.Target.Position), hit.Speed);
            // A projectile a script fired in place of the attack missile: only the clock tells.
            return now > hit.LandTime ? null : Ticks(hit.LandTime - now);
        }

        private const int OverdueTicks = 6;

        /// <summary>
        /// Every basic-attack hit expected on <paramref name="unit"/> within <paramref name="horizon"/> ticks, soonest
        /// first. With <paramref name="includeFuture"/>, minions and turrets keep swinging at their attack speed, and
        /// those that have just picked this target start at once (champions are unpredictable: one more swing at most).
        /// </summary>
        internal List<Hit> IncomingHits(AttackableUnit unit, int horizon, bool includeFuture = true, ObjAIBase? except = null)
        {
            float now = LastTrackTime;
            var hits = new List<Hit>();
            foreach (var hit in _pendingHits)
            {
                if (hit.Target == unit && hit.Attacker != except && TicksUntil(hit, now) is { } due && due <= horizon)
                {
                    hits.Add(new(due, hit.Damage));
                }
            }
            if (includeFuture)
            {
                foreach (var attacker in _aggressors)
                {
                    if (attacker == except || attacker.TargetUnit != unit || attacker.Stats.IsDead || attacker.AutoAttackSpell is null) continue;
                    bool swung = _attackers.TryGetValue(attacker, out var state);
                    bool champion = attacker is Champion;
                    if (champion && (!swung || state!.Target != unit)) continue;
                    float distance = Vector2.Distance(attacker.Position, unit.Position);
                    if ((!swung || state!.Target != unit) && distance > attacker.GetTotalAttackRange(unit)) continue; // still walking up
                    int period = Math.Max(1, Ticks(AttackPeriod(attacker)));
                    int first = swung ? (int)MathF.Round((state!.CastStart - now) / TickSeconds) + period : 0;
                    // Long overdue on the same target: it is walking or held, so its swings cannot be counted on.
                    if (swung && state!.Target == unit && first < -OverdueTicks) continue;
                    int land = Math.Max(0, first) + WindupTicks(attacker) + FlightTicks(distance, AttackMissileSpeed(attacker));
                    if (land > horizon) continue;
                    float damage = AutoDamage(attacker, unit);
                    for (int k = 0; k < (champion ? 1 : 12) && land <= horizon; k++, land += period)
                    {
                        hits.Add(new(land, damage));
                    }
                }
            }
            hits.Sort(static (a, b) => a.Tick.CompareTo(b.Tick));
            return hits;
        }

        /// <summary>
        /// <paramref name="unit"/>'s health <paramref name="seconds"/> from now, after every basic attack that lands by
        /// then (see <see cref="IncomingHits"/>).
        /// </summary>
        internal float PredictHealth(AttackableUnit unit, float seconds, bool includeFuture = true, ObjAIBase? except = null)
        {
            float hp = unit.Stats.CurrentHealth;
            foreach (var hit in IncomingHits(unit, (int)MathF.Floor(Math.Max(0, seconds) / TickSeconds + 0.01f), includeFuture, except))
            {
                hp -= hit.Damage;
            }
            return hp;
        }

        /// <summary>Basic-attack damage per second currently aimed at <paramref name="unit"/> by visible units (any team).</summary>
        internal float IncomingDps(AttackableUnit unit, Func<ObjAIBase, bool>? filter = null)
        {
            float dps = 0;
            foreach (var (attacker, state) in _attackers)
            {
                if (state.Target == unit && Visible(attacker) && attacker.TargetUnit == unit && !attacker.Stats.IsDead && (filter is null || filter(attacker)))
                {
                    dps += AutoDamage(attacker, unit) / Math.Max(0.1f, AttackPeriod(attacker));
                }
            }
            return dps;
        }

        /// <summary>True if the last attack we saw from <paramref name="attacker"/>, moments ago, was on <paramref name="target"/>.</summary>
        internal bool HasAttackedLately(ObjAIBase attacker, AttackableUnit target) =>
            _attackers.TryGetValue(attacker, out var state) && state.Target == target && LastTrackTime - state.CastStart < 2f;

        private bool Visible(ObjAIBase unit) => unit.Team == bot.Owner.Team || unit.IsVisibleByTeam(bot.Owner.Team);

        /// <summary>Visible units currently attacking <paramref name="unit"/>.</summary>
        internal IEnumerable<ObjAIBase> AttackersOf(AttackableUnit unit) =>
            _attackers.Where(kv => kv.Value.Target == unit && Visible(kv.Key) && kv.Key.TargetUnit == unit && !kv.Key.Stats.IsDead).Select(kv => kv.Key);

        #endregion

        #region Own attack and orbwalker

        /// <summary>True while the bot's basic attack is winding up (moving now would cancel it).</summary>
        internal bool IsWindingUp => bot.Owner.AutoAttackSpell?.State == SpellState.CASTING;

        /// <summary>Seconds until the bot may start its next basic attack (0 if it can now), from the engine's own clock.</summary>
        internal float MyAttackCooldown => Math.Max(0, bot.Owner.AutoAttackCooldownLeft);

        /// <summary>True if the bot can start a basic attack this tick (not winding up, attack off cooldown, able to attack).</summary>
        internal bool CanAttackNow => !IsWindingUp && MyAttackCooldown <= 0.001f && bot.Owner.CanAttack();

        /// <summary>
        /// Seconds until the bot's basic attack would land on <paramref name="target"/> if it starts it as soon as it can,
        /// walking into range first when needed.
        /// </summary>
        internal float MyHitTime(AttackableUnit target)
        {
            float walk = Math.Max(0, Vector2.Distance(bot.Owner.Position, target.Position) - MyAttackReach(target));
            // Walking up to a minion in the middle of a wave is never a straight line.
            float walkTime = walk / Math.Max(100f, bot.Owner.Stats.MoveSpeed.Total) + (walk > 40f ? 0.12f : 0f);
            float start = Math.Max(Ticks(MyAttackCooldown), Ticks(walkTime)) * TickSeconds;
            Vector2 away = bot.Owner.Position - target.Position;
            Vector2 from = walk > 0 && away.LengthSquared() > 1 ? target.Position + Vector2.Normalize(away) * MyAttackReach(target) : bot.Owner.Position;
            return start + WindupTicks(bot.Owner) * TickSeconds + AttackTravelTime(bot.Owner, target, from);
        }

        /// <summary>Seconds until a swing of ours that is <paramref name="elapsed"/> seconds old reaches <paramref name="target"/>.</summary>
        internal float RemainingHitTime(AttackableUnit target, float elapsed) =>
            Math.Max(0, WindupTicks(bot.Owner) * TickSeconds - elapsed) + AttackTravelTime(bot.Owner, target);

        /// <summary>The bot's own basic-attack damage against <paramref name="target"/>.</summary>
        internal float MyAutoDamage(AttackableUnit target) => AutoDamage(bot.Owner, target);

        /// <summary>Starts (or keeps) a basic attack on <paramref name="target"/>.</summary>
        internal bool AttackUnit(AttackableUnit target)
        {
            if (!bot._farming.AllowsAttack(target))
            {
                return HoldPosition(); // that swing would leave us on cooldown when the reserved minion dies
            }
            bot.SetUnitAIAttackTarget(target);
            return bot.IssueAttackOrder();
        }

        /// <summary>
        /// One orbwalker step: never interrupts a wind-up; attacks <paramref name="target"/> whenever the attack is ready and
        /// the target in range; otherwise moves to <paramref name="movePos"/> (or holds still when it is null).
        /// Returns true if it issued or kept an order.
        /// </summary>
        internal bool Orbwalk(AttackableUnit? target, Vector2? movePos)
        {
            if (IsWindingUp)
            {
                return true; // let the hit go out
            }
            if (target is not null && !target.Stats.IsDead && bot._farming.AllowsAttack(target))
            {
                bool inRange = InAttackRange(target);
                if (CanAttackNow && inRange)
                {
                    return AttackUnit(target);
                }
                // Never stop dead just outside attack range when we arrived at a standoff spot for a live target.
                if (!inRange && (movePos is not { } targetPos || Vector2.Distance(bot.Owner.Position, targetPos) < 30f))
                {
                    return AttackUnit(target);
                }
            }
            if (bot._mode is not (Mode.Retreat or Mode.Recall)
                && SafeDesiredStep(bot.Owner, target) is { } desired
                && Vector2.Distance(bot.Owner.Position, desired) <= 750f
                && !bot.InEnemyTurretRange(desired, 50)
                && Game.Map.NavigationGrid.IsWalkable(desired, bot.Owner.PathfindingRadius))
            {
                movePos = desired;
            }
            if (movePos is { } pos)
            {
                if (Vector2.Distance(bot.Owner.Position, pos) < 30f)
                {
                    return HoldPosition();
                }
                return bot.IssueMoveFine(AlongLane(SafeWalkable(pos)));
            }
            return HoldPosition();
        }

        /// <summary>
        /// Stands still without auto-attacking whatever is nearest: drops the attack target and stops, unless already idle.
        /// </summary>
        internal bool HoldPosition()
        {
            if (IsWindingUp)
            {
                return true;
            }
            if (bot.Owner.TargetUnit is not null || bot.Owner.MoveOrder is OrderType.AttackTo or OrderType.AttackMove
                || bot.Owner.Waypoints.Count > 1)
            {
                bot.ClearUnitAIAttackTarget();
                return bot.IssueStopOrder();
            }
            return true;
        }

        /// <summary>A walkable point at or near <paramref name="pos"/>.</summary>
        internal Vector2 SafeWalkable(Vector2 pos)
        {
            if (Game.Map.NavigationGrid.IsWalkable(pos, bot.Owner.PathfindingRadius))
            {
                return pos;
            }
            return Game.Map.NavigationGrid.GetClosestTerrainExit(pos, bot.Owner.PathfindingRadius + 1);
        }

        #endregion
    }
}
