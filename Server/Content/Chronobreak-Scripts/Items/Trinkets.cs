using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.Scripting.CSharp;

// 4.20 trinkets (Warding Totem, Greater Vision Totem/Stealth Totem lvl2+3, Oracle's Lens line, Farsight Alteration).
// All trinket behaviour in 4.20 is implemented by the item's active SpellName (TrinketTotemLvl1/2/3,
// TrinketSweeperLvl1/2/3, TrinketOrbLvl1/2/3 -> see Content/CBProject-Converted/Spells/TrinketActives.cs and
// WardPlacement.cs). None of these items has an on-equip/on-proc passive in 4.20 (no stat mods, no triggered
// effect while just sitting in the trinket slot), so ItemPassives for them are intentionally empty. These
// classes exist purely to stop the "Could not find script: ItemPassives.ItemID_<id>" warning that the engine
// logs for every trinket on pickup (see ItemInventory.AddTrinketItem), since they otherwise have no script at all.
namespace ItemPassives
{
    // 3340 - Warding Totem (starting trinket)
    public class ItemID_3340 : ItemScript
    {
    }

    // 3341 - Sweeper Totem / Oracle's Lens line, level 1 (reveals stealthed wards/traps)
    public class ItemID_3341 : ItemScript
    {
    }

    // 3342 - Farsight Alteration (long range reveal)
    public class ItemID_3342 : ItemScript
    {
    }

    // 3345 - Warding Totem's old "Promote"/instant-revive trinket variant (OdinTrinketRevive active)
    public class ItemID_3345 : ItemScript
    {
    }

    // 3361 - Greater Stealth Totem / Sightstone-line trinket upgrade, level 3 (TrinketTotemLvl3)
    public class ItemID_3361 : ItemScript
    {
    }

    // 3362 - alternate level-3 stealth totem upgrade (TrinketTotemLvl3B)
    public class ItemID_3362 : ItemScript
    {
    }

    // 3363 - Oracle's Lens line, level 3 (TrinketOrbLvl3)
    public class ItemID_3363 : ItemScript
    {
    }

    // 3364 - Sweeper Totem, level 3 (TrinketSweeperLvl3)
    public class ItemID_3364 : ItemScript
    {
    }
}
