// Patch 4.20 Sheen line ("Spellblade") and Phage line ("Rage").
using System;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace ItemPassives
{
    /// <summary>
    /// Arming and consuming "Spellblade". The armed state and the 1.5s cooldown are buffs, so they are shared by all
    /// items of the line and survive an upgrade.
    /// </summary>
    public abstract class SpellbladeItem : ItemScript
    {
        private const float Cooldown = 1.5f;

        /// <summary>Which item works when several are owned.</summary>
        protected abstract float Strength { get; }

        public override IReadOnlyDictionary<string, float> UniquePassives =>
            new Dictionary<string, float> { ["Spellblade"] = Strength };

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            // Champion abilities only: item actives, summoner spells and attacks also raise this event.
            if (spell.Slot is < 0 or > 3 || !IsUniqueActive("Spellblade") || HasBuff(owner, nameof(Buffs.SheenDelay)))
            {
                return;
            }
            AddBuff(owner, owner, new Buffs.Sheen(), 1, 1, 10, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (!RageAndSpellblade.Landed(target, hitResult) || !IsUniqueActive("Spellblade")
                || !HasBuff(owner, nameof(Buffs.Sheen))
                // A removed buff still counts until the next update; one cast must not proc on two hits of the same tick.
                || HasBuff(owner, nameof(Buffs.SheenDelay)))
            {
                return;
            }
            SpellBuffClear(owner, nameof(Buffs.Sheen));
            AddBuff(owner, owner, new Buffs.SheenDelay(), 1, 1, Cooldown, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL);
            Proc(target);
        }

        protected abstract void Proc(AttackableUnit target);

        // A separate instance, so that the bonus does not crit.
        protected void Deal(AttackableUnit target, float damage, DamageType type) =>
            ApplyDamage(owner, target, damage, type, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, owner);
    }

    static class RageAndSpellblade
    {
        public static bool Landed(AttackableUnit target, HitResult hitResult) =>
            hitResult != HitResult.HIT_Dodge && hitResult != HitResult.HIT_Miss && target is not Minion { IsWard: true };
    }

    // Sheen
    public class ItemID_3057 : SpellbladeItem
    {
        protected override float Strength => 1;

        protected override void Proc(AttackableUnit target) =>
            Deal(target, GetBaseAttackDamage(owner) * Effect(2), DamageType.DAMAGE_TYPE_PHYSICAL);
    }

    // Iceborn Gauntlet
    public class ItemID_3025 : SpellbladeItem
    {
        // The tooltip only says "half-sized if ranged"; 210 is the 4.x field radius.
        private const float MeleeRadius = 210;

        protected override float Strength => 2;

        public override void OnUpdateStats()
        {
            // The CDR is not in the item data.
            IncPercentCooldownMod(owner, Effect(1) * Count);
        }

        protected override void Proc(AttackableUnit target)
        {
            float radius = IsRanged(owner) ? MeleeRadius / 2 : MeleeRadius;
            float damage = GetBaseAttackDamage(owner) * Effect(2);
            Vector3 center = target.Position3D;

            var victims = GetUnitsInArea(owner, center, radius, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral
                    | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes)
                .Where(u => u != target && u is not Minion { IsWard: true }).Append(target).ToArray();
            foreach (var victim in victims)
            {
                Deal(victim, damage, DamageType.DAMAGE_TYPE_PHYSICAL);
            }

            AddBuff(owner, owner, new Buffs.ItemFrozenFistField(center, radius, -Effect(4)), 4, 1, Effect(3),
                BuffAddType.STACKS_AND_OVERLAPS, BuffType.INTERNAL);
        }
    }

    // Lich Bane
    public class ItemID_3100 : SpellbladeItem
    {
        private (float, float, int) _shown;

        protected override float Strength => 3;

        public override void OnUpdateActions()
        {
            var values = (MathF.Round(GetFlatMagicDamageMod(owner) * Effect(2)),
                MathF.Round(GetBaseAttackDamage(owner) * Effect(1)), slot);
            if (values != _shown)
            {
                _shown = values;
                SetSpellToolTipVar(values.Item1, 1, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
                SetSpellToolTipVar(values.Item2, 2, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            }
        }

        protected override void Proc(AttackableUnit target) =>
            Deal(target, GetBaseAttackDamage(owner) * Effect(1) + GetFlatMagicDamageMod(owner) * Effect(2),
                DamageType.DAMAGE_TYPE_MAGICAL);
    }

    // Trinity Force
    public class ItemID_3078 : SpellbladeItem
    {
        protected override float Strength => 4;

        public override IReadOnlyDictionary<string, float> UniquePassives =>
            new Dictionary<string, float> { ["Spellblade"] = Strength, ["Rage"] = 2 };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            base.OnHitUnit(target, ref damageAmount, damageType, damageSource, ref hitResult);
            if (RageAndSpellblade.Landed(target, hitResult) && IsUniqueActive("Rage"))
            {
                AddBuff(owner, owner, new Buffs.ItemPhageMiniSpeed(IsRanged(owner) ? Effect(1) / 2 : Effect(1)), 1, 1,
                    Effect(3), BuffAddType.REPLACE_EXISTING, BuffType.HASTE);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            if (IsUniqueActive("Rage"))
            {
                AddBuff(owner, owner, new Buffs.ItemPhageSpeed(IsRanged(owner) ? Effect(2) / 2 : Effect(2)), 1, 1,
                    Effect(3), BuffAddType.REPLACE_EXISTING, BuffType.HASTE);
            }
        }

        protected override void Proc(AttackableUnit target) =>
            Deal(target, GetBaseAttackDamage(owner) * Effect(4), DamageType.DAMAGE_TYPE_PHYSICAL);
    }

    // Phage
    public class ItemID_3044 : ItemScript
    {
        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["Rage"] = 1 };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (RageAndSpellblade.Landed(target, hitResult) && IsUniqueActive("Rage"))
            {
                AddBuff(owner, owner, new Buffs.ItemPhageMiniSpeed(IsRanged(owner) ? Effect(1) / 2 : Effect(1)), 1, 1,
                    Effect(2), BuffAddType.REPLACE_EXISTING, BuffType.HASTE);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            if (IsUniqueActive("Rage"))
            {
                AddBuff(owner, owner, new Buffs.ItemPhageSpeed(IsRanged(owner) ? Effect(3) / 2 : Effect(3)), 1, 1,
                    Effect(2), BuffAddType.REPLACE_EXISTING, BuffType.HASTE);
            }
        }
    }
}

namespace Buffs
{
    public class Sheen : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "l_hand", "r_hand" },
            AutoBuffActivateEffect = new[] { "enrage_buf.troy", "enrage_buf.troy" },
            BuffName = "Sheen",
            BuffTextureName = "3057_Sheen.dds",
        };
    }

    public class SheenDelay : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SheenDelay",
            BuffTextureName = "3057_Sheen.dds",
        };
    }

    public class ItemPhageMiniSpeed : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemPhageMiniSpeed",
            BuffTextureName = "3044_Phage.dds",
        };

        private readonly float _speed;

        public ItemPhageMiniSpeed(float speed = 0) => _speed = speed;

        public override void OnUpdateStats()
        {
            // A kill's bonus replaces this one.
            if (!HasBuff(owner, nameof(ItemPhageSpeed)))
            {
                IncFlatMovementSpeedMod(owner, _speed);
            }
        }
    }

    public class ItemPhageSpeed : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemPhageSpeed",
            BuffTextureName = "3044_Phage.dds",
        };

        private readonly float _speed;

        public ItemPhageSpeed(float speed = 0) => _speed = speed;

        public override void OnUpdateStats() => IncFlatMovementSpeedMod(owner, _speed);
    }

    public class ItemFrozenFistField : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemFrozenFistField",
            BuffTextureName = "3025_Frozen_Fist.dds",
            PersistsThroughDeath = true,
        };

        private readonly Vector3 _center;
        private readonly float _radius;
        private readonly float _slow;
        private float _lastTick;
        private EffectEmitter? _field;
        private EffectEmitter? _enemyField;

        public ItemFrozenFistField(Vector3 center = default, float radius = 0, float slow = 0)
        {
            _center = center;
            _radius = radius;
            _slow = slow;
        }

        public override void OnActivate()
        {
            string size = IsRanged((ObjAIBase)owner) ? "_tiny" : "";
            SpellEffectCreate(out var field, out var enemyField, $"item_frozen_gauntlet{size}_green.troy",
                $"item_frozen_gauntlet{size}_red.troy", FOWTeam: owner.Team, pos: _center);
            _field = field;
            _enemyField = enemyField;
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(_field);
            SpellEffectRemove(_enemyField);
        }

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.25f, ref _lastTick, true))
            {
                return;
            }
            foreach (var unit in GetUnitsInArea(attacker, _center, _radius, SpellDataFlags.AffectEnemies
                | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes))
            {
                if (unit is not Minion { IsWard: true })
                {
                    AddBuff(attacker, unit, new ItemFrozenFistSlow(_slow), 1, 1, 0.5f, BuffAddType.RENEW_EXISTING,
                        BuffType.SLOW);
                }
            }
        }
    }

    public class ItemFrozenFistSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "ItemFrozenFistSlow",
            BuffTextureName = "3025_Frozen_Fist.dds",
        };

        private readonly float _slow;

        public ItemFrozenFistSlow(float slow = 0) => _slow = slow;

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, -_slow);
    }
}
