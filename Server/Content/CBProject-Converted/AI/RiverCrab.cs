using System;
using System.Collections.Generic;
using Chronobreak.GameServer.Scripting.CSharp.Converted;

namespace AIScripts;

/// <summary>
/// The Scuttle Crab of Map 11. Port of RiverCrab.lua, RiverRegions.lua and the WanderAlongPath, SkittishMonster and
/// LockMovementToRiver components: it walks up and down its river, runs from whoever hits it and never fights back.
/// </summary>
internal class RiverCrabAI : CAIScript
{
    protected override float FEAR_WANDER_DISTANCE => 500;

    private const float SpawnAnimationSeconds = 2.2f; // SpawnDuration of camps 15 and 16
    private const float WaypointReachedDistance = 300;
    private const float FleeDistance = 600;
    private const float FleeSeconds = 5;
    private const float FleeTick = 0.5f;
    private const float MeleeDistance = 500;
    private const int ShortDashSlot = 0;
    private const int LongDashSlot = 1;

    /// <summary>Borders run from low to high X. The walkable river is between them.</summary>
    private sealed record River(Vector2 Center, Vector2[] Path, Vector2[] TopBorder, Vector2[] BottomBorder);

    private static readonly River DragonRiver = new(
        new(10500, 5000),
        [new(11190, 4660), new(11020, 5130), new(10440, 5520), new(9830, 5780), new(9190, 6030)],
        [new(8150, 6100), new(8850, 6650), new(9500, 6200), new(10800, 5500), new(11300, 4900), new(11900, 4000)],
        [new(8150, 6100), new(9500, 5300), new(10200, 4800), new(11000, 4100), new(11300, 3900), new(11900, 4000)]);

    private static readonly River BaronRiver = new(
        new(4200, 9800),
        [new(3720, 9920), new(4030, 9460), new(4710, 9190), new(5240, 8950), new(5890, 8810)],
        [new(2840, 11270), new(3100, 11500), new(3800, 11000), new(4500, 9900), new(6750, 8650)],
        [new(2840, 11270), new(3600, 9700), new(4700, 8900), new(6115, 8100), new(6800, 8600)]);

    private sealed class Attacker(ObjAIBase unit)
    {
        public readonly ObjAIBase Unit = unit;
        public float Remaining = FleeSeconds;
    }

    private readonly List<Attacker> _attackers = [];
    private River _river = DragonRiver;
    private int _waypoint = 3;
    private int _direction = -1;

    public override bool OnInit()
    {
        base.OnInit();
        _river = Vector2.DistanceSquared(Me.Position, DragonRiver.Center) <= Vector2.DistanceSquared(Me.Position, BaronRiver.Center)
            ? DragonRiver
            : BaronRiver;
        foreach (int slot in new[] { ShortDashSlot, LongDashSlot })
        {
            if (Me.Spells[slot] is not { } dash) continue;
            dash.SetLevel(1);
            dash.Sealed = false;
        }

        SetState(AIState.AI_IDLE);
        InitTimer(TimerWander, 0.25f, true);
        InitTimer(TimerSkittish, FleeTick, true);
        InitTimer(TimerFeared, 0.5f, true);
        InitTimer(TimerFlee, 0.5f, true);
        StopTimer(TimerWander);
        StopTimer(TimerSkittish);
        StopTimer(TimerFeared);
        StopTimer(TimerFlee);
        // It digs itself out first.
        InitTimer(TimerSpawned, SpawnAnimationSeconds, false);
        return false;
    }

    public override void HaltAI()
    {
        StopTimer(TimerSpawned);
        StopTimer(TimerWander);
        StopTimer(TimerSkittish);
        StopTimer(TimerFeared);
        StopTimer(TimerFlee);
        _attackers.Clear();
        NetSetState(AIState.AI_HALTED);
    }

    private void TimerSpawned()
    {
        if (_attackers.Count == 0 && !IsControlled())
        {
            ResetAndStartTimer(TimerWander);
        }
    }

    #region Walking the river

    private void TimerWander()
    {
        if (GetState() == AIState.AI_HALTED) return;

        Vector2 waypoint = _river.Path[_waypoint];
        MoveInRiver(AIState.AI_MOVE, waypoint);
        if (Vector2.Distance(Me.Position, waypoint) < WaypointReachedDistance)
        {
            if (_waypoint == _river.Path.Length - 1) _direction = -1;
            else if (_waypoint == 0) _direction = 1;
            _waypoint += _direction;
        }
    }

    private void MoveInRiver(AIState state, Vector2 target)
    {
        target = ClampToRiver(target, out int clamps);
        // Pushed into a corner: dash back to the middle of the river, past the attacker.
        if (clamps > 1 && TryDashToCenter())
        {
            return;
        }
        SetStateAndMove(state, target);
    }

    private Vector2 ClampToRiver(Vector2 point, out int clamps)
    {
        clamps = 0;
        float x = Math.Clamp(point.X, _river.TopBorder[0].X, _river.TopBorder[^1].X);
        if (x != point.X) clamps++;

        float y = point.Y;
        if (BorderAt(_river.TopBorder, x) is float top && y > top)
        {
            y = top;
            clamps++;
        }
        if (BorderAt(_river.BottomBorder, x) is float bottom && y < bottom)
        {
            y = bottom;
            clamps++;
        }
        return new Vector2(x, y);
    }

    private static float? BorderAt(Vector2[] border, float x)
    {
        for (int i = 0; i + 1 < border.Length; i++)
        {
            Vector2 a = border[i], b = border[i + 1];
            if (x >= a.X && x <= b.X)
            {
                return a.Y + (b.Y - a.Y) * (x - a.X) / (b.X - a.X);
            }
        }
        return null;
    }

    private bool TryDashToCenter()
    {
        if (Me.MovementParameters != null) return true; // already dashing

        bool melee = _attackers.Exists(a => Vector2.Distance(a.Unit.Position, Me.Position) <= MeleeDistance);
        var center = new Vector3(_river.Center.X, 0, _river.Center.Y);
        if (Me.Spells[melee ? ShortDashSlot : LongDashSlot]?.TryCast(null, center, center) != true)
        {
            return false;
        }
        // Walk on afterwards in the direction that leads away from the corner.
        Vector2 waypoint = _river.Path[_waypoint];
        Vector2 outward = Me.Position + Vector2.Normalize(Me.Position - _river.Center) * 400;
        if (Vector2.DistanceSquared(Me.Position, waypoint) > Vector2.DistanceSquared(outward, waypoint))
        {
            _direction = -_direction;
        }
        return true;
    }

    #endregion

    #region Running from attackers

    public override void OnLeashedCallForHelp(ObjAIBase attacker, ObjAIBase victim)
    {
        if (attacker == null || GetState() == AIState.AI_HALTED) return;

        if (_attackers.Find(a => a.Unit == attacker) is { } known)
        {
            known.Remaining = FleeSeconds;
            return;
        }
        if (_attackers.Count == 0)
        {
            StopTimer(TimerWander);
            ResetAndStartTimer(TimerSkittish);
        }
        _attackers.Add(new Attacker(attacker));
    }

    private void TimerSkittish()
    {
        if (GetState() == AIState.AI_HALTED) return;

        _attackers.ForEach(a => a.Remaining -= FleeTick);
        _attackers.RemoveAll(a => a.Remaining <= 0);
        if (_attackers.Count == 0)
        {
            StopTimer(TimerSkittish);
            if (!IsControlled()) ResetAndStartTimer(TimerWander);
            return;
        }
        if (IsControlled()) return;

        Vector2 away = Me.Position - _attackers[0].Unit.Position;
        if (away == Vector2.Zero) away = _river.Center - Me.Position;
        if (away == Vector2.Zero) away = Vector2.UnitX;
        MoveInRiver(AIState.AI_MOVE, Me.Position + Vector2.Normalize(away) * FleeDistance);
    }

    #endregion

    #region Crowd control

    private bool IsControlled() => GetState() is AIState.AI_TAUNTED or AIState.AI_FEARED or AIState.AI_FLEEING;

    private void BeginControl(AIState state)
    {
        StopTimer(TimerWander);
        SetState(state);
    }

    private void EndControl()
    {
        if (GetState() == AIState.AI_HALTED) return;
        StopTimer(TimerFeared);
        StopTimer(TimerFlee);
        NetSetState(AIState.AI_IDLE);
        // While it still has attackers, TimerSkittish keeps it running and starts the walk again later.
        if (_attackers.Count == 0) ResetAndStartTimer(TimerWander);
    }

    public override void OnTauntBegin()
    {
        if (GetState() == AIState.AI_HALTED) return;
        // It cannot attack, so a taunt only holds it in place.
        BeginControl(AIState.AI_TAUNTED);
        ClearTarget();
        Me.StopMovement();
    }

    public override void OnTauntEnd() => EndControl();

    public override void OnFearBegin()
    {
        if (GetState() == AIState.AI_HALTED) return;
        BeginControl(AIState.AI_FEARED);
        TimerFeared();
        ResetAndStartTimer(TimerFeared);
    }

    public override void OnFearEnd() => EndControl();

    private void TimerFeared()
    {
        if (GetState() == AIState.AI_HALTED) return;
        SetStateAndMove(AIState.AI_FEARED, ClampToRiver(MakeWanderPoint(GetFearLeashPoint(), FEAR_WANDER_DISTANCE), out _));
    }

    public override void OnFleeBegin()
    {
        if (GetState() == AIState.AI_HALTED) return;
        BeginControl(AIState.AI_FLEEING);
        TimerFlee();
        ResetAndStartTimer(TimerFlee);
    }

    public override void OnFleeEnd() => EndControl();

    private void TimerFlee()
    {
        if (GetState() == AIState.AI_HALTED) return;
        SetStateAndMove(AIState.AI_FLEEING, ClampToRiver(MakeFleePoint(), out _));
    }

    #endregion
}
