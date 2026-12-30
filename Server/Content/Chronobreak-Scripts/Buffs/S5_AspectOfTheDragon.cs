using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using GameServerLib.Services;

namespace Buffs;

/// <summary>
/// Patch 4.20 5th-stack Aspect of the Dragon buff (180 seconds, persists through death).
/// Doubles all Dragon Slayer bonuses (checked by S5Test_DragonSlayerBuff) and causes basic
/// attacks to burn enemies for 150 true damage over 3 seconds.
/// </summary>
public class S5_AspectOfTheDragon : BuffScript
{
    private const float BurnDurationSeconds = 3.1f;

    public override BuffScriptMetaData BuffMetaData { get; } = new()
    {
        BuffType = BuffType.COMBAT_ENCHANCER,
        BuffAddType = BuffAddType.RENEW_EXISTING,
        MaxStacks = 1
    };

    public override BuffScriptMetadataUnmutable MetaData { get; } = new()
    {
        BuffName = "S5_AspectOfTheDragon",
        BuffTextureName = "Dragonbuff_Final.dds",
        NonDispellable = true,
        PersistsThroughDeath = true
    };

    private EffectEmitter? _auraFx;

    public override void OnActivate()
    {
        if (owner == null)
        {
            return;
        }

        if (owner is ObjAIBase ai)
        {
            ApiEventManager.OnHitUnit.AddListener(this, ai, OnAspectHitUnit);
        }
        RefreshAuraVisual();
    }

    public override void OnUpdateActions()
    {
        RefreshAuraVisual();
    }

    public override void OnDeactivate(bool expired)
    {
        _auraFx?.SetToRemove();
        _auraFx = null;
    }

    private void OnAspectHitUnit(DamageData data)
    {
        if (owner == null || data.Target == null || data.Target.Stats.IsDead || data.Target.Team == owner.Team)
        {
            return;
        }

        if (data.Target is BaseTurret or ObjBuilding)
        {
            return;
        }

        if (data.Target is Minion { IsWard: true })
        {
            return;
        }

        if (owner is ObjAIBase caster)
        {
            OldAPI.AddBuff(nameof(S5_AspectOfTheDragonBurn), BurnDurationSeconds, 1, null, data.Target, caster);
        }
    }

    private void RefreshAuraVisual()
    {
        if (owner == null)
        {
            return;
        }

        if (owner.Stats.IsDead)
        {
            if (_auraFx != null)
            {
                _auraFx.SetToRemove();
                _auraFx = null;
            }
            return;
        }

        if (_auraFx == null)
        {
            _auraFx = new EffectEmitter("SRU_JungleBuff_Dragon_Buff_Lvl05.troy", owner, bindObj: owner, position: owner.Position);
            SpecialEffectService.SpawnFx([_auraFx], owner.NetId);
        }
    }
}

/// <summary>
/// Aspect of the Dragon burn: 150 true damage over 3 seconds (3 ticks of 50 true damage every 1 second).
/// </summary>
public class S5_AspectOfTheDragonBurn : BuffScript
{
    private const float TickDamage = 50f;
    private const float TickInterval = 1.0f;

    public override BuffScriptMetaData BuffMetaData { get; } = new()
    {
        BuffType = BuffType.DAMAGE,
        BuffAddType = BuffAddType.RENEW_EXISTING,
        MaxStacks = 1
    };

    public override BuffScriptMetadataUnmutable MetaData { get; } = new()
    {
        BuffName = "S5_AspectOfTheDragon",
        BuffTextureName = "Dragonbuff_Final.dds",
        AutoBuffActivateEffect = new[] { "enrage_buf.troy" },
        IsDeathRecapSource = true
    };

    private float _elapsed;

    public override void OnActivate()
    {
        _elapsed = 0f;
    }

    public override void OnUpdateActions()
    {
        if (owner == null || owner.Stats.IsDead || attacker == null)
        {
            return;
        }

        _elapsed += Time.DeltaTimeSeconds;
        while (_elapsed >= TickInterval)
        {
            _elapsed -= TickInterval;
            ApplyDamage(
                attacker,
                owner,
                TickDamage,
                DamageType.DAMAGE_TYPE_TRUE,
                DamageSource.DAMAGE_SOURCE_PERIODIC,
                1f,
                0f,
                0f,
                false,
                false,
                attacker);
        }
    }
}
