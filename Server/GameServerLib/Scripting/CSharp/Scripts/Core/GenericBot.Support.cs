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
/// Support AI in two modes:
/// 1. Lane phase (<see cref="InLaningPhase"/>): operates between base and bot lane. When the ADC is in bot lane,
///    positions beside the ADC according to the support's archetype (aggressive/vanguard slightly ahead, poke/mage
///    parallel, passive/enchanter slightly behind — never stacked on top or directly in front/behind), pokes, peels,
///    and heals/shields. When the ADC is dead/recalling/away from bot, stays safely in bot lane (or recalls).
/// 2. Post-lane phase (!<see cref="InLaningPhase"/>, once either bot outer turret falls or 15:00 passes): follows
///    the ADC across the map using turret-safe routing, peels/buffs/pokes around the ADC, and keeps the same
///    archetype-aware parallel positioning.
/// </summary>
public partial class GenericBot
{
    internal sealed partial class Support(GenericBot bot)
    {
        internal void Propose()
        {
            if (bot.Owner.BotRole != BotRole.Support) return;
            var adc = FindAdc();
            bool peel = adc != null && !adc.Stats.IsDead && NeedsPeel(adc)
                && Vector2.Distance(bot.Owner.Position, adc.Position) < 1200f;
            bot._actions.Offer(peel
                ? new(BotAction.Protect, 100, "ADC threatened", adc, Rule: Interruption.Urgent)
                : new(BotAction.Support, 55, "support partner", adc, Rule: Interruption.Commit));
        }

        internal void OnDeath()
        {
            _supportIntent = SupportIntent.Hold;
            _supportUntil = _supportMoveAt = 0;
        }

        private const float SupportPokeManaFloor = 0.40f;
        private const float SupportEngageManaFloor = 0.20f;
        private const float SupportHealManaFloor = 0.30f;

        private enum SupportArchetype
        {
            /// <summary>Melee or tank/fighter support (e.g. Leona, Taric, Alistar, Blitzcrank, Braum): beside &amp; slightly ahead.</summary>
            Aggressive,
            /// <summary>Ranged mage/poke support (e.g. Lux, Morgana, Annie, Zyra, Karma): parallel beside the ADC.</summary>
            Poke,
            /// <summary>Ranged enchanter/healer support (e.g. Soraka, Janna, Nami, Sona, Lulu): beside &amp; slightly behind.</summary>
            Passive
        }

        private SupportArchetype? _supportArchetype;
        private bool _supportPostLaneLogged;

        private SupportArchetype GetSupportArchetype()
        {
            if (_supportArchetype is { } cached)
            {
                return cached;
            }
            var (roles, tags) = Jungle.ReadChampionRoles(bot.Owner.Model);
            bool isTankOrFighter = bot.Owner.IsMelee
                || roles.Contains("TANK") || roles.Contains("FIGHTER")
                || tags.Contains("tank") || tags.Contains("fighter");
            bool isMage = roles.Contains("MAGE") || tags.Contains("mage");

            _supportArchetype = isTankOrFighter
                ? SupportArchetype.Aggressive
                : isMage
                    ? SupportArchetype.Poke
                    : SupportArchetype.Passive;
            bot.TraceEvent($"support archetype: {_supportArchetype} (melee={bot.Owner.IsMelee})");
            return _supportArchetype.Value;
        }

        internal static bool IsChampionRecalling(Champion c) =>
            c.Spells[(int)SpellSlotType.BluePillSlot]?.State is SpellState.CASTING or SpellState.CHANNELING;

        internal static bool IsChampionNearFountain(Champion c) =>
            c.ShopEnabled || Vector2.Distance(c.Position, c.GetSpawnPosition()) < 2200f;

        internal bool SupportTick(float now, List<Champion> enemiesNear)
        {
            if (bot.Owner.BotRole != BotRole.Support)
            {
                return false;
            }

            Champion? adc = FindAdc();
            if (bot._lane is null)
            {
                if (adc == null || adc.Stats.IsDead || !adc.IsVisibleByTeam(bot.Owner.Team)) return false;
                return SupportPostLaneTick(adc, enemiesNear);
            }
            bool inLanePhase = bot.InLaningPhase;

            if (!inLanePhase && !_supportPostLaneLogged)
            {
                _supportPostLaneLogged = true;
                bot.TraceEvent($"support entering post-lane phase ({GetSupportArchetype()}, following {adc?.Model ?? "none"})");
            }

            return inLanePhase
                ? SupportLanePhaseTick(adc, now)
                : SupportPostLaneTick(adc, null);
        }

        private enum SupportIntent { Hold, Pressure, Poke, Protect, Brush, Ward, Regroup }

        private SupportIntent _supportIntent;
        private Vector2 _supportGoal;
        private float _supportUntil, _supportMoveAt, _nextSupportPoke, _nextSupportWard;
        private float SupportSpacing => (bot._personality.Caution - 0.5f) * BotSettings.Current.SupportSpacingScale;
        private float SupportInitiative => (bot._personality.Initiative + bot._personality.Aggression - 1f) * 0.08f;

        internal bool IsLanePartner(Champion? adc) =>
            adc is not null && !adc.Stats.IsDead && adc.IsVisibleByTeam(bot.Owner.Team)
            && !IsChampionRecalling(adc) && !IsChampionNearFountain(adc)
            && OffLane(bot._lane!, adc.Position) <= 1600f;

        /// <summary>A champion or turret on the ADC. Minions hitting them is everyday laning, and a fleeing low-HP enemy being finished off is not a peel emergency.</summary>
        internal bool NeedsPeel(Champion adc) => GetUnitAIAttackers(out var attackers, adc) && attackers.Any(a => a is Champion or BaseTurret)
            || Game.ObjectManager.GetAllChampions().Any(e => e.Team != bot.Owner.Team && !e.Stats.IsDead
                && e.IsVisibleByTeam(bot.Owner.Team) && (e.TargetUnit == adc
                    || (Vector2.Distance(e.Position, adc.Position) < 450f
                        && (HealthRatio(adc) < 0.65f || (HealthRatio(e) > 0.35f && HealthRatio(e) >= HealthRatio(adc) - 0.15f)))));

        private bool SupportLanePhaseTick(Champion? adc, float now)
        {
            if (adc is null || !IsLanePartner(adc))
            {
                _supportUntil = 0;
                // The normal lane fallback owns ward attempts while the ADC is away.
                _supportIntent = SupportIntent.Hold;
                return false;
            }

            var lane = bot._lane!;
            var enemies = lane.Enemies;
            float gap = Vector2.Distance(bot.Owner.Position, adc.Position);
            if (_trace.IsDebugEnabled) _trace.Debug($"{GameSeconds:F2}s {bot.TraceName} ADC gap={gap:F0} intent={_supportIntent}");
            bool urgent = NeedsPeel(adc);
            bool cautious = urgent || HealthRatio(adc) < 0.55f || HealthRatio(bot.Owner) < 0.5f
                || bot._trading.Stance == LaneStance.Passive || bot._trading.Danger > 0.65f || lane.WaveBalance < -1.5f;
            bool warding = bot._vision.Destination.HasValue;
            bool safeTrip = !cautious && lane.WaveBalance >= -0.5f && (warding || gap <= 650f)
                && !Game.ObjectManager.GetAllChampions().Any(e => e.Team != bot.Owner.Team && !e.Stats.IsDead
                    && e.IsVisibleByTeam(bot.Owner.Team)
                    && (Vector2.Distance(e.Position, adc.Position) < 1050f
                        || Vector2.Distance(e.Position, bot.Owner.Position) < 950f));
            if (!safeTrip) bot._vision.CancelWard();

            if (TrySupportCombat(adc, enemies, allowPoke: false))
            {
                _supportUntil = 0;
                return true;
            }
            if (bot._navigation.IsWindingUp) return true;

            if (bot.InEnemyTurretRange(bot.Owner.Position, 60))
            {
                _supportUntil = 0;
                bot.Retreat();
                return true;
            }

            if (safeTrip && (warding || now >= _nextSupportWard) && bot._vision.WardTick(now))
            {
                _supportIntent = SupportIntent.Ward;
                _supportUntil = 0;
                if (!bot._vision.Destination.HasValue) _nextSupportWard = now + 4f;
                return true;
            }
            if (warding || _supportIntent == SupportIntent.Ward)
            {
                bot._vision.CancelWard();
                _nextSupportWard = now + 4f;
                _supportUntil = 0;
                _supportIntent = SupportIntent.Regroup;
            }

            if (gap > 950f)
            {
                _supportUntil = 0;
                bot.Doing("regroup with ADC");
                Vector2 meet = adc.Position;
                if (bot.InEnemyTurretRange(meet, 60))
                {
                    // Wait for them on the lane, just outside the turret, pacing instead of freezing.
                    meet = PointAt(lane, ProgressOn(lane, meet) - 600f);
                    if (bot.InEnemyTurretRange(meet, 60) || Vector2.Distance(meet, bot.Owner.Position) < 180f)
                    {
                        Vector2 pace = bot._dance.NextWaitSpot(lane, bot.InEnemyTurretRange(meet, 60) ? bot.Owner.Position : meet, now);
                        return bot.IssueMoveFine(pace);
                    }
                }
                bot._navigation.TravelLane(meet);
                return true;
            }

            bool unsafeGoal = bot.InEnemyTurretRange(_supportGoal, 60)
                || enemies.Any(e => Vector2.Distance(e.Position, _supportGoal) < 325f);
            bool regroup = gap > 650f;
            bool immediate = urgent || unsafeGoal || regroup || gap < 250f;
            if (now >= _supportUntil || unsafeGoal || Vector2.Distance(_supportGoal, adc.Position) > 700f
                || (cautious && _supportIntent != SupportIntent.Protect)
                || (regroup && !cautious && _supportIntent != SupportIntent.Regroup)
                || (gap < 250f && Vector2.Distance(_supportGoal, adc.Position) < 250f))
            {
                ChooseSupportGoal(adc, now, cautious, regroup);
                _supportMoveAt = immediate || cautious ? now : now + 0.15f + bot._random.NextSingle() * 0.3f;
            }

            bool crowded = enemies.Any(e => Vector2.Distance(e.Position, bot.Owner.Position) < 325f);
            if (_supportGoal == bot.Owner.Position && (regroup || crowded))
            {
                if (crowded) bot.Retreat();
                else if (!bot.InEnemyTurretRange(adc.Position, 60)) bot._navigation.TravelLane(adc.Position);
                else bot.IssueMoveFine(bot._dance.NextWaitSpot(lane, bot.Owner.Position, now));
                return true;
            }

            // Whatever the plan was, an enemy in reach of a ready ability gets hit.
            // Even when cautious (losing lane), counter-poke/CC an enemy who steps close to our ADC or into our reach.
            if (!regroup && now >= _nextSupportPoke && bot._trading.Stance != LaneStance.Flee
                && HealthRatio(bot.Owner) >= 0.35f)
            {
                var pokePool = cautious
                    ? enemies.Where(e => Vector2.Distance(e.Position, adc.Position) <= 620f
                        || Vector2.Distance(e.Position, bot.Owner.Position) <= bot.Owner.GetTotalAttackRange() + 180f).ToList()
                    : enemies;
                if (pokePool.Count > 0 && TrySupportPoke(pokePool, GetSupportArchetype(), allowWhenPassive: cautious))
                {
                    _nextSupportPoke = now + 2.5f + bot._personality.Patience + bot._random.NextSingle();
                    ChooseSupportGoal(adc, now, true, false);
                    _supportMoveAt = now;
                    return true;
                }
            }

            bot.Doing($"support {_supportIntent}");
            if (!immediate && now < _supportMoveAt)
            {
                Vector2 waitWeave = bot._dance.NextSupportSpot(lane, adc, _supportGoal,
                    ResolveThreatForward(adc, true, enemies), cautious, now);
                bot.IssueMoveFine(waitWeave);
                return true;
            }
            if (Vector2.Distance(bot.Owner.Position, _supportGoal) <= 130f)
            {
                Vector2 weave = bot._dance.NextSupportSpot(lane, adc, _supportGoal,
                    ResolveThreatForward(adc, true, enemies), cautious, now);
                bot.IssueMoveFine(weave);
                return true;
            }
            bot.IssueMoveFine(_supportGoal);
            return true;
        }

        private void ChooseSupportGoal(Champion adc, float now, bool cautious, bool regroup)
        {
            var lane = bot._lane!;
            var style = GetSupportArchetype();
            var (spacing, pressureChance, pokeChance, brushChance) = style switch
            {
                SupportArchetype.Aggressive => (365f, 0.50f, 0.25f, 0.18f),
                SupportArchetype.Poke => (380f, 0.22f, 0.55f, 0.15f),
                _ => (330f, 0.10f, 0.20f, 0.08f)
            };
            var forward = ResolveThreatForward(adc, true, lane.Enemies);
            var left = new Vector2(-forward.Y, forward.X);
            float width = spacing + SupportSpacing + bot._random.Next(-30, 31);
            float roll = bot._random.NextSingle();
            bool canPoke = now >= _nextSupportPoke && bot.ManaRatio() >= (style == SupportArchetype.Poke ? 0.30f : SupportPokeManaFloor)
                && (!bot.Owner.IsMelee || Enumerable.Range(0, 3).Any(slot => bot.Owner.Spells[slot] is { } spell
                    && spell.SpellData.Flags.HasFlag(SpellDataFlags.AffectEnemies)
                    && TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot)));
            var enemy = lane.Enemies.Where(e => !e.Stats.IsDead && !bot.InEnemyTurretRange(e.Position)
                    && Vector2.Distance(e.Position, adc.Position) < 1200f)
                .OrderByDescending(e => e.TargetUnit is LaneMinion).ThenBy(e => Vector2.Distance(e.Position, bot.Owner.Position))
                .FirstOrDefault();
            _supportIntent = cautious ? SupportIntent.Protect : regroup ? SupportIntent.Regroup
                : roll < brushChance ? SupportIntent.Brush
                : enemy != null && canPoke && roll < brushChance + pokeChance + SupportInitiative ? SupportIntent.Poke
                : lane.AllyFront >= 0 && roll > 1f - pressureChance - SupportInitiative ? SupportIntent.Pressure
                : SupportIntent.Hold;

            float advance = _supportIntent switch
            {
                SupportIntent.Pressure => style == SupportArchetype.Aggressive ? 220f : 190f,
                SupportIntent.Poke => 160f,
                SupportIntent.Protect => -155f,
                _ => style == SupportArchetype.Aggressive ? 95f : style == SupportArchetype.Passive ? -110f : 0f
            };
            if (_supportIntent == SupportIntent.Protect) width = Math.Min(width, 300f);
            Vector2 anchor = adc.Position + forward * advance;
            float adcProgress = ProgressOn(lane, adc.Position);
            float limit = lane.AllyFront < 0 ? adcProgress : Math.Max(lane.AllyFront - 50f, adcProgress);
            bool Valid(Vector2 p) => Game.Map.NavigationGrid.IsWalkable(p, bot.Owner.PathfindingRadius)
                && !bot.InEnemyTurretRange(p, 60) && OffLane(lane, p) <= 600f
                && Vector2.Distance(p, adc.Position) is >= 250f and <= 650f
                && ProgressOn(lane, p) <= limit
                && !lane.Enemies.Any(e => Vector2.Distance(e.Position, p) < 325f);

            var candidates = new List<Vector2>();
            if (_supportIntent == SupportIntent.Brush)
            {
                candidates.AddRange(JungleCamps.Brushes.Select(b => b.Center)
                    .Where(p => Vector2.Distance(p, adc.Position) <= 650f && Valid(p)));
                if (candidates.Count == 0) _supportIntent = SupportIntent.Hold;
            }
            if (_supportIntent == SupportIntent.Poke && enemy != null)
            {
                Vector2 toward = enemy.Position - bot.Owner.Position;
                if (toward.Length() > 550f)
                {
                    var step = bot.Owner.Position + Vector2.Normalize(toward) * Math.Min(300f, toward.Length() - 500f);
                    if (Valid(step)) candidates.Add(step);
                }
                else if (Valid(bot.Owner.Position)) candidates.Add(bot.Owner.Position);
            }
            if (candidates.Count == 0)
            {
                foreach (float sign in new[] { 1f, -1f })
                {
                    var side = anchor + left * width * sign;
                    if (Valid(side)) candidates.Add(side);
                    else
                    {
                        var back = adc.Position - forward * 245f + left * 220f * sign;
                        if (Valid(back)) candidates.Add(back);
                    }
                }
            }
            if (candidates.Count == 0)
            {
                var behind = adc.Position - DirectionAt(lane, adcProgress) * 350f;
                if (Valid(behind)) candidates.Add(behind);
            }
            _supportGoal = candidates.OrderByDescending(p => ScoreSupportSpot(p, true))
                .DefaultIfEmpty(bot.Owner.Position).First();
            _supportUntil = now + 1.5f + bot._random.NextSingle() * 2.5f;
        }

        /// <summary>
        /// Post-lane phase: follows the ADC anywhere on the map. Always returns true so <see cref="LaneTick"/> does not
        /// pull the support back to bot lane.
        /// </summary>
        private bool SupportPostLaneTick(Champion? adc, List<Champion>? localEnemies)
        {
            float now = GameSeconds;
            // Post-first-tower roam: ward ahead of an upcoming objective when safe, or shadow JG/Mid if ADC is unavailable [S17].
            if (bot.PreparingPit(now) is { } pit && (adc is null || adc.Stats.IsDead || !NeedsPeel(adc))
                && bot._vision.PrepareObjective(pit, now))
            {
                return true;
            }
            if (adc is null || adc.Stats.IsDead || IsChampionNearFountain(adc))
            {
                // Shadow allied Mid or Jungler when ADC is dead/based and we are healthy, instead of sitting idle in base.
                if (HealthRatio(bot.Owner) >= 0.60f && AnyOuterTurretDown)
                {
                    var partner = Game.ObjectManager.GetAllChampions()
                        .Where(a => a.Team == bot.Owner.Team && a != bot.Owner && !a.Stats.IsDead && !IsChampionNearFountain(a)
                            && a.BotRole is BotRole.Jungle or BotRole.Mid)
                        .OrderBy(a => Vector2.DistanceSquared(a.Position, bot.Owner.Position))
                        .FirstOrDefault();
                    if (partner is not null)
                    {
                        bot.Doing($"roam shadow {partner.Model}");
                        if (Vector2.Distance(bot.Owner.Position, partner.Position) > 550f)
                            bot._navigation.MoveVia(partner.Position);
                        else
                            PositionWithAdc(partner, inLanePhase: false, localEnemies ?? []);
                        return true;
                    }
                }
                // ADC is dead or at base: wait at base if we're already home, otherwise fall back safely (ShouldRecall handles backing).
                if (IsChampionNearFountain(bot.Owner))
                {
                    bot.Doing("wait for ADC at base");
                    bot._navigation.HoldPosition();
                    return true;
                }
                bot.Doing("fall back (ADC unavailable)");
                bot._navigation.MoveVia(bot._recall.PickSafeSpot(GameSeconds));
                return true;
            }

            var nearbyEnemies = localEnemies ?? Game.ObjectManager.GetAllChampions()
                .Where(e => e.Team != bot.Owner.Team && !e.Stats.IsDead && e.IsVisibleByTeam(bot.Owner.Team) && e.IsTargetable
                    && (Vector2.Distance(e.Position, bot.Owner.Position) <= SightRange
                        || Vector2.Distance(e.Position, adc.Position) <= SightRange))
                .ToList();

            if (TrySupportCombat(adc, nearbyEnemies))
            {
                return true;
            }

            float distToAdc = Vector2.Distance(bot.Owner.Position, adc.Position);
            if (distToAdc > (localEnemies == null ? 650f : 250f))
            {
                if (bot.InEnemyTurretRange(adc.Position, 60))
                {
                    // Approach the edge of turret range without routing onto the ADC.
                    var (tower, _) = Jungle.NearestTurretOf(bot.EnemyTeam, adc.Position);
                    if (tower == null) return bot._navigation.HoldPosition();
                    var away = bot.Owner.Position - tower.Position;
                    if (away.LengthSquared() < 1f || bot.InEnemyTurretRange(bot.Owner.Position, 60))
                    {
                        bot.Retreat();
                        return true;
                    }
                    var guard = bot._navigation.SafeWalkable(tower.Position + Vector2.Normalize(away)
                        * (tower.GetTotalAttackRange() + bot.Owner.CollisionRadius + 150f));
                    if (bot.InEnemyTurretRange(guard, 60) || Vector2.Distance(bot.Owner.Position, guard) < 80f)
                        return bot._navigation.HoldPosition();
                    bot.Doing("guard outside turret range");
                    bot._navigation.MoveVia(guard);
                    return true;
                }
                bot.Doing($"follow {adc.Model}");
                if (localEnemies == null) bot._navigation.MoveVia(adc.Position);
                else
                {
                    var threat = nearbyEnemies.MinBy(e => Vector2.DistanceSquared(adc.Position, e.Position));
                    var away = adc.Position - (threat?.Position ?? bot.Owner.GetSpawnPosition());
                    var follow = adc.Position + (away.LengthSquared() < 1 ? Vector2.UnitY : Vector2.Normalize(away)) * 120;
                    if (bot.InEnemyTurretRange(follow, 60)) return bot._navigation.HoldPosition();
                    bot.IssueMoveToPositionOrder(follow);
                }
                return true;
            }

            if (!PositionWithAdc(adc, inLanePhase: false, nearbyEnemies))
            {
                bot.Doing($"guard {adc.Model}");
            }
            return true;
        }

        /// <summary>
        /// Shared combat duties for both lane and post-lane phase: follow up all-ins, peel threats off the ADC,
        /// heal/shield/buff the ADC, and poke nearby enemies. Supports never attack minions.
        /// </summary>
        private bool TrySupportCombat(Champion adc, List<Champion> nearbyEnemies, bool allowPoke = true)
        {
            var archetype = GetSupportArchetype();

            // 1. Follow up an all-in the trade module already committed to: CC the target first, then damage.
            if (bot._trading.Stance == LaneStance.AllIn && bot._trading.LaneTarget is { Stats.IsDead: false } target
                && Vector2.Distance(target.Position, bot.Owner.Position) <= SightRange)
            {
                if (TryCrowdControl(target) || TrySupportDamage(bestDamageSlot: true, target))
                {
                    return true;
                }
            }

            // 1b. The ADC is hitting a champion: hit the same one, so the trade is two against one.
            // Its last swings count: between two attacks the ADC is walking and has no target.
            var focus = adc.TargetUnit as Champion ?? nearbyEnemies.FirstOrDefault(e => bot._navigation.HasAttackedLately(adc, e));
            if (focus is { Stats.IsDead: false } && focus.Team != bot.Owner.Team
                && focus.IsVisibleByTeam(bot.Owner.Team) && HealthRatio(bot.Owner) > 0.35f
                && bot._trading.Stance is not LaneStance.Flee && !bot.InEnemyTurretRange(focus.Position, 50))
            {
                if (bot.ManaRatio() >= SupportEngageManaFloor && (TryCrowdControl(focus) || TrySupportDamage(bestDamageSlot: true, focus)))
                {
                    bot.TraceEvent($"followed the ADC onto {focus.Model}");
                    return true;
                }
                if (Vector2.Distance(focus.Position, bot.Owner.Position) <= bot.Owner.GetTotalAttackRange() + (bot.Owner.IsMelee ? 250f : 50f)
                    && !bot.InEnemyTurretRange(focus.Position, 300))
                {
                    bot.Doing($"trade with ADC on {focus.Model}");
                    bot._navigation.Orbwalk(focus, bot._navigation.SafeWalkable(focus.Position));
                    return true;
                }
                // A little too far for the crowd control: step in, unless that means walking into a bad fight.
                float gap = Vector2.Distance(focus.Position, bot.Owner.Position);
                if (gap <= 950f && HealthRatio(bot.Owner) > 0.5f && bot._trading.Danger < 0.5f
                    && bot.ManaRatio() >= SupportEngageManaFloor && CrowdControlReach() is > 0 and var reach && gap > reach
                    && nearbyEnemies.Count(e => Vector2.Distance(e.Position, focus.Position) < 900f) <= 2
                    && !bot.InEnemyTurretRange(focus.Position, 200))
                {
                    bot.Doing($"step in with ADC on {focus.Model}");
                    bot._navigation.Orbwalk(null, bot._navigation.SafeWalkable(focus.Position));
                    return true;
                }
            }

            // 2. Peel: whatever enemy is currently hitting our ADC, CC/slow it if we have something ready for it.
            var threat = nearbyEnemies.FirstOrDefault(e => (e as ObjAIBase)?.TargetUnit == adc)
                ?? bot._navigation.AttackersOf(adc).OfType<Champion>().FirstOrDefault();
            if (threat is not null && Vector2.Distance(threat.Position, bot.Owner.Position) <= SightRange)
            {
                if (bot.ManaRatio() >= SupportEngageManaFloor && (TryCrowdControl(threat) || TrySupportDamage(bestDamageSlot: false, threat)))
                {
                    bot.Doing("peel for ADC");
                    return true;
                }
            }

            // 2b. Opportunistic support engage / punish: if an enemy champion steps close to us (or pressures our ADC /
            // steps up to last-hit) while our ADC is within follow-up range, punish or step in to CC them.
            if (bot._trading.Stance is not LaneStance.Flee && HealthRatio(bot.Owner) > 0.42f
                && Vector2.Distance(bot.Owner.Position, adc.Position) <= 800f)
            {
                float ccReach = CrowdControlReach();
                float engageRadius = archetype == SupportArchetype.Aggressive
                    ? Math.Max(ccReach + 240f, 620f)
                    : Math.Max(bot.Owner.GetTotalAttackRange() + 140f, 400f);
                var misstepped = nearbyEnemies
                    .Where(e => !e.Stats.IsDead && !bot.InEnemyTurretRange(e.Position, 50)
                        && (Vector2.Distance(e.Position, bot.Owner.Position) <= engageRadius
                            || Vector2.Distance(e.Position, adc.Position) <= 580f))
                    .OrderByDescending(e => e.BotRole == BotRole.Adc || IsMarksmanChampion(e.Model))
                    .ThenBy(e => e.TargetUnit is LaneMinion ? 0 : 1)
                    .ThenBy(e => Vector2.Distance(e.Position, bot.Owner.Position))
                    .FirstOrDefault();
                if (misstepped is not null)
                {
                    if (bot.ManaRatio() >= SupportEngageManaFloor && (TryCrowdControl(misstepped) || TrySupportDamage(bestDamageSlot: true, misstepped)))
                    {
                        bot.Doing($"engage {misstepped.Model}");
                        bot.TraceEvent($"support engage on {misstepped.Model}");
                        return true;
                    }
                    float gapToEnemy = Vector2.Distance(misstepped.Position, bot.Owner.Position);
                    if (gapToEnemy <= bot.Owner.GetTotalAttackRange() + 50f
                        && !bot.InEnemyTurretRange(bot.Owner.Position, 50) && bot._navigation.CanAttackNow)
                    {
                        bot.Doing($"punish {misstepped.Model}");
                        bot._navigation.Orbwalk(misstepped, bot._navigation.SafeWalkable(bot._trading.KiteStep(misstepped, GameSeconds)));
                        return true;
                    }
                    // Aggressive support closing the final 150-240u to land ready CC when the enemy ADC is in follow-up range.
                    if (archetype == SupportArchetype.Aggressive && ccReach > 0 && gapToEnemy > ccReach
                        && gapToEnemy <= ccReach + 240f && HealthRatio(bot.Owner) > 0.50f && bot._trading.Danger < 0.50f
                        && bot.ManaRatio() >= SupportEngageManaFloor
                        && Vector2.Distance(misstepped.Position, adc.Position) <= 720f
                        && !bot.InEnemyTurretRange(misstepped.Position, 120))
                    {
                        bot.Doing($"step in to engage {misstepped.Model}");
                        bot._navigation.Orbwalk(null, bot._navigation.SafeWalkable(misstepped.Position));
                        return true;
                    }
                }
            }

            // 3. Buff/shield/heal the ADC (or ourselves) when taking damage, or top off a hurt ADC for passive/enchanter supports.
            bool adcNeedsSustain = TestUnitUnderAttack(adc) && HealthRatio(adc) < 0.85f
                || (archetype == SupportArchetype.Passive && HealthRatio(adc) < 0.80f && bot.ManaRatio() >= SupportHealManaFloor)
                || (HealthRatio(adc) < 0.65f && bot.ManaRatio() >= SupportHealManaFloor);
            if (adcNeedsSustain && bot._combat.TryCastAllySpell())
            {
                bot.Doing("buff ADC");
                return true;
            }

            // 3b. Help hit a tanked structure when the ADC is sieging and no enemy champion is contesting nearby.
            if (adc.TargetUnit is { Stats.IsDead: false } structure
                && structure.Team != bot.Owner.Team
                && structure is BaseTurret or Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings.Inhibitor
                    or Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings.Nexus
                && !nearbyEnemies.Any(e => Vector2.Distance(e.Position, bot.Owner.Position) < 1000f)
                && (structure is not BaseTurret siegeTurret || (bot.TurretIsTanked(siegeTurret) && siegeTurret.TargetUnit != bot.Owner))
                && Vector2.Distance(bot.Owner.Position, structure.Position) <= bot.Owner.GetTotalAttackRange() + 450f)
            {
                bot.Doing("siege turret with ADC");
                bot._navigation.AttackUnit(structure);
                return true;
            }

            return allowPoke && TrySupportPoke(nearbyEnemies, archetype);
        }

        private bool TrySupportPoke(List<Champion> nearbyEnemies, SupportArchetype archetype, bool allowWhenPassive = false)
        {
            // 4. Poke: harass an enemy champion in spell/auto range, keeping enough mana to peel/engage.
            float pokeMana = archetype == SupportArchetype.Poke ? 0.30f : SupportPokeManaFloor;
            bool stanceOk = bot._trading.Stance is LaneStance.Neutral or LaneStance.Aggressive
                || (allowWhenPassive && bot._trading.Stance == LaneStance.Passive);
            if (bot.ManaRatio() >= pokeMana && stanceOk)
            {
                var poke = PickPokeTarget(nearbyEnemies);
                if (poke is not null)
                {
                    if (TryCrowdControl(poke) || TrySupportDamage(bestDamageSlot: true, poke))
                    {
                        bot.Doing($"poke {poke.Model}");
                        return true;
                    }
                    bool allowAutoPoke = !bot.Owner.IsMelee || bot._trading.Stance == LaneStance.Aggressive || allowWhenPassive;
                    if (allowAutoPoke && Vector2.Distance(poke.Position, bot.Owner.Position) <= bot.Owner.GetTotalAttackRange() + 20
                        && !bot.InEnemyTurretRange(bot.Owner.Position, 50))
                    {
                        bot._navigation.AttackUnit(poke);
                        bot.Doing($"poke {poke.Model}");
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>The best enemy to harass: the enemy ADC preferentially, in range of an ability or our autos,
        /// walking up to last-hit (most vulnerable), and not safely under its own turret.</summary>
        private Champion? PickPokeTarget(List<Champion> nearbyEnemies)
        {
            float bestReach = bot.Owner.Spells.Take(4).Where(s => s is { Level: > 0 } && HarmsChampions(s)).Select(s => SpellReach(s!)).DefaultIfEmpty(0).Max();
            bestReach = Math.Max(bestReach, bot.Owner.GetTotalAttackRange());

            return nearbyEnemies
                .Where(e => !e.Stats.IsDead && Vector2.Distance(e.Position, bot.Owner.Position) <= bestReach + 60
                    && !bot.InEnemyTurretRange(e.Position, 0))
                .OrderByDescending(e => e.BotRole == BotRole.Adc || IsMarksmanChampion(e.Model))
                .ThenBy(e => (e as ObjAIBase)?.TargetUnit is LaneMinion ? 0 : 1) // mid-last-hit first
                .ThenBy(HealthRatio)
                .FirstOrDefault();
        }

        /// <summary>Casts the first ready non-self ability at <paramref name="target"/>: the best crowd control first if
        /// <paramref name="bestDamageSlot"/> is false, otherwise prefers raw damage/poke slots (still CC as fallback).</summary>
        private bool TrySupportDamage(bool bestDamageSlot, AttackableUnit target)
        {
            int[] order = bot.Kit.Style == CombatStyle.Enchanter ? bot.Kit.Offense : bestDamageSlot ? new[] { 0, 2, 1, 3 } : new[] { 2, 0, 1, 3 };
            foreach (int slot in order)
            {
                if (bestDamageSlot && bot.Kit.Reserve > 0 && bot.UsesMana && bot.Owner.Spells[slot] is { } spell
                    && !bot.Kit.CanSpend(bot.Owner.Stats.CurrentMana, bot.Owner.Stats.ManaPoints.Total, spell.ManaCost, false))
                    continue;
                if (bot._combat.TryCastOn(slot, target, isUltimate: slot == 3))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Casts a ready ability whose kit flags it as crowd control (checked via its data rather than a
        /// champion-specific table: any non-self-targeted spell that applies a hard CC status).</summary>
        private bool TryCrowdControl(AttackableUnit target)
        {
            for (int slot = 0; slot < 4; slot++)
            {
                Spell? spell = bot.Owner.Spells[slot];
                if (spell is null || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                {
                    continue;
                }
                if (!IsLikelyCrowdControlSpell(spell))
                {
                    continue;
                }
                if (bot._combat.TryCastOn(slot, target, isUltimate: slot == 3))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Reach of the ready crowd control ability with the longest range (0: none ready).</summary>
        private float CrowdControlReach() => Enumerable.Range(0, 4)
            .Where(slot => bot.Owner.Spells[slot] is { } s && IsLikelyCrowdControlSpell(s) && TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
            .Select(slot => SpellReach(bot.Owner.Spells[slot]!)).DefaultIfEmpty(0).Max();

        /// <summary>Checks explicit <see cref="BotIntent"/> tags first, falling back to spell-name keywords when unhinted.</summary>
        internal static bool IsLikelyCrowdControlSpell(Spell spell)
        {
            var intent = SafeIntent(spell);
            if ((intent & BotIntent.CrowdControl) != 0)
                return true;
            if (intent != BotIntent.None)
                return false;
            return spell.SpellData.Flags.HasFlag(SpellDataFlags.AffectEnemies) &&
                (spell.SpellName.Contains("stun", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("dazzle", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("root", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("bind", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("entangle", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("binding", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("snare", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("slow", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("taunt", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("charm", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("fear", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("silence", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("knockup", StringComparison.OrdinalIgnoreCase)
                    || spell.SpellName.Contains("suppress", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Positions the support beside the ADC (parallel line, never stacked on top, never directly in front or directly
        /// behind). Forward/back offset depends on <see cref="SupportArchetype"/> and situational stance/danger:
        /// - Aggressive (Leona, Taric, Alistar, Blitzcrank, Braum): beside and slightly ahead of the ADC.
        /// - Poke (Lux, Morgana, Zyra, Annie): level/parallel beside the ADC.
        /// - Passive (Soraka, Janna, Sona, Nami, Lulu): beside and slightly behind the ADC.
        /// </summary>
        private bool PositionWithAdc(Champion adc, bool inLanePhase, List<Champion> nearbyEnemies)
        {
            Vector2 forward = ResolveThreatForward(adc, inLanePhase, nearbyEnemies);
            Vector2 left = new(-forward.Y, forward.X);
            Vector2 right = new(forward.Y, -forward.X);

            var archetype = GetSupportArchetype();
            float dangerPull = 130f * Math.Max(0f, bot._trading.Danger - 0.35f);
            float forwardOffset = archetype switch
            {
                SupportArchetype.Aggressive => bot._trading.Stance switch
                {
                    LaneStance.Aggressive or LaneStance.AllIn => 135f,
                    LaneStance.Passive => -30f,
                    _ => 90f
                },
                SupportArchetype.Poke => bot._trading.Stance switch
                {
                    LaneStance.Aggressive or LaneStance.AllIn => 55f,
                    LaneStance.Passive => -95f,
                    _ => 0f
                },
                _ => bot._trading.Stance switch // Passive / Enchanter (Soraka, Janna, etc.)
                {
                    LaneStance.Aggressive or LaneStance.AllIn => -40f,
                    LaneStance.Passive => -180f,
                    _ => -110f
                }
            } - dangerPull;

            const float lateralOffset = 210f;

            Vector2 candLeft = adc.Position + forward * forwardOffset + left * lateralOffset;
            Vector2 candRight = adc.Position + forward * forwardOffset + right * lateralOffset;

            float scoreLeft = ScoreSupportSpot(candLeft, inLanePhase);
            float scoreRight = ScoreSupportSpot(candRight, inLanePhase);
            Vector2 chosenSide = scoreLeft >= scoreRight ? left : right;
            Vector2 spot = scoreLeft >= scoreRight ? candLeft : candRight;

            // In lane phase, never stand ahead of our own front minions (avoids drawing minion aggro onto the support).
            if (inLanePhase && bot._lane is not null && bot._lane.AllyFront >= 0 && bot._lane.EnemyFront >= 0)
            {
                float spotProg = ProgressOn(bot._lane, spot);
                float maxProg = bot._lane.AllyFront - 50f;
                if (spotProg > maxProg)
                {
                    spot -= forward * (spotProg - maxProg);
                }
            }

            // Never stand inside enemy turret range; shift back while keeping lateral separation when possible.
            if (bot.InEnemyTurretRange(spot, 60))
            {
                Vector2 pulled = adc.Position - forward * 160f + chosenSide * 180f;
                spot = bot.InEnemyTurretRange(pulled, 60) ? adc.Position - forward * 200f : pulled;
            }

            spot = bot._navigation.SafeWalkable(spot);
            if (bot.InEnemyTurretRange(spot, 60))
            {
                if (!bot.InEnemyTurretRange(bot.Owner.Position, 60)) return bot._navigation.HoldPosition();
                bot.Retreat();
                return true;
            }
            if (Vector2.Distance(bot.Owner.Position, spot) > 75f)
            {
                bot.Doing(inLanePhase ? $"support {archetype.ToString().ToLowerInvariant()} position" : $"follow {adc.Model} ({archetype.ToString().ToLowerInvariant()})");
                bot.IssueMoveFine(spot);
                return true;
            }
            if (bot._lane is not null)
            {
                Vector2 weave = bot._dance.NextSupportSpot(bot._lane, adc, spot, forward,
                    bot._trading.Stance == LaneStance.Passive, GameSeconds);
                if (Vector2.Distance(bot.Owner.Position, weave) > 40f)
                {
                    bot.Doing(inLanePhase ? $"support {archetype.ToString().ToLowerInvariant()} position" : $"follow {adc.Model} ({archetype.ToString().ToLowerInvariant()})");
                    bot.IssueMoveFine(weave);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Unit vector pointing from the ADC toward the active threat or forward lane direction.</summary>
        private Vector2 ResolveThreatForward(Champion adc, bool inLanePhase, List<Champion> nearbyEnemies)
        {
            var closestEnemy = nearbyEnemies
                .Where(e => Vector2.Distance(e.Position, adc.Position) <= 1600f)
                .OrderBy(e => Vector2.Distance(e.Position, adc.Position))
                .FirstOrDefault();
            if (closestEnemy is not null)
            {
                Vector2 d = closestEnemy.Position - adc.Position;
                if (d.LengthSquared() > 1f) return Vector2.Normalize(d);
            }

            if (inLanePhase && bot._lane is not null)
            {
                var closestMinion = bot._lane.EnemyMinions
                    .Where(m => Vector2.Distance(m.Position, adc.Position) <= 1200f)
                    .OrderBy(m => Vector2.Distance(m.Position, adc.Position))
                    .FirstOrDefault();
                if (closestMinion is not null)
                {
                    Vector2 d = closestMinion.Position - adc.Position;
                    if (d.LengthSquared() > 1f) return Vector2.Normalize(d);
                }
                return DirectionAt(bot._lane, ProgressOn(bot._lane, adc.Position));
            }

            // Post-lane with no enemy champion nearby: point toward the nearest visible enemy unit, or away from our base.
            var nearThreat = bot.Units(adc.Position, 1200f, enemies: true)
                .OrderBy(u => Vector2.Distance(u.Position, adc.Position))
                .FirstOrDefault();
            if (nearThreat is not null)
            {
                Vector2 d = nearThreat.Position - adc.Position;
                if (d.LengthSquared() > 1f) return Vector2.Normalize(d);
            }

            Vector2 awayFromBase = adc.Position - bot.Owner.GetSpawnPosition();
            return awayFromBase.LengthSquared() > 1f ? Vector2.Normalize(awayFromBase) : new Vector2(0, 1);
        }

        /// <summary>Scores a left/right lateral candidate spot: prefers walkable, turret-safe, in-lane spots, with
        /// hysteresis toward whichever side the support is already on (prevents crossing over the ADC).</summary>
        private float ScoreSupportSpot(Vector2 candidate, bool inLanePhase)
        {
            float score = 0f;
            if (!Game.Map.NavigationGrid.IsWalkable(candidate, 40))
            {
                score -= 1000f;
            }
            if (bot.InEnemyTurretRange(candidate, 60))
            {
                score -= 800f;
            }
            if (inLanePhase && bot._lane is not null)
            {
                float off = OffLane(bot._lane, candidate);
                if (off > 480f)
                {
                    score -= (off - 480f);
                }
            }
            // Hysteresis: prefer the side we are already closer to so we don't zig-zag across the ADC.
            score -= Vector2.Distance(bot.Owner.Position, candidate) * 0.25f;
            return score;
        }
    }
}
