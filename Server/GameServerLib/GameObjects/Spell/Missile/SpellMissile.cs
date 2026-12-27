using System;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.AttackableUnits;

namespace Chronobreak.GameServer.GameObjects.SpellNS.Missile;

public abstract class SpellMissile : GameObject
{
    public virtual MissileType Type => MissileType.None;
    public CastInfo CastInfo { get; }
    public AttackableUnit? TargetUnit { get; protected set; }
    public Spell SpellOrigin { get; }
    public Vector3 StartPoint { get; protected set; }
    public Vector3 EndPoint { get; protected set; }
    protected bool IsServerOnly { get; }
    protected SpellDataFlags Flags { get; } = 0;

    public override bool IsAffectedByFoW => true;
    public override bool SpawnShouldBeHidden => true;

    public float CreationTime { get; internal set; }
    public float Lifetime => SpellOrigin.Data.MissileLifetime;
    public bool UseFixedTravelTime => SpellOrigin.Data.MissileFixedTravelTime > 0 && (SpellOrigin.Data.MissileGravity > 0 || SpellOrigin.Data.MissileUnblockable);
    public float TimeSinceCreation => Game.Time.GameTime / 1000.0f - CreationTime;
    private float _legStartTime;
    /// <summary>
    /// Time flown from <see cref="StartPoint"/>, which is what clients are told: they draw the missile from there.
    /// Lifetime and acceleration stay counted from the launch.
    /// </summary>
    public float TimeSinceLegStart => SpeedScripted && Speed > 0
        // A stretch flown at changing speeds: the time that puts a late viewer's missile where this one is.
        ? Vector2.Distance(new(StartPoint.X, StartPoint.Z), Position) / Speed
        : Game.Time.GameTime / 1000.0f - _legStartTime;
    /// <summary>The server drives this missile's speed step by step, without its data's acceleration.</summary>
    protected bool SpeedScripted;
    // This parameter paves the way for the implementation of LuaOnMissileUpdateDistanceInterval in SpellData
    public float DistanceSinceCreation = 0;
    public float Speed;
    protected Vector2 TargetPosition;
    public Vector2 Destination
    {
        get => TargetUnit?.Position ?? TargetPosition;
        set
        {
            Game.PacketNotifier.NotifyS2C_ChangeMissileTarget(this, value.ToVector3(0));
            TargetPosition = value;
        }
    }

    public float Physics
    {
        get =>
        SpellOrigin.Data.MissileAccel == 0 || SpeedScripted ? Speed :
        Math.Clamp(
            Speed + SpellOrigin.Data.MissileAccel * TimeSinceCreation,
            SpellOrigin.Data.MissileMinSpeed,
            SpellOrigin.Data.MissileMaxSpeed
        );
        set
        {
            Game.PacketNotifier.NotifyS2C_ChangeMissileSpeed(this, value - Speed, 0);
            Speed = value;
        }
    }
    public SpellMissile(
        Spell spell,
        CastInfo castInfo,
        SpellDataFlags flags
    ) : base(
        position: castInfo.SpellCastLaunchPosition.ToVector2(),
        name: spell.SpellData.MissileEffect,
        collisionRadius: spell.SpellData.LineWidth,
        pathingRadius: 0,
        //TODO: spell.Data.MissilePerceptionBubbleRevealsStealth
        visionRadius: spell.Data.MissilePerceptionBubbleRadius,
        netId: 0
    )
    {
        Team = castInfo.Caster.Team;
        IsServerOnly = spell.Data.MissileEffect != "";
        SpellOrigin = spell;
        CastInfo = castInfo;
        Flags = flags;

        TargetUnit = castInfo.Target?.Unit;
        StartPoint = castInfo.SpellCastLaunchPosition;
        EndPoint = castInfo.TargetPosition;
        TargetPosition = EndPoint.ToVector2();
        // The launch is networked before the first Update, which would leave the default direction (map north).
        Vector2 aim = (TargetUnit?.Position ?? TargetPosition) - Position;
        if (aim != Vector2.Zero)
        {
            Direction = Vector2.Normalize(aim).ToVector3(0);
        }
        Speed = UseFixedTravelTime ? Vector3.Distance(StartPoint, EndPoint) / spell.Data.MissileFixedTravelTime : spell.Data.MissileSpeed;
    }

    // A cast creates its missile when the windup starts and adds it when the windup ends. Its age counts from the launch:
    // counted from the cast, clients skipped it ahead by the windup and its lifetime and acceleration ran early.
    // Not in OnSpawn: that runs once per viewer, possibly much later, or never when no player sees the missile.
    internal override void OnAdded()
    {
        base.OnAdded();
        CreationTime = _legStartTime = Game.Time.GameTime / 1000f;
    }

    /// <summary>A bounce or return: the missile flies a new stretch from where it is now.</summary>
    protected void StartLeg(Vector2 toward)
    {
        StartPoint = Position3D;
        _legStartTime = Game.Time.GameTime / 1000f;
        // Told to clients before the next movement update turns the missile.
        if (toward != Position)
        {
            Direction = Vector2.Normalize(toward - Position).ToVector3(0);
        }
    }

    protected override void OnSpawn(int userId, TeamId team, bool doVision)
    {
        //if(!IsServerOnly)
        {
            Game.PacketNotifier.NotifyMissileReplication(this, userId);
        }
    }

    internal override void Update()
    {
        SpellOrigin.OnMissileUpdate(this);
        if (Lifetime > 0 && TimeSinceCreation > Lifetime)
        {
            SetToRemove();
        }
    }

    public override Vector3 GetPosition3D()
    {
        return Position.ToVector3(GetHeight() + SpellOrigin.Data.MissileTargetHeightAugment);
    }

    internal override float GetHeight()
    {
        return SpellOrigin.Data.MissileFollowsTerrainHeight ? base.GetHeight() : StartPoint.Y;
    }

    protected bool LinearMoveTo(Vector2 dest, float distance = 0)
    {
        var dir = (dest - Position).Normalized();
        Direction = dir.ToVector3(0);

        //TODO: FixedTravelTime + MinTravelTime
        float dist = Physics * Game.Time.DeltaTime / 1000;
        if (dist * dist < Position.DistanceSquared(dest))
        {
            Position += dir * dist;
            DistanceSinceCreation += dist;
            return false;
        }
        Position = dest;
        return true;
    }

    public void SetToRemoveBlocked()
    {
        if (!IsToRemove())
        {
            base.SetToRemove();
            ApiEventManager.OnSpellMissileRemoved.Publish(this);
            //if(!IsServerOnly)
            {
                Game.PacketNotifier.NotifyDestroyClientMissile(this);
            }
        }
    }

    public override void SetToRemove()
    {
        if (!IsToRemove())
        {
            base.SetToRemove();
            SpellOrigin.OnMissileEnd(this);
            ApiEventManager.OnSpellMissileEnd.Publish(this);
            ApiEventManager.OnSpellMissileRemoved.Publish(this);
            //if(!IsServerOnly)
            {
                Game.PacketNotifier.NotifyDestroyClientMissile(this);
            }
        }
    }

    public override void OnCollision(GameObject collider, bool isTerrain = false)
    {
        if (isTerrain)
        {
            SpellOrigin.OnSpellMissileHitTerrain(this);
            ApiEventManager.OnSpellMissileHitTerrain.Publish(this);
        }
    }
}
