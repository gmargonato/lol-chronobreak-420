using System;
using System.Numerics;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;

namespace Chronobreak.GameServer.Scripting.CSharp;

internal sealed class MovementOrders
{
    // Orders that repeat the previous one are re-sent at most this often (seconds).
    private const float ORDER_REPEAT_INTERVAL = 0.25f;
    private const float MOVE_REPEAT_INTERVAL = 0.5f;

    private OrderType _lastOrderType = OrderType.OrderNone;
    private AttackableUnit? _lastOrderTarget;
    private Vector2 _lastOrderPosition;
    private float _lastOrderTime = float.MinValue;

    private float _sidestepUntil = float.MinValue;

    /// <summary>Walks around an obstacle: movement orders wait until the step is done.</summary>
    internal void Sidestep(Champion owner, Vector2 position, float now, float duration)
    {
        Reset();
        if (Send(owner, OrderType.MoveTo, null, position, now, fine: true)) _sidestepUntil = now + duration;
    }

    internal bool Sidestepping(float now) => now < _sidestepUntil;

    internal void Reset()
    {
        _sidestepUntil = float.MinValue;
        _lastOrderType = OrderType.OrderNone;
        _lastOrderTarget = null;
    }

    /// <summary>
    /// Issues an order the way a player's client would, skipping exact repeats sent within the last quarter second.
    /// </summary>
    internal bool Send(Champion owner, OrderType orderType, AttackableUnit? target, Vector2 position, float now, bool fine = false)
    {
        if (owner is null || owner.Stats.IsDead)
        {
            return false;
        }
        // Mid-sidestep only an attack that can start right away goes through.
        if (now < _sidestepUntil && !(orderType == OrderType.AttackTo && target is not null
            && Vector2.Distance(owner.Position, target.Position) <= owner.GetTotalAttackRange()))
        {
            return true;
        }
        // Every move order runs a pathfinding search, the most expensive thing a bot does.
        // A far destination that only drifted a little gives nearly the same path, so it is
        // re-sent at most every half second; close destinations (kiting, dodging) stay precise.
        float travel = Vector2.Distance(owner.Position, position);
        float tolerance = fine ? 25f : Math.Clamp(travel * 0.15f, 50f, 250f);
        float interval = fine ? 0.1f : orderType == OrderType.MoveTo ? MOVE_REPEAT_INTERVAL : ORDER_REPEAT_INTERVAL;
        bool repeat = orderType == _lastOrderType
            && target == _lastOrderTarget
            && Vector2.Distance(position, _lastOrderPosition) < tolerance
            && now - _lastOrderTime < interval;
        if (repeat)
        {
            return true;
        }
        // An attack order on the unit already being attacked would reset the attack windup or repath unnecessarily.
        if (orderType == OrderType.AttackTo && owner.TargetUnit == target
            && (owner.MoveOrder == OrderType.AttackTo
                || (owner.MoveOrder == OrderType.Hold && target is not null
                    && Vector2.Distance(owner.Position, target.Position) <= owner.GetTotalAttackRange())))
        {
            return true;
        }
        // Move and stop have no unit target. The engine signature predates nullable annotations.
        owner.IssueOrDelayOrder(orderType, target!, position);
        _lastOrderType = orderType;
        _lastOrderTarget = target;
        _lastOrderPosition = position;
        _lastOrderTime = now;
        return true;
    }
}
