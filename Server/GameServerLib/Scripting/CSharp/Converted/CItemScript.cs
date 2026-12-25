using System.Collections.Generic;
using System.Linq;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.Inventory;
using GameServerCore.Enums;

namespace Chronobreak.GameServer.Scripting.CSharp.Converted;

/// <summary>
/// Passive of an item. There is one instance per item id, however many copies are owned, so a passive written here is
/// unique by default. Use <see cref="Count"/> for a passive that stacks with each copy.
/// </summary>
public class CItemScript : CScript, IItemScript
{
    protected new ObjAIBase owner => _owner;

    /// <summary>Id of the item this script belongs to. Set before OnActivate.</summary>
    public int ItemId { get; internal set; }

    /// <summary>
    /// Named unique passives of this item and their strength, for example { ["Spellblade"] = 2 }. Only the strongest
    /// one owned works: check <see cref="IsUniqueActive"/> before applying it.
    /// </summary>
    public virtual IReadOnlyDictionary<string, float> UniquePassives { get; } = new Dictionary<string, float>();

    /// <summary>Tenacity from an item whose data file does not state it. Never stacks with other items.</summary>
    public virtual float UniqueTenacity => 0f;

    protected ItemData Data => _data ??= ApiFunctionManager.GetItemData(ItemId);
    private ItemData? _data;

    /// <summary>EffectNAmount from the item's data file, counted from 1 like the file and the tooltips.</summary>
    protected float Effect(int number) => Data.Effects[number - 1];

    /// <summary>How many copies the owner holds.</summary>
    protected int Count => _owner.ItemInventory.GetBaseItems().Count(i => i?.ItemData.Id == ItemId);

    /// <summary>Inventory slot (0-6) of the first copy, or 0 when it is not in the inventory.</summary>
    protected int slot
    {
        get
        {
            var items = _owner.ItemInventory.Items;
            for (int i = 0; i < 7; i++)
            {
                if (items[i]?.ItemData.Id == ItemId)
                {
                    return i;
                }
            }
            return 0;
        }
    }

    /// <summary>The spell in this item's slot: its active, and where its cooldown is shown.</summary>
    protected Spell? ItemSpell => _owner.Spells[(int)SpellSlotType.InventorySlots + slot];

    protected bool IsUniqueActive(string passive) => _owner.ItemInventory.IsUniqueActive(this, passive);

    public virtual void OnActivate()
    {
    }
    public virtual void OnDeactivate()
    {
    }

    /// <summary>The owner healed another unit. The amount is what was really restored.</summary>
    public virtual void OnHealUnit(AttackableUnit target, float amount)
    {
    }
    /// <summary>A buff of the owner put a shield on another unit.</summary>
    public virtual void OnShieldUnit(AttackableUnit target)
    {
    }

    private ObjAIBase _owner = null!;
    public virtual void OnActivate(ObjAIBase owner)
    {
        base.Init(owner, owner, null); //TODO: Move to Init
        base.Activate();
        _owner = owner;
        ApiEventManager.OnHealUnit.AddListener(this, owner, heal => OnHealUnit(heal.TargetUnit, heal.HealAmount));
        ApiEventManager.OnShieldUnit.AddListener(this, owner, target => OnShieldUnit(target));
        OnActivate();
    }

    public virtual void OnDeactivate(ObjAIBase owner)
    {
        //TODO: Next MR will move this into CScript/CScriptBase to do it auto
        ApiEventManager.RemoveAllListenersForOwner(this);
        OnDeactivate();
        Cleanup();
    }
}
