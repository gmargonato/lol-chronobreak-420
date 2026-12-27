using System;
using System.Numerics;
using System.Collections.Generic;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using F = Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Chronobreak.GameServer.GameObjects.SpellNS.Missile;

public class SpellLineMissile : SpellMissile
{
    private List<AttackableUnit> _unitsHit = [];
    private List<AttackableUnit> _newUnitsHit = [];
    public bool Bounced { get; private set; } = false;
    public override MissileType Type => MissileType.Arc;
    public SpellLineMissile(Spell spell, CastInfo castInfo, SpellDataFlags flags) : base(spell, castInfo, flags)
    {
        Direction = (EndPoint - StartPoint).Normalized();
        // A piercing attack (Twitch's R) is aimed at a unit but flies on to its full range.
        bool fullRange = castInfo.IsBasicAttack && !spell.Data.LineMissileEndsAtTargetPoint;
        float length = fullRange ? float.MaxValue : Vector2.Distance(StartPoint.ToVector2(), EndPoint.ToVector2());
        EndPoint = StartPoint + Direction * MathF.Min(castInfo.Spell.CastRange, length);
        if (fullRange)
        {
            // It flies straight: following the unit would end it there.
            TargetUnit = null;
            TargetPosition = EndPoint.ToVector2();
        }
    }
    // Seconds after the call, and the share of the launch speed flown from then on: brake, turn, pick up speed.
    private static readonly (float At, float Speed)[] SlowTurn =
        [(0, 0.7f), (0.08f, 0.45f), (0.16f, 0.2f), (0.25f, 0.2f), (0.33f, 0.4f), (0.41f, 0.6f), (0.49f, 0.8f), (0.57f, 1)];
    private const int TurnStep = 3;
    private int _turnStep = -1;
    private float _turnClock;
    private float _launchSpeed;

    /// <summary>Like <see cref="ReturnToCaster"/>, but slowing down first and speeding up again on the way back.</summary>
    public void SlowReturnToCaster()
    {
        if (Bounced || _turnStep >= 0) return;
        _launchSpeed = Physics;
        SpeedScripted = true;
        // What the clients have been flying it at.
        Speed = _launchSpeed;
        _turnStep = 0;
        AdvanceTurn(0);
    }

    private void AdvanceTurn(float elapsed)
    {
        _turnClock += elapsed;
        while (_turnStep < SlowTurn.Length && _turnClock >= SlowTurn[_turnStep].At)
        {
            if (_turnStep == TurnStep) ReturnToCaster();
            float speed = _launchSpeed * SlowTurn[_turnStep++].Speed;
            // Every change is sent, so that the clients fly the same stretches.
            if (speed != Speed) Physics = speed;
        }
    }

    public void ReturnToCaster()
    {
        if (Bounced) return;
        Bounced = true;
        StartLeg(SpellOrigin.Caster.Position);
        TargetUnit = SpellOrigin.Caster;
        EndPoint = TargetUnit.Position3D;
        _unitsHit.Clear();
        Game.PacketNotifier.NotifyS2C_ChangeMissileTarget(this, EndPoint);
    }
    /// <summary>
    /// Sends the caster's current position to the clients, for a returning missile whose data does not make the client follow the caster.
    /// </summary>
    public void UpdateReturnTarget()
    {
        if (!Bounced || TargetUnit == null) return;
        EndPoint = TargetUnit.Position3D;
        Game.PacketNotifier.NotifyS2C_ChangeMissileTarget(this, EndPoint);
    }
    public void ResetHitHistory() => _unitsHit.Clear();

    internal override float GetHeight()
    {
        return SpellOrigin.Data.LineMissileFollowsTerrainHeight ? base.GetHeight() : StartPoint.Y;
    }
    internal override void Update()
    {
        base.Update();

        if (_turnStep >= 0 && _turnStep < SlowTurn.Length) AdvanceTurn(Game.Time.DeltaTimeSeconds);

        bool reached = LinearMoveTo(Destination);

        //TODO: Consider it as a collision of two stadiums?
        // Currently a collision is expected between a fast-moving missile and a static unit.
        //TODO: Consider the possibility of a missile going through an entity during a lag-spike/low tick-rate
        var units = F.GetUnitsInArea(SpellOrigin.Caster, Position.ToVector3(GetHeight()), SpellOrigin.Data.LineWidth, Flags);
        foreach (var unit in units)
        {
            if (!_unitsHit.Contains(unit))
            {
                _newUnitsHit.Add(unit);
            }
        }

        if (_newUnitsHit.Count > 0)
        {
            Game.PacketNotifier.NotifyS2C_LineMissileHitList(this, _newUnitsHit);
            foreach (var unit in _newUnitsHit)
            {
                SpellOrigin.ApplyEffects(unit, this, Flags);
                if (IsToRemove())
                {
                    // To avoid unnecessary multiple triggering
                    return;
                }
            }
            _unitsHit.AddRange(_newUnitsHit);
            _newUnitsHit.Clear();
        }

        if (reached) //TODO: SpellOrigin.Data.LineMissileEndsAtTargetPoint
        {
            if (!Bounced && SpellOrigin.Data.LineMissileBounces > 0)
            {
                Bounced = true;
                StartLeg(SpellOrigin.Caster.Position);
                TargetUnit = SpellOrigin.Caster;
                EndPoint = TargetUnit.Position3D;
            }
            else
                SetToRemove();
        }
    }
}
