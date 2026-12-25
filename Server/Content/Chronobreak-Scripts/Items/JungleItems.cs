using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using Chronobreak.GameServer.GameObjects.SpellNS;

// 4.20 jungle items: Hunter's Machete, the four Smite items and their four enchantments each.
namespace ItemPassives
{
    public enum JungleEnchant
    {
        None,
        Warrior,
        Magus,
        Juggernaut,
        Devourer
    }

    public static class JungleItemRules
    {
        public const string Smite = "SummonerSmite";

        /// <summary>The Smite spell an item turns Smite into, or null for items that leave it alone.</summary>
        private static string? SmiteOfItem(int itemId) => itemId switch
        {
            >= 3706 and <= 3710 => nameof(Spells.S5_SummonerSmitePlayerGanker),
            >= 3714 and <= 3718 => nameof(Spells.S5_SummonerSmiteDuel),
            3711 or (>= 3719 and <= 3722) => nameof(Spells.S5_SummonerSmiteQuick),
            3713 or (>= 3723 and <= 3726) => nameof(Spells.ItemSmiteAoE),
            _ => null
        };

        /// <summary>Puts the Smite that matches the inventory in the summoner slot, keeping its cooldown.</summary>
        public static void SyncSmite(ObjAIBase owner)
        {
            string wanted = owner.ItemInventory.GetBaseItems()
                .Select(item => item == null ? null : SmiteOfItem(item.ItemData.Id))
                .FirstOrDefault(name => name != null) ?? Smite;
            for (int i = 0; i < 2; i++)
            {
                int index = (int)SpellSlotType.SummonerSpellSlots + i;
                Spell? current = owner.Spells[index];
                if (current == null || current.SpellName == wanted || !SummonerSpellValues.IsSmite(current.SpellName))
                {
                    continue;
                }
                float cooldown = current.CurrentCooldown;
                SetSpell(owner, i, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, wanted);
                if (cooldown > 0)
                {
                    owner.Spells[index].SetCooldown(cooldown);
                }
            }
        }

        public static bool IsLargeMonster(AttackableUnit unit) =>
            unit is NeutralMinion && (unit.CharData.UnitTags & (UnitTag.Monster_Large | UnitTag.Monster_Epic)) != 0;
    }

    /// <summary>
    /// "Passive - Jungler" (burn on monsters, regen while fighting them), the Smite upgrade of the item line and the
    /// enchantment. Enchantment stats are only in the tooltips, not in the item data.
    /// </summary>
    public abstract class JungleItem(JungleEnchant enchant) : ItemScript
    {
        private const float CombatDuration = 3f;
        private const float BurnDuration = 2f;
        private const float DevourerBaseDamage = 40f;

        private float lastMonsterCombat = float.NegativeInfinity;
        private int devoured;
        private Buffs.Enchantment_Slayer_Stacks? devourBuff;

        public override float UniqueTenacity => enchant == JungleEnchant.Juggernaut ? 0.35f : 0f;

        public override void OnActivate()
        {
            JungleItemRules.SyncSmite(owner);
        }

        public override void OnUpdateActions()
        {
            // Added here because no buff can be added while the item is bought during death.
            if (enchant == JungleEnchant.Devourer && !owner.Stats.IsDead
                && !HasBuff(owner, nameof(Buffs.Enchantment_Slayer_Stacks)))
            {
                devourBuff = new Buffs.Enchantment_Slayer_Stacks();
                AddBuff(owner, owner, devourBuff, 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.AURA);
                devourBuff.Show(DevourerBaseDamage + devoured);
            }
        }

        public override void OnDeactivate()
        {
            JungleItemRules.SyncSmite(owner);
            if (devourBuff != null)
            {
                SpellBuffRemove(owner, nameof(Buffs.Enchantment_Slayer_Stacks), owner);
            }
        }

        public override void OnUpdateStats()
        {
            if (GetGameTime() - lastMonsterCombat < CombatDuration)
            {
                IncFlatHPRegenMod(owner, Effect(2));
                IncFlatPARRegenMod(owner, Effect(3));
            }

            switch (enchant)
            {
                case JungleEnchant.Warrior:
                    IncFlatPhysicalDamageMod(owner, 45);
                    IncPercentCooldownMod(owner, -0.1f);
                    IncFlatArmorPenetrationMod(owner, 10);
                    break;
                case JungleEnchant.Magus:
                    IncFlatMagicDamageMod(owner, 80);
                    IncPercentCooldownMod(owner, -0.2f);
                    break;
                case JungleEnchant.Juggernaut:
                    IncFlatHPPoolMod(owner, 500);
                    IncPercentCooldownMod(owner, -0.1f);
                    break;
                case JungleEnchant.Devourer:
                    IncPercentAttackSpeedMod(owner, 0.5f);
                    break;
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss
                || target is not ObjAIBase || target is BaseTurret || target is Minion { IsWard: true })
            {
                return;
            }
            if (target is NeutralMinion)
            {
                AddBuff(owner, target, new Buffs.ItemMonsterBurn(Effect(1), BurnDuration), 1, 1, BurnDuration,
                    BuffAddType.RENEW_EXISTING, BuffType.DAMAGE, 0, true, false, true);
            }
            if (enchant == JungleEnchant.Devourer)
            {
                ApplyDamage(owner, target, DevourerBaseDamage + devoured, DamageType.DAMAGE_TYPE_MAGICAL,
                    DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, owner);
            }
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            if (target is NeutralMinion)
            {
                lastMonsterCombat = GetGameTime();
            }
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            if (attacker is NeutralMinion)
            {
                lastMonsterCombat = GetGameTime();
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            if (JungleItemRules.IsLargeMonster(target))
            {
                Devour(1);
            }
            else if (target is Champion)
            {
                Devour(2);
            }
        }

        public override void OnAssist(ObjAIBase attacker, AttackableUnit target)
        {
            if (target is Champion)
            {
                Devour(2);
            }
        }

        private void Devour(int amount)
        {
            if (enchant != JungleEnchant.Devourer)
            {
                return;
            }
            devoured += amount;
            devourBuff?.Show(DevourerBaseDamage + devoured);
        }
    }

    public class ItemID_1039() : JungleItem(JungleEnchant.None);

    // Stalker's Blade (Chilling Smite)
    public class ItemID_3706() : JungleItem(JungleEnchant.None);
    public class ItemID_3707() : JungleItem(JungleEnchant.Warrior);
    public class ItemID_3708() : JungleItem(JungleEnchant.Magus);
    public class ItemID_3709() : JungleItem(JungleEnchant.Juggernaut);
    public class ItemID_3710() : JungleItem(JungleEnchant.Devourer);

    // Skirmisher's Sabre (Challenging Smite)
    public class ItemID_3715() : JungleItem(JungleEnchant.None);
    public class ItemID_3714() : JungleItem(JungleEnchant.Warrior);
    public class ItemID_3716() : JungleItem(JungleEnchant.Magus);
    public class ItemID_3717() : JungleItem(JungleEnchant.Juggernaut);
    public class ItemID_3718() : JungleItem(JungleEnchant.Devourer);

    /// <summary>Poacher's Knife line (Scavenging Smite): its tooltip counts the gold harvested.</summary>
    public abstract class PoacherItem(JungleEnchant enchant) : JungleItem(enchant)
    {
        private float shownGold = -1;

        public override void OnUpdateActions()
        {
            base.OnUpdateActions();
            float gold = GetBuffStackCount(owner, nameof(Buffs.ItemPoachersKnifeHarvest))
                * Spells.S5_SummonerSmiteQuick.BonusGold;
            if (gold != shownGold)
            {
                shownGold = gold;
                SetSpellToolTipVar(gold, 1, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            }
        }
    }

    public class ItemID_3711() : PoacherItem(JungleEnchant.None);
    public class ItemID_3719() : PoacherItem(JungleEnchant.Warrior);
    public class ItemID_3720() : PoacherItem(JungleEnchant.Magus);
    public class ItemID_3721() : PoacherItem(JungleEnchant.Juggernaut);
    public class ItemID_3722() : PoacherItem(JungleEnchant.Devourer);

    // Ranger's Trailblazer (Blasting Smite)
    public class ItemID_3713() : JungleItem(JungleEnchant.None);
    public class ItemID_3723() : JungleItem(JungleEnchant.Warrior);
    public class ItemID_3724() : JungleItem(JungleEnchant.Magus);
    public class ItemID_3725() : JungleItem(JungleEnchant.Juggernaut);
    public class ItemID_3726() : JungleItem(JungleEnchant.Devourer);
}

namespace Buffs
{
    /// <summary>Damage split in ticks every half second; renewing it keeps the tick timer running.</summary>
    public abstract class ItemDamageOverTime(DamageType damageType, float total, float duration) : BuffScript
    {
        private const float TickInterval = 0.5f;
        private float lastTick;

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(TickInterval, ref lastTick, true))
            {
                ApplyDamage(attacker, owner, total * TickInterval / duration, damageType,
                    DamageSource.DAMAGE_SOURCE_PERIODIC, 1, 0, 0, false, false, attacker);
            }
        }
    }

    public class ItemMonsterBurn(float total, float duration)
        : ItemDamageOverTime(DamageType.DAMAGE_TYPE_MAGICAL, total, duration);

    public class Enchantment_Slayer_Stacks : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Enchantment_Slayer_Stacks",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public void Show(float damage)
        {
            if (_buff != null)
            {
                SetBuffToolTipVar(1, damage);
            }
        }
    }
}
