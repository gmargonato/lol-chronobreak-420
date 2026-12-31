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
/// Situational aggression for laners: reads the lane (<see cref="_lane"/>) and visible information only, picks
/// <see cref="Stance"/>/<see cref="Aggression"/>/<see cref="Danger"/>/<see cref="LaneTarget"/>
/// (<see cref="AssessLane"/>), then fights, trades, kites, flees or joins a gank (<see cref="LaneCombatTick"/>).
/// The kit selects offensive slots. Level, AD and AP give a rough damage estimate.
/// </summary>
public partial class GenericBot
{
    internal sealed partial class Trading(GenericBot bot)
    {
        internal void ProposeCombat(bool fleeing, bool clear)
        {
            // Bucketed 0..1 utility desire [S3]:
            // - Immediate Flee is Urgent; active AllIn/trade is Committed; otherwise Opportunity scaled by Aggression.
            if (fleeing)
            {
                bot._actions.Offer(new(BotAction.Combat, clear ? 0.72f : 0.98f,
                    StanceReason, LaneTarget,
                    Rule: clear ? Interruption.Commit : Interruption.Urgent,
                    BucketOverride: clear ? ActionBucket.Committed : ActionBucket.Urgent));
                return;
            }
            bool committed = Stance == LaneStance.AllIn || _tradeStartedAt > 0;
            float desire = Stance == LaneStance.AllIn
                ? 0.92f
                : Math.Clamp(0.55f + Aggression * 0.25f - Danger * 0.15f, 0.25f, 0.88f);
            bot._actions.Offer(new(BotAction.Combat, desire, StanceReason, LaneTarget,
                Rule: committed ? Interruption.Commit : Interruption.Flexible,
                BucketOverride: committed ? ActionBucket.Committed : ActionBucket.Opportunity));
        }

        internal void OnDeath()
        {
            _tradeStartedAt = 0;
            _tradeTarget = LaneTarget = null;
            Stance = LaneStance.Neutral;
            _withdrawUntil = 0;
        }

        internal LaneStance Stance { get; private set; } = LaneStance.Neutral;
        /// <summary>The enemy champion to trade with / kill this tick (null: none worth it).</summary>
        internal Champion? LaneTarget { get; private set; }
        /// <summary>0 (safe) .. 1 (gank or fight about to land on us). Lane positioning plays further back as it rises.</summary>
        internal float Danger { get; private set; }
        /// <summary>Situational aggression from the trade module, -1 (very behind) .. +1 (far ahead). Replaces playstyle.</summary>
        internal float Aggression { get; private set; }
        /// <summary>Short reason for the current stance (trace only).</summary>
        internal string StanceReason { get; private set; } = "";

        // ---- Trade-window and all-in bookkeeping (per bot instance) ----

        /// <summary>Game time the current short trade started (0: not trading).</summary>
        private float _tradeStartedAt;
        /// <summary>Game time a trade/all-in may be (re)started again (hysteresis against oscillating in/out).</summary>
        private float _nextTradeAllowed;
        /// <summary>Game time an all-in may be re-entered after one ended (kills are not held back by trade pacing).</summary>
        private float _nextAllInAllowed;
        /// <summary>Whether this trade has reached the target yet. Its duration counts from there, not from the walk up.</summary>
        private bool _tradeContact;
        private const float TradeApproach = 1.4f;

        private bool TradeExpired(float now)
        {
            bool approaching = !_tradeContact && (!IndividualLane || _tradeAction is TradeAction.Short or TradeAction.Extended);
            return now - _tradeStartedAt >= (approaching ? Math.Max(_tradeDuration, TradeApproach) : _tradeDuration);
        }

        private void TradeContact(float now)
        {
            if (_tradeContact || _tradeStartedAt <= 0) return;
            _tradeContact = true;
            _tradeStartedAt = now;
        }

        /// <summary>The champion the current trade is against (to close the trade out if we stop calling TryTradeWindow).</summary>
        private Champion? _tradeTarget;
        /// <summary>Game time we may leave Flee for a more aggressive stance again (hysteresis).</summary>
        private float _nextStanceUpgradeAllowed;
        /// <summary>Health ratios (ours, theirs) when the current trade started, to judge whether it went our way.</summary>
        private (float Mine, float Theirs) _tradeHpAtStart;

        private const float TradeMaxDuration = 2.2f;
        // Share of current health that enemy minions may be expected to take before a fight is not started.
        private const float TradeMinionDamageLimit = 0.18f;
        private const float PunishMinionDamageLimit = 0.12f;
        /// <summary>Minimum pause between two trades; a trade we lost waits <see cref="LostTradeCooldown"/> instead.</summary>
        private static float TradeCooldown => BotSettings.Current.TradeCooldown;
        private static float LostTradeCooldown => BotSettings.Current.LostTradeCooldown;
        /// <summary>How long after an enemy ability cast its cooldown counts as a trade window.</summary>
        private const float FreshCastWindow = 1.5f;
        /// <summary>A lane enemy only forces a flee by the numbers ("losing") when it is this close.</summary>
        private const float LosingFleeRange = 1300f;

        #region AssessLane

        internal void AssessLane(float now)
        {
            LaneTarget = null;
            Aggression = 0f;
            Danger = 0f;
            StanceReason = "no lane";

            if (bot._lane is not { } lane)
            {
                Stance = LaneStance.Neutral;
                return;
            }

            var enemies = lane.Enemies;
            var allies = lane.Allies;
            float myHp = HealthRatio(bot.Owner);
            float myMana = bot.ManaRatio();

            // ---- Danger (0..1): things that should make us play further back regardless of the matchup. ----
            float danger = bot._memory.ApproachRisk(bot.Owner.Position, now) * .18f;
            bool individual = IndividualLane;
            bool enemyJungleThreat = EnemyJunglerMayBeNear(now);
            if (enemyJungleThreat)
            {
                danger += 0.35f;
            }
            bool missing = MidOrOffLanerMissing(now);
            if (individual && (missing || enemyJungleThreat || enemies.Any(e => HasSmite(e))))
                danger += bot._personality.Caution * 0.1f + (bot.Owner.BotRole == BotRole.Mid ? 0.04f : 0f);
            if (missing)
            {
                danger += 0.15f;
            }
            if (lane.MyProgress > lane.TotalLength * 0.5f)
            {
                // Past the middle: deeper into enemy territory. Much less of a worry while we can see who we play against.
                danger += enemies.Any(e => e.BotLane == bot.Owner.BotLane) ? 0.05f : 0.15f;
            }
            int visibleEnemiesNear = enemies.Count;
            int visibleAlliesNear = allies.Count + 1;
            if (visibleEnemiesNear > visibleAlliesNear)
            {
                danger += 0.25f * (visibleEnemiesNear - visibleAlliesNear);
            }
            // Blend shared ThreatGrid danger (includes fading last-known missing enemies & nearby threats) [S5].
            float gridDanger = bot.ThreatGrid.NetDangerAt(bot.Owner.Position);
            if (gridDanger > 0.25f)
            {
                danger += Math.Clamp((gridDanger - 0.25f) * 0.28f, 0f, 0.35f);
            }
            if (myHp < 0.4f)
            {
                danger += (0.4f - myHp); // low health alone raises danger even with nobody visible
            }
            danger = Math.Clamp(danger, 0f, 1f);
            Danger = danger;

            // ---- Aggression (-1..1): the matchup and the moment, from everything we can see. ----
            float aggression = 0f;
            string reason = "even lane";
            FightEstimate? judged = null;

            if (enemies.Count > 0)
            {
                // Compare ourselves against the single most threatening/relevant visible enemy (lane opponent(s) weighted
                // more than a roamer passing through).
                Champion? best = null;
                float bestScore = float.MinValue;
                foreach (var e in enemies)
                {
                    // The lane opponent matters most (same lane; for bot lane the same role), then distance.
                    float score = -Vector2.Distance(e.Position, bot.Owner.Position)
                        + (e.BotLane == bot.Owner.BotLane && e.BotRole != BotRole.Jungle ? 1500f : 0f)
                        + (e.BotRole == bot.Owner.BotRole ? 500f : 0f);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = e;
                    }
                }
                if (best is { } enemy)
                {
                    aggression -= bot._memory.Pressure(enemy, now) * .12f;
                    aggression += (myHp - HealthRatio(enemy)) * 1.4f;
                    aggression += (myHp * bot.Owner.Stats.HealthPoints.Total - HealthRatio(enemy) * enemy.Stats.HealthPoints.Total)
                        / Math.Max(400f, bot.Owner.Stats.HealthPoints.Total); // absolute HP matters too (early levels)

                    int myLevel = bot.Owner.Experience.Level;
                    int theirLevel = enemy.Experience.Level;
                    int levelDiff = myLevel - theirLevel;
                    float levelWeight = (myLevel is 2 or 3 or 6 || theirLevel is 2 or 3 or 6) ? 0.15f : 0.10f;
                    aggression += Math.Clamp(levelDiff * levelWeight, -0.3f, 0.3f) + bot.Kit.OpeningBonus(myLevel, bot.UltimateReady);

                    float myGold = ItemGoldValue(bot.Owner);
                    float theirGold = ItemGoldValue(enemy);
                    aggression += Math.Clamp((myGold - theirGold) / 1200f, -0.4f, 0.4f);

                    // Range advantage: ranged vs melee is a big deal pre-6.
                    bool iAmRanged = !bot.Owner.IsMelee;
                    bool theyAreRanged = !enemy.IsMelee;
                    if (iAmRanged && !theyAreRanged)
                    {
                        aggression += 0.20f;
                    }
                    else if (!iAmRanged && theyAreRanged)
                    {
                        aggression -= 0.20f;
                    }

                    // Summoners: ours ready vs theirs (Flash/Ignite/Exhaust/Heal/Barrier) is leverage either way.
                    aggression += (SummonersReady(bot.Owner) - EnemySummonersReadyEstimate(enemy, now)) * 0.08f;

                    // Our abilities ready & mana vs theirs (estimated: only CDs we saw land are known).
                    aggression += (ReadyAbilityCount(bot.Owner) - EstimatedEnemyReadyAbilities(enemy, now)) * 0.07f;
                    aggression += (myMana - 0.5f) * 0.15f;

                    // Turret proximity: good for us if the enemy is near our turret, bad if we're near theirs.
                    if (bot.InAllyTurretRange(enemy.Position, 150))
                    {
                        aggression += 0.25f;
                    }
                    if (bot.InEnemyTurretRange(bot.Owner.Position, 150))
                    {
                        aggression -= 0.35f;
                    }

                    // Wave state: their bigger wave crashing on us is dangerous at low levels (minion damage adds up).
                    if (myLevel <= 4 && lane.WaveBalance < -1.5f)
                    {
                        aggression -= 0.2f;
                    }

                    // Numbers near the fight (allied jungler or lane partner arriving counts for a lot).
                    aggression += 0.18f * (visibleAlliesNear - visibleEnemiesNear);

                    // Ranged vs Melee matchup adaptation [S11]:
                    // Melee into ranged plays more patiently to preserve HP; ranged into melee presses tether advantage.
                    float rangeDiff = bot.Owner.GetTotalAttackRange() - enemy.GetTotalAttackRange();
                    if (rangeDiff <= -200f && myLevel <= 5)
                    {
                        aggression -= 0.15f; // preserve HP against poke until spike
                    }
                    else if (rangeDiff >= 200f && myHp > 0.55f)
                    {
                        aggression += 0.10f; // poke/tether advantage
                    }

                    // XP-based power spike bonus (actual XP/level, never minion count) [S11].
                    if ((myLevel == 2 && theirLevel == 1) || (myLevel == 6 && theirLevel < 6))
                    {
                        aggression += 0.22f;
                    }
                    else if ((theirLevel == 2 && myLevel == 1) || (theirLevel == 6 && myLevel < 6))
                    {
                        aggression -= 0.22f;
                    }

                    // The matchup above is about who should press; the fight estimate is about who dies.
                    var fight = bot.Estimate(enemy);
                    judged = fight;
                    aggression = aggression * 0.45f + fight.Margin * 0.75f;

                    reason = $"vs {enemy.Model}: hp {myHp:P0}/{HealthRatio(enemy):P0}, lvl {myLevel}v{theirLevel}";
                    LaneTarget = PickLaneTarget(enemies);
                }
            }
            else
            {
                // No visible enemy: mildly more willing to shove/push, not a trade decision.
                aggression = 0.1f;
                reason = "no enemy visible";
            }

            if (individual && enemies.Count > 0)
                aggression -= RecentLosses(now) * 0.18f;
            aggression -= danger * 0.6f;
            aggression = Math.Clamp(aggression, -1f, 1f);
            Aggression = aggression;
            StanceReason = reason;

            // ---- Stance ----
            // Missing enemies raise Danger and pull positioning back (Passive); Flee requires real immediate danger
            // (outnumbered, taking burst while exposed, or low health under threat).
            bool exposed = (danger >= 0.72f && myHp < 0.6f)
                || (danger >= 0.55f && (visibleEnemiesNear > visibleAlliesNear || bot.RecentDamageRatio(now, 1.5f) >= 0.15f));
            bool veryLow = myHp <= 0.22f && enemies.Count > 0 && enemies.Any(e => Vector2.Distance(e.Position, bot.Owner.Position) < 900);
            // A worse matchup means playing Passive (further back, still farming), not leaving the lane to them. Run only
            // when they can actually kill or run us down now: hurt, taking heavy burst while injured, or outnumbered up close.
            bool losing = aggression <= -0.55f
                && (myHp < 0.42f
                    || (myHp < 0.65f && bot.RecentDamageRatio(now, 1.5f) >= 0.25f)
                    || (visibleEnemiesNear > visibleAlliesNear && myHp < 0.78f
                        && enemies.Any(e => Vector2.Distance(e.Position, bot.Owner.Position) < e.GetTotalAttackRange() + 180f)))
                && enemies.Any(e => Vector2.Distance(e.Position, bot.Owner.Position) < LosingFleeRange + e.GetTotalAttackRange());
            // Standing where they can start a fight that kills us, however healthy we look.
            bool outmatched = judged is { Die: < 5f } j && j.Margin <= (bot.InLaningPhase ? -0.45f : -0.25f)
                && enemies.Any(e => Vector2.Distance(e.Position, bot.Owner.Position) < Math.Max(500f, e.GetTotalAttackRange()) + 250f);

            bool keepAllIn = Stance == LaneStance.AllIn && LaneTarget is { Stats.IsDead: false } curTarget
                && KillCheck(curTarget, now, out _)
                && Vector2.Distance(curTarget.Position, bot.Owner.Position) <= bot.Owner.GetTotalAttackRange() + bot.Style.ChaseReach + 200f
                ;

            LaneStance next;
            if ((exposed && aggression < 0.2f) || veryLow || losing || outmatched ||
                bot.Kit.Escape(myHp, enemies.Count, allies.Count, bot.UltimateReady))
            {
                next = LaneStance.Flee;
            }
            // Holding a turret two short: the one we see is not alone, so only whoever comes under it.
            else if (LaneTarget is { } target && (!bot.HoldingTurret || bot.InAllyTurretRange(target.Position, -50f)) && (keepAllIn || (now >= _nextAllInAllowed && KillCheck(target, now, out string killReason))))
            {
                next = LaneStance.AllIn;
                if (!keepAllIn && KillCheck(target, now, out string kr)) StanceReason = kr;
            }
            // Dead zones: entering a stance needs a clear margin, keeping it a little less (no flip-flop every tick).
            else if (aggression >= (Stance == LaneStance.Aggressive ? 0.37f : 0.45f) && danger < 0.5f)
            {
                next = LaneStance.Aggressive;
            }
            else if (aggression <= (Stance == LaneStance.Passive ? -0.17f : -0.25f) || danger >= (Stance == LaneStance.Passive ? 0.28f : 0.35f))
            {
                next = LaneStance.Passive;
            }
            else
            {
                next = LaneStance.Neutral;
            }

            // Hysteresis: don't drop out of Flee the instant the numbers tick back up, and don't re-enter AllIn/Aggressive
            // immediately after a trade/flee ended.
            // Once fleeing, keep fleeing for the whole window (dropping to Passive for one tick and re-entering Flee the
            // next made the mode flip Fight/Lane every tick).
            if (Stance == LaneStance.Flee && next is not LaneStance.Flee && now < _nextStanceUpgradeAllowed)
            {
                next = LaneStance.Flee;
            }
            else if (next == LaneStance.Flee && Stance != LaneStance.Flee)
            {
                _nextStanceUpgradeAllowed = now + 1.5f;
            }
            else if (next == LaneStance.Flee)
            {
                _nextStanceUpgradeAllowed = Math.Max(_nextStanceUpgradeAllowed, now + 1.5f);
            }
            if (Stance == LaneStance.AllIn && next != LaneStance.AllIn)
            {
                _nextAllInAllowed = now + 1f;
                _nextTradeAllowed = Math.Max(_nextTradeAllowed, now + 1f);
            }

            Stance = next;
        }

        /// <summary>Best enemy to focus: lowest effective HP (incl. incoming), then most out of position, then closest.
        /// Supports prefer the enemy ADC when visible.</summary>
        private Champion? PickLaneTarget(List<Champion> enemies)
        {
            if (enemies.Count == 0)
            {
                return null;
            }
            if (bot.Owner.BotRole == BotRole.Support)
            {
                var adc = enemies.FirstOrDefault(e => e.BotRole == BotRole.Adc);
                if (adc is not null)
                {
                    return adc;
                }
            }
            if (!bot.InLaningPhase || enemies.Count > 1)
            {
                float reach = bot.Owner.GetTotalAttackRange() + bot.Style.ChaseReach + 350f;
                var best = enemies.Select(e => (Who: e, Score: bot.ScoreTargetUnified(e, bot.Owner.TargetUnit as Champion, reach,
                        bot.EnemyTurretCovering(e.Position) is { } t && !bot.TurretIsTanked(t))))
                    .Where(x => x.Score > 0f).OrderByDescending(x => x.Score).FirstOrDefault();
                if (best.Who is not null) return best.Who;
            }
            return enemies
                .OrderBy(e => bot._navigation.PredictHealth(e, 1.5f) / Math.Max(1, e.Stats.HealthPoints.Total))
                .ThenByDescending(e => OutOfPosition(e))
                .ThenBy(e => Vector2.Distance(e.Position, bot.Owner.Position))
                .First();
        }

        /// <summary>How out of position an enemy looks: closer to us / our minions than to its own wave or turret.</summary>
        private float OutOfPosition(Champion enemy)
        {
            if (bot._lane is not { } lane)
            {
                return 0f;
            }
            float toOwnTurret = lane.EnemyTurret is { } t ? Vector2.Distance(enemy.Position, t.Position) : 99999f;
            float toOwnWave = lane.EnemyMinions.Count > 0
                ? lane.EnemyMinions.Min(m => Vector2.Distance(enemy.Position, m.Position))
                : 99999f;
            return 1f / (1f + Math.Min(toOwnTurret, toOwnWave) / 300f);
        }

        #endregion

        #region Kill check (AllIn)

        /// <summary>
        /// Whether the shared estimate gives us this kill: they go down first, within reach and soon enough. Once committed
        /// the bot keeps going down to a lower margin.
        /// </summary>
        private bool KillCheck(Champion target, float now, out string reason)
        {
            reason = "";
            if (!target.IsTargetable || target.Stats.IsDead) return false;
            bool committed = Stance == LaneStance.AllIn && LaneTarget == target;
            if (Vector2.Distance(bot.Owner.Position, target.Position) > bot.Owner.GetTotalAttackRange() + bot.Style.ChaseReach + 200f
                && !bot.ReachableNow(target)) return false;
            var fight = bot.Estimate(target);
            // In lane both sides still have a wave to play for: only a kill is worth everything. Later a won fight is enough.
            bool worth = bot.InLaningPhase
                ? (fight.Finishes && fight.Kill <= (committed ? 6f : 4.5f)
                    // Too sturdy to fall within the estimate, but half dead against a healthy bot that is in no danger.
                    || fight.Die >= FightEstimate.Never && fight.Margin >= 0.25f && HealthRatio(target) <= 0.45f && HealthRatio(bot.Owner) >= HealthRatio(target) + 0.3f) && fight.Margin >= (committed ? FightEstimate.LeaveAt : FightEstimate.StartAt)
                : fight.Margin + bot.FightBias >= (committed ? FightEstimate.LeaveAt : FightEstimate.StartAt) && fight.Kill < FightEstimate.Never;
            if (!worth) return false;
            if (bot.EnemyTurretCovering(target.Position) is { } turret && !bot.DiveWorks(target, turret, fight, now, out _)) return false;
            reason = $"kill check: {target.Model} margin {fight.Margin:+0.00;-0.00} ({string.Join(", ", fight.Why)})";
            return true;
        }

        /// <summary>
        /// Damage enemy minions would deal to us over <paramref name="window"/> seconds if we hit
        /// <paramref name="target"/> now: those near enough to hear its call for help turn on us, after walking into reach.
        /// </summary>
        private float MinionAggroDamage(Champion target, float window)
        {
            float damage = 0f;
            foreach (var minion in bot._lane?.EnemyMinions ?? [])
            {
                float hears = minion.Stats.AcquisitionRange.Total;
                float distance = Vector2.Distance(minion.Position, bot.Owner.Position);
                if (minion.Stats.IsDead || distance > hears || Vector2.Distance(minion.Position, target.Position) > hears)
                {
                    continue;
                }
                float walk = Math.Max(0f, distance - minion.GetTotalAttackRange()) / Math.Max(1f, minion.Stats.MoveSpeed.Total);
                damage += Math.Max(0f, window - walk) / Math.Max(0.5f, Navigation.AttackPeriod(minion))
                    * Navigation.AutoDamage(minion, bot.Owner);
            }
            return damage;
        }

        private static int ReadyAbilityCount(Champion champion)
        {
            int n = 0;
            for (int slot = 0; slot < 4; slot++)
            {
                if (champion.Spells[slot] is { State: SpellState.READY, Level: > 0 })
                {
                    n++;
                }
            }
            return n;
        }

        private static int SummonersReady(Champion champion)
        {
            int n = 0;
            for (int i = 0; i < 2; i++)
            {
                if (champion.Spells[(int)SpellSlotType.SummonerSpellSlots + i]?.State == SpellState.READY)
                {
                    n++;
                }
            }
            return n;
        }

        /// <summary>
        /// Whether a champion can have this ability yet. For an enemy it is judged from its level, which everyone sees:
        /// one basic ability at level 1, two at level 2, the ultimate from level 6.
        /// </summary>
        private bool HasLearned(Champion champion, int slot)
        {
            if (champion.Team == bot.Owner.Team) return champion.Spells[slot] is { Level: > 0 };
            int level = champion.Experience.Level;
            return slot == 3 ? level >= 6 : slot < level;
        }

        private int EstimatedEnemyReadyAbilities(Champion enemy, float now) =>
            Enumerable.Range(0, 4).Count(slot => HasLearned(enemy, slot) && bot._memory.CastConfidence(enemy, slot, now) <= 0);

        private float EnemySummonersReadyEstimate(Champion enemy, float now) =>
            2f - Enumerable.Range((int)SpellSlotType.SummonerSpellSlots, 2)
                .Sum(slot => bot._memory.CastConfidence(enemy, slot, now));

        private static float ItemGoldValue(Champion champion) => champion.ItemInventory.GetItems().Sum(i => i.ItemData.TotalPrice);

        /// <summary>True if an enemy jungler (carries Smite) has not been seen for a while but was last seen close enough
        /// to reach our lane by now.</summary>
        private bool EnemyJunglerMayBeNear(float now)
        {
            foreach (var (champion, seen) in bot._memory.Sightings)
            {
                if (champion.Team == bot.Owner.Team || !HasSmite(champion))
                {
                    continue;
                }
                float since = now - seen.Time;
                if (since < 3f)
                {
                    continue; // currently visible or just seen: not a surprise
                }
                float reachDistance = since * 420f; // a generous run-speed estimate
                if (Vector2.Distance(seen.Pos, bot.Owner.Position) <= reachDistance && since < 20f)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>True if another lane's enemy (not our direct opponent, e.g. enemy mid) has vanished from sight
        /// recently while roughly able to reach us (a roam).</summary>
        private bool MidOrOffLanerMissing(float now)
        {
            if (bot._lane is not { } lane)
            {
                return false;
            }
            foreach (var (champion, seen) in bot._memory.Sightings)
            {
                if (champion.Team == bot.Owner.Team || HasSmite(champion) || champion.BotLane == bot.Owner.BotLane)
                {
                    continue;
                }
                float since = now - seen.Time;
                if (since is > 6f and < 18f && Vector2.Distance(seen.Pos, bot.Owner.Position) < 4000f)
                {
                    return true;
                }
            }
            return false;
        }

        #endregion

        #region LaneCombatTick

        internal bool LaneCombatTick(float now)
        {
            if (bot._lane is not { } lane)
            {
                return false;
            }

            // A trade we stopped driving (stance changed, a last hit took over, time ran out) still ends with its
            // cooldown, so the next one isn't opened at once.
            if (_tradeStartedAt > 0 && _tradeTarget is { } tradedWith
                && (Stance is not (LaneStance.Aggressive or LaneStance.Neutral) || (TradeExpired(now) && !ShouldExtendTrade(tradedWith, now))))
            {
                bool won = EndTrade(tradedWith, now);
                if (IndividualLane && (!won || Aggression < 0.45f || HealthRatio(bot.Owner) < 0.55f))
                {
                    _withdrawUntil = now + 0.55f;
                }
            }

            if (Stance == LaneStance.Flee)
            {
                return DoFlee(now);
            }

            // Never fight/push while actively channelling recall or mid-ability recast; let the shared loop handle it.
            if (bot._combat.TickChannel())
            {
                return true;
            }

            // A last hit already on its way (walk-in or wind-up) lands first; a trade cast now would cancel it.
            if (bot._farming.LastHitCommitted && bot._farming.LastHitIsReal && Stance != LaneStance.AllIn)
            {
                return false;
            }

            if (LaneTarget is { } focus && !bot._reactions.Ready(focus, now)
                && Vector2.Distance(bot.Owner.Position, focus.Position) <= SightRange) return false;

            if (now < _withdrawUntil && IndividualLane && Stance is LaneStance.Neutral or LaneStance.Aggressive)
                return bot._navigation.Orbwalk(null, StepTowardBase(bot.Owner.Position, 230f));

            // Paired supports own routine trades and must be free to peel during a ward trip.
            var partner = bot.Owner.BotRole == BotRole.Support && bot.InLaningPhase ? bot._support.FindAdc() : null;
            bool pairedSupport = partner != null && bot._support.IsLanePartner(partner);
            if (pairedSupport && bot._support.NeedsPeel(partner!) && Stance != LaneStance.AllIn)
            {
                bot._vision.CancelWard();
                return false;
            }

            // Joining an ally's engage (e.g. the human jungler diving our lane opponent, or our lane partner engaging)
            // takes priority over our own trade bookkeeping (skip if already committed to an AllIn).
            if (Stance is not (LaneStance.Flee or LaneStance.AllIn) && TryJoinAllyEngage(now))
            {
                bot._vision.CancelWard();
                return true;
            }

            if (Stance == LaneStance.AllIn && LaneTarget is { } allInTarget && !allInTarget.Stats.IsDead)
            {
                return DoAllIn(allInTarget, now);
            }

            if (Stance is LaneStance.Aggressive or LaneStance.Neutral && LaneTarget is { } target && !target.Stats.IsDead)
            {
                if (!pairedSupport && TryTradeWindow(target, now))
                {
                    return true;
                }
            }

            // Even on trade cooldown or in Passive stance, punish an enemy champion that walks right into our
            // auto-attack or poke range (e.g. during a misstep or last-hit) instead of passively walking past them.
            if (!pairedSupport && Stance is not LaneStance.Flee && LaneTarget is { Stats.IsDead: false } punishTarget
                && TryOpportunisticPunish(punishTarget, now))
            {
                return true;
            }

            return false;
        }

        private float _nextOpportunisticPoke;
        private int _kiteSide = 1;
        private float _kiteFlipAt;

        /// <summary>
        /// Fires a free auto-attack or quick poke spell when an enemy champion walks into range during trade cooldown
        /// (e.g. stepping up to farm or misstepping), preventing enemy bots from walking past each other passively.
        /// </summary>
        private bool TryOpportunisticPunish(Champion target, float now)
        {
            if (Danger > 0.60f || HealthRatio(bot.Owner) < 0.32f || bot.InEnemyTurretRange(bot.Owner.Position, 60)
                || bot.InEnemyTurretRange(target.Position, 50))
            {
                return false;
            }
            if (bot._farming.LastHitCommitted && bot._farming.LastHitIsReal)
            {
                return false;
            }
            if (!IsRetaliating(target) && bot._farming.HasImminentLastHit(0.9f))
            {
                return false;
            }

            // Starting a hit in the middle of their wave is not free: the minions answer.
            if (!IsRetaliating(target) && MinionAggroDamage(target, 1.5f) > bot.Owner.Stats.CurrentHealth * PunishMinionDamageLimit)
            {
                return false;
            }

            // A free hit is only free when the answer to it is not worse: against two, or somebody far stronger, step back.
            if (bot.Estimate(target).Margin < -0.2f) return false;

            float dist = Vector2.Distance(bot.Owner.Position, target.Position);
            float reach = bot.Owner.GetTotalAttackRange();
            bool inAuto = bot._navigation.InAttackRange(target);
            bool enemyLastHitting = target.TargetUnit is LaneMinion;
            bool inFace = dist <= Math.Min(reach + 40f, 340f);

            // Free auto punish whenever they are inside our attack range and our attack is ready (or they're right in our face).
            if (inAuto && (bot._navigation.CanAttackNow || enemyLastHitting || inFace))
            {
                bot.Doing($"punish {target.Model}");
                bot._navigation.Orbwalk(target, bot._navigation.SafeWalkable(KiteStep(target, now)));
                return true;
            }

            // Opportunistic poke spell when an enemy steps into spell range (even during trade cooldown).
            if (now >= _nextOpportunisticPoke && HealthRatio(bot.Owner) >= 0.40f && Danger < 0.50f
                && Stance is LaneStance.Neutral or LaneStance.Aggressive)
            {
                foreach (int slot in bot.Kit.Offense)
                {
                    if (slot == 3 || !CanPokeWith(slot, target)) continue;
                    if (bot._combat.TryOffensiveSpell(slot, target, isUltimate: false))
                    {
                        _nextOpportunisticPoke = now + 2.2f;
                        bot.Doing($"poke {target.Model}");
                        bot.TraceEvent($"poke cast on {target.Model}");
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Continuous kiting/orbwalking move target between auto-attacks: ranged champions weave diagonally back,
        /// forward, or perpendicular around sweet-spot attack range; melee champions step ahead along the target's
        /// escape path or strafe laterally—never returning a static spot inside Orbwalk's 30u stop dead-zone.
        /// </summary>
        internal Vector2 KiteStep(Champion target, float now, bool allowTurretDive = false)
        {
            Vector2 pos = bot.Owner.Position;
            Vector2 toTarget = target.Position - pos;
            float dist = toTarget.Length();
            if (dist < 1f) return StepTowardBase(pos, 140f);

            Vector2 dir = toTarget / dist;
            Vector2 left = new(-dir.Y, dir.X);
            if (now >= _kiteFlipAt)
            {
                _kiteFlipAt = now + 0.55f + bot._random.NextSingle() * 0.35f;
                if (bot._random.NextSingle() < 0.75f) _kiteSide = -_kiteSide;
            }
            Vector2 side = left * _kiteSide;

            float reach = bot.Owner.GetTotalAttackRange();
            Vector2 desired;
            if (!bot._navigation.InAttackRange(target))
            {
                // Close in with a slight lateral angle to dodge counter-skillshots.
                Vector2 targetVel = target.Waypoints is { Count: > 1 } wp ? wp[1] - target.Position : Vector2.Zero;
                Vector2 chaseTarget = targetVel.LengthSquared() > 1f
                    ? target.Position + Vector2.Normalize(targetVel) * 140f
                    : target.Position;
                Vector2 toChase = chaseTarget - pos;
                Vector2 chaseDir = toChase.LengthSquared() > 1f ? Vector2.Normalize(toChase) : dir;
                desired = pos + Vector2.Normalize(chaseDir + side * 0.25f) * 180f;
            }
            else if (bot.Owner.IsMelee)
            {
                // Melee orbwalking: step ahead along the enemy's escape path (or strafe around them if they stand & fight).
                Vector2 targetVel = target.Waypoints is { Count: > 1 } wp ? wp[1] - target.Position : Vector2.Zero;
                if (targetVel.LengthSquared() > 1f)
                {
                    desired = target.Position + Vector2.Normalize(targetVel) * 130f;
                }
                else
                {
                    desired = pos + Vector2.Normalize(side + dir * 0.35f) * 150f;
                }
            }
            else if (dist < reach * 0.72f)
            {
                // Too close for ranged: kite diagonally away from the enemy.
                desired = pos + Vector2.Normalize(-dir + side * 0.45f) * 170f;
            }
            else if (dist > reach * 0.88f)
            {
                // Near max range: orbwalk diagonally forward to stay in range for the next swing.
                desired = pos + Vector2.Normalize(dir * 0.75f + side * 0.55f) * 160f;
            }
            else
            {
                // Sweet spot: strafe perpendicular around the target at constant attack range (never stand still!).
                desired = pos + side * 165f;
            }

            if (!allowTurretDive && bot.InEnemyTurretRange(desired, 60))
            {
                Vector2 alt = pos + Vector2.Normalize(-dir - side * 0.4f) * 160f;
                desired = bot.InEnemyTurretRange(alt, 60) ? StepTowardBase(pos, 180f) : alt;
            }
            if (!Game.Map.NavigationGrid.IsWalkable(desired, bot.Owner.PathfindingRadius + 15f))
            {
                _kiteSide = -_kiteSide;
                Vector2 flipped = pos - side * 160f;
                if (Game.Map.NavigationGrid.IsWalkable(flipped, bot.Owner.PathfindingRadius + 15f)
                    && (allowTurretDive || !bot.InEnemyTurretRange(flipped, 60)))
                {
                    desired = flipped;
                }
            }
            return desired;
        }

        /// <summary>True when <paramref name="target"/> is actively attacking us right now (triggers immediate retaliation).</summary>
        private bool IsRetaliating(Champion target) =>
            target.TargetUnit == bot.Owner || bot._navigation.HasAttackedLately(target, bot.Owner);

        /// <summary>True when a trade that just hit its timer is going decisively our way and should keep pressing.</summary>
        private bool ShouldExtendTrade(Champion target, float now)
        {
            if (!target.IsVisibleByTeam(bot.Owner.Team) || target.Stats.IsDead || _tradeAction is TradeAction.Feint or TradeAction.Wait or TradeAction.Poke)
            {
                return false;
            }
            if (_tradeDuration >= 5.0f || Danger >= 0.35f || bot.InEnemyTurretRange(target.Position, 50))
            {
                return false;
            }
            float myHp = HealthRatio(bot.Owner);
            float theirHp = HealthRatio(target);
            return myHp >= 0.50f && theirHp < 0.62f && myHp - theirHp >= 0.15f
                && Vector2.Distance(bot.Owner.Position, target.Position) <= bot.Owner.GetTotalAttackRange() + 260f;
        }

        /// <summary>A short, timed trade: open with the best ready ability/auto, a couple more autos, then disengage
        /// before the wave/turret/cooldowns turn it around. Only opens on an actual window or to retaliate.</summary>
        private bool TryTradeWindow(Champion target, float now)
        {
            bool inTrade = _tradeStartedAt > 0 && !TradeExpired(now);
            bool retaliating = IsRetaliating(target);
            if (_tradeStartedAt > 0 && TradeExpired(now) && ShouldExtendTrade(target, now))
            {
                _tradeDuration = Math.Min(5.0f, _tradeDuration + 1.2f);
                inTrade = true;
            }
            if (!inTrade)
            {
                if ((!retaliating && now < _nextTradeAllowed) || !TradeWindowOpen(target, now))
                {
                    return false;
                }
                if (!retaliating && bot._farming.HasImminentLastHit(1.1f) && !JustDisarmed(target, now))
                {
                    return false;
                }
                _tradeDuration = TradeMaxDuration;
                if (IndividualLane && JustDisarmed(target, now)) _tradeAction = TradeAction.Short;
                else if (IndividualLane && !BeginIndividualTrade(target, now)) return false;
                _tradeStartedAt = now;
                _tradeContact = false;
                _tradeTarget = target;
                _tradeHpAtStart = (HealthRatio(bot.Owner), HealthRatio(target));
                bot.Doing($"trade {target.Model}");
            }

            bool lowAndLosing = HealthRatio(bot.Owner) < 0.35f && HealthRatio(bot.Owner) <= HealthRatio(target);
            if (TradeExpired(now) || lowAndLosing || Danger > 0.65f)
            {
                bool won = EndTrade(target, now);
                if (won && Aggression >= 0.45f && HealthRatio(bot.Owner) >= 0.55f && !lowAndLosing)
                {
                    return false;
                }
                return DisengageToLanePosition(target);
            }

            // Long-range poke spells reach well past basic-attack range: do not abort a Poke trade for auto-attack distance.
            bool longRangePoke = IndividualLane && _tradeAction is TradeAction.Poke or TradeAction.Wait && PokeReady(target);
            if (!longRangePoke && !bot._navigation.InAttackRange(target, slack: -bot.Style.ChaseReach)
                && Vector2.Distance(bot.Owner.Position, target.Position) > bot.Owner.GetTotalAttackRange() + 660)
            {
                // Out of reach entirely: the window closed before we got there. End it properly (with the cooldown) so
                // it can't re-open next tick and flip Fight/Lane every decision.
                EndTrade(target, now);
                return false;
            }

            if (bot.InEnemyTurretRange(target.Position, 50))
            {
                EndTrade(target, now);
                return DisengageToLanePosition(target);
            }

            if (IndividualLane)
            {
                if (_tradeTarget != target || Danger >= 0.45f)
                {
                    EndTrade(_tradeTarget!, now);
                    return WithdrawFromTrade(now);
                }
                if (_tradeAction == TradeAction.Feint)
                {
                    var stepIn = StepToward(target.Position, target.GetTotalAttackRange() + 80f);
                    if (stepIn == bot.Owner.Position || bot.InEnemyTurretRange(stepIn, 100))
                    {
                        EndTrade(target, now);
                        return WithdrawFromTrade(now);
                    }
                    return bot._navigation.Orbwalk(null, bot._navigation.SafeWalkable(stepIn));
                }
                if (_tradeAction == TradeAction.Poke)
                {
                    foreach (int slot in bot.Kit.Offense)
                    {
                        if (slot == 3 || !CanPokeWith(slot, target)) continue;
                        if (!bot._combat.TryOffensiveSpell(slot, target, isUltimate: false)) continue;
                        bot.TraceEvent($"poke cast on {target.Model}");
                        _tradeDuration = now - _tradeStartedAt + 0.8f; // until it has landed
                        _tradeAction = TradeAction.Wait;
                        return true;
                    }
                    // The poke did not come off. Hit them if they stand in reach, but don't run far in for it.
                    if (Vector2.Distance(bot.Owner.Position, target.Position) > bot.Owner.GetTotalAttackRange() + 220f)
                    {
                        EndTrade(target, now);
                        return false;
                    }
                    _tradeAction = TradeAction.Short;
                }
                if (_tradeAction == TradeAction.Wait) // let the poke fly, already stepping back
                    return bot.IsCasting || bot._navigation.Orbwalk(null, StepTowardBase(bot.Owner.Position, 230f));
            }

            // In a real exchange our own buffs (attack speed, shield, heal) count too.
            if (IndividualLane && bot._navigation.InAttackRange(target, slack: -150f) && bot.ManaRatio() > 0.35f
                && bot._combat.TryCastAllySpell())
            {
                return true;
            }
            foreach (int slot in bot.Kit.Offense)
            {
                if (bot._combat.TryOffensiveSpell(slot, target, isUltimate: slot == 3))
                {
                    TradeContact(now);
                    bot.TraceEvent($"trade cast on {target.Model}");
                    return true;
                }
            }

            if (bot._navigation.InAttackRange(target)) TradeContact(now);
            // Continuous kiting/orbwalking between every auto-attack instead of stopping on a sweet-spot pixel.
            Vector2 step = KiteStep(target, now);
            bot._navigation.Orbwalk(target, bot._navigation.SafeWalkable(step));
            return true;
        }

        /// <summary>Ends the current trade and sets how long until the next one: longer when it went against us, shorter when dominating.</summary>
        private bool EndTrade(Champion target, float now)
        {
            float lost = _tradeHpAtStart.Mine - HealthRatio(bot.Owner);
            // A vanished target's live health is unavailable. Only count confirmed damage.
            float dealt = target.IsVisibleByTeam(bot.Owner.Team)
                ? _tradeHpAtStart.Theirs - HealthRatio(target) : 0f;
            bool lostTrade = lost > dealt + 0.03f;
            bool wonTrade = dealt > lost + 0.03f;
            _tradeStartedAt = 0;
            float baseCd = lostTrade
                ? LostTradeCooldown
                : (wonTrade && Aggression >= 0.4f ? TradeCooldown * 0.45f : TradeCooldown);
            _nextTradeAllowed = now + baseCd;
            if (IndividualLane)
            {
                _recentLosses = Math.Clamp(RecentLosses(now) + (lostTrade ? 0.45f : wonTrade ? -0.3f : 0f), 0f, 1f);
                _lastTradeResult = now;
                float pace = bot._personality.Patience * 1.2f - bot._personality.Initiative * 0.5f + bot._random.NextSingle() * 0.5f;
                _nextTradeAllowed += wonTrade && Aggression >= 0.4f ? Math.Max(0f, pace * 0.35f) : pace;
            }
            bot.TraceEvent($"trade ended vs {target.Model}: lost {lost:P0}, dealt {dealt:P0}{(lostTrade ? " (lost, backing off)" : "")}");
            return wonTrade;
        }

        /// <summary>We just saw them waste what they fight with, and what is left is not enough: the moment to step up.</summary>
        private bool JustDisarmed(Champion target, float now)
        {
            int wasted = 0, left = 0;
            for (int slot = 0; slot < 3; slot++)
            {
                if (!HasLearned(target, slot) || target.Spells[slot] is not { } s || !HarmsChampions(s)) continue;
                var intent = SafeIntent(s);
                if ((intent & BotIntent.Defensive) != 0 && (intent & (BotIntent.CrowdControl | BotIntent.Poke | BotIntent.Finisher)) == 0) continue;
                if (bot._memory.RecentCast(target, slot, now, 3f) && bot._memory.CastConfidence(target, slot, now) > 0) wasted++;
                else if (bot._memory.CastConfidence(target, slot, now) <= 0) left++;
            }
            return wasted > 0 && left == 0 && Danger < 0.35f && bot.Estimate(target).Margin > 0f;
        }

        /// <summary>The conditions that open a trade window: opponent committed to last-hitting, caught out of position,
        /// just spent a key ability, or we're simply ahead enough on levels to bully. Never while we are already the
        /// lower-health side (unless far ahead) or low: an even trade from behind just loses the lane.</summary>
        private bool TradeWindowOpen(Champion target, float now)
        {
            if (bot.InEnemyTurretRange(target.Position, 50))
            {
                return false;
            }
            float myHp = HealthRatio(bot.Owner);
            float theirHp = HealthRatio(target);
            float dist = Vector2.Distance(bot.Owner.Position, target.Position);
            float reach = bot.Owner.GetTotalAttackRange();
            // Always fight back when an opponent is actively hitting us and we are not forced to flee.
            if (IsRetaliating(target) && myHp >= 0.35f && dist <= reach + 260f)
            {
                return true;
            }
            bool farAhead = Aggression >= 0.6f;
            bool pressLow = theirHp < 0.45f && myHp > theirHp + 0.08f && myHp >= 0.35f;
            if (!farAhead && !pressLow && (myHp < 0.45f || myHp < theirHp - 0.10f))
            {
                return false;
            }
            // Only a large wave closes the window; a few minions are an ordinary cost of trading.
            if (!pressLow && MinionAggroDamage(target, TradeMaxDuration) > bot.Owner.Stats.CurrentHealth * TradeMinionDamageLimit)
            {
                return false;
            }
            bool canPoke = PokeReady(target);
            if (dist <= reach + 620f && JustDisarmed(target, now)) return true;
            if (!canPoke && dist > reach + 320f)
            {
                return false;
            }
            bool lastHitting = target is ObjAIBase ai && ai.TargetUnit is LaneMinion;
            bool outOfPosition = OutOfPosition(target) > 0.6f;
            bool usedKeyAbility = Enumerable.Range(0, 4).Any(slot =>
                bot._memory.RecentCast(target, slot, now, FreshCastWindow)
                && bot._memory.CastConfidence(target, slot, now) > 0);
            // A free hit from range, or a fight that is simply even or better, is reason enough. How often the bot takes
            // it is up to its personality (Personality.Choose) and the pause between trades.
            bool freeHit = canPoke || !bot.Owner.IsMelee && target.IsMelee;
            return lastHitting || outOfPosition || usedKeyAbility || farAhead || pressLow || freeHit || Aggression >= 0.05f;
        }

        /// <summary>A ready basic ability that reaches the target from here, with mana left for the rest of the lane.</summary>
        private bool CanPokeWith(int slot, Champion target)
        {
            if (slot == 3 || !bot.Kit.Offense.Contains(slot) || bot.Owner.Spells[slot] is not { } spell || !HarmsChampions(spell)
                || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot)
                || Hints(spell)?.BotWantsCast(target) == false)
            {
                return false;
            }
            var data = spell.SpellData;
            float range = SpellReach(spell);
            float radius = data.CastRadius.ElementAtOrDefault(Math.Max(0, spell.Level - 1));
            float maxReach = data.TargetingType == TargetingType.Area
                ? range + radius * 0.6f
                : data.TargetingType is TargetingType.Target or TargetingType.TargetOrLocation or TargetingType.LineTargetToCaster
                    ? Math.Max(range, 150f) + target.CollisionRadius + bot.Owner.CollisionRadius
                    : range + target.CollisionRadius;
            return Vector2.Distance(bot.Owner.Position, target.Position) <= maxReach
                && (!bot.UsesMana || bot.Owner.Stats.CurrentMana - spell.ManaCost >= bot.Owner.Stats.ManaPoints.Total * 0.25f);
        }

        private bool PokeReady(Champion target) => Enumerable.Range(0, 3).Any(slot => CanPokeWith(slot, target));

        /// <summary>Walks/orbwalks back to where the lane module wants us, instead of lingering in the enemy's face.</summary>
        private bool DisengageToLanePosition(Champion target)
        {
            Vector2 back = StepTowardBase(bot.Owner.Position, 250f);
            bot.Doing("disengage");
            return bot._navigation.Orbwalk(bot._navigation.InAttackRange(target) && !bot.InEnemyTurretRange(bot.Owner.Position, 50) ? target : null, back);
        }

        /// <summary>All-in: commit every ready resource on the target, kiting if ranged and being chased, stop the moment
        /// the kill is no longer there or it has become unsafe.</summary>
        private bool DoAllIn(Champion target, float now)
        {
            bot.Doing($"all-in {target.Model}");
            bot.NoteFight(target, now);
            bool diving = bot.InEnemyTurretRange(target.Position, 50);
            if (diving && !KillCheck(target, now, out _))
            {
                Stance = LaneStance.Neutral;
                return DisengageToLanePosition(target);
            }

            bot._combat.UseOffensiveSummoners(target);
            if (bot._combat.TryCastAllySpell())
            {
                return true;
            }
            foreach (int slot in bot.Kit.Offense)
            {
                if (bot._combat.TryOffensiveSpell(slot, target, isUltimate: slot == 3))
                {
                    bot.TraceEvent($"all-in cast on {target.Model}");
                    return true;
                }
            }

            if (!bot.Owner.IsMelee && IsBeingChased(target) && !(HealthRatio(target) < 0.22f && HealthRatio(bot.Owner) > 0.50f))
            {
                bot._navigation.Orbwalk(target, KiteStep(target));
                return true;
            }

            // Chase forward between auto-attacks along the fleeing target's path instead of stopping at max range
            // (stopping between swings lets a fleeing low-HP target walk clean out of attack range).
            float reach = bot.Owner.GetTotalAttackRange();
            Vector2 predicted = bot._combat.PredictPosition(target, reach + 500f, 0f);
            float standoff = bot.Owner.IsMelee ? 40f : Math.Max(160f, reach * 0.55f);
            Vector2 chase = StepToward(predicted, standoff);
            if (!diving && bot.InEnemyTurretRange(chase, 50))
            {
                chase = StepToward(target.Position, Math.Max(40f, reach - 50f));
                if (bot.InEnemyTurretRange(chase, 50))
                {
                    chase = bot.Owner.Position;
                }
            }
            bot._navigation.Orbwalk(target, bot._navigation.SafeWalkable(chase));
            return true;
        }

        /// <summary>Follows an ally that engaged our lane opponent (the human jungler diving, or our lane partner
        /// committing) with an immediate all-in, even if our own stance had not reached AllIn yet.</summary>
        private bool TryJoinAllyEngage(float now)
        {
            if (bot._lane is not { } lane || Danger > 0.75f)
            {
                return false;
            }
            foreach (var ally in lane.Allies)
            {
                if (ally.BotLane == bot.Owner.BotLane && ally.BotRole == bot.Owner.BotRole)
                {
                    continue; // that's us (shouldn't happen)
                }
                bool isPartner = ally.BotLane == bot.Owner.BotLane; // our own lane partner (support/ADC) already covered by stance
                foreach (var enemy in lane.Enemies)
                {
                    bool allyFighting = ally.TargetUnit == enemy || Vector2.Distance(ally.Position, enemy.Position) < 1000;
                    bool allyAttacking = bot._navigation.AttackersOf(enemy).Contains(ally) || ally.TargetUnit == enemy;
                    if (!allyFighting || HealthRatio(enemy) >= 0.95f && !allyAttacking)
                    {
                        continue;
                    }
                    bool worthJoining = !isPartner // an outside gank (e.g. human jungler) is always worth joining if safe
                        || Aggression > -0.3f;
                    if (worthJoining && KillCheck(enemy, now, out string reason))
                    {
                        LaneTarget = enemy;
                        Stance = LaneStance.AllIn;
                        bot.TraceEvent($"joining gank on {enemy.Model}: {reason}");
                        return DoAllIn(enemy, now);
                    }
                    if ((!IndividualLane || now >= _nextTradeAllowed && _tradeStartedAt <= 0)
                        && worthJoining && allyAttacking && Aggression > 0f && HealthRatio(bot.Owner) > 0.5f)
                    {
                        // Not a clean kill check yet, but free damage while an ally already has them busy.
                        LaneTarget = enemy;
                        foreach (int slot in bot.Kit.Offense)
                        {
                            if (bot._combat.TryOffensiveSpell(slot, enemy, isUltimate: slot == 3))
                            {
                                return true;
                            }
                        }
                        if (bot._navigation.InAttackRange(enemy) && !bot.InEnemyTurretRange(bot.Owner.Position, 50))
                        {
                            bot._navigation.AttackUnit(enemy);
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        #endregion

        #region Flee and kiting

        private bool DoFlee(float now)
        {
            bot.Doing($"flee: {StanceReason}");
            bot.ClearUnitAIAttackTarget();
            var enemiesNear = (bot._lane?.Enemies ?? []).Where(e => Vector2.Distance(e.Position, bot.Owner.Position) < 1400).ToList();
            bot._combat.UseDefensiveSummoners(enemiesNear);
            if (bot._combat.TryCastAllySpell())
            {
                return true;
            }

            bool offLane = bot._lane is not { } own || OffLane(own, bot.Owner.Position) >= 1200f;
            Vector2 runTo = offLane ? bot.Owner.GetSpawnPosition() : StepTowardBase(bot.Owner.Position, 300f);
            if (bot._combat.TryFlashOut(enemiesNear, StepTowardBase(bot.Owner.Position, 400f))) return true;

            // Somebody we cannot outrun: every shot fired on the way is free.
            var chaser = enemiesNear.Where(e => bot._navigation.InAttackRange(e) && IsBeingChased(e)
                    && (e.Stats.MoveSpeed.Total >= bot.Owner.Stats.MoveSpeed.Total - 10f || Vector2.Distance(e.Position, bot.Owner.Position) < e.GetTotalAttackRange()))
                .OrderBy(e => Vector2.Distance(e.Position, bot.Owner.Position)).FirstOrDefault();
            if (chaser is not null && !bot.InEnemyTurretRange(bot.Owner.Position, 50))
            {
                foreach (int slot in bot.Kit.Offense)
                    if (bot.Owner.Spells[slot] is { } s && (SafeIntent(s) & BotIntent.CrowdControl) != 0
                        && bot._combat.TryOffensiveSpell(slot, chaser, isUltimate: slot == 3)) return true;
                return bot._navigation.Orbwalk(chaser, bot._navigation.SafeWalkable(runTo));
            }
            bot.IssueMoveFine(bot._navigation.SafeWalkable(runTo));
            return true;
        }

        /// <summary>True if a unit is chasing us with intent (targeting us or closing distance while we retreat).</summary>
        private bool IsBeingChased(Champion target) => target.TargetUnit == bot.Owner || bot._navigation.AttackersOf(bot.Owner).Contains(target);

        /// <summary>A kite step away from <paramref name="target"/> toward our own side, used while backing off and still
        /// attacking (ranged vs a chaser, or kiting a fleeing target the other way).</summary>
        private Vector2 KiteStep(Champion target)
        {
            bool fleeingFromUs = Vector2.Distance(target.Position, bot.Owner.Position) > bot._navigation.MyAttackReach(target) * 0.8f
                && !IsBeingChased(target);
            if (fleeingFromUs)
            {
                return bot._navigation.SafeWalkable(bot._combat.PredictPosition(target, bot.Owner.GetTotalAttackRange() + 200, 0));
            }

            // Being chased (or chasing in melee range already): step back toward our own base/turret along the lane.
            Vector2 backStep = StepTowardBase(bot.Owner.Position, 200f);
            if (backStep == bot.Owner.Position || bot.InEnemyTurretRange(backStep, 50)
                || !Game.Map.NavigationGrid.IsWalkable(backStep, bot.Owner.PathfindingRadius))
            {
                Vector2 away = Vector2.Normalize(bot.Owner.Position - target.Position);
                backStep = bot.Owner.Position + (float.IsNaN(away.X) ? new Vector2(0, 1) : away) * 200f;
            }
            return bot._navigation.SafeWalkable(backStep);
        }

        /// <summary>A point <paramref name="distance"/> back along the lane toward our own base/turret from
        /// <paramref name="from"/> (falls back to walking straight toward our spawn if we have no lane view).</summary>
        private Vector2 StepTowardBase(Vector2 from, float distance)
        {
            // Only near that lane: from anywhere else its path is across the map, past whoever we are running from.
            if (bot._lane is { } lane && OffLane(lane, from) < 1200f)
            {
                float progress = ProgressOn(lane, from);
                return PointAt(lane, progress - Math.Max(50f, distance));
            }
            Vector2 dir = Vector2.Normalize(bot.Owner.GetSpawnPosition() - from);
            return from + (float.IsNaN(dir.X) ? Vector2.Zero : dir * distance);
        }

        /// <summary>A point toward <paramref name="target"/> stopping at <paramref name="standoff"/> distance from it.</summary>
        private Vector2 StepToward(Vector2 target, float standoff)
        {
            Vector2 toTarget = target - bot.Owner.Position;
            float dist = toTarget.Length();
            if (dist <= standoff || dist < 1f)
            {
                return bot.Owner.Position;
            }
            return bot.Owner.Position + Vector2.Normalize(toTarget) * (dist - standoff);
        }

        #endregion
    }
}
