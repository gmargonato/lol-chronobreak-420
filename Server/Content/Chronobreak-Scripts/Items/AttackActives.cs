using System;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    internal static class ItemActive
    {
        /// <summary>Set while an item active deals damage, so that it does not count as a spell.</summary>
        public static bool Dealing;

        public static void Damage(ObjAIBase owner, AttackableUnit target, float amount, DamageType type)
        {
            BreakSpellShields(target);
            Dealing = true;
            try
            {
                target.TakeDamage(owner, amount, type, DamageSource.DAMAGE_SOURCE_SPELL, DamageResultType.RESULT_NORMAL);
            }
            finally
            {
                Dealing = false;
            }
        }
    }

    // Tiamat and Ravenous Hydra: Crescent
    public class ItemTiamatCleave : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            CooldownIsAffectedByCDR = false,
        };

        // The data says 7, the tooltips 10.
        public override float AdjustCooldown() => 10;

        public override void SelfExecute()
        {
            bool hydra = owner.ItemInventory.HasItem(3074);
            SpellEffectCreate(out _, out _, hydra ? "TiamatMelee_itm_hydra_active.troy" : "TiamatMelee_itm_active.troy",
                bindObject: owner, targetObject: owner);
            ItemPassives.Cleave.Splash(owner, owner.Position3D, owner, 0.6f, 1f,
                DamageSource.DAMAGE_SOURCE_SPELLAOE, hydra);
        }
    }

    public class BilgewaterCutlass : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
            CooldownIsAffectedByCDR = false,
        };

        // The data says 60, the tooltip 90.
        public override float AdjustCooldown() => 90;

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            SpellEffectCreate(out _, out _, "PirateCutlass_cas.troy", bindObject: owner, targetObject: owner);
            ItemActive.Damage(owner, target, 100, DamageType.DAMAGE_TYPE_MAGICAL);
            AddBuff(owner, target, new Buffs.BilgewaterCutlass(0.25f), 1, 1, 2, BuffAddType.REPLACE_EXISTING, BuffType.SLOW);
        }
    }

    public class HextechGunblade : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
            CooldownIsAffectedByCDR = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            SpellEffectCreate(out _, out _, "hexTech_Gunblade_cas.troy", bindObject: owner, targetObject: owner);
            SpellEffectCreate(out _, out _, "hextech_gunBlade_tar.troy", bindObject: target, targetObject: target);
            ItemActive.Damage(owner, target, 150 + 0.4f * owner.Stats.AbilityPower.Total, DamageType.DAMAGE_TYPE_MAGICAL);
            AddBuff(owner, target, new Buffs.HextechGunblade(0.4f), 1, 1, 2, BuffAddType.REPLACE_EXISTING, BuffType.SLOW);
        }
    }

    // Blade of the Ruined King
    public class ItemSwordOfFeastAndFamine : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
            CooldownIsAffectedByCDR = false,
        };

        // The data says 60, the tooltip 90.
        public override float AdjustCooldown() => 90;

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            float amount = Math.Max(100, target.Stats.HealthPoints.Total * 0.1f);
            SpellEffectCreate(out _, out _, "PirateCutlass_cas.troy", bindObject: owner, targetObject: owner);
            ItemActive.Damage(owner, target, amount, DamageType.DAMAGE_TYPE_PHYSICAL);
            // "Heals for the same amount": the stated amount, before armor.
            IncHealth(owner, amount, owner);
            AddBuff(owner, target, new Buffs.ItemSwordOfFeastAndFamine(0.25f), 1, 1, 3,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW);
            AddBuff(owner, owner, new Buffs.ItemSwordOfFeastAndFamineSelf(0.25f), 1, 1, 3,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE);
        }
    }

    // Youmuu's Ghostblade
    public class YoumusBlade : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CooldownIsAffectedByCDR = false,
        };

        // The data says 60, the tooltip 45.
        public override float AdjustCooldown() => 45;

        public override void SelfExecute()
        {
            SpellEffectCreate(out _, out _, "spectral_fury_cas.troy", bindObject: owner, targetObject: owner);
            AddBuff(owner, owner, new Buffs.YoumusBlade(), 1, 1, 6, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER);
        }
    }

    internal static class Quicksilver
    {
        private static readonly BuffType[] Debuffs =
        {
            BuffType.STUN, BuffType.SILENCE, BuffType.TAUNT, BuffType.POLYMORPH, BuffType.SLOW, BuffType.SNARE,
            BuffType.DAMAGE, BuffType.SLEEP, BuffType.NEAR_SIGHT, BuffType.FEAR, BuffType.FLEE, BuffType.CHARM,
            BuffType.POISON, BuffType.SUPPRESSION, BuffType.BLIND, BuffType.SHRED, BuffType.COMBAT_DEHANCER,
            BuffType.DISARM,
        };

        public static void Cleanse(ObjAIBase owner)
        {
            SpellBuffRemoveTypesFromOthers(owner, Debuffs);
            // Has the slowed attacker itself as its source, so that several owners do not stack.
            SpellBuffClear(owner, nameof(Buffs.ColdSteel));
            // Summoner debuffs that are not filed under one of those types.
            SpellBuffClear(owner, "SummonerDot");
            SpellBuffClear(owner, "SummonerExhaust");
            SpellBuffClear(owner, "SummonerExhaustDebuff");
            SpellBuffClear(owner, "SummonerExhaustSlow");
        }
    }

    public class QuicksilverSash : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            CooldownIsAffectedByCDR = false,
        };

        // The data says 60, the tooltip 90.
        public override float AdjustCooldown() => 90;

        public override void SelfExecute()
        {
            SpellEffectCreate(out _, out _, "QuicksilverSash.troy", bindObject: owner, targetObject: owner);
            Quicksilver.Cleanse(owner);
        }
    }

    // Mercurial Scimitar
    public class ItemMercurial : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            CooldownIsAffectedByCDR = false,
        };

        public override float AdjustCooldown() => 90;

        public override void SelfExecute()
        {
            SpellEffectCreate(out _, out _, "Item_Mercurial.troy", bindObject: owner, targetObject: owner);
            Quicksilver.Cleanse(owner);
            AddBuff(owner, owner, new Buffs.ItemMercurial(), 1, 1, 1, BuffAddType.REPLACE_EXISTING, BuffType.HASTE);
        }
    }
}

namespace Buffs
{
    public class BilgewaterCutlass : ItemSlowBuff
    {
        public BilgewaterCutlass(float amount = 0) : base(amount) { }
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BilgewaterCutlass",
            BuffTextureName = "3144_Bilgewater_Cutlass.dds",
            AutoBuffActivateEffect = new[] { "Global_Slow_buf.troy" },
        };
    }

    public class HextechGunblade : ItemSlowBuff
    {
        public HextechGunblade(float amount = 0) : base(amount) { }
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HextechGunblade",
            BuffTextureName = "3146_Hextech_Gunblade.dds",
            AutoBuffActivateEffect = new[] { "Global_Slow_buf.troy" },
        };
    }

    public class ItemSwordOfFeastAndFamine : ItemSlowBuff
    {
        public ItemSwordOfFeastAndFamine(float amount = 0) : base(amount) { }
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemSwordOfFeastAndFamine",
            BuffTextureName = "3153_Blade_of_the_Ruined_King.dds",
            AutoBuffActivateEffect = new[] { "Global_Slow_buf.troy" },
        };
    }

    // The movement speed taken from the target.
    public class ItemSwordOfFeastAndFamineSelf : BuffScript
    {
        private readonly float amount;
        public ItemSwordOfFeastAndFamineSelf(float amount = 0) => this.amount = amount;
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemSwordOfFeastAndFamineSelf",
            BuffTextureName = "3153_Blade_of_the_Ruined_King.dds",
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, amount);
    }

    public class YoumusBlade : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "YoumusBlade",
            BuffTextureName = "3142_YomuuGhostblade.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, 0.2f);
            IncPercentAttackSpeedMod(owner, 0.4f);
        }
    }

    public class ItemMercurial : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemMercurial",
            BuffTextureName = "3139_Mercurial_Scimitar.dds",
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, 0.5f);
    }
}
