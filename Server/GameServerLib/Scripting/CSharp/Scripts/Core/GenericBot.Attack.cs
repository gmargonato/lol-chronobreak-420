using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;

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
            _myNextAttackReady = 0;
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
        }

        /// <summary>What an attacker was last seen doing, for predicting its next attacks on the same target.</summary>
        private sealed class AttackerState
        {
            public required AttackableUnit Target;
            public float CastStart;
            public float Period;
            public float Windup;
            public float Travel;
            public float Damage;
        }

        private const float TrackRadius = 2200f;
        private readonly List<PendingHit> _pendingHits = [];
        private readonly Dictionary<ObjAIBase, AttackerState> _attackers = [];
        private float _myAttackStart = float.MinValue;
        private float _myNextAttackReady;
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

        /// <summary>Basic-attack missile speed (0 for melee units, whose hit lands at the end of the wind-up).</summary>
        private static float AttackMissileSpeed(ObjAIBase unit)
        {
            if (unit.IsMelee || unit.AutoAttackSpell is null)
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
            float distance = Math.Max(0, Vector2.Distance(from ?? attacker.Position, target.Position) - target.CollisionRadius);
            return distance / speed;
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
        /// Damage one of the bot's abilities would deal, as the engine would apply it, for a raw amount and type.
        /// </summary>
        internal float SpellDamage(AttackableUnit target, float raw, DamageType type)
        {
            float damage = target.GetPostMitigationDamage(raw * target.GetAttackRatio(bot.Owner), type, bot.Owner);
            return damage * Game.Config.BotBuffs.DamageMultiplier(bot.Owner, target);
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

            // Our own attack clock.
            var myAa = bot.Owner.AutoAttackSpell;
            if (myAa is not null && myAa.State == SpellState.CASTING)
            {
                float start = now - myAa.CurrentCastTime;
                if (Math.Abs(start - _myAttackStart) > 0.02f)
                {
                    _myAttackStart = start;
                    _myNextAttackReady = start + AttackPeriod(bot.Owner);
                }
            }

            foreach (var unit in Game.ObjectManager.GetUnitsInRange(bot.Owner.Position, TrackRadius, true))
            {
                if (unit is not ObjAIBase ai || ai.Stats.IsDead || ai.AutoAttackSpell is null)
                {
                    continue;
                }
                var aa = ai.AutoAttackSpell;
                if (aa.State != SpellState.CASTING || ai.TargetUnit is not { } target || target.Stats.IsDead)
                {
                    continue;
                }
                if (ai.Team != bot.Owner.Team && !ai.IsVisibleByTeam(bot.Owner.Team))
                {
                    continue; // fair play: an attacker in the fog is unknown to us
                }
                float castStart = now - aa.CurrentCastTime;
                if (_attackers.TryGetValue(ai, out var known) && known.Target == target && Math.Abs(known.CastStart - castStart) < 0.02f)
                {
                    continue; // already recorded this swing
                }
                float windup = AttackWindup(ai);
                float travel = AttackTravelTime(ai, target);
                float damage = AutoDamage(ai, target);
                _attackers[ai] = new AttackerState
                {
                    Target = target,
                    CastStart = castStart,
                    Period = AttackPeriod(ai),
                    Windup = windup,
                    Travel = travel,
                    Damage = damage
                };
                _pendingHits.Add(new PendingHit
                {
                    Attacker = ai,
                    Target = target,
                    CastStart = castStart,
                    ReleaseTime = castStart + windup,
                    LandTime = castStart + windup + travel,
                    Damage = damage
                });
            }

            // Drop hits that landed, whose target died, or whose swing was cancelled before release.
            _pendingHits.RemoveAll(h =>
            {
                if (h.Target.Stats.IsDead || now > h.LandTime + 0.1f)
                {
                    return true;
                }
                if (now < h.ReleaseTime - 0.034f && Visible(h.Attacker))
                {
                    var aa = h.Attacker.AutoAttackSpell;
                    bool stillSwinging = !h.Attacker.Stats.IsDead && aa is not null && aa.State == SpellState.CASTING
                        && h.Attacker.TargetUnit == h.Target;
                    if (!stillSwinging)
                    {
                        if (h.Attacker == bot.Owner)
                        {
                            _myNextAttackReady = now; // a cancelled swing does not put the attack on cooldown
                        }
                        return true;
                    }
                }
                return false;
            });

            // Forget attackers that died or stopped attacking a while ago.
            foreach (var key in _attackers.Where(kv => kv.Key.Stats.IsDead || kv.Value.Target.Stats.IsDead
                         || now - kv.Value.CastStart > kv.Value.Period * 2.5f + 0.5f).Select(kv => kv.Key).ToList())
            {
                _attackers.Remove(key);
            }
        }

        #endregion

        #region Health prediction

        /// <summary>
        /// <paramref name="unit"/>'s health <paramref name="seconds"/> from now, after every tracked basic attack that lands
        /// by then. With <paramref name="includeFuture"/>, minions and turrets that keep attacking it are assumed to keep
        /// swinging at their attack speed (champions are not: they are unpredictable).
        /// </summary>
        internal float PredictHealth(AttackableUnit unit, float seconds, bool includeFuture = true)
        {
            float now = LastTrackTime;
            float horizon = now + Math.Max(0, seconds);
            float hp = unit.Stats.CurrentHealth;
            foreach (var hit in _pendingHits)
            {
                if (hit.Target == unit && hit.LandTime <= horizon && hit.LandTime >= now - 0.05f)
                {
                    hp -= hit.Damage;
                }
            }
            if (!includeFuture)
            {
                return hp;
            }
            foreach (var (attacker, state) in _attackers)
            {
                if (state.Target != unit || !Visible(attacker) || attacker.Stats.IsDead || attacker.TargetUnit != unit)
                {
                    continue;
                }
                // A champion can retarget any time: count only its very next swing on this minion (an enemy laner
                // auto-attacking the wave), not a whole string of future ones.
                int maxSwings = attacker is Champion ? 2 : 12;
                for (int k = 1; k < maxSwings; k++)
                {
                    float land = state.CastStart + k * state.Period + state.Windup + state.Travel;
                    if (land > horizon)
                    {
                        break;
                    }
                    if (land >= now)
                    {
                        hp -= state.Damage;
                    }
                }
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
                    dps += state.Damage / Math.Max(0.1f, state.Period);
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

        /// <summary>Seconds until the bot may start its next basic attack (0 if it can now).</summary>
        internal float MyAttackCooldown => Math.Max(0, _myNextAttackReady - LastTrackTime);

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
            float start = Math.Max(MyAttackCooldown, walkTime);
            Vector2 away = bot.Owner.Position - target.Position;
            Vector2 from = walk > 0 && away.LengthSquared() > 1 ? target.Position + Vector2.Normalize(away) * MyAttackReach(target) : bot.Owner.Position;
            return start + AttackWindup(bot.Owner) + AttackTravelTime(bot.Owner, target, from);
        }

        /// <summary>The bot's own basic-attack damage against <paramref name="target"/>.</summary>
        internal float MyAutoDamage(AttackableUnit target) => AutoDamage(bot.Owner, target);

        /// <summary>Starts (or keeps) a basic attack on <paramref name="target"/>.</summary>
        internal bool AttackUnit(AttackableUnit target)
        {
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
            if (target is not null && !target.Stats.IsDead)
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
