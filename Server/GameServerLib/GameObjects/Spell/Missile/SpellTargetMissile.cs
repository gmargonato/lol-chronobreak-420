using System.Diagnostics;
using System.Numerics;
using GameServerCore.Enums;
using Chronobreak.GameServer.Logging;
using log4net;

namespace Chronobreak.GameServer.GameObjects.SpellNS.Missile;

public class SpellTargetMissile : SpellMissile
{
    private readonly ILog _logger = LoggerProvider.GetLogger();
    private bool IsAxeReturn => SpellOrigin.Name is "DravenSpinningReturn" or "DravenSpinningReturnLeftAxe";
    public override MissileType Type => MissileType.Target;
    public SpellTargetMissile(Spell spell, CastInfo castInfo, SpellDataFlags flags) : base(spell, castInfo, flags)
    {
        Debug.Assert(TargetUnit != null || IsAxeReturn);
        EndPoint = TargetUnit?.Position3D ?? castInfo.TargetPosition;
        if (IsAxeReturn && UseFixedTravelTime)
        {
            // The reticle starts immediately. OnSpawn runs separately for each viewer,
            // possibly much later or never if the origin is outside vision.
            StartOnSpawn = false;
            CreationTime = Game.Time.GameTime / 1000f;
            Vector3 travel = EndPoint - StartPoint;
            Direction = travel.LengthSquared() > 0.001f ? Vector3.Normalize(travel) : Vector3.UnitY;
            Speed = new Vector2(travel.X, travel.Z).Length() / spell.Data.MissileFixedTravelTime;
        }
    }
    internal override float GetHeight()
    {
        if (!IsAxeReturn || !UseFixedTravelTime) return base.GetHeight();
        float duration = SpellOrigin.Data.MissileFixedTravelTime;
        float time = System.Math.Clamp(TimeSinceCreation, 0f, duration);
        float height = StartPoint.Y + (EndPoint.Y - StartPoint.Y) * time / duration;
        return height + 0.5f * SpellOrigin.Data.MissileGravity * time * (duration - time);
    }
    internal override void Update()
    {
        if (IsToRemove()) return;
        base.Update();
        // A script can end the missile during OnMissileUpdate (e.g. Draven lost his target).
        if (IsToRemove()) return;
        if (TargetUnit is null && !IsAxeReturn)
        {
            _logger.Warn("TargetUnit can't be null!");
            SetToRemove();
            return;
        }
        if (IsAxeReturn && UseFixedTravelTime)
        {
            float progress = System.Math.Clamp(TimeSinceCreation / SpellOrigin.Data.MissileFixedTravelTime, 0f, 1f);
            Position = Vector2.Lerp(new Vector2(StartPoint.X, StartPoint.Z), Destination, progress);
            Vector3 tangent = new Vector3((EndPoint.X - StartPoint.X) / SpellOrigin.Data.MissileFixedTravelTime,
                (EndPoint.Y - StartPoint.Y) / SpellOrigin.Data.MissileFixedTravelTime +
                SpellOrigin.Data.MissileGravity * (SpellOrigin.Data.MissileFixedTravelTime * 0.5f - TimeSinceCreation),
                (EndPoint.Z - StartPoint.Z) / SpellOrigin.Data.MissileFixedTravelTime);
            if (tangent.LengthSquared() > 0.001f) Direction = Vector3.Normalize(tangent);
            if (progress >= 1f) SetToRemove();
            return;
        }
        if (LinearMoveTo(Destination))
        {
            if (TargetUnit != null) SpellOrigin.ApplyEffects(TargetUnit, this, Flags);
            SetToRemove();
        }
    }
}
