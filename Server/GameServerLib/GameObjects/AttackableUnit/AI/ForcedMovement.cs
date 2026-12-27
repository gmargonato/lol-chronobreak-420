using System;
using System.Linq;
using System.Numerics;
using GameServerCore.Enums;

namespace Chronobreak.GameServer.GameObjects.AttackableUnits.AI;

/// <summary>
/// Fear, flee, charm and taunt on champions. Minions and monsters get this from their AI scripts; champions have no
/// working AI script (Hero.lua loads nothing and stays off), so without this they only stand and ignore their orders.
/// </summary>
internal sealed class ForcedMovement(ObjAIBase owner)
{
    private const float FearDistance = 500; // FEAR_WANDER_DISTANCE of the unit AI scripts
    private enum Mode { None, Fear, Charm, Taunt }

    private Mode _mode;
    private AttackableUnit? _source;
    private Vector2 _leash;
    private float _nextPath;

    public void Update()
    {
        var status = owner.Status;
        Mode mode = owner.Stats.IsDead ? Mode.None
            : status.HasFlag(StatusFlags.Feared) ? Mode.Fear
            : status.HasFlag(StatusFlags.Charmed) ? Mode.Charm
            : status.HasFlag(StatusFlags.Taunted) ? Mode.Taunt
            : Mode.None;

        var source = mode == Mode.None ? null : Source(mode);
        if (mode != _mode || source != _source)
        {
            Mode previous = _mode;
            _mode = mode;
            _source = source;
            _nextPath = 0;
            if (mode == Mode.None)
            {
                // Player orders are accepted again from here on.
                if (previous != Mode.None && !owner.Stats.IsDead)
                {
                    owner.IssueOrDelayOrder(OrderType.Stop, null!, owner.Position, null, true);
                }
                return;
            }
            _leash = source?.Position ?? owner.Position;
            // Also breaks off an attack on someone else that is still winding up.
            owner.CancelAutoAttack(!owner.HasAutoAttacked, true);
            owner.SetTargetUnit(null);
        }

        // A dash or knock-up moves the unit itself; walk again once it is over.
        if (mode == Mode.None || owner.MovementParameters != null)
        {
            _nextPath = 0;
            return;
        }

        if (mode == Mode.Taunt)
        {
            if (source != null && !source.Stats.IsDead && source.IsVisibleByTeam(owner.Team)
                && source.Status.HasFlag(StatusFlags.Targetable) && (owner.TargetUnit != source || !owner.AutoAttackOn))
            {
                owner.IssueOrDelayOrder(OrderType.AttackTo, source, source.Position, null, true);
            }
            return;
        }

        // Rooted or stunned on top: stand still.
        if (owner.IsImmobilized())
        {
            _nextPath = 0;
            return;
        }

        if (Game.Time.GameTime < _nextPath)
        {
            return;
        }

        if (mode == Mode.Fear)
        {
            var away = owner.Position - _leash;
            away = away.LengthSquared() > 1 ? Vector2.Normalize(away) : new Vector2(owner.Direction.X, owner.Direction.Z);
            Walk(owner.Position + away * FearDistance);
            _nextPath = Game.Time.GameTime + 1000;
        }
        else
        {
            if (source != null && !source.Stats.IsDead
                && Vector2.Distance(owner.Position, source.Position) > owner.CollisionRadius + source.CollisionRadius)
            {
                Walk(source.Position);
            }
            else if (!owner.IsPathEnded())
            {
                owner.StopMovement();
            }
            _nextPath = Game.Time.GameTime + 250;
        }
    }

    private void Walk(Vector2 to)
    {
        if (!Game.Map.PathingHandler.IsWalkable(to, owner.PathfindingRadius))
        {
            to = Game.Map.NavigationGrid.GetClosestTerrainExit(to, owner.Position, owner.PathfindingRadius);
        }
        owner.IssueOrDelayOrder(OrderType.MoveTo, null!, to, null, true);
    }

    /// <summary>The newest buff holding the unit: by the status its script sets, else by its type.</summary>
    private AttackableUnit? Source(Mode mode)
    {
        var (flag, type) = mode switch
        {
            Mode.Fear => (StatusFlags.Feared, BuffType.FEAR),
            Mode.Charm => (StatusFlags.Charmed, BuffType.CHARM),
            _ => (StatusFlags.Taunted, BuffType.TAUNT)
        };
        return owner.Buffs.All().LastOrDefault(b => !b.IsToRemove && b.SourceUnit != owner
            && ((b.AllStatusToEnable & flag) != 0 || b.BuffType == type))?.SourceUnit;
    }
}
