using System;
using System.Linq;
using System.Numerics;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;

namespace Chronobreak.GameServer.Scripting.CSharp;

public partial class GenericBot
{
    internal sealed partial class Trading
    {
        internal bool IndividualLane => (bot.Owner.BotRole is BotRole.Top or BotRole.Mid or BotRole.Adc) && bot.InLaningPhase;
        private TradeAction _tradeAction;
        private float _recentLosses, _lastTradeResult, _shiftAt, _laneOffset;
        private float _withdrawUntil;
        private float _tradeDuration = TradeMaxDuration;
        internal float RecentLosses(float now) => Math.Max(0f, _recentLosses - (now - _lastTradeResult) / 60f);

        private bool WithdrawFromTrade(float now)
        {
            _withdrawUntil = now + 0.55f;
            return bot._navigation.Orbwalk(null, StepTowardBase(bot.Owner.Position, 230f));
        }

        private bool BeginIndividualTrade(Champion target, float now)
        {
            var style = bot._personality;
            bool top = bot.Owner.BotRole == BotRole.Top;
            bool canCast = PokeReady(target);
            // A marksman without nearby backup takes fewer marginal openings.
            bool isolated = bot.Owner.BotRole == BotRole.Adc && !bot._lane!.Allies.Any(a =>
                Vector2.Distance(a.Position, bot.Owner.Position) < 1050f);
            _tradeAction = style.Choose(Aggression - (isolated ? 0.25f : 0f), RecentLosses(now), top, bot.Owner.IsMelee, canCast, bot._random);
            if (isolated && _tradeAction == TradeAction.Extended) _tradeAction = TradeAction.Short;
            // When being hit directly, always trade back rather than waiting or feinting.
            if (IsRetaliating(target) && _tradeAction is TradeAction.Wait or TradeAction.Feint)
            {
                _tradeAction = TradeAction.Short;
            }
            // Press a clearly weakened opponent when we hold a decisive health lead instead of randomly idling.
            if (_tradeAction == TradeAction.Wait && HealthRatio(target) < 0.50f
                && HealthRatio(bot.Owner) > HealthRatio(target) + 0.20f)
            {
                _tradeAction = TradeAction.Short;
            }
            // Too far to walk up and trade: from here it is the ability or nothing.
            if (canCast && _tradeAction != TradeAction.Wait
                && Vector2.Distance(bot.Owner.Position, target.Position) > bot.Owner.GetTotalAttackRange() + 320f)
            {
                _tradeAction = TradeAction.Poke;
            }
            if (_tradeAction == TradeAction.Wait)
            {
                _nextTradeAllowed = now + 0.8f + style.Patience * 1.4f;
                return false;
            }
            _tradeDuration = style.Duration(_tradeAction, top, bot._random);
            bot.TraceEvent($"individual {_tradeAction} vs {target.Model} for {_tradeDuration:F2}s");
            return true;
        }

        internal Vector2 IndividualPosition(LaneView lane, Vector2 center, float now)
        {
            var style = bot._personality;
            bool top = bot.Owner.BotRole == BotRole.Top;
            Vector2 forward = DirectionAt(lane, ProgressOn(lane, center));
            Vector2 left = new(-forward.Y, forward.X);
            if (now >= _shiftAt)
            {
                _shiftAt = now + (top ? 4f : 2.5f) + bot._random.NextSingle() * 2f;
                bool leftVision = bot._vision.AlreadyWardedNear(center + left * 700f);
                bool rightVision = bot._vision.AlreadyWardedNear(center - left * 700f);
                int side = leftVision != rightVision ? (leftVision ? 1 : -1)
                    : bot._random.NextSingle() < 0.75f ? style.Side : -style.Side;
                _laneOffset = side * (65f + bot._random.NextSingle() * (bot.Owner.IsMelee ? 65f : 110f));
            }
            bool Safe(Vector2 p) => Game.Map.NavigationGrid.IsWalkable(p, bot.Owner.PathfindingRadius)
                && !bot.InEnemyTurretRange(p, 100) && OffLane(lane, p) <= 500f
                && ProgressOn(lane, p) <= ProgressOn(lane, center) + 5f
                && !lane.Enemies.Any(e => Vector2.Distance(e.Position, p) + 30f <
                    Math.Min(Vector2.Distance(e.Position, center), e.GetTotalAttackRange() + 100f));

            if (top && Danger < 0.2f && Stance == LaneStance.Neutral)
            {
                var brush = JungleCamps.BrushNear(center, 320f,
                    p => Vector2.Dot(p - center, left) * _laneOffset > 0 && Safe(p));
                if (brush.HasValue) return brush.Value;
            }
            var offset = center + left * _laneOffset;
            return Safe(offset) ? offset : center;
        }
    }
}
