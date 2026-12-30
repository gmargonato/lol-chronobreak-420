using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using GameServerLib.Services;

namespace Buffs;

/// <summary>
/// Patch 4.20 permanent stacking Dragon Slayer buff (1-5 stacks):
/// 1: Dragon's Might (+8% total AD and AP)
/// 2: Dragon's Dominance (+15% damage to minions and monsters)
/// 3: Dragon's Flight (+5% movement speed)
/// 4: Dragon's Wrath (+15% damage to turrets and buildings)
/// 5: Aspect of the Dragon (handled via S5_AspectOfTheDragon, doubles all bonuses above)
/// </summary>
public class S5Test_DragonSlayerBuff : BuffScript
{
    private const float AdApPercentPerTier = 0.08f;
    private const float MinionMonsterDamageBonus = 0.15f;
    private const float MoveSpeedPercentBonus = 0.05f;
    private const float BuildingDamageBonus = 0.15f;

    public override BuffScriptMetaData BuffMetaData { get; } = new()
    {
        BuffType = BuffType.COMBAT_ENCHANCER,
        BuffAddType = BuffAddType.STACKS_AND_RENEWS,
        MaxStacks = 5
    };

    public override BuffScriptMetadataUnmutable MetaData { get; } = new()
    {
        BuffName = "S5Test_DragonSlayerBuff",
        BuffTextureName = "Dragonbuff_Stack.dds",
        NonDispellable = true,
        PersistsThroughDeath = true
    };

    private bool _isPrimary;
    private EffectEmitter? _auraFx;
    private string _currentAuraParticle = "";

    public override void OnActivate()
    {
        if (owner == null)
        {
            return;
        }

        // STACKS_AND_RENEWS creates one BuffScript per stack; only the first stack registers listeners and VFX.
        if (SpellBuffCount(owner, nameof(S5Test_DragonSlayerBuff), null) != 1)
        {
            return;
        }

        _isPrimary = true;
        ApiEventManager.OnPreDealDamage.AddListener(this, owner, OnChampionPreDealDamage);
        RefreshAuraVisual();
    }

    public override void OnUpdateStats()
    {
        if (!_isPrimary || owner == null)
        {
            return;
        }

        int stackCount = SpellBuffCount(owner, nameof(S5Test_DragonSlayerBuff), null);
        if (stackCount <= 0)
        {
            return;
        }

        float mult = OldAPI.HasBuff(owner, nameof(S5_AspectOfTheDragon)) ? 2f : 1f;

        if (stackCount >= 1)
        {
            float adApBonus = AdApPercentPerTier * mult;
            IncPercentTotalAttackDamage(owner, adApBonus);
            IncPercentMagicDamageMod(owner, adApBonus);
        }

        if (stackCount >= 3)
        {
            IncPercentMovementSpeedMod(owner, MoveSpeedPercentBonus * mult);
        }
    }

    public override void OnUpdateActions()
    {
        if (!_isPrimary || owner == null)
        {
            return;
        }

        RefreshAuraVisual();
    }

    public override void OnDeactivate(bool expired)
    {
        ClearAuraVisual();
        _isPrimary = false;
    }

    private void OnChampionPreDealDamage(DamageData data)
    {
        if (!_isPrimary || owner == null || data.Target == null)
        {
            return;
        }

        int stackCount = SpellBuffCount(owner, nameof(S5Test_DragonSlayerBuff), null);
        if (stackCount < 2)
        {
            return;
        }

        float mult = OldAPI.HasBuff(owner, nameof(S5_AspectOfTheDragon)) ? 2f : 1f;

        if (stackCount >= 2 && data.Target is Minion { IsWard: false })
        {
            data.Damage *= 1f + MinionMonsterDamageBonus * mult;
        }
        else if (stackCount >= 4 && data.Target is BaseTurret or ObjBuilding)
        {
            data.Damage *= 1f + BuildingDamageBonus * mult;
        }
    }

    private void RefreshAuraVisual()
    {
        if (owner == null)
        {
            return;
        }

        string desired = "";
        if (!owner.Stats.IsDead && !OldAPI.HasBuff(owner, nameof(S5_AspectOfTheDragon)))
        {
            int stackCount = SpellBuffCount(owner, nameof(S5Test_DragonSlayerBuff), null);
            if (stackCount >= 3)
            {
                desired = "SRU_JungleBuff_Dragon_Buff_Lvl03.troy";
            }
            else if (stackCount >= 1)
            {
                desired = "SRU_JungleBuff_Dragon_Buff_Lvl01.troy";
            }
        }

        if (desired == _currentAuraParticle)
        {
            return;
        }

        ClearAuraVisual();
        if (!string.IsNullOrEmpty(desired))
        {
            _auraFx = new EffectEmitter(desired, owner, bindObj: owner, position: owner.Position);
            SpecialEffectService.SpawnFx([_auraFx], owner.NetId);
            _currentAuraParticle = desired;
        }
    }

    private void ClearAuraVisual()
    {
        _auraFx?.SetToRemove();
        _auraFx = null;
        _currentAuraParticle = "";
    }
}
