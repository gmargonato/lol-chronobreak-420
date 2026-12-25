// Patch 4.20 Tear of the Goddess line, Catalyst line, stacking items, Hex Cores and Abyssal Scepter.
using System;
using System.Runtime.CompilerServices;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.Inventory;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace ItemPassives
{
    static class TearLine
    {
        public const int Tear = 3070;
        public const int Archangel = 3003;
        public const int Manamune = 3004;
        public const int Seraph = 3040;
        public const int Muramana = 3042;
        public const float Cap = 750;

        public static bool UsesMana(AttackableUnit unit) =>
            unit.Stats.PrimaryAbilityResourceType == PrimaryAbilityResourceType.MANA;

        // The live pool of each champion; scripts cannot read a buff instance back from the unit.
        public static readonly ConditionalWeakTable<AttackableUnit, Buffs.TearOfTheGoddessTrack> Pools = new();

        public static Buffs.TearOfTheGoddessTrack? Pool(ObjAIBase owner) =>
            Pools.TryGetValue(owner, out var pool) ? pool : null;
    }

    /// <summary>
    /// "Mana Charge". The bonus mana lives in a buff, so it survives the upgrades; the buff also transforms the item
    /// and drops the mana once no charging item is left.
    /// </summary>
    public abstract class ManaChargeItem : ItemScript
    {
        private (float, float, int) _shown = (-1, -1, -1);

        protected abstract float Strength { get; }
        protected abstract float ManaPerProc { get; }

        /// <summary>Second tooltip value: the stat gained from maximum mana.</summary>
        protected virtual float BonusStat => 0;

        public override IReadOnlyDictionary<string, float> UniquePassives =>
            new Dictionary<string, float> { ["Mana Charge"] = Strength };

        // Building the item takes the mana of its parts away for a moment; that is not spending it.
        public override void OnActivate() => TearLine.Pool(owner)?.NoteCast();

        protected void Charge()
        {
            if (TearLine.UsesMana(owner) && IsUniqueActive("Mana Charge"))
            {
                TearLine.Pool(owner)?.Charge(ManaPerProc);
            }
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spell.Slot is >= 0 and <= 3)
            {
                TearLine.Pool(owner)?.NoteCast();
                Charge();
            }
        }

        public override void OnUpdateActions()
        {
            if (!TearLine.UsesMana(owner))
            {
                return;
            }
            // Buffs cannot be added to the dead, so this also covers an item bought while dead.
            if (TearLine.Pool(owner) == null)
            {
                AddBuff(owner, owner, new Buffs.TearOfTheGoddessTrack(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING,
                    BuffType.INTERNAL);
            }
            var pool = TearLine.Pool(owner);
            if (pool == null)
            {
                return;
            }
            // Mana spent without a cast (toggles, channels).
            if (IsUniqueActive("Mana Charge") && pool.SpentMana())
            {
                Charge();
            }

            var values = (pool.Mana, MathF.Round(BonusStat), slot);
            if (values != _shown)
            {
                _shown = values;
                SetSpellToolTipVar(values.Item1, 1, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
                SetSpellToolTipVar(values.Item2, 2, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            }
        }
    }

    // Tear of the Goddess
    public class ItemID_3070 : ManaChargeItem
    {
        private float _lastPassive;

        protected override float Strength => 1;
        protected override float ManaPerProc => Effect(1);

        public override void OnUpdateActions()
        {
            base.OnUpdateActions();
            if (ExecutePeriodically(Effect(4), ref _lastPassive, false) && IsUniqueActive("Mana Charge"))
            {
                TearLine.Pool(owner)?.Gain(Effect(3));
            }
        }
    }

    // Archangel's Staff
    public class ItemID_3003 : ManaChargeItem
    {
        private float _maxMana;

        protected override float Strength => 3;
        protected override float ManaPerProc => Effect(2);
        protected override float BonusStat => _maxMana * Effect(1);

        public override IReadOnlyDictionary<string, float> UniquePassives =>
            new Dictionary<string, float> { ["Mana Charge"] = Strength, ["Insight"] = 1 };

        public override void OnUpdateStats()
        {
            if (IsUniqueActive("Insight"))
            {
                IncFlatMagicDamageMod(owner, BonusStat);
            }
        }

        public override void OnUpdateActions()
        {
            _maxMana = GetMaxPAR(owner, PrimaryAbilityResourceType.MANA);
            base.OnUpdateActions();
        }
    }

    // Manamune
    public class ItemID_3004 : ManaChargeItem
    {
        private float _maxMana;

        protected override float Strength => 2;
        protected override float ManaPerProc => Effect(2);
        protected override float BonusStat => _maxMana * Effect(1);

        public override IReadOnlyDictionary<string, float> UniquePassives =>
            new Dictionary<string, float> { ["Mana Charge"] = Strength, ["Awe"] = 1 };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (hitResult != HitResult.HIT_Dodge && hitResult != HitResult.HIT_Miss && target is not Minion { IsWard: true })
            {
                Charge();
            }
        }

        public override void OnUpdateStats()
        {
            if (IsUniqueActive("Awe"))
            {
                IncFlatPhysicalDamageMod(owner, BonusStat);
            }
        }

        public override void OnUpdateActions()
        {
            _maxMana = GetMaxPAR(owner, PrimaryAbilityResourceType.MANA);
            base.OnUpdateActions();
        }
    }

    // Seraph's Embrace (its 750 charged mana are part of the item data)
    public class ItemID_3040 : ItemScript
    {
        private float _bonus;
        private (float, int) _shown;

        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["Insight"] = 2 };

        public override void OnUpdateStats()
        {
            if (IsUniqueActive("Insight"))
            {
                IncFlatMagicDamageMod(owner, _bonus);
            }
        }

        public override void OnUpdateActions()
        {
            _bonus = GetMaxPAR(owner, PrimaryAbilityResourceType.MANA) * Effect(1);
            var values = (MathF.Round(_bonus), slot);
            if (values != _shown)
            {
                _shown = values;
                SetSpellToolTipVar(values.Item1, 2, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            }
        }
    }

    // Muramana
    public class ItemID_3042 : ItemScript
    {
        // Not in the item data; from the tooltip.
        private const float AweRatio = 0.02f;
        private const float ManaSpent = 0.03f;
        private const float DamagePerMana = 2;

        private float _bonus;
        private (float, float, int) _shown;
        private readonly Dictionary<uint, float> _lastHit = new();

        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["Awe"] = 2 };

        public override void OnUpdateStats()
        {
            if (IsUniqueActive("Awe"))
            {
                IncFlatPhysicalDamageMod(owner, _bonus);
            }
        }

        public override void OnUpdateActions()
        {
            _bonus = GetMaxPAR(owner, PrimaryAbilityResourceType.MANA) * AweRatio;
            var values = (MathF.Round(GetPAR(owner, PrimaryAbilityResourceType.MANA) * ManaSpent * DamagePerMana),
                MathF.Round(_bonus), slot);
            if (values != _shown)
            {
                _shown = values;
                SetSpellToolTipVar(values.Item1, 1, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
                SetSpellToolTipVar(values.Item2, 2, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (hitResult != HitResult.HIT_Dodge && hitResult != HitResult.HIT_Miss)
            {
                Shock(target);
            }
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            if (damageSource == DamageSource.DAMAGE_SOURCE_SPELL)
            {
                Shock(target);
            }
        }

        private void Shock(AttackableUnit target)
        {
            if (!HasBuff(owner, nameof(Buffs.Muramana)) || target.Stats.IsDead
                || target is not ObjAIBase or BaseTurret or Minion { IsWard: true })
            {
                return;
            }
            // A spell that also applies on-hit effects reaches here twice in the same tick.
            float now = GetGameTime();
            if (_lastHit.TryGetValue(target.NetId, out float last) && last == now)
            {
                return;
            }
            _lastHit[target.NetId] = now;

            float mana = GetPAR(owner, PrimaryAbilityResourceType.MANA) * ManaSpent;
            if (mana <= 0)
            {
                return;
            }
            IncPAR(owner, -mana, PrimaryAbilityResourceType.MANA);
            ApplyDamage(owner, target, mana * DamagePerMana, DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, owner);
        }

        public override void OnDeactivate()
        {
            SpellBuffClear(owner, nameof(Buffs.Muramana));
        }
    }

    /// <summary>"Valor's Reward", shared with the other items that carry it.</summary>
    public abstract class ValorsRewardItem : ItemScript
    {
        protected abstract float Health { get; }
        protected abstract float Mana { get; }
        protected abstract float Duration { get; }

        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["Valor's Reward"] = 1 };

        public override void OnLevelUp()
        {
            if (IsUniqueActive("Valor's Reward"))
            {
                AddBuff(owner, owner, new Buffs.CatalystHeal(Health, Mana, Duration), 18, 1, Duration,
                    BuffAddType.STACKS_AND_OVERLAPS, BuffType.HEAL);
            }
        }
    }

    // Catalyst the Protector
    public class ItemID_3010 : ValorsRewardItem
    {
        protected override float Health => Effect(1);
        protected override float Mana => Effect(2);
        protected override float Duration => Effect(3);
    }

    // Rod of Ages
    public class ItemID_3027 : ValorsRewardItem
    {
        // Each copy charges on its own.
        private readonly Dictionary<Item, float> _bought = new();
        private int _stacks;
        private int _shownStacks = -1;
        private int _shownSlot = -1;
        private float _healthToFill;
        private float _maxHealthBefore;

        protected override float Health => Effect(6);
        protected override float Mana => Effect(7);
        protected override float Duration => Effect(8);

        public override void OnUpdateStats()
        {
            IncFlatHPPoolMod(owner, _stacks * Effect(1));
            IncFlatPARPoolMod(owner, _stacks * Effect(2), PrimaryAbilityResourceType.MANA);
            IncFlatMagicDamageMod(owner, _stacks * Effect(3));
        }

        public override void OnUpdateActions()
        {
            float now = GetGameTime();
            int stacks = 0;
            foreach (var item in owner.ItemInventory.GetBaseItems())
            {
                if (item?.ItemData.Id != ItemId)
                {
                    continue;
                }
                if (!_bought.TryGetValue(item, out float bought))
                {
                    _bought[item] = bought = now;
                }
                // Effect4 stacks a minute, up to Effect5.
                stacks += (int)Math.Min((now - bought) / 60 * Effect(4), Effect(5));
            }

            // A new stack also fills the health and mana it adds, once the higher maximum is there.
            if (_healthToFill > 0 && _maxHealthBefore < owner.Stats.HealthPoints.Total)
            {
                IncHealth(owner, _healthToFill, owner);
                _healthToFill = 0;
            }
            if (stacks > _stacks && !owner.Stats.IsDead)
            {
                SpellEffectCreate(out _, out _, "RodofAges_itm.troy", bindObject: owner);
                _healthToFill = (stacks - _stacks) * Effect(1);
                _maxHealthBefore = owner.Stats.HealthPoints.Total;
                if (TearLine.UsesMana(owner))
                {
                    owner.Stats.CurrentMana += (stacks - _stacks) * Effect(2);
                }
            }
            _stacks = stacks;

            if (_stacks != _shownStacks || slot != _shownSlot)
            {
                _shownStacks = _stacks;
                _shownSlot = slot;
                for (int i = 1; i <= 3; i++)
                {
                    SetSpellToolTipVar(_stacks * Effect(i), i, slot, SpellSlotType.InventorySlots,
                        SpellbookType.SPELLBOOK_CHAMPION, owner);
                }
            }
        }
    }

    // Mejai's Soulstealer (no numbers in the item data; from the tooltip)
    public class ItemID_3041 : ItemScript
    {
        private const int StartStacks = 5;
        private const int MaxStacks = 20;
        private const float AbilityPowerPerStack = 8;
        private const float CooldownReduction = 0.15f;

        private int _stacks;
        private bool _started;

        public override void OnUpdateStats()
        {
            IncFlatMagicDamageMod(owner, _stacks * AbilityPowerPerStack);
            if (_stacks >= MaxStacks)
            {
                IncPercentCooldownMod(owner, -CooldownReduction);
            }
        }

        public override void OnUpdateActions()
        {
            if (owner.Stats.IsDead)
            {
                return;
            }
            bool marked = HasBuff(owner, nameof(Buffs.MejaisCheck));
            if (!_started && !marked)
            {
                SetStacks(_stacks + StartStacks);
            }
            _started = true;
            // The marker stays for the whole game, so the starting stacks are given once. It is only set after
            // leaving the shop: until then the purchase can be undone.
            if (!marked && owner is not Champion { ShopEnabled: true })
            {
                AddBuff(owner, owner, new Buffs.MejaisCheck(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL);
            }
        }

        // Champion takedowns only.
        public override void OnKill(AttackableUnit target)
        {
            if (target is Champion)
            {
                SetStacks(_stacks + 2);
            }
        }

        public override void OnAssist(ObjAIBase attacker, AttackableUnit target)
        {
            if (target is Champion)
            {
                SetStacks(_stacks + 1);
            }
        }

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie) => SetStacks(_stacks - _stacks / 2);

        public override void OnDeactivate()
        {
            SpellBuffClear(owner, nameof(Buffs.MejaisStats));
        }

        private void SetStacks(int stacks)
        {
            _stacks = Math.Min(stacks, MaxStacks);
            if (_stacks > 0)
            {
                AddBuff(owner, owner, new Buffs.MejaisStats(), MaxStacks, _stacks, 25000, BuffAddType.REPLACE_EXISTING,
                    BuffType.COUNTER);
            }
            else
            {
                SpellBuffClear(owner, nameof(Buffs.MejaisStats));
            }
        }
    }

    // Seeker's Armguard
    public class ItemID_3191 : ItemScript
    {
        private int _stacks;
        private (int, int) _shown = (-1, -1);

        public override void OnUpdateStats()
        {
            float bonus = _stacks * Effect(1);
            IncFlatArmorMod(owner, bonus);
            IncFlatMagicDamageMod(owner, bonus);
        }

        public override void OnUpdateActions()
        {
            var values = (_stacks, slot);
            if (values != _shown)
            {
                _shown = values;
                for (int i = 1; i <= 2; i++)
                {
                    SetSpellToolTipVar(_stacks * Effect(1), i, slot, SpellSlotType.InventorySlots,
                        SpellbookType.SPELLBOOK_CHAMPION, owner);
                }
            }
        }

        public override void OnKill(AttackableUnit target) => _stacks = (int)Math.Min(_stacks + 1, Effect(2));
    }

    /// <summary>
    /// Viktor's Hex Cores. The ability upgrades are read from the inventory by his spells; this adds the ability power
    /// per level.
    /// </summary>
    public abstract class HexCoreItem : ItemScript
    {
        private (float, int) _shown;

        /// <summary>FlatMagicDamageMod of the item data, which scripts cannot read.</summary>
        protected abstract float FlatAbilityPower { get; }

        private float PerLevelBonus => Effect(1) * GetLevel(owner);

        public override void OnUpdateStats() => IncFlatMagicDamageMod(owner, PerLevelBonus);

        public override void OnUpdateActions()
        {
            var values = (FlatAbilityPower + PerLevelBonus, slot);
            if (values != _shown)
            {
                _shown = values;
                SetSpellToolTipVar(values.Item1, 1, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            }
        }
    }

    public class ItemID_3196 : HexCoreItem
    {
        protected override float FlatAbilityPower => 20;
    }

    public class ItemID_3197 : HexCoreItem
    {
        protected override float FlatAbilityPower => 40;
    }

    public class ItemID_3198 : HexCoreItem
    {
        protected override float FlatAbilityPower => 60;
    }

    // Abyssal Scepter
    public class ItemID_3001 : ItemScript
    {
        // EffectRadius of the item data.
        private const float Radius = 700;
        private float _lastTick;

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.25f, ref _lastTick, true) || owner.Stats.IsDead)
            {
                return;
            }
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, Radius, SpellDataFlags.AffectEnemies
                | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes))
            {
                // One buff name whoever carries it, so two sceptres do not stack.
                AddBuff(owner, unit, new Buffs.AbyssalScepterAura(Effect(1)), 1, 1, 0.5f, BuffAddType.RENEW_EXISTING,
                    BuffType.AURA);
            }
        }
    }
}

namespace Spells
{
    // Seraph's Embrace active
    public class ItemSeraphsEmbrace : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CooldownIsAffectedByCDR = false,
        };

        // The spell data says 60, the tooltip 120.
        public override float AdjustCooldown() => 120;

        public override void SelfExecute()
        {
            float consumed = GetPAR(owner, PrimaryAbilityResourceType.MANA) * 0.2f;
            IncPAR(owner, -consumed, PrimaryAbilityResourceType.MANA);
            AddBuff(owner, owner, new Buffs.ItemSeraphsEmbrace(150 + consumed), 1, 1, 3, BuffAddType.REPLACE_EXISTING,
                BuffType.COMBAT_ENCHANCER);
        }
    }

    // Muramana toggle
    public class Muramana : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CooldownIsAffectedByCDR = false,
        };

        public override void SelfExecute()
        {
            if (HasBuff(owner, nameof(Buffs.Muramana)))
            {
                SpellBuffClear(owner, nameof(Buffs.Muramana));
                return;
            }
            SpellEffectCreate(out _, out _, "ItemMuramana_Activate.troy", bindObject: owner);
            AddBuff(owner, owner, new Buffs.Muramana(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER);
        }
    }
}

namespace Buffs
{
    /// <summary>The bonus mana of the Tear line.</summary>
    public class TearOfTheGoddessTrack : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private const float Window = 8;
        private const int ProcsPerWindow = 2;

        private readonly Queue<float> _procs = new();
        private float _lastCast = float.MinValue;
        private float _lastMana;
        private float _lastMaxMana;

        public float Mana { get; private set; }

        public override void OnActivate() => ItemPassives.TearLine.Pools.AddOrUpdate(owner, this);

        public override void OnDeactivate(bool expired)
        {
            if (ItemPassives.TearLine.Pool((ObjAIBase)owner) == this)
            {
                ItemPassives.TearLine.Pools.Remove(owner);
            }
        }

        public void Gain(float mana)
        {
            float gained = Math.Min(mana, ItemPassives.TearLine.Cap - Mana);
            Mana += gained;
            if (!owner.Stats.IsDead)
            {
                owner.Stats.CurrentMana += gained;
            }
        }

        public void Charge(float mana)
        {
            float now = GetGameTime();
            while (_procs.Count > 0 && now - _procs.Peek() >= Window)
            {
                _procs.Dequeue();
            }
            if (_procs.Count >= ProcsPerWindow || Mana >= ItemPassives.TearLine.Cap)
            {
                return;
            }
            _procs.Enqueue(now);
            SpellEffectCreate(out _, out _, "TearoftheGoddess_itm.troy", bindObject: owner);
            Gain(mana);
        }

        public void NoteCast()
        {
            _lastCast = GetGameTime();
            _lastMana = owner.Stats.CurrentMana;
        }

        /// <summary>Whether mana went down since the last call for another reason than a cast.</summary>
        public bool SpentMana()
        {
            float mana = owner.Stats.CurrentMana;
            // A lower maximum (an item sold or built into another) also takes mana away, without spending it.
            float maxMana = owner.Stats.ManaPoints.Total;
            bool spent = !owner.Stats.IsDead && mana < _lastMana - 1 && maxMana >= _lastMaxMana
                && GetGameTime() - _lastCast > 0.5f;
            _lastMana = mana;
            _lastMaxMana = maxMana;
            return spent;
        }

        private bool _hasItem = true;

        public override void OnUpdateStats()
        {
            if (_hasItem)
            {
                IncFlatPARPoolMod(owner, Mana, PrimaryAbilityResourceType.MANA);
            }
        }

        public override void OnUpdateActions()
        {
            var unit = (ObjAIBase)owner;
            var inventory = unit.ItemInventory;
            var items = inventory.GetBaseItems();
            _hasItem = items.Any(i => i?.ItemData.Id is ItemPassives.TearLine.Tear or ItemPassives.TearLine.Archangel
                or ItemPassives.TearLine.Manamune);
            if (!_hasItem)
            {
                // While in the shop the sale can still be undone.
                if (unit is not Champion { ShopEnabled: true })
                {
                    Drop();
                }
                return;
            }
            if (Mana < ItemPassives.TearLine.Cap)
            {
                return;
            }
            // Done here and not in the item script: the item scripts cannot be replaced while they are being run.
            for (byte i = 0; i < items.Length; i++)
            {
                int upgrade = items[i]?.ItemData.Id switch
                {
                    ItemPassives.TearLine.Archangel => ItemPassives.TearLine.Seraph,
                    ItemPassives.TearLine.Manamune => ItemPassives.TearLine.Muramana,
                    _ => 0,
                };
                if (upgrade == 0)
                {
                    continue;
                }
                // The upgraded item holds the 750 mana itself; the swap must not give or take current mana.
                float current = unit.Stats.CurrentMana;
                inventory.RemoveItem(i);
                var item = inventory.SetItemToSlot(GetItemData(upgrade), i);
                ApiHandlers.PacketNotifier.NotifyBuyItem(unit, item);
                unit.Stats.CurrentMana = current;
                // Undoing an older purchase would bring the old item back.
                inventory.ClearUndoHistory();
                Drop();
                return;
            }
        }

        private void Drop()
        {
            Mana = 0;
            ItemPassives.TearLine.Pools.Remove(owner);
            SpellBuffRemoveCurrent(owner);
        }
    }

    // Mana Shield
    public class ItemSeraphsEmbrace : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "SeraphsEmbrace_shield.troy" },
            BuffName = "ItemSeraphsEmbrace",
            BuffTextureName = "3040_Seraphs_Embrace.dds",
        };

        private readonly float _amount;
        private Shield? _shield;

        public ItemSeraphsEmbrace(float amount = 0) => _amount = amount;

        public override void OnActivate() => _shield = AddShield((ObjAIBase)owner, owner, _amount, true, true);

        public override void OnDeactivate(bool expired)
        {
            if (_shield != null)
            {
                RemoveShield(owner, _shield);
            }
        }

        public override void OnUpdateActions()
        {
            if (_shield != null && _shield.IsConsumed())
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class Muramana : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "ItemMuramana.troy" },
            BuffName = "Muramana",
            BuffTextureName = "3042_Muramana.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class CatalystHeal : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "env_manaheal.troy" },
            BuffName = "CatalystHeal",
            BuffTextureName = "3010_Catalyst_the_Protector.dds",
        };

        private readonly float _health;
        private readonly float _mana;
        private readonly float _ticks;
        private int _done;
        private float _lastTick;

        public CatalystHeal(float health = 0, float mana = 0, float duration = 1)
        {
            _health = health;
            _mana = mana;
            _ticks = duration;
        }

        public override void OnUpdateActions()
        {
            // One tick a second, the first at once, so that none is lost when the buff expires.
            if (_done < _ticks && ExecutePeriodically(1, ref _lastTick, true))
            {
                _done++;
                IncHealth(owner, _health / _ticks, owner);
                IncPAR(owner, _mana / _ticks, PrimaryAbilityResourceType.MANA);
            }
        }
    }

    // Shown for the stack count; the item gives the stats.
    public class MejaisStats : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MejaisStats",
            BuffTextureName = "3041_Mejais_Soulstealer.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class MejaisCheck : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class AbyssalScepterAura : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AbyssalScepterAura",
            BuffTextureName = "3001_Abyssal_Scepter.dds",
        };

        private readonly float _magicResist;

        public AbyssalScepterAura(float magicResist = 0) => _magicResist = magicResist;

        public override void OnUpdateStats() => IncFlatSpellBlockMod(owner, _magicResist);
    }
}
