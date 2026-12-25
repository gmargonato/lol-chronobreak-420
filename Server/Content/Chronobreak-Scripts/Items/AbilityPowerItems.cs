using System;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

// Ability power items: spell vamp, mana regeneration, spell damage procs and actives.
// Cooldown reduction that is a plain stat of an item but missing from its data is added here, once per copy.
namespace ItemPassives
{
    internal static class SpellDamageItems
    {
        // Item procs use DAMAGE_SOURCE_PROC, so they never count as spell damage and cannot trigger themselves.
        public static bool IsSpellDamage(DamageSource source) => source is DamageSource.DAMAGE_SOURCE_SPELL
            or DamageSource.DAMAGE_SOURCE_SPELLAOE or DamageSource.DAMAGE_SOURCE_SPELLPERSIST
            or DamageSource.DAMAGE_SOURCE_PERIODIC;

        public static bool IsEnemyUnit(ObjAIBase owner, AttackableUnit target) =>
            target is ObjAIBase and not BaseTurret && target is not Minion { IsWard: true } && target.Team != owner.Team;

        // Mana Font: 1.5% of missing mana every 5 seconds
        public static void ApplyManaFont(ObjAIBase owner)
        {
            if (owner.Stats.PrimaryAbilityResourceType != PrimaryAbilityResourceType.MANA)
            {
                return;
            }
            // During the stat rebuild the maximum may not hold every bonus yet.
            float missing = Math.Max(0, owner.Stats.ManaPoints.Total - owner.Stats.CurrentMana);
            IncFlatPARRegenMod(owner, missing * 0.015f / 5f, PrimaryAbilityResourceType.MANA);
        }
    }

    // Hextech Revolver
    public class ItemID_3145 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentSpellVampMod(owner, Effect(1));
    }

    // Will of the Ancients
    public class ItemID_3152 : ItemScript
    {
        public override void OnUpdateStats()
        {
            IncPercentSpellVampMod(owner, 0.2f);
            IncPercentCooldownMod(owner, -0.1f * Count);
        }
    }

    // Nashor's Tooth
    public class ItemID_3115 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentCooldownMod(owner, -0.2f);

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (hitResult is HitResult.HIT_Miss or HitResult.HIT_Dodge || !SpellDamageItems.IsEnemyUnit(owner, target))
            {
                return;
            }
            float damage = 15f + 0.15f * owner.Stats.AbilityPower.Total;
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, owner);
        }
    }

    // Morellonomicon
    public class ItemID_3165 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentCooldownMod(owner, -Effect(1) / 100f * Count);

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType == DamageType.DAMAGE_TYPE_MAGICAL && target is Champion && target.Team != owner.Team
                && target.Stats.CurrentHealth < target.Stats.HealthPoints.Total * Effect(2) / 100f)
            {
                AddBuff(owner, target, new Buffs.MorellonomiconGrievousWounds(), 1, 1, Effect(3),
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER);
            }
        }
    }

    // Aether Wisp
    public class ItemID_3113 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, Effect(1));
    }

    // Ardent Censer
    public class ItemID_3504 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, Effect(1));

        public override void OnHealUnit(AttackableUnit target, float amount) => Empower(target);

        public override void OnShieldUnit(AttackableUnit target) => Empower(target);

        private void Empower(AttackableUnit target)
        {
            if (target != owner && target is ObjAIBase and not BaseTurret && target.Team == owner.Team)
            {
                AddBuff(owner, target, new Buffs.ItemArdentCenserBuff(Effect(2)), 1, 1, Effect(3),
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER);
            }
        }
    }

    // Rabadon's Deathcap
    public class ItemID_3089 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentMagicDamageMod(owner, Effect(1) / 100f);
    }

    // Rylai's Crystal Scepter
    public class ItemID_3116 : ItemScript
    {
        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (!SpellDamageItems.IsSpellDamage(damageSource) || !SpellDamageItems.IsEnemyUnit(owner, target))
            {
                return;
            }
            if (damageSource == DamageSource.DAMAGE_SOURCE_SPELL)
            {
                AddBuff(owner, target, new Buffs.RylaisScepterSlow(Effect(1)), 1, 1, Effect(3),
                    BuffAddType.RENEW_EXISTING, BuffType.SLOW);
            }
            // The weaker slow adds nothing useful while the strong one runs.
            else if (!target.HasBuff(nameof(Buffs.RylaisScepterSlow)))
            {
                AddBuff(owner, target, new Buffs.RylaisScepterAreaSlow(Effect(2)), 1, 1, Effect(3),
                    BuffAddType.RENEW_EXISTING, BuffType.SLOW);
            }
        }
    }

    // Liandry's Torment
    public class ItemID_3151 : ItemScript
    {
        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["EyesOfPain"] = 1 };

        public override void OnUpdateStats()
        {
            if (IsUniqueActive("EyesOfPain"))
            {
                IncFlatMagicPenetrationMod(owner, Effect(1));
            }
        }

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (SpellDamageItems.IsSpellDamage(damageSource) && SpellDamageItems.IsEnemyUnit(owner, target))
            {
                AddBuff(owner, target, new Buffs.LiandrysTormentBurn(Effect(2), Effect(4), Effect(5)), 1, 1, Effect(3),
                    BuffAddType.RENEW_EXISTING, BuffType.DAMAGE, 0, true);
            }
        }
    }

    // Deathfire Grasp
    public class ItemID_3128 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentCooldownMod(owner, Effect(1) * Count);
    }

    // Chalice of Harmony
    public class ItemID_3028 : ItemScript
    {
        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["ManaFont"] = 1 };

        public override void OnUpdateStats()
        {
            if (IsUniqueActive("ManaFont"))
            {
                SpellDamageItems.ApplyManaFont(owner);
            }
        }
    }

    // Athene's Unholy Grail
    public class ItemID_3174 : ItemScript
    {
        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["ManaFont"] = 1 };

        public override void OnUpdateStats()
        {
            IncPercentCooldownMod(owner, -Effect(1) / 100f * Count);
            if (IsUniqueActive("ManaFont"))
            {
                SpellDamageItems.ApplyManaFont(owner);
            }
        }

        public override void OnKill(AttackableUnit target) => RestoreMana(target);

        public override void OnAssist(ObjAIBase attacker, AttackableUnit target) => RestoreMana(target);

        private void RestoreMana(AttackableUnit victim)
        {
            if (victim is Champion && owner.Stats.PrimaryAbilityResourceType == PrimaryAbilityResourceType.MANA)
            {
                IncPAR(owner, owner.Stats.ManaPoints.Total * Effect(2) / 100f, PrimaryAbilityResourceType.MANA);
            }
        }
    }

    // Mikael's Crucible
    public class ItemID_3222 : ItemScript
    {
        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["ManaFont"] = 1 };

        public override void OnUpdateStats()
        {
            IncPercentCooldownMod(owner, -0.1f * Count);
            if (IsUniqueActive("ManaFont"))
            {
                SpellDamageItems.ApplyManaFont(owner);
            }
        }
    }

    // Zhonya's Hourglass: the stats are in the data, the active is Spells.ZhonyasHourglass.
    public class ItemID_3157 : ItemScript
    {
    }
}

namespace Buffs
{
    public class MorellonomiconGrievousWounds : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MorellonomiconGrievousWounds",
            BuffTextureName = "3165_Morellonomicon.dds",
            PopupMessage = new[] { "game_floatingtext_GrievousWounds" },
            AutoBuffActivateEffect = new[] { "global_grievousWound_tar.troy" },
        };

        public override float OnHeal(float health) => health > 0 ? health * 0.5f : health;

        // Life steal, spell vamp and regeneration do not pass through OnHeal.
        public override void OnUpdateStats()
        {
            owner.Stats.LifeSteal.IncPercentMultiplicativeBonus(-0.5f);
            owner.Stats.SpellVamp.IncPercentMultiplicativeBonus(-0.5f);
            IncPercentHPRegenMod(owner, -0.5f);
        }
    }

    public class ItemArdentCenserBuff : BuffScript
    {
        private readonly float _attackSpeed;

        public ItemArdentCenserBuff(float attackSpeed = 0.25f) => _attackSpeed = attackSpeed;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemArdentCenserBuff",
            BuffTextureName = "3504_ArdentCenser.dds",
            AutoBuffActivateEffect = new[] { "Item_ArdentCenser_Buff.troy" },
        };

        public override void OnUpdateStats() => IncPercentAttackSpeedMod(owner, _attackSpeed);
    }

    // Two classes: renewing a buff keeps the first instance, and with it its strength.
    public class RylaisScepterSlow : BuffScript
    {
        private readonly float _slow;

        public RylaisScepterSlow(float slow = -0.35f) => _slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RylaisScepterSlow",
            BuffTextureName = "3116_Rylais_Sceptre.dds",
            AutoBuffActivateEffect = new[] { "Global_Slow_buf.troy" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, _slow);
    }

    public class RylaisScepterAreaSlow : BuffScript
    {
        private readonly float _slow;

        public RylaisScepterAreaSlow(float slow = -0.15f) => _slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RylaisScepterAreaSlow",
            BuffTextureName = "3116_Rylais_Sceptre.dds",
            AutoBuffActivateEffect = new[] { "Global_Slow_buf.troy" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, _slow);
    }

    public class LiandrysTormentBurn : BuffScript
    {
        private const float TickInterval = 0.5f;

        private readonly float _healthRatio;
        private readonly float _monsterCap;
        private readonly float _impairedMultiplier;
        private float _lastTick;

        public LiandrysTormentBurn(float healthRatio = 0.02f, float monsterCap = 100f, float impairedMultiplier = 2f)
        {
            _healthRatio = healthRatio;
            _monsterCap = monsterCap;
            _impairedMultiplier = impairedMultiplier;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LiandrysTormentBurn",
            BuffTextureName = "3151_Liandrys_Lament.dds",
        };

        public override void OnUpdateActions()
        {
            // The first tick is immediate, so none is lost when the buff expires.
            if (!ExecutePeriodically(TickInterval, ref _lastTick, true))
            {
                return;
            }
            float perSecond = owner.Stats.CurrentHealth * _healthRatio * (IsImpaired() ? _impairedMultiplier : 1f);
            if (owner is NeutralMinion)
            {
                perSecond = Math.Min(perSecond, _monsterCap);
            }
            ApplyDamage(attacker, owner, perSecond * TickInterval, DamageType.DAMAGE_TYPE_MAGICAL,
                DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, attacker);
        }

        private bool IsImpaired() =>
            owner.HasBuffType(BuffType.SLOW) || owner.HasBuffType(BuffType.STUN) || owner.HasBuffType(BuffType.TAUNT)
            || owner.HasBuffType(BuffType.FEAR) || owner.HasBuffType(BuffType.FLEE) || owner.HasBuffType(BuffType.SNARE)
            || owner.HasBuffType(BuffType.CHARM) || owner.HasBuffType(BuffType.SUPPRESSION)
            || owner.HasBuffType(BuffType.KNOCKUP) || owner.HasBuffType(BuffType.KNOCKBACK)
            || (owner.Status & (StatusFlags.Rooted | StatusFlags.Stunned)) != 0;
    }

    // Deathfire Grasp: more magic damage from every source
    public class DeathfireGraspSpell : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DeathfireGraspSpell",
            BuffTextureName = "3128_Deathfire_Grasp.dds",
            AutoBuffActivateEffect = new[] { "obj_DeathfireGrasp_debuff.troy" },
        };

        public override void OnPreMitigationDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType == DamageType.DAMAGE_TYPE_MAGICAL)
            {
                damageAmount *= 1.2f;
            }
        }
    }

    // Zhonya's stasis. Status effects belong to the buff, so they end with it without touching other effects.
    public class ZhonyasRingShield : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Zhonyas Ring",
            BuffTextureName = "3157_Zhonyas_Hourglass.dds",
            AutoBuffActivateEffect = new[] { "zhonyas_cylinder.troy", "zhonya_ring_self_skin.troy", "zhonyas_ring_activate.troy" },
            AutoBuffActivateAttachBoneName = new[] { "", "head", "head" },
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            if (owner is ObjAIBase unit)
            {
                StopChanneling(unit, ChannelingStopCondition.Cancel, ChannelingStopSource.StunnedOrSilencedOrTaunted);
            }
            PauseAnimation(owner, true);
            DestroyMissileForTarget(owner);
            Buff.SetStatusEffect(StatusFlags.Stunned, true);
            // Also stops the spells and items that may be used while stunned.
            Buff.SetStatusEffect(StatusFlags.CanCast, false);
            Buff.SetStatusEffect(StatusFlags.CanMove, false);
            Buff.SetStatusEffect(StatusFlags.CanAttack, false);
            Buff.SetStatusEffect(StatusFlags.Invulnerable, true);
            Buff.SetStatusEffect(StatusFlags.Targetable, false);
        }

        public override void OnDeactivate(bool expired) => PauseAnimation(owner, false);
    }
}

namespace Spells
{
    public class DeathfireGrasp : SpellScript
    {
        // Unused extra slot that holds the projectile
        private const int MissileSlot = 15;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = false,
            CooldownIsAffectedByCDR = false,
        };

        public override float AdjustCooldown() => target is Champion ? 90f : 0f;

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            // The data also allows monsters, and the engine does not filter the targets of an instant cast.
            if (target is not Champion)
            {
                return;
            }
            SetSpell(owner, MissileSlot, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(DeathfireGraspSpell));
            SpellCast(owner, target, target.Position3D, target.Position3D, MissileSlot, SpellSlotType.ExtraSlots, 1, true, true);
        }
    }

    public class DeathfireGraspSpell : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            OverrideFlags = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            ApplyDamage(owner, target, target.Stats.HealthPoints.Total * 0.15f, DamageType.DAMAGE_TYPE_MAGICAL,
                DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            // Added after the damage so that it does not amplify itself.
            AddBuff(owner, target, new Buffs.DeathfireGraspSpell(), 1, 1, 4f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER);
        }
    }

    // Mikael's Crucible
    public class ItemMorellosBane : SpellScript
    {
        private const int MissileSlot = 14;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CooldownIsAffectedByCDR = false,
        };

        public override float AdjustCooldown() => 180f;

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            SetSpell(owner, MissileSlot, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(ItemMorellosBaneSpell));
            SpellCast(owner, target, target.Position3D, target.Position3D, MissileSlot, SpellSlotType.ExtraSlots, 1, true, true);
        }
    }

    public class ItemMorellosBaneSpell : SpellScript
    {
        private static readonly BuffType[] Removed =
        {
            BuffType.STUN, BuffType.SNARE, BuffType.TAUNT, BuffType.FEAR, BuffType.FLEE, BuffType.SILENCE, BuffType.SLOW,
        };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            OverrideFlags = SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            foreach (BuffType type in Removed)
            {
                SpellBuffRemoveType(target, type);
            }
            IncHealth(target, 150f + 0.1f * target.Stats.HealthPoints.Total, owner);
        }
    }

    public class ZhonyasHourglass : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = false,
            CooldownIsAffectedByCDR = false,
        };

        public override void SelfExecute()
        {
            AddBuff(owner, owner, new Buffs.ZhonyasRingShield(), 1, 1, 2.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INVULNERABILITY);
        }
    }
}
