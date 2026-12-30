using System;

namespace Buffs;

/// <summary>
/// Patch 4.20 Ancient Grudge passive on SRU_Dragon: gains +20% damage dealt and 7% damage reduction
/// against champions for each Dragon that champion's team has slain (up to 5 stacks).
/// </summary>
public class S5_DragonVengeance : BuffScript
{
    private const float DamageIncreasePerStack = 0.20f;
    private const float DamageReductionPerStack = 0.07f;
    private const int MaxCountedStacks = 5;

    public override BuffScriptMetaData BuffMetaData { get; } = new()
    {
        BuffType = BuffType.AURA,
        BuffAddType = BuffAddType.RENEW_EXISTING,
        MaxStacks = 1
    };

    public override BuffScriptMetadataUnmutable MetaData { get; } = new()
    {
        BuffName = "S5_DragonVengeance",
        BuffTextureName = "ShyvanaDragonsDescent.dds",
        NonDispellable = true
    };

    public override void OnActivate()
    {
        if (owner == null)
        {
            return;
        }

        ApiEventManager.OnPreDealDamage.AddListener(this, owner, OnDragonPreDealDamage);
        ApiEventManager.OnPreTakeDamage.AddListener(this, owner, OnDragonPreTakeDamage);
    }

    private static int TeamStacksFor(AttackableUnit? unit)
    {
        if (unit == null)
        {
            return 0;
        }

        bool isChampOrPet = unit is Champion || (unit is Minion m && m.Owner is Champion);
        if (!isChampOrPet)
        {
            return 0;
        }

        return Math.Min(GetTeamDragonKills(unit.Team), MaxCountedStacks);
    }

    private static void OnDragonPreDealDamage(DamageData data)
    {
        int stacks = TeamStacksFor(data.Target);
        if (stacks > 0)
        {
            data.Damage *= 1f + DamageIncreasePerStack * stacks;
        }
    }

    private static void OnDragonPreTakeDamage(DamageData data)
    {
        int stacks = TeamStacksFor(data.Attacker);
        if (stacks > 0)
        {
            data.Damage *= 1f - DamageReductionPerStack * stacks;
        }
    }
}
