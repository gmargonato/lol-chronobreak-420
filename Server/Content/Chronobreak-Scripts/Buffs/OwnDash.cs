using GameServerCore;

/// <summary>
/// The dash of a unit's own ability, checked every tick by the ability's buff.
/// The engine stops a dash when its unit casts something with a wind-up and reports it as finished: here it flies on.
/// A knock-up, a knockback or a blink ends it for good, short of its landing point.
/// </summary>
public class OwnDash
{
    private readonly ObjAIBase unit;
    private readonly Vector3 destination;
    private readonly float speed;
    private readonly float gravity;
    private readonly ForceMovementOrdersFacing facing;
    private readonly byte teleportId;
    private readonly Vector2? lastOrder;
    private ForceMovementParameters? movement;
    private Vector2 landing;

    public OwnDash(ObjAIBase unit, Vector3 destination, float speed, float gravity = 0,
        ForceMovementOrdersFacing facing = ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION)
    {
        this.unit = unit;
        this.destination = destination;
        this.speed = speed;
        this.gravity = gravity;
        this.facing = facing;
        teleportId = unit.TeleportID;
        lastOrder = unit.LastIssueOrderPosition;
        landing = destination.ToVector2();
        Fly();
    }

    public bool Arrived => unit.MovementParameters == null && Vector2.Distance(unit.Position, landing) <= 50f;

    /// <summary>False once the dash is over; Arrived then tells how it ended.</summary>
    public bool Flying()
    {
        if (movement != null && unit.MovementParameters == movement)
        {
            return true;
        }
        if (unit.MovementParameters == null && !Arrived && unit.TeleportID == teleportId && unit.CastSpell is { IsAutoAttack: false })
        {
            Fly();
            return movement != null;
        }
        return false;
    }

    /// <summary>For the landing: attacks the target, unless the player gave another order in flight.</summary>
    public void Attack(AttackableUnit target)
    {
        if (!target.Stats.IsDead && unit.LastIssueOrderPosition == lastOrder)
        {
            IssueOrder(unit, OrderType.AttackTo, default, target);
        }
    }

    private void Fly()
    {
        Move(unit, destination, speed, gravity, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 0, facing);
        movement = unit.MovementParameters;
        // The engine moves a landing point inside a wall to the edge.
        landing = movement?.FollowPosition ?? landing;
    }
}
