using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// Wave management: last hits (exact, every engine tick), lane-clear without ruining them, wave intent (freeze /
/// hold / push / siege / under turret), positioning behind the wave, walking to lane, and voluntary recall timing.
/// Supports never attack minions here: they just position (see role checks below) and leave the wave to the ADC.
/// </summary>
public partial class GenericBot
{
    internal sealed partial class Farming(GenericBot bot)
    {
        internal WaveIntent Wave { get; private set; }

        internal void ProposeRecall(float now, bool low)
        {
            string reason = "continue recall";
            if (!bot._voluntaryRecall && !ShouldRecall(now, out reason) && !low) return;
            bot._actions.Offer(new(BotAction.Recall, bot._voluntaryRecall ? 92 : 75,
                string.IsNullOrEmpty(reason) ? "losing lane" : reason,
                Point: bot.Owner.GetSpawnPosition(), Rule: Interruption.Commit));
        }

        internal void OnDeath()
        {
            _lastHitTarget = null;
            _lastHitWatch = null;
            Wave = WaveIntent.None;
            _lastHitUntil = 0;
            LastHitIsReal = false;
            _recallSpotCache = null;
            _recallDecidedAt = float.MinValue;
        }

        /// <summary>Safety margin so a last hit isn't attempted on a sliver that a stray hit could miss.</summary>
        private float LastHitMargin => bot._skill.LastHitMargin;
        /// <summary>How far past attack range a laner rests from the enemy wave, and may walk for a last hit.</summary>
        private static float LastHitWalk => BotSettings.Current.LastHitWalk;
        private float _recallDecidedAt = float.MinValue;
        private bool _recallDecision;
        private Vector2? _recallSpotCache;
        private string _recallReason = "";
        /// <summary>The minion a last hit was fired at (walking in or swinging): positioning leaves the bot alone until then.</summary>
        private LaneMinion? _lastHitTarget;
        /// <summary>Diagnostics for the trace line: how many last hits were fired (compare with cs).</summary>
        internal int LastHitsFired { get; private set; }
        internal int LastHitsGot { get; private set; }
        /// <summary>The last fired last hit being followed up for the trace: target, cs when fired, give-up time.</summary>
        private (LaneMinion Minion, int Cs, float Until, float Predicted)? _lastHitWatch;
        private float _lastHitUntil;
        /// <summary>The lock is a real last hit / prep hit (not a push approach): trades wait for it.</summary>
        internal bool LastHitIsReal { get; private set; }
        private float _recallSpotCacheAt;

        #region LaneFastTick — exact last hits, every engine tick

        /// <summary>
        /// Every engine tick: if a minion is armed (our next attack would kill it, respecting travel/windup time) and it is
        /// safe to hit, start the attack immediately. Never interrupts our own wind-up. Supports never last-hit.
        /// </summary>
        internal void LaneFastTick(float now)
        {
            WatchLastHitOutcome(now);
            bot._csGate = "fast-tick";
            if (bot._lane is null || bot.Owner.BotRole == BotRole.Support || bot._navigation.IsWindingUp)
            {
                return;
            }
            if (bot._trading.Stance is LaneStance.Flee or LaneStance.AllIn)
            {
                return; // the trade/flee module owns our orders this tick
            }
            if (bot._trading.Danger > 0.75f)
            {
                return; // a gank may be coming: positioning backs us off, no walking up for minions
            }
            if (_lastHitTarget is not null && (_lastHitTarget.Stats.IsDead || now > _lastHitUntil))
            {
                _lastHitTarget = null;
            }
            if (bot.IsCasting || TrySpellLastHit(now))
            {
                bot._csGate = "casting";
                return;
            }
            if (!bot._navigation.CanAttackNow && bot._navigation.MyAttackCooldown > 0.35f)
            {
                return;
            }

            // Minions we can reach in time: in range, or a short walk away (MyHitTime includes the walk). Less walking
            // when the lane is dangerous or we play passive.
            // Never smaller than the gap PositionBehindWave leaves (LastHitWalk), so the resting spot is always in reach.
            float walk = LastHitReachBeyondRange();
            if (bot.SteppingAside) walk = 0; // finish walking round the obstacle first
            bool turretFarming = Wave is WaveIntent.UnderTurret or WaveIntent.Siege;
            var candidates = bot._lane.EnemyMinions
                .Where(m => m != _spellTarget || now > _spellTargetUntil) // already dying to our own spell
                .Where(m => m.IsVisibleByTeam(bot.Owner.Team) && !m.Stats.IsDead && Vector2.Distance(bot.Owner.Position, m.Position) <= bot._navigation.MyAttackReach(m) + walk)
                .Where(m => turretFarming || !bot.InEnemyTurretRange(AttackSpotFor(m), 60))
                .ToList();
            if (candidates.Count == 0)
            {
                return;
            }

            LaneMinion? best = null;
            float bestEta = float.MaxValue;
            int bestPriority = -1;
            foreach (var m in candidates)
            {
                float eta = bot._navigation.MyHitTime(m);
                // Other hits due at almost the same moment may land just before or just after ours: the kill has to work
                // either way, or our hit leaves a sliver of health that the wave then finishes.
                float hp = bot._navigation.PredictHealth(m, eta);
                float hpIfOthersAreLate = bot._navigation.PredictHealth(m, Math.Max(0, eta - HitOrderSlack));
                if (hp <= 0 || hpIfOthersAreLate > bot._navigation.MyAutoDamage(m) * LastHitMargin)
                {
                    continue; // not killable by our hit (either already dead or would overkill/underkill)
                }
                int priority = MinionPriority(m);
                if (priority > bestPriority || (priority == bestPriority && eta < bestEta))
                {
                    best = m;
                    bestEta = eta;
                    bestPriority = priority;
                }
            }
            if (best is not null)
            {
                if (best == _lastHitTarget && bot.Owner.TargetUnit == best)
                {
                    return; // already on its way
                }
                bot.Doing($"last hit {MinionKindName(best)}");
                bool repeated = best == _lastHitTarget && _lastHitWatch is not null; // same attempt, order sent again
                if (!repeated) LastHitsFired++;
                if (!repeated && (LastHitsFired <= 12 || LastHitsFired % 10 == 0))
                {
                    bot.TraceEvent($"last hit fired #{LastHitsFired} on {MinionKindName(best)} hp {best.Stats.CurrentHealth:0} predicted {bot._navigation.PredictHealth(best, bestEta):0} dmg {bot._navigation.MyAutoDamage(best):0} eta {bestEta:0.00}s dist {Vector2.Distance(bot.Owner.Position, best.Position):0}");
                }
                if (best != _lastHitTarget || _lastHitWatch is null)
                {
                    _lastHitStartedAt = now;
                    _lastHitEta = bestEta;
                }
                _lastHitTarget = best;
                LastHitIsReal = true;
                _lastHitUntil = now + bestEta + 0.15f;
                _lastHitWatch = (best, bot.Owner.ChampionStatistics.MinionsKilled, now + bestEta + 1.5f, bot._navigation.PredictHealth(best, bestEta));
                bot._navigation.AttackUnit(best);
                return;
            }
            if (!bot._navigation.CanAttackNow)
            {
                return;
            }

            // Prep hit: a minion that will die to others (turret/allied minions) soon unless we chip it now to open our
            // own last-hit window (classic under-turret pattern). Only while we actually intend to farm here.
            if (Wave is WaveIntent.Hold or WaveIntent.Freeze or WaveIntent.UnderTurret or WaveIntent.SlowPush)
            {
                foreach (var m in candidates.Where(c => bot._navigation.InAttackRange(c, slack: 10f)).OrderByDescending(MinionPriority))
                {
                    float hpNow = bot._navigation.PredictHealth(m, 0.05f);
                    float hpAfterOthers = bot._navigation.PredictHealth(m, 1.2f);
                    float hpIfWeHitNow = hpNow - bot._navigation.MyAutoDamage(m);
                    // It would die to others before we could land a clean hit, but a hit now leaves exactly a window
                    // for our next swing to finish it off.
                    if (hpAfterOthers > 0 && hpIfWeHitNow > 0 && hpIfWeHitNow <= bot._navigation.MyAutoDamage(m) * 1.3f
                        && bot._navigation.PredictHealth(m, Navigation.AttackPeriod(bot.Owner)) < hpNow)
                    {
                        bot.Doing($"prep hit {MinionKindName(m)}");
                        _lastHitTarget = m;
                        LastHitIsReal = true;
                        _lastHitUntil = now + bot._navigation.MyHitTime(m) + 0.15f;
                        bot._navigation.AttackUnit(m);
                        return;
                    }
                }
            }
        }

        /// <summary>How far past attack range a last hit may walk right now.</summary>
        internal float LastHitReachBeyondRange()
        {
            float walk = bot._trading.Stance == LaneStance.Passive || bot._trading.Danger > 0.4f ? LastHitWalk * 0.75f : LastHitWalk * 2f;
            if (bot._trading.IndividualLane && bot._trading.Stance != LaneStance.Passive && bot._trading.Danger < 0.35f)
                walk += (bot._personality.Greed - 0.5f) * 100f;
            return walk;
        }

        internal bool IsLastHitTarget(LaneMinion m) => _lastHitTarget == m && LastHitIsReal;

        /// <summary>
        /// A minion our auto-attack can't secure (it dies to others first, or it is out of reach) but a ready
        /// unit-targeted ability would kill outright: cast it (e.g. Annie's Q). Only for roles that farm with abilities,
        /// with mana to spare, and never during a trade/flee.
        /// </summary>
        private bool TrySpellLastHit(float now)
        {
            if (!bot.Style.AbilityFarm || now < _nextSpellLastHit)
            {
                return false;
            }
            // A kill-securing cast is worth more mana than wave clear, but trades need it too: below half, only cannons.
            float mana = bot.ManaRatio();
            if (mana < 0.25f)
            {
                return false;
            }
            for (int slot = 0; slot < 3; slot++)
            {
                Spell? spell = bot.Owner.Spells[slot];
                if (spell is null || spell.SpellData.TargetingType != TargetingType.Target
                    || !bot.Kit.Offense.Contains(slot)
                    || bot.Kit.Reserve > 0 && bot.UsesMana && !bot.Kit.CanSpend(bot.Owner.Stats.CurrentMana,
                        bot.Owner.Stats.ManaPoints.Total, spell.ManaCost, false)
                    || !Harms(spell) || !spell.SpellData.Flags.HasFlag(SpellDataFlags.AffectMinions)
                    || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                {
                    continue;
                }
                float range = SpellReach(spell);
                float level = Math.Max(1, spell.Level);
                // Same generic estimate as EstimateBurst, a little conservative so the spell doesn't leave it alive.
                float raw = 60f + 45f * (level - 1) + 0.6f * bot.Owner.Stats.AbilityPower.Total + 0.45f * bot.Owner.Stats.AttackDamage.Total;
                float travel = spell.SpellData.MissileSpeed > 0 ? 1f / spell.SpellData.MissileSpeed : 0f;
                foreach (var m in bot._lane!.EnemyMinions.OrderByDescending(MinionPriority))
                {
                    if (!m.IsVisibleByTeam(bot.Owner.Team) || m.Stats.IsDead || Vector2.Distance(bot.Owner.Position, m.Position) > range
                        || mana < 0.5f && MinionPriority(m) < 2)
                    {
                        continue;
                    }
                    float spellEta = 0.25f + Vector2.Distance(bot.Owner.Position, m.Position) * travel;
                    float hpAtSpell = bot._navigation.PredictHealth(m, spellEta);
                    if (hpAtSpell <= 0 || hpAtSpell > bot._navigation.SpellDamage(m, raw, DamageType.DAMAGE_TYPE_MAGICAL) * 0.9f)
                    {
                        continue;
                    }
                    // Only where the auto-attack can't do it: out of reach, or it dies to others before our hit lands.
                    float autoEta = bot._navigation.MyHitTime(m);
                    bool autoWorks = Vector2.Distance(bot.Owner.Position, m.Position) <= bot._navigation.MyAttackReach(m) + LastHitWalk * 2f
                        && bot._navigation.PredictHealth(m, autoEta) > 0 && bot._navigation.PredictHealth(m, autoEta) <= bot._navigation.MyAutoDamage(m) * LastHitMargin;
                    if (autoWorks)
                    {
                        continue;
                    }
                    if (bot._combat.TryCastOn(slot, m))
                    {
                        _nextSpellLastHit = now + 0.5f;
                        _spellTarget = m;
                        _spellTargetUntil = now + spellEta + 0.25f;
                        bot.TraceEvent($"spell last hit (slot {slot}) on {MinionKindName(m)} hp {m.Stats.CurrentHealth:0} predicted {hpAtSpell:0}");
                        return true;
                    }
                }
            }
            return false;
        }

        private const float HitOrderSlack = 0.13f;
        private float _shopWishSince;
        private float _lastHitStartedAt, _lastHitEta;
        private float _nextSpellLastHit;
        private LaneMinion? _spellTarget;
        private float _spellTargetUntil;

        /// <summary>
        /// The next enemy minion we can kill and the spot to hit it from, so the bot is already there when it gets low
        /// instead of watching it die from behind the wave.
        /// </summary>
        private (LaneMinion Minion, Vector2 Spot)? UpcomingLastHit(LaneView lane, Vector2 rest)
        {
            const float horizon = 3.5f;
            float speed = Math.Max(200f, bot.Owner.Stats.MoveSpeed.Total);
            float swing = Navigation.AttackWindup(bot.Owner);
            (LaneMinion Minion, Vector2 Spot)? best = null;
            float bestScore = float.MinValue;
            foreach (var m in lane.EnemyMinions)
            {
                if (m.Stats.IsDead || !m.IsVisibleByTeam(bot.Owner.Team) || m == _spellTarget && GameSeconds < _spellTargetUntil) continue;
                float damage = bot._navigation.MyAutoDamage(m) * LastHitMargin;
                float ready = 0f;
                while (ready <= horizon && bot._navigation.PredictHealth(m, ready) > damage) ready += 0.25f;
                if (ready > horizon) continue;
                Vector2 back = rest - m.Position;
                if (back.LengthSquared() < 1f) back = bot.Owner.Position - m.Position;
                if (back.LengthSquared() < 1f) continue;
                Vector2 spot = m.Position + Vector2.Normalize(back) * Math.Max(60f, bot._navigation.MyAttackReach(m) - 30f);
                float walk = Vector2.Distance(bot.Owner.Position, spot) / speed;
                if (bot._navigation.PredictHealth(m, Math.Max(walk, bot._navigation.MyAttackCooldown) + swing) <= 0) continue; // too late
                if (bot.InEnemyTurretRange(spot, 60) && !(lane.EnemyTurret?.TargetUnit is LaneMinion && bot.TurretIsTanked(lane.EnemyTurret))) continue;
                if (lane.Enemies.Any(e => Vector2.Distance(e.Position, spot) < 250f)) continue;
                float score = MinionPriority(m) * 0.8f - ready - walk;
                if (score <= bestScore) continue;
                bestScore = score;
                best = (m, spot);
            }
            return best;
        }

        /// <summary>
        /// Trace only: once a fired last hit resolves, logs whether we got the kill, someone else did, or it survived
        /// (with its health), so a test log shows where last hitting goes wrong.
        /// </summary>
        internal void WatchLastHitOutcome(float now)
        {
            if (_lastHitWatch is not { } w)
            {
                return;
            }
            int cs = bot.Owner.ChampionStatistics.MinionsKilled;
            string? outcome = null;
            if (cs > w.Cs)
            {
                LastHitsGot++;
                outcome = "got it";
            }
            else if (w.Minion.Stats.IsDead)
            {
                outcome = $"died to something else {now - _lastHitStartedAt:0.00}s after we went for it (eta {_lastHitEta:0.00}s, now {Vector2.Distance(bot.Owner.Position, w.Minion.Position):0} away, winding up {bot._navigation.IsWindingUp})";
            }
            else if (now > w.Until)
            {
                outcome = $"survived with {w.Minion.Stats.CurrentHealth:0} hp";
            }
            if (outcome is null)
            {
                return;
            }
            _lastHitWatch = null;
            if (LastHitsFired <= 12 || LastHitsFired % 10 == 0 || outcome != "got it")
            {
                bot.TraceEvent($"last hit #{LastHitsFired} {outcome} (predicted {w.Predicted:0} hp left before our hit; {LastHitsGot}/{LastHitsFired} got)");
            }
        }

        /// <summary>Where the bot will stand to hit <paramref name="m"/> (its position, or the edge of attack range toward it).</summary>
        internal Vector2 AttackSpotFor(AttackableUnit m)
        {
            float reach = bot._navigation.MyAttackReach(m);
            Vector2 d = bot.Owner.Position - m.Position;
            if (d.Length() <= reach || d.LengthSquared() < 1)
            {
                return bot.Owner.Position;
            }
            return m.Position + Vector2.Normalize(d) * reach;
        }

        /// <summary>True while a fired last hit is still walking in / winding up: positioning must not cancel it.</summary>
        internal bool LastHitCommitted =>
            _lastHitTarget is { Stats.IsDead: false } t && bot._navigation.LastTrackTime <= _lastHitUntil && bot.Owner.TargetUnit == t;

        /// <summary>
        /// True when a reachable enemy minion will become last-hittable within <paramref name="horizonSeconds"/>,
        /// so the laner finishes securing CS before opening an optional new trade.
        /// </summary>
        internal bool HasImminentLastHit(float horizonSeconds = 1.1f)
        {
            if (bot._lane is null || bot.Owner.BotRole == BotRole.Support) return false;
            float maxDist = bot.Owner.GetTotalAttackRange() + LastHitWalk * 1.5f;
            bool turretFarming = Wave is WaveIntent.UnderTurret or WaveIntent.Siege;
            foreach (var m in bot._lane.EnemyMinions)
            {
                if (m.Stats.IsDead || !m.IsVisibleByTeam(bot.Owner.Team)) continue;
                if (Vector2.Distance(bot.Owner.Position, m.Position) > maxDist) continue;
                if (!turretFarming && bot.InEnemyTurretRange(AttackSpotFor(m), 60)) continue;
                float hpAtHorizon = bot._navigation.PredictHealth(m, horizonSeconds);
                if (hpAtHorizon > 0 && hpAtHorizon <= bot._navigation.MyAutoDamage(m) * LastHitMargin)
                {
                    return true;
                }
            }
            return false;
        }

        private static int MinionPriority(LaneMinion m) => (MinionSpawnType)m.MinionSpawnType switch
        {
            MinionSpawnType.MINION_TYPE_CANNON or MinionSpawnType.MINION_TYPE_SUPER => 2,
            MinionSpawnType.MINION_TYPE_CASTER => 1,
            _ => 0
        };

        private static string MinionKindName(LaneMinion m) => (MinionSpawnType)m.MinionSpawnType switch
        {
            MinionSpawnType.MINION_TYPE_CANNON or MinionSpawnType.MINION_TYPE_SUPER => "cannon",
            MinionSpawnType.MINION_TYPE_CASTER => "caster",
            _ => "melee"
        };

        #endregion

        #region LaneTick — decision-tick wave intent, lane-clear, positioning, siege

        /// <summary>
        /// The laner's final step every decision tick: decide what the wave should do, clear it without over-pushing or
        /// ruining last hits when the intent calls for it, siege a tanked turret, or simply position behind the wave.
        /// </summary>
        internal void LaneTick(float now)
        {
            if (bot._lane is null)
            {
                bot.Doing("no lane");
                return;
            }
            bool support = bot.Owner.BotRole == BotRole.Support;
            if (bot._navigation.IsWindingUp || LastHitCommitted)
            {
                return; // a last hit is on its way (GenericBot.Lane.cs LaneFastTick)
            }

            // No enemy wave yet and ours is still behind us (just spawned / walking up): go to where the waves will meet
            // instead of falling back to our turret next to our fresh wave.
            if (bot._lane.EnemyFront < 0 && (bot._lane.AllyFront < 0 || bot._lane.AllyFront < bot._lane.MyProgress - 200f))
            {
                Wave = WaveIntent.None;
                WalkToLaneMeetingPoint(now);
                return;
            }

            Wave = support ? WaveIntent.None : DecideWaveIntent(now);

            if (!support)
            {
                if (Wave == WaveIntent.Siege && TrySiegeTurret())
                {
                    return;
                }
                if (Wave is WaveIntent.FastPush or WaveIntent.SlowPush && TryPushClear())
                {
                    return;
                }
            }

            PositionBehindWave(support);
        }

        /// <summary>Decides what the wave should do this tick (role, stance, danger, wave state, time, gold plans).</summary>
        private WaveIntent DecideWaveIntent(float now)
        {
            var lane = bot._lane!;
            bool waveAtOurTurret = lane.EnemyFront >= 0 && lane.AllyTurret is not null
                && bot.InAllyTurretRange(PointAt(lane, lane.EnemyFront), 150);
            bool waveAtEnemyTurret = lane.AllyFront >= 0 && lane.EnemyTurret is not null
                && bot.InEnemyTurretRange(PointAt(lane, lane.AllyFront), 150);

            if (waveAtOurTurret && lane.EnemyMinions.Count > 0)
            {
                return WaveIntent.UnderTurret;
            }
            if (FindSiegeStructure(lane) is { } structure)
            {
                if (structure is BaseTurret et)
                {
                    bool canSiege = Wave == WaveIntent.Siege ? TurretCanKeepSieging(et) : TurretHasMinionShield(et);
                    if (canSiege)
                    {
                        return WaveIntent.Siege;
                    }
                }
                else
                {
                    return WaveIntent.Siege;
                }
            }

            // The lane opponent is dead, or was in lane and has not been seen for a while (roaming / recalling).
            // Before it ever showed up (game start), it is not "missing".
            var opponent = OpposingLaner();
            // Nobody has shown up to contest the lane: take the free turret pressure.
            if (now > 100f && lane.Enemies.Count == 0 && lane.EnemyMinions.Count > 0
                && (opponent is null || !bot._memory.Sightings.ContainsKey(opponent)))
            {
                return WaveIntent.SlowPush;
            }
            bool opponentMissing = lane.EnemyMinions.Count > 0 && opponent is not null
                && (opponent.Stats.IsDead
                    || (lane.Enemies.Count == 0 && bot._memory.Sightings.TryGetValue(opponent, out var seen) && now - seen.Time > 6f));
            if (bot._voluntaryRecall && lane.WaveBalance >= -0.5f)
            {
                return WaveIntent.FastPush; // shove before recalling
            }
            if (opponentMissing)
            {
                return WaveIntent.FastPush;
            }

            if (bot._trading.Stance is LaneStance.Passive)
            {
                return WaveIntent.Freeze;
            }
            if (bot._trading.Stance is LaneStance.Aggressive && lane.WaveBalance > 1.5f)
            {
                return WaveIntent.SlowPush;
            }
            // Freeze a wave sitting on our side when we are not ahead: denies farm and zones the enemy off XP.
            if (lane.EnemyFront >= 0 && lane.EnemyMinions.Count > 0 && lane.ClashRatio < 0.42f && bot._trading.Aggression <= 0.15f)
            {
                return WaveIntent.Freeze;
            }
            if (ObjectiveSchedule.Assignment(bot.Owner.BotRole, true) == ObjectiveDuty.Wave
                && CanPrepareWave(lane, bot._trading.Stance, bot._trading.Danger, BotSettings.Current.DangerLimit)
                && bot.PreparingPit(now).HasValue
                && !UrgentCannon(lane))
            {
                return WaveIntent.SlowPush;
            }
            return WaveIntent.Hold;
        }

        // Only the ordinary hold can become an objective push. The existing freeze, siege and defense decisions come first.
        internal static bool CanPrepareWave(LaneView lane, LaneStance stance, float danger, float dangerLimit) =>
            (stance is LaneStance.Neutral or LaneStance.Aggressive)
            && danger < Math.Min(0.35f, dangerLimit)
            && lane.Enemies.Count == 0
            && lane.AllyFront >= 0 && lane.EnemyFront >= 0 && lane.WaveBalance >= -0.5f;

        private bool UrgentCannon(LaneView lane) =>
            lane.EnemyMinions.Any(m => !m.Stats.IsDead && MinionPriority(m) == 2
                && bot._navigation.PredictHealth(m, bot._navigation.MyHitTime(m) + Navigation.AttackPeriod(bot.Owner))
                    <= bot._navigation.MyAutoDamage(m));

        /// <summary>The enemy champion that plays our lane (for "missing" tracking), falling back to the closest enemy.</summary>
        private Champion? OpposingLaner() =>
            Game.ObjectManager.GetAllChampions().FirstOrDefault(c => c.Team == bot.EnemyTeam && c.BotLane == bot.Owner.BotLane
                    && c.BotRole == bot.Owner.BotRole && c.IsBot)
            ?? Game.ObjectManager.GetAllChampions().FirstOrDefault(c => c.Team == bot.EnemyTeam && c.BotLane == bot.Owner.BotLane
                    && c.BotRole is not BotRole.Jungle && c.IsBot)
            ?? bot._lane?.Enemies.FirstOrDefault();

        /// <summary>
        /// Clears minions for a push intent without stealing a last hit that will arm within ~2 attack periods: hits the
        /// highest-priority minion that is safe to farm fully, or uses wave-clear abilities on a clump.
        /// </summary>
        private bool TryPushClear()
        {
            var lane = bot._lane!;
            if (lane.EnemyMinions.Count == 0)
            {
                return false;
            }
            if (bot.InEnemyTurretRange(bot.Owner.Position, 50) && Wave != WaveIntent.UnderTurret)
            {
                return false; // don't push into their turret's range
            }

            if (Wave == WaveIntent.FastPush && bot.Style.AbilityFarm
                && bot.ManaRatio() >= bot.Style.AbilityFarmMana)
            {
                var clump = lane.EnemyMinions.Where(m => Vector2.Distance(m.Position, lane.EnemyMinions[0].Position) < 400).ToList();
                if (clump.Count >= 3 && bot._combat.UseAbilitiesOn(clump[0], false))
                {
                    bot.Doing("clear wave");
                    return true;
                }
            }

            if (!bot._navigation.CanAttackNow && !bot._navigation.IsWindingUp)
            {
                // Between swings: keep walking in on the minion we already chose instead of drifting back to position.
                return bot.Owner.MoveOrder == OrderType.AttackTo && bot.Owner.TargetUnit is LaneMinion { Stats.IsDead: false } cur
                    && !bot._navigation.InAttackRange(cur);
            }
            var target = lane.EnemyMinions
                .Where(m => !m.Stats.IsDead)
                .OrderByDescending(MinionPriority)
                .ThenBy(m => Vector2.Distance(m.Position, bot.Owner.Position))
                .FirstOrDefault(m => bot._navigation.PredictHealth(m, 2 * Navigation.AttackPeriod(bot.Owner) + bot._navigation.MyHitTime(m)) > bot._navigation.MyAutoDamage(m));
            if (target is null)
            {
                return false; // every minion in range is about to be last-hittable: hold instead of overkilling it
            }
            bot.Doing($"push {MinionKindName(target)}");
            Vector2 approach = AttackSpotFor(target);
            if (bot.InEnemyTurretRange(approach, 50) && Wave != WaveIntent.UnderTurret)
            {
                return false;
            }
            if (!bot._navigation.InAttackRange(target))
            {
                CommitApproach(target);
                return bot._navigation.Orbwalk(target, approach);
            }
            // Between push autos, step/orbit around the target minion instead of standing still on AttackSpotFor.
            Vector2 moveBetween = bot._dance.NextLaneSpot(lane, approach, GameSeconds, allowMisstep: false, upcomingMinion: target);
            return bot._navigation.Orbwalk(target, bot._navigation.SafeWalkable(moveBetween));
        }

        /// <summary>While walking in to hit a minion/turret, keep positioning from cancelling the approach.</summary>
        private void CommitApproach(AttackableUnit target)
        {
            if (target is LaneMinion m)
            {
                _lastHitTarget = m;
                LastHitIsReal = false;
                _lastHitUntil = bot._navigation.LastTrackTime + bot._navigation.MyHitTime(m) + 0.15f;
            }
        }

        /// <summary>Nearest standing enemy structure for this lane: outer/inner/inhib turret first, then base turrets, inhibitors, or nexus.</summary>
        private AttackableUnit? FindSiegeStructure(LaneView lane)
        {
            if (lane.EnemyTurret is { Stats.IsDead: false } turret)
            {
                return turret;
            }
            Vector2 anchor = lane.AllyFront >= 0 ? PointAt(lane, lane.AllyFront) : bot.Owner.Position;
            return Game.ObjectManager.GetUnitsInRange(anchor, 1800f, true)
                .Where(u => u.Team == bot.EnemyTeam && !u.Stats.IsDead && u.IsTargetable
                    && u is BaseTurret or Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings.Inhibitor
                        or Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings.Nexus)
                .OrderBy(u => u is BaseTurret ? 0 : u is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings.Inhibitor ? 1 : 2)
                .ThenBy(u => Vector2.DistanceSquared(bot.Owner.Position, u.Position))
                .FirstOrDefault();
        }

        /// <summary>True when our wave is actively under the turret and safely absorbing its shots to start a siege.</summary>
        private bool TurretHasMinionShield(BaseTurret turret)
        {
            if (turret.Stats.IsDead || turret.TargetUnit == bot.Owner)
            {
                return false;
            }
            float range = turret.GetTotalAttackRange();
            int inside = bot._view.Allies.Count(m => !m.Stats.IsDead && Vector2.Distance(m.Position, turret.Position) <= range - 25f);
            if (inside >= 2)
            {
                return true;
            }
            return turret.TargetUnit is LaneMinion tank && !tank.Stats.IsDead
                && bot._view.Allies.Count(m => !m.Stats.IsDead && Vector2.Distance(m.Position, turret.Position) <= range + 150f) >= 2;
        }

        /// <summary>Hysteresis while already sieging: avoids stepping back during the 1-tick gap when a turret swaps minions.</summary>
        private bool TurretCanKeepSieging(BaseTurret turret)
        {
            if (turret.Stats.IsDead || turret.TargetUnit == bot.Owner)
            {
                return false;
            }
            float range = turret.GetTotalAttackRange();
            int inside = bot._view.Allies.Count(m => !m.Stats.IsDead && Vector2.Distance(m.Position, turret.Position) <= range + 80f);
            if (inside >= 2)
            {
                return true;
            }
            if (inside == 1)
            {
                var tank = bot._view.Allies.FirstOrDefault(m => !m.Stats.IsDead && Vector2.Distance(m.Position, turret.Position) <= range + 80f);
                if (tank is not null && tank.Stats.CurrentHealth > Navigation.AutoDamage(turret, tank) * 1.4f
                    && bot._view.Allies.Any(m => m != tank && !m.Stats.IsDead && Vector2.Distance(m.Position, turret.Position) <= range + 320f))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Hits the enemy turret (or base structure) while our wave tanks it; steps just outside range when minions run out.</summary>
        private bool TrySiegeTurret()
        {
            var lane = bot._lane!;
            if (FindSiegeStructure(lane) is not { } structure || structure.Stats.IsDead)
            {
                return false;
            }
            // Outnumbered, a turret is not worth standing in reach of two people for: wait behind the wave.
            if (lane.Enemies.Count(e => Vector2.Distance(e.Position, bot.Owner.Position) < 1400f) >
                1 + lane.Allies.Count(a => Vector2.Distance(a.Position, bot.Owner.Position) < 1000f))
            {
                return false;
            }
            if (structure is BaseTurret turret && !TurretCanKeepSieging(turret))
            {
                bot.Doing("leave turret range");
                float safeProg = ProgressOn(lane, turret.Position) - (turret.GetTotalAttackRange() + bot.Owner.CollisionRadius + 140f);
                bot._navigation.Orbwalk(null, bot._navigation.SafeWalkable(PointAt(lane, safeProg)));
                return true;
            }
            // A last hit on a minion still comes first (see LaneFastTick); hit it right here instead of retreating 900 units.
            var lastHitMinion = lane.EnemyMinions.FirstOrDefault(m => !m.Stats.IsDead && bot._navigation.InAttackRange(m)
                && bot._navigation.PredictHealth(m, bot._navigation.MyHitTime(m)) <= bot._navigation.MyAutoDamage(m) * LastHitMargin);
            if (lastHitMinion is not null)
            {
                bot.Doing($"siege last hit {MinionKindName(lastHitMinion)}");
                return bot._navigation.AttackUnit(lastHitMinion);
            }
            bot.Doing("siege turret");
            // Issue AttackTo directly once close to the structure so the engine paths cleanly around the turret's
            // collision footprint and swings continuously at full attack speed without stopping between autos.
            float dist = Vector2.Distance(bot.Owner.Position, structure.Position);
            if (dist <= bot._navigation.MyAttackReach(structure) + 500f)
            {
                return bot._navigation.AttackUnit(structure);
            }
            return bot._navigation.TravelLane(bot._navigation.SafeWalkable(AttackSpotFor(structure)));
        }

        #endregion

        #region Positioning

        /// <summary>
        /// Stands behind our own front minions, in XP range of the clash, out of enemy turret range, and further back or
        /// forward with stance and danger. Never the unit nearest the enemy minions (so they don't aggro onto us).
        /// </summary>
        private void PositionBehindWave(bool support)
        {
            var lane = bot._lane!;
            if (lane.Clash < 0)
            {
                WalkToLaneMeetingPoint(bot._navigation.LastTrackTime);
                return;
            }

            float reach = bot.Owner.GetTotalAttackRange();
            // Measured back from the enemy wave's front (where the minions we last-hit are): a ranged champion waits at
            // its attack range so last hits need no walking; a melee champion a little further, out of caster range.
            // A support (it never farms) stands further back, beside the ADC's line.
            float behind = bot._trading.Stance switch
            {
                LaneStance.Passive => reach + (HealthRatio(bot.Owner) < 0.45f ? 450f : 200f) + 500f * bot._trading.Danger,
                LaneStance.Aggressive => bot.Owner.IsMelee ? reach + 40f : reach - 60f,
                _ => bot.Owner.IsMelee ? reach + LastHitWalk * 0.6f : reach - 30f
            } + 400f * Math.Max(0, bot._trading.Danger - 0.3f);
            if (support)
            {
                behind = Math.Max(behind, 650f);
            }
            if (bot._trading.IndividualLane)
                behind += (bot._personality.Caution - 0.5f) * 70f + bot._trading.RecentLosses(GameSeconds) * 60f;
            // Direction back toward our own base (progress grows toward the enemy base).
            float ourSide = -1f;
            float reference = lane.EnemyFront >= 0 ? lane.EnemyFront : lane.Clash;
            float targetProgress = reference + ourSide * behind;

            if (bot._trading.Stance == LaneStance.Aggressive && lane.Enemies.Count > 0 && !support)
            {
                // Zone at our attack range from the enemy laner, never nearer than their own range to us.
                // If they step inside our attack range while safe from turret, punish them with a free auto.
                var enemy = lane.Enemies.OrderBy(e => Vector2.Distance(e.Position, bot.Owner.Position)).First();
                float enemyReach = enemy.GetTotalAttackRange();
                float dist = Math.Max(reach, enemyReach + 40f);
                Vector2 away = bot.Owner.Position - enemy.Position;
                Vector2 zonePos = enemy.Position + (away.LengthSquared() > 1 ? Vector2.Normalize(away) : new Vector2(-ourSide, 0)) * dist;
                zonePos = ClampToSafeLane(lane, zonePos);
                var zoneHit = bot._navigation.InAttackRange(enemy) && !bot.InEnemyTurretRange(bot.Owner.Position, 60) ? enemy : null;
                Vector2 zoneMove = bot._dance.NextLaneSpot(lane, zonePos, GameSeconds, allowMisstep: true);
                bot._navigation.Orbwalk(zoneHit, bot._navigation.SafeWalkable(zoneMove));
                bot.Doing("zone");
                return;
            }

            float xpEdge = lane.Clash - 1300f; // stay in XP range of the clash
            targetProgress = Math.Max(targetProgress, xpEdge);
            targetProgress = Math.Max(targetProgress, lane.AllyTurretProgress - 100f);
            // Never stand in front of our own wave (the enemy minions would target us first).
            if (lane.AllyFront >= 0 && lane.EnemyFront >= 0)
            {
                targetProgress = Math.Min(targetProgress, lane.AllyFront - 80f);
            }
            Vector2 spot = PointAt(lane, targetProgress);
            spot = ClampToSafeLane(lane, spot);
            if (!support && bot._trading.Danger < 0.45f && UpcomingLastHit(lane, spot) is { } next)
            {
                bot.Doing($"step up for {MinionKindName(next.Minion)}");
                Vector2 orbit = bot._dance.NextLaneSpot(lane, next.Spot, GameSeconds, allowMisstep: false, upcomingMinion: next.Minion);
                bot._navigation.Orbwalk(null, bot._navigation.SafeWalkable(orbit));
                return;
            }
            if (bot._trading.IndividualLane) spot = bot._trading.IndividualPosition(lane, spot, GameSeconds);
            Vector2 danced = bot._dance.NextLaneSpot(lane, spot, GameSeconds, allowMisstep: !support);
            bot._navigation.Orbwalk(null, bot._navigation.SafeWalkable(danced));
            bot.Doing(support ? "support lane position" : Wave == WaveIntent.Freeze ? "freeze position" : "lane hold");
        }

        /// <summary>Nudges a spot out of enemy turret range (toward our side) and keeps it near the lane line.</summary>
        private Vector2 ClampToSafeLane(LaneView lane, Vector2 pos)
        {
            if (bot.InEnemyTurretRange(pos, 100))
            {
                float safeProgress = Math.Min(ProgressOn(lane, pos), lane.EnemyTurretProgress - 900f);
                pos = PointAt(lane, safeProgress);
            }
            if (OffLane(lane, pos) > 500f)
            {
                pos = PointAt(lane, ProgressOn(lane, pos));
            }
            return pos;
        }

        /// <summary>No wave yet: walk toward the point the two waves will first meet (never past the middle), waiting at
        /// our outer turret side before the first wave is due.</summary>
        private void WalkToLaneMeetingPoint(float now)
        {
            var lane = bot._lane!;
            float meeting = lane.TotalLength / 2f;
            float waypoint = now < Game.Map.LevelScript.InitialSpawnTime + 20f ? Math.Min(meeting, lane.AllyTurretProgress + 700f) : meeting;
            Vector2 spot = PointAt(lane, waypoint);
            if (bot.Owner.BotRole == BotRole.Support)
            {
                // Beside the ADC, who waits on the lane line, instead of shoving for the same spot.
                Vector2 forward = DirectionAt(lane, waypoint);
                spot = bot._navigation.SafeWalkable(spot + new Vector2(-forward.Y, forward.X) * 280f - forward * 60f);
            }
            if (Vector2.Distance(bot.Owner.Position, spot) > (bot.Owner.BotRole == BotRole.Support ? 120f : 250f))
            {
                bot.Doing("walk lane");
                bot._navigation.TravelLane(spot);
            }
            else
            {
                bot.Doing("wait for wave");
                Vector2 pace = bot._dance.NextWaitSpot(lane, spot, now);
                bot._navigation.Orbwalk(null, bot._navigation.SafeWalkable(pace));
            }
        }

        #endregion

        #region Recall timing

        /// <summary>
        /// Whether to walk home now: low health/mana, enough gold for the next build step at a good moment (shoved wave,
        /// small/absent enemy wave, dead enemy laner), never while committed to a kill, never under a crashing cannon wave
        /// while healthy. A support follows its ADC's recall. Hysteresis: once decided for a tick, sticks for ~2 s.
        /// </summary>
        internal bool ShouldRecall(float now, out string reason)
        {
            reason = "";
            if (bot._trading.Stance == LaneStance.AllIn)
            {
                return false;
            }
            if (now - _recallDecidedAt < 2f)
            {
                reason = _recallReason;
                return _recallDecision;
            }
            _recallDecidedAt = now;
            _recallDecision = EvaluateRecall(now, out reason);
            _recallReason = reason;
            return _recallDecision;
        }

        private bool EvaluateRecall(float now, out string reason)
        {
            reason = "";
            float hp = HealthRatio(bot.Owner);
            bool enemyLower = bot._lane?.Enemies.Any(e => HealthRatio(e) < hp - 0.1f) ?? false;

            if (bot.Owner.BotRole == BotRole.Support)
            {
                var adc = bot._support.FindAdc();
                if (adc is null || adc.Stats.IsDead || Support.IsChampionNearFountain(adc))
                {
                    if (!bot.InLaningPhase && (hp < 0.7f || bot.WorthShopping(now)))
                    {
                        reason = "sync base with adc";
                        return true;
                    }
                    if (hp < 0.5f)
                    {
                        reason = "adc gone";
                        return true;
                    }
                }
                else if (Support.IsChampionRecalling(adc) && now - bot._lastShopVisit > 60f && (!bot.InLaningPhase || Vector2.Distance(adc.Position, bot.Owner.Position) < 1800f))
                {
                    reason = "follow adc recall";
                    return true;
                }
            }

            if (hp < 0.35f && !enemyLower)
            {
                reason = "low health";
                return true;
            }
            // Out of mana alone is no reason to leave: a laner can still last hit. Go when there is something else to gain.
            if (bot.ManaRatio() < 0.12f && bot.Style.AbilityFarm && now - bot._lastShopVisit > 100f
                && (hp < 0.55f || bot.Owner.GoldOwner.Gold >= 600f))
            {
                reason = "low mana";
                return true;
            }

            if (bot.WorthShopping(now)) // GenericBot.Baseline.cs
            {
                bool cannonCrashingHealthy = bot._lane is { } lane && lane.EnemyMinions.Any(m => (MinionSpawnType)m.MinionSpawnType
                    is MinionSpawnType.MINION_TYPE_CANNON or MinionSpawnType.MINION_TYPE_SUPER)
                    && bot.InAllyTurretRange(PointAt(lane, lane.EnemyFront is >= 0 and var ef ? ef : lane.MyProgress), 300) && hp > 0.7f;
                if (_shopWishSince <= 0) _shopWishSince = now;
                // A laner stuck under pressure never gets a perfect window. Unspent gold only makes that worse: after a
                // while any moment without a big wave on our side will do.
                bool overdue = now - _shopWishSince > 45f && bot._lane is not { WaveBalance: < -3f };
                if (!cannonCrashingHealthy && (overdue || GoodRecallMoment()))
                {
                    reason = "shop timing";
                    return true;
                }
            }
            else
            {
                _shopWishSince = 0;
            }
            return false;
        }

        /// <summary>Shoved wave, small/no enemy wave, or the enemy laner dead/gone: a safe window to spend on recalling.</summary>
        private bool GoodRecallMoment()
        {
            if (bot._lane is not { } lane)
            {
                return true;
            }
            bool wePushed = lane.WaveBalance > 1f && lane.ClashRatio > 0.55f;
            bool enemyWaveSmall = lane.EnemyMinions.Count <= 1;
            // Nobody in sight is not a free window while their wave is about to hit our turret.
            bool enemyLanerGone = lane.Enemies.Count == 0 && lane.WaveBalance > -0.5f && Wave != WaveIntent.UnderTurret;
            return wePushed || enemyWaveSmall || enemyLanerGone;
        }

        /// <summary>A safe spot behind our current lane turret, nudged off the lane line, to channel recall from.</summary>
        internal Vector2 RecallSpot()
        {
            if (_recallSpotCache is { } cached && bot._navigation.LastTrackTime - _recallSpotCacheAt < 1f)
            {
                return cached;
            }
            Vector2 spot;
            if (bot._lane is { } lane)
            {
                float basis = lane.AllyTurret is not null ? lane.AllyTurretProgress : lane.MyProgress;
                float progress = Math.Clamp(basis - 750f, 0f, lane.TotalLength);
                Vector2 onLane = PointAt(lane, progress);
                Vector2 dir = DirectionAt(lane, progress);
                Vector2 side = new(-dir.Y, dir.X); // perpendicular: step off the lane line, away from enemy sightlines
                Vector2 toBase = bot.Owner.GetSpawnPosition() - onLane;
                if (Vector2.Dot(side, toBase) < 0)
                {
                    side = -side;
                }
                spot = onLane + side * (bot.Owner.BotRole == BotRole.Support ? 420f : 250f); // not on top of the ADC
            }
            else
            {
                spot = Vector2.Lerp(bot.Owner.Position, bot.Owner.GetSpawnPosition(), 0.3f);
            }
            spot = bot._navigation.SafeWalkable(spot);
            _recallSpotCache = spot;
            _recallSpotCacheAt = bot._navigation.LastTrackTime;
            return spot;
        }

        #endregion
    }
}
