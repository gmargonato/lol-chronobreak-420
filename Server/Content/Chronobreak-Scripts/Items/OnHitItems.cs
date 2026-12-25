using System;
using System.Runtime.CompilerServices;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using Chronobreak.GameServer.GameObjects.SpellNS;

namespace ItemPassives
{
    internal static class OnHit
    {
        /// <summary>A basic attack (or Runaan bolt) that connects.</summary>
        public static bool Landed(DamageSource source, HitResult hitResult) =>
            source == DamageSource.DAMAGE_SOURCE_ATTACK &&
            hitResult != HitResult.HIT_Dodge && hitResult != HitResult.HIT_Miss;

        /// <summary>Units that on-hit and splash effects work on: no buildings, turrets or wards.</summary>
        public static bool Affects(AttackableUnit target) =>
            target is ObjAIBase && target is not BaseTurret && target is not Minion { IsWard: true };

        public static void Damage(ObjAIBase owner, AttackableUnit target, float amount, DamageType type,
            DamageSource source = DamageSource.DAMAGE_SOURCE_PROC, DamageResultType result = DamageResultType.RESULT_NORMAL)
        {
            target.TakeDamage(owner, amount, type, source, result);
        }
    }

    internal static class Cleave
    {
        // CastRadius of ItemTiamatCleave.ini, also used for the splash of the passive.
        public const float Radius = 325f;

        /// <summary>Splash damage around a point, from maxRatio of total AD at the centre to minRatio at the edge.</summary>
        public static void Splash(ObjAIBase owner, Vector3 center, AttackableUnit excluded, float minRatio, float maxRatio,
            DamageSource source, bool lifeSteal)
        {
            var units = GetUnitsInArea(owner, center, Radius, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral
                | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes).ToList();
            foreach (var unit in units)
            {
                if (unit == excluded || !OnHit.Affects(unit) || unit.Status.HasFlag(StatusFlags.Invulnerable))
                {
                    continue;
                }
                float closeness = 1 - Math.Clamp(Vector2.Distance(unit.Position, new Vector2(center.X, center.Z)) / Radius, 0, 1);
                float amount = owner.Stats.AttackDamage.Total * (minRatio + (maxRatio - minRatio) * closeness);
                var dealt = unit.TakeDamage(owner, amount, DamageType.DAMAGE_TYPE_PHYSICAL, source, DamageResultType.RESULT_NORMAL);
                // The engine only life steals from basic attacks.
                if (lifeSteal && owner.Stats.LifeSteal.Total > 0)
                {
                    ApplyLifeSteal(owner, dealt.Damage * owner.Stats.LifeSteal.Total);
                }
            }
        }
    }

    // Infinity Edge
    public class ItemID_3031 : ItemScript
    {
        public override void OnUpdateStats() => IncFlatCritDamageMod(owner, Effect(2));
    }

    // The Black Cleaver
    public class ItemID_3071 : ItemScript
    {
        public override void OnUpdateStats()
        {
            IncPercentCooldownMod(owner, -0.1f);
            IncFlatArmorPenetrationMod(owner, Effect(1));
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            if (damageType == DamageType.DAMAGE_TYPE_PHYSICAL && target is Champion && target.Team != owner.Team)
            {
                AddBuff(owner, target, new Buffs.BlackCleaver(Effect(2)), (int)Effect(4), 1, Effect(3),
                    BuffAddType.STACKS_AND_RENEWS, BuffType.SHRED);
            }
        }
    }

    // The Bloodthirster
    public class ItemID_3072 : ItemScript
    {
        private sealed class OverhealShield : Shield
        {
            public OverhealShield(ObjAIBase owner) : base(owner, owner, true, true, 0) { }
            public void Set(float amount) => Amount = amount;
        }

        private OverhealShield? shield;
        private float lastCombat;
        private float lastDecay;

        public override void OnDeactivate() => Change(-float.MaxValue);

        public override void OnUpdateStats()
        {
            IncPercentLifeStealMod(owner, Effect(5));
            SetSpellToolTipVar(Cap(), 1, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }

        public override void OnUpdateActions()
        {
            if (shield == null)
            {
                return;
            }
            if (shield.IsConsumed())
            {
                Change(-float.MaxValue);
            }
            // Effect3: seconds out of combat before the decay. The decay speed (Effect4 of the cap per second) is assumed.
            else if (GetTime() - lastCombat >= Effect(3) && ExecutePeriodically(0.5f, ref lastDecay, false))
            {
                Change(-Cap() * Effect(4) * 0.5f);
            }
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            lastCombat = GetTime();
            // Structures give no life steal.
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || owner.Stats.IsDead || target is BaseTurret or Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }
            // This runs before the engine applies life steal, so the excess is what will not fit.
            float excess = damageAmount * owner.Stats.LifeSteal.Total
                - Math.Max(0, owner.Stats.HealthPoints.Total - owner.Stats.CurrentHealth);
            if (excess > 0)
            {
                Change(excess);
            }
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource) => lastCombat = GetTime();

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie) => Change(-float.MaxValue);

        private float Cap() => Effect(1) + (Effect(2) - Effect(1)) * Math.Clamp((GetLevel(owner) - 1) / 17f, 0, 1);

        private void Change(float delta)
        {
            float current = shield != null && owner.HasShield(shield) ? shield.Amount : 0;
            float next = Math.Clamp(current + delta, 0, Cap());
            if (next == current && next > 0)
            {
                return;
            }
            // Removing and adding again is what keeps the client's shield bar right.
            if (shield != null)
            {
                owner.RemoveShield(shield);
            }
            if (next <= 0)
            {
                shield = null;
                owner.RemoveBuff(nameof(Buffs.ItemBTOverhealTimer));
                return;
            }
            shield ??= new OverhealShield(owner);
            shield.Set(next);
            owner.AddShield(shield);
            if (!owner.HasBuff(nameof(Buffs.ItemBTOverhealTimer)))
            {
                AddBuff(owner, owner, new Buffs.ItemBTOverhealTimer(), buffType: BuffType.COMBAT_ENCHANCER);
            }
        }
    }

    public class ItemCleaveScript : ItemScript
    {
        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (IsUniqueActive("Cleave") && IsMelee(owner) && !HurricaneBolt.InFlight &&
                OnHit.Landed(damageSource, hitResult) && OnHit.Affects(target))
            {
                Cleave.Splash(owner, target.Position3D, target, Effect(1), Effect(2),
                    DamageSource.DAMAGE_SOURCE_PROC, ItemId == 3074);
            }
        }
    }

    // Tiamat
    public class ItemID_3077 : ItemCleaveScript
    {
        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["Cleave"] = 1 };
    }

    // Ravenous Hydra
    public class ItemID_3074 : ItemCleaveScript
    {
        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["Cleave"] = 2 };
    }

    /// <summary>State of the Runaan bolt that is currently hitting.</summary>
    internal static class HurricaneBolt
    {
        public static bool InFlight;
    }

    // Runaan's Hurricane
    public class ItemID_3085 : ItemScript
    {
        private const string BoltSpell = "ItemHurricaneAttack";
        // "Near the target": assumed, neither tooltip nor data give the radius.
        private const float BoltRadius = 375f;
        private readonly object attackListener = new();

        public override void OnDeactivate() => ApiEventManager.OnSpellPostCast.RemoveListener(attackListener);

        public override void OnUpdateStats() =>
            SetSpellToolTipVar(owner.Stats.AttackDamage.Total * Effect(2) / 100f, 1, slot,
                SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);

        public override void OnLaunchAttack(AttackableUnit target)
        {
            ApiEventManager.OnSpellPostCast.RemoveListener(attackListener);
            if (!IsRanged(owner) || !OnHit.Affects(target) || owner.AutoAttackSpell == null || BoltSlot() < 0)
            {
                return;
            }
            // Bolts leave with the attack itself, after the windup; a cancelled attack fires none.
            ApiEventManager.OnSpellPostCast.AddListener(attackListener, owner.AutoAttackSpell, _ => Fire(target), true);
        }

        private void Fire(AttackableUnit mainTarget)
        {
            int boltSlot = BoltSlot();
            if (boltSlot < 0)
            {
                return;
            }
            var targets = GetClosestUnitsInArea(owner, mainTarget.Position3D, BoltRadius,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions
                    | SpellDataFlags.AffectHeroes, int.MaxValue)
                .Where(u => u != mainTarget && OnHit.Affects(u) && u.IsVisibleByTeam(owner.Team) &&
                    u.Status.HasFlag(StatusFlags.Targetable))
                .Take((int)Effect(3))
                .ToList();
            foreach (var unit in targets)
            {
                owner.Spells[boltSlot].TryCast(unit, null, null, 1, true, true);
            }
        }

        /// <summary>An extra spell slot holding the bolt, taking a free one the first time.</summary>
        private int BoltSlot()
        {
            int first = (int)SpellSlotType.ExtraSlots;
            for (int i = first + 15; i >= first; i--)
            {
                if (owner.Spells[i]?.SpellName == BoltSpell)
                {
                    return i;
                }
            }
            for (int i = first + 15; i >= first; i--)
            {
                if (owner.Spells[i]?.SpellName == "BaseSpell")
                {
                    owner.SetSpell(BoltSpell, i, true);
                    owner.Spells[i].Enabled = true;
                    return i;
                }
            }
            return -1;
        }
    }

    // Statikk Shiv
    public class ItemID_3087 : ItemScript
    {
        // Charge rates and chain range are assumed: tooltip and data only give the 100 charges, damage and targets.
        private const float UnitsPerCharge = 30f;
        private const float ChargesPerAttack = 10f;
        private const float ChainRange = 500f;

        private float charges;
        private int shownCharges = -1;
        private Vector2 lastPosition;
        private Buffs.ItemStatikShankCharge? counter;

        public override void OnActivate() => lastPosition = owner.Position;

        public override void OnDeactivate() => owner.RemoveBuff(nameof(Buffs.ItemStatikShankCharge));

        public override void OnUpdateActions()
        {
            float moved = Vector2.Distance(owner.Position, lastPosition);
            lastPosition = owner.Position;
            if (owner.Stats.IsDead)
            {
                return;
            }
            // Longer jumps are teleports, not movement.
            if (moved < 200)
            {
                charges = Math.Min(Effect(1), charges + moved / UnitsPerCharge);
            }
            if (!owner.HasBuff(nameof(Buffs.ItemStatikShankCharge)))
            {
                counter = new Buffs.ItemStatikShankCharge();
                AddBuff(owner, owner, counter, buffType: BuffType.COUNTER);
                shownCharges = -1;
            }
            if ((int)charges != shownCharges)
            {
                shownCharges = (int)charges;
                counter?.Buff?.SetCounter(shownCharges);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            // Bolts do not spend or build charges: the attack that fired them does.
            if (HurricaneBolt.InFlight || !OnHit.Landed(damageSource, hitResult) || !OnHit.Affects(target))
            {
                return;
            }
            if (charges < Effect(1))
            {
                charges = Math.Min(Effect(1), charges + ChargesPerAttack);
                return;
            }
            charges = 0;

            float damage = Effect(2);
            var result = DamageResultType.RESULT_NORMAL;
            if (Random.Shared.NextDouble() < owner.Stats.CriticalChance.Total)
            {
                damage *= owner.Stats.CriticalDamage.Total;
                result = DamageResultType.RESULT_CRITICAL;
            }

            var chain = new List<AttackableUnit> { target };
            var from = target;
            while (chain.Count < (int)Effect(3))
            {
                var next = GetClosestUnitsInArea(owner, from.Position3D, ChainRange,
                        SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions
                        | SpellDataFlags.AffectHeroes, int.MaxValue)
                    .FirstOrDefault(u => !chain.Contains(u) && OnHit.Affects(u) && u.IsVisibleByTeam(owner.Team));
                if (next == null)
                {
                    break;
                }
                chain.Add(next);
                from = next;
            }
            foreach (var unit in chain)
            {
                SpellEffectCreate(out _, out _, "kennen_btl_tar.troy", bindObject: unit, targetObject: unit);
                OnHit.Damage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, result: result);
            }
        }
    }

    // Phantom Dancer
    public class ItemID_3046 : ItemScript
    {
        public override void OnDeactivate() => owner.RemoveBuff(nameof(Buffs.ItemPhantomDancer));

        // A buff cannot be added to a dead champion, so it is checked until it sticks.
        public override void OnUpdateActions()
        {
            if (!owner.Stats.IsDead && !owner.HasBuff(nameof(Buffs.ItemPhantomDancer)))
            {
                AddBuff(owner, owner, new Buffs.ItemPhantomDancer(), buffType: BuffType.INTERNAL, isHiddenOnClient: true);
            }
        }
    }

    // Wit's End
    public class ItemID_3091 : ItemScript
    {
        // Duration of the stolen magic resist is assumed: the tooltip gives none.
        private const float StealDuration = 5f;

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (!OnHit.Landed(damageSource, hitResult) || !OnHit.Affects(target))
            {
                return;
            }
            int maxStacks = (int)Effect(3);
            AddBuff(owner, target, new Buffs.WitsEnd(Effect(2)), maxStacks, 1, StealDuration,
                BuffAddType.STACKS_AND_RENEWS, BuffType.SHRED);
            AddBuff(owner, owner, new Buffs.WitsEndBuff(Effect(2)), maxStacks, 1, StealDuration,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER);
            OnHit.Damage(owner, target, Effect(1), DamageType.DAMAGE_TYPE_MAGICAL);
        }
    }

    // Blade of the Ruined King
    public class ItemID_3153 : ItemScript
    {
        private const float CurrentHealthRatio = 0.08f;
        private const float NonChampionCap = 60f;

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (!OnHit.Landed(damageSource, hitResult) || !OnHit.Affects(target))
            {
                return;
            }
            float bonus = target.Stats.CurrentHealth * CurrentHealthRatio;
            if (target is not Champion)
            {
                bonus = Math.Min(bonus, NonChampionCap);
            }
            OnHit.Damage(owner, target, bonus, DamageType.DAMAGE_TYPE_PHYSICAL);
        }
    }

    // Youmuu's Ghostblade
    public class ItemID_3142 : ItemScript
    {
        public override void OnUpdateStats() => IncFlatArmorPenetrationMod(owner, Effect(2));
    }

    // Hextech Gunblade
    public class ItemID_3146 : ItemScript
    {
        private const float CooldownRefund = 3f;

        public override void OnUpdateStats()
        {
            IncPercentSpellVampMod(owner, Effect(1));
            SetSpellToolTipVar(owner.Stats.AbilityPower.Total * 0.4f, 1, slot,
                SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (OnHit.Landed(damageSource, hitResult) && target is Champion)
            {
                Refund();
            }
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            // SPELL is single target damage; item actives are not spells.
            if (damageSource == DamageSource.DAMAGE_SOURCE_SPELL && target is Champion && !Spells.ItemActive.Dealing)
            {
                Refund();
            }
        }

        private void Refund()
        {
            var active = ItemSpell;
            if (active != null && active.CurrentCooldown > 0)
            {
                active.SetCooldown(Math.Max(0, active.CurrentCooldown - CooldownRefund));
            }
        }
    }

    // Guinsoo's Rageblade
    public class ItemID_3124 : ItemScript
    {
        private const float StackDuration = 8f;
        private const float EnrageCooldown = 30f;
        // "Until out of combat": assumed 5 seconds without dealing or taking damage.
        private const float CombatTimeout = 5f;

        private float lastCombat;
        private float enrageReady;

        public override void OnDeactivate()
        {
            owner.RemoveBuff(nameof(Buffs.RagebladeEnrage));
            SpellBuffClear(owner, nameof(Buffs.Rageblade));
        }

        public override void OnLaunchAttack(AttackableUnit target) => AddStack();

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            // Champion abilities only.
            if (spell.Slot < 4)
            {
                AddStack();
            }
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource) => lastCombat = GetTime();

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            lastCombat = GetTime();
            if (GetTime() >= enrageReady && !owner.Stats.IsDead && owner.Stats.CurrentHealth > 0 &&
                owner.Stats.CurrentHealth < owner.Stats.HealthPoints.Total * 0.5f)
            {
                enrageReady = GetTime() + EnrageCooldown;
                AddBuff(owner, owner, new Buffs.RagebladeEnrage(Effect(4), Effect(3), Effect(5)),
                    buffType: BuffType.COMBAT_ENCHANCER);
            }
        }

        public override void OnUpdateActions()
        {
            if (GetTime() - lastCombat >= CombatTimeout && owner.HasBuff(nameof(Buffs.RagebladeEnrage)))
            {
                owner.RemoveBuff(nameof(Buffs.RagebladeEnrage));
            }
        }

        private void AddStack() =>
            AddBuff(owner, owner, new Buffs.Rageblade(Effect(1) * Count, Effect(2) * Count), 8, 1, StackDuration,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER);
    }

    // Essence Reaver
    public class ItemID_3508 : ItemScript
    {
        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            float maxMana = owner.Stats.ManaPoints.Total;
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || maxMana <= 0 ||
                owner.Stats.PrimaryAbilityResourceType != PrimaryAbilityResourceType.MANA)
            {
                return;
            }
            float missing = 1 - Math.Clamp(owner.Stats.CurrentMana / maxMana, 0, 1);
            IncPAR(owner, damageAmount * (Effect(2) + (Effect(3) - Effect(2)) * missing));
        }
    }

    // Sword of the Occult
    public class ItemID_3141 : ItemScript
    {
        private const int FirstPurchaseStacks = 5;
        private static readonly ConditionalWeakTable<ObjAIBase, object> alreadyBought = new();

        private int stacks;
        private int shownStacks = -1;
        private Buffs.ItemSoTD? counter;

        public override void OnActivate()
        {
            if (!alreadyBought.TryGetValue(owner, out _))
            {
                stacks = FirstPurchaseStacks;
            }
        }

        public override void OnDeactivate() => owner.RemoveBuff(nameof(Buffs.ItemSoTD));

        public override void OnUpdateStats()
        {
            IncFlatPhysicalDamageMod(owner, stacks * Effect(1));
            if (stacks >= (int)Effect(4))
            {
                IncPercentAttackSpeedMod(owner, Effect(5));
            }
        }

        public override void OnUpdateActions()
        {
            if (owner.Stats.IsDead)
            {
                return;
            }
            // Only counts as bought after leaving the shop: until then the purchase can be undone.
            if (owner is not Champion { ShopEnabled: true })
            {
                alreadyBought.TryAdd(owner, this);
            }
            if (!owner.HasBuff(nameof(Buffs.ItemSoTD)))
            {
                counter = new Buffs.ItemSoTD();
                AddBuff(owner, owner, counter, buffType: BuffType.COUNTER);
                shownStacks = -1;
            }
            if (stacks != shownStacks)
            {
                shownStacks = stacks;
                counter?.Buff?.SetCounter(stacks);
            }
        }

        public override void OnKill(AttackableUnit target) => Gain(target, (int)Effect(2));

        public override void OnAssist(ObjAIBase attacker, AttackableUnit target) => Gain(target, (int)Effect(3));

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie) => stacks -= stacks / 2;

        private void Gain(AttackableUnit victim, int amount)
        {
            if (victim is Champion)
            {
                stacks = Math.Min((int)Effect(4), stacks + amount);
            }
        }
    }

    // Zephyr: the tenacity comes from the item data, the cooldown reduction does not.
    public class ItemID_3172 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentCooldownMod(owner, -0.1f);
    }

    // Frozen Mallet
    public class ItemID_3022 : ItemScript
    {
        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["Icy"] = 1 };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (IsUniqueActive("Icy") && OnHit.Landed(damageSource, hitResult) && OnHit.Affects(target))
            {
                AddBuff(owner, target, new Buffs.ItemSlow(IsRanged(owner) ? Effect(3) : Effect(2)), 1, 1, Effect(1),
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW);
            }
        }
    }
}

namespace Spells
{
    public class ItemHurricaneAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            IsDamagingSpell = true,
            // Part of the basic attack: no turning towards the bolt's target and no popping of spell shields.
            AutoFaceDirection = false,
            DoesntBreakShields = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            // 10 (+50% AD). Dealt as a basic attack so that on-hit effects and life steal apply; bolts do not crit.
            float damage = 10 + owner.Stats.AttackDamage.Total * 0.5f;
            var result = owner.HasBuffType(BuffType.BLIND)
                ? DamageResultType.RESULT_MISS
                : DamageResultType.RESULT_NORMAL;
            if (result == DamageResultType.RESULT_MISS)
            {
                damage = 0;
            }
            ItemPassives.HurricaneBolt.InFlight = true;
            try
            {
                target.TakeDamage(owner, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, result);
            }
            finally
            {
                ItemPassives.HurricaneBolt.InFlight = false;
            }
        }
    }
}

namespace Buffs
{
    /// <summary>A movement slow of a fixed strength; each item has its own subclass so that the client names it.</summary>
    public abstract class ItemSlowBuff : BuffScript
    {
        private readonly float amount;
        protected ItemSlowBuff(float amount) => this.amount = amount;

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, -amount);
    }

    public class ItemSlow : ItemSlowBuff
    {
        public ItemSlow(float amount = 0) : base(amount) { }
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemSlow",
            BuffTextureName = "3022_Frozen_Mallet.dds",
            AutoBuffActivateEffect = new[] { "Global_Slow_buf.troy" },
        };
    }

    public class BlackCleaver : BuffScript
    {
        private readonly float reduction;
        public BlackCleaver(float reduction = 0) => this.reduction = reduction;
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BlackCleaver",
            BuffTextureName = "3071_The_Black_Cleaver.dds",
        };

        // Once per stack.
        public override void OnUpdateStats() => IncPercentArmorMod(owner, -reduction);
    }

    public class ItemBTOverhealTimer : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemBTOverhealTimer",
            BuffTextureName = "3072_The_Bloodthirster.dds",
            AutoBuffActivateEffect = new[] { "Item_BTOverheal_Shield.troy" },
        };
    }

    public class ItemStatikShankCharge : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemStatikShankCharge",
            BuffTextureName = "3087_Statikk_Shiv.dds",
            PersistsThroughDeath = true,
        };
    }

    public class ItemPhantomDancer : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            PersistsThroughDeath = true,
        };

        // A buff status, so other ghosting effects are not switched off when this ends.
        public override void OnActivate() => Buff.SetStatusEffect(StatusFlags.Ghosted, true);
    }

    // Magic resist taken from the target, once per stack.
    public class WitsEnd : BuffScript
    {
        private readonly float amount;
        public WitsEnd(float amount = 0) => this.amount = amount;
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "WitsEnd",
            BuffTextureName = "3091_Wits_End.dds",
        };

        public override void OnUpdateStats() => IncFlatSpellBlockMod(owner, -amount);
    }

    public class WitsEndBuff : BuffScript
    {
        private readonly float amount;
        public WitsEndBuff(float amount = 0) => this.amount = amount;
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "WitsEndBuff",
            BuffTextureName = "3091_Wits_End.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatSpellBlockMod(owner, amount);
            SetBuffToolTipVar(1, amount * owner.GetBuffsWithName(nameof(WitsEndBuff)).Count);
        }
    }

    public class Rageblade : BuffScript
    {
        private readonly float attackSpeed;
        private readonly float abilityPower;
        public Rageblade(float attackSpeed = 0, float abilityPower = 0)
        {
            this.attackSpeed = attackSpeed;
            this.abilityPower = abilityPower;
        }
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Rageblade",
            BuffTextureName = "3064_Spike_the_Ripper.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, attackSpeed);
            IncFlatMagicDamageMod(owner, abilityPower);
        }
    }

    public class RagebladeEnrage : BuffScript
    {
        private readonly float attackSpeed;
        private readonly float lifeSteal;
        private readonly float spellVamp;
        public RagebladeEnrage(float attackSpeed = 0, float lifeSteal = 0, float spellVamp = 0)
        {
            this.attackSpeed = attackSpeed;
            this.lifeSteal = lifeSteal;
            this.spellVamp = spellVamp;
        }
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RagebladeEnrage",
            BuffTextureName = "3064_Spike_the_Ripper.dds",
            AutoBuffActivateEffect = new[] { "TEMP_ItemRagebladeEnrage.troy" },
        };

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, attackSpeed);
            IncPercentLifeStealMod(owner, lifeSteal);
            IncPercentSpellVampMod(owner, spellVamp);
        }
    }

    public class ItemSoTD : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemSoTD",
            BuffTextureName = "3034_Kenyus_Kukri.dds",
            PersistsThroughDeath = true,
        };
    }
}
