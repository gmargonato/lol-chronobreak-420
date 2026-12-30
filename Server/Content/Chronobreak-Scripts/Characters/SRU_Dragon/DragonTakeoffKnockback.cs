using GameServerLib.Services;

namespace Buffs;

/// <summary>
/// Brief pushback applied to nearby enemies when SRU_Dragon first takes off upon entering combat.
/// </summary>
public class DragonTakeoffKnockback : BuffScript
{
    private const float PushSpeed = 850f;
    private const float PushGravity = 15f;
    private const float PushDistance = 250f;

    private readonly Vector3 _origin;

    public DragonTakeoffKnockback(Vector3 origin = default)
    {
        _origin = origin;
    }

    public override BuffScriptMetaData BuffMetaData { get; } = new()
    {
        BuffType = BuffType.KNOCKBACK,
        BuffAddType = BuffAddType.REPLACE_EXISTING,
        MaxStacks = 1
    };

    public override BuffScriptMetadataUnmutable MetaData { get; } = new()
    {
        BuffName = "DragonTakeoff",
        BuffTextureName = "Minotaur_Pulverize.dds",
        PopupMessage = new[] { "game_floatingtext_Knockup" }
    };

    public override void OnActivate()
    {
        if (owner == null)
        {
            return;
        }

        SetCanAttack(owner, false);
        SetCanMove(owner, false);
        SetCanCast(owner, false);

        var tarFx = new EffectEmitter("SRU_Dragon_Spawn_tar.troy", attacker ?? owner, bindObj: owner, position: owner.Position);
        SpecialEffectService.SpawnFx([tarFx], owner.NetId);

        Vector3 away = _origin == default ? (attacker?.Position3D ?? owner.Position3D) : _origin;
        MoveAway(
            owner,
            away,
            PushSpeed,
            PushGravity,
            PushDistance,
            0f,
            ForceMovementType.FURTHEST_WITHIN_RANGE,
            ForceMovementOrdersType.CANCEL_ORDER,
            0f,
            ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
    }

    public override void OnUpdateStats()
    {
        if (owner == null)
        {
            return;
        }

        SetCanAttack(owner, false);
        SetCanMove(owner, false);
        SetCanCast(owner, false);
    }

    public override void OnDeactivate(bool expired)
    {
        if (owner == null)
        {
            return;
        }

        SetCanAttack(owner, true);
        SetCanMove(owner, true);
        SetCanCast(owner, true);
    }
}

/// <summary>
/// Brief self-lock matching DragonTakeoff.ini's 0.6s cast time so Dragon finishes lifting off
/// (Spell2) before launching its first DragonFireBall attack.
/// </summary>
public class DragonTakeoffWindup : BuffScript
{
    public override BuffScriptMetaData BuffMetaData { get; } = new()
    {
        BuffType = BuffType.INTERNAL,
        BuffAddType = BuffAddType.REPLACE_EXISTING,
        MaxStacks = 1,
        IsHidden = true
    };

    public override void OnActivate()
    {
        if (owner != null)
        {
            SetCanAttack(owner, false);
        }
    }

    public override void OnUpdateStats()
    {
        if (owner != null)
        {
            SetCanAttack(owner, false);
        }
    }

    public override void OnDeactivate(bool expired)
    {
        if (owner != null)
        {
            SetCanAttack(owner, true);
        }
    }
}
