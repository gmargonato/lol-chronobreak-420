// 4.20 defensive items.
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace ItemPassives
{
    // Doran's Shield: blocks damage from single target attacks and spells of champions.
    public class ItemID_1054 : ItemScript
    {
        public override void OnActivate()
        {
            ApiEventManager.OnPreTakeDamage.AddListener(this, owner, data =>
            {
                if (data.Attacker is Champion
                    && data.DamageSource is DamageSource.DAMAGE_SOURCE_ATTACK or DamageSource.DAMAGE_SOURCE_SPELL
                    && data.DamageType != DamageType.DAMAGE_TYPE_TRUE)
                {
                    data.Damage = System.Math.Max(0, data.Damage - Effect(1));
                }
            });
        }
    }

    // Doran's Ring: mana on kill (the regen is in the item data).
    public class ItemID_1056 : ItemScript
    {
        public override void OnKill(AttackableUnit target) => IncPAR(owner, Effect(1) * Count);
    }

    // Ninja Tabi: less damage from basic attacks. 4.20 does not reduce turret shots.
    public class ItemID_3047 : ItemScript
    {
        public override void OnActivate()
        {
            ApiEventManager.OnPreTakeDamage.AddListener(this, owner, data =>
            {
                if (data.DamageSource == DamageSource.DAMAGE_SOURCE_ATTACK && data.Attacker is not BaseTurret)
                {
                    data.Damage *= 0.9f;
                }
            });
        }
    }

    // Thornmail: reflects the damage of basic attacks before mitigation.
    public class ItemID_3075 : ItemScript
    {
        public override void OnActivate()
        {
            ApiEventManager.OnPreMitigationDamage.AddListener(this, owner, data =>
            {
                // The reflected damage is not an attack, so two Thornmails cannot bounce it back and forth.
                if (data.DamageSource != DamageSource.DAMAGE_SOURCE_ATTACK
                    || data.DamageResultType is DamageResultType.RESULT_DODGE or DamageResultType.RESULT_MISS
                    || data.Attacker is not ObjAIBase source || source is BaseTurret)
                {
                    return;
                }
                SpellEffectCreate(out _, out _, "Thornmail_tar.troy", bindObject: source, targetObject: source);
                ApplyDamage(owner, source, data.Damage * Effect(1), DamageType.DAMAGE_TYPE_MAGICAL,
                    DamageSource.DAMAGE_SOURCE_REACTIVE, 1, 0, 0, false, false, owner);
            });
        }
    }

    public abstract class ColdSteelItem : ItemScript
    {
        public override void OnBeingHit(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, HitResult hitResult)
        {
            if (attacker == null || attacker is BaseTurret
                || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss
                || !IsUniqueActive("Cold Steel"))
            {
                return;
            }
            // Its own source, so that several owners do not stack the slow.
            AddBuff(attacker, attacker, new Buffs.ColdSteel(), 1, 1, 1f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER);
        }
    }

    // Warden's Mail
    public class ItemID_3082 : ColdSteelItem
    {
        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["Cold Steel"] = 1 };
    }

    // Randuin's Omen (active: Spells.RanduinsOmen)
    public class ItemID_3143 : ColdSteelItem
    {
        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["Cold Steel"] = 2 };

        public override void OnUpdateStats()
        {
            // Extra seconds of the active's slow.
            SetSpellToolTipVar(owner.Stats.Armor.Total / 200, 2, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            SetSpellToolTipVar(owner.Stats.MagicResist.Total / 200, 3, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }
    }

    // Sunfire Cape
    public class ItemID_3068 : ItemScript
    {
        private const float Radius = 400f;
        private float lastBurn;

        public override void OnUpdateStats() =>
            SetSpellToolTipVar(Effect(2) * GetLevel(owner), 1, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);

        public override void OnUpdateActions()
        {
            if (owner.Stats.IsDead || !ExecutePeriodically(1, ref lastBurn, false))
            {
                return;
            }
            AddBuff(owner, owner, new Buffs.ItemSunfireAura(), 1, 1, 1.5f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA);
            float damage = Effect(1) + Effect(2) * GetLevel(owner);
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, Radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes))
            {
                if (unit is Minion { IsWard: true })
                {
                    continue;
                }
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL,
                    DamageSource.DAMAGE_SOURCE_PERIODIC, 1, 0, 0, false, false, owner);
            }
        }

        public override void OnDeactivate() => owner.RemoveBuff(nameof(Buffs.ItemSunfireAura));
    }

    // Spirit Visage
    public class ItemID_3065 : ItemScript
    {
        public override void OnUpdateStats()
        {
            // The 10% cooldown reduction is not in the item data's stats.
            IncPercentCooldownMod(owner, Effect(1));
            float bonus = Effect(2);
            IncPercentHPRegenMod(owner, bonus);
            owner.Stats.LifeSteal.IncPercentMultiplicativeBonus(bonus);
            owner.Stats.SpellVamp.IncPercentMultiplicativeBonus(bonus);
        }

        // "Self-healing": not the heals of allies. Life steal and regeneration are raised through the stats above.
        public override void OnActivate()
        {
            ApiEventManager.OnHeal.AddListener(this, owner, heal =>
            {
                if (heal.HealType != AddHealthType.RGEN && heal.SourceUnit == owner)
                {
                    heal.HealAmount *= 1 + Effect(2);
                }
            });
        }
    }

    // Warmog's Armor
    public class ItemID_3083 : ItemScript
    {
        private const float OutOfCombat = 8f;
        private float lastDamaged = -OutOfCombat;

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageAmount > 0)
            {
                lastDamaged = GetGameTime();
            }
        }

        public override void OnUpdateStats()
        {
            float fraction = GetGameTime() - lastDamaged >= OutOfCombat ? Effect(3) : Effect(1);
            float maxHealth = owner.Stats.HealthPoints.Total;
            IncFlatHPRegenMod(owner, maxHealth * fraction / Effect(2));
            SetSpellToolTipVar(System.MathF.Round(maxHealth * Effect(1)), 2, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            SetSpellToolTipVar(System.MathF.Round(maxHealth * Effect(3)), 3, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }
    }

    // Spectre's Cowl
    public class ItemID_3211 : ItemScript
    {
        private float lastDamaged = float.NegativeInfinity;

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (attacker is Champion && attacker.Team != owner.Team)
            {
                lastDamaged = GetGameTime();
            }
        }

        public override void OnUpdateStats()
        {
            if (GetGameTime() - lastDamaged < Effect(2))
            {
                IncFlatHPRegenMod(owner, owner.Stats.HealthRegeneration.TotalBase * Effect(1));
            }
        }
    }

    // Guardian Angel
    public class ItemID_3026 : ItemScript
    {
        // Runs after shields and health loss but before the death check, so it also stops true damage.
        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (owner is not Champion || owner.Stats.IsDead || owner.Stats.CurrentHealth > 0
                || owner.HasBuff(nameof(Buffs.GuardianAngelCooldown)))
            {
                return;
            }
            float cooldown = Effect(3);
            IncHealth(owner, 1, owner);
            AddBuff(owner, owner, new Buffs.GuardianAngelCooldown(), 1, 1, cooldown,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL);
            AddBuff(owner, owner, new Buffs.GuardianAngelStasis(Effect(1)), 1, 1, Effect(2),
                BuffAddType.REPLACE_EXISTING, BuffType.INVULNERABILITY);
            ItemSpell?.SetCooldown(cooldown);
        }
    }

    // Banshee's Veil
    public class ItemID_3102 : ItemScript
    {
        public override void OnUpdateActions()
        {
            if (!owner.Stats.IsDead && !owner.HasBuff(nameof(Buffs.BansheesVeil))
                && !owner.HasBuff(nameof(Buffs.BansheesVeilTimer)))
            {
                AddBuff(owner, owner, new Buffs.BansheesVeil(Effect(1)), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SPELL_SHIELD);
            }
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageAmount > 0 && attacker is Champion && attacker.Team != owner.Team
                && owner.HasBuff(nameof(Buffs.BansheesVeilTimer)))
            {
                AddBuff(owner, owner, new Buffs.BansheesVeilTimer(), 1, 1, Effect(1),
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL);
            }
        }

        public override void OnDeactivate() => owner.RemoveBuff(nameof(Buffs.BansheesVeil));
    }

    /// <summary>"Lifeline": a magic shield against the hit that would bring the owner below the threshold.</summary>
    public abstract class LifelineItem : ItemScript
    {
        protected abstract float Threshold { get; }
        protected abstract float ShieldAmount { get; }
        protected abstract float Duration { get; }
        protected abstract float Cooldown { get; }

        public override IReadOnlyDictionary<string, float> UniquePassives =>
            new Dictionary<string, float> { ["Lifeline"] = ShieldAmount };

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType != DamageType.DAMAGE_TYPE_MAGICAL || damageAmount <= 0
                || owner.Stats.CurrentHealth - damageAmount >= owner.Stats.HealthPoints.Total * Threshold
                || owner.HasBuff(nameof(Buffs.HexdrinkerTimer)) || !IsUniqueActive("Lifeline"))
            {
                return;
            }
            // The cooldown is a buff, so it survives the upgrade to Maw of Malmortius.
            AddBuff(owner, owner, new Buffs.HexdrinkerTimer(), 1, 1, Cooldown,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL);
            // Added before shields are consumed, so it absorbs this hit.
            AddBuff(owner, owner, new Buffs.Hexdrinker(ShieldAmount), 1, 1, Duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER);
        }
    }

    // Hexdrinker
    public class ItemID_3155 : LifelineItem
    {
        protected override float Threshold => Effect(1);
        protected override float ShieldAmount => Effect(2);
        protected override float Duration => Effect(3);
        protected override float Cooldown => Effect(4);
    }

    // Maw of Malmortius
    public class ItemID_3156 : LifelineItem
    {
        protected override float Threshold => Effect(3);
        protected override float ShieldAmount => Effect(4);
        protected override float Duration => Effect(5);
        protected override float Cooldown => Effect(6);

        public override void OnUpdateStats()
        {
            float missing = 1 - owner.Stats.CurrentHealth / System.Math.Max(1, owner.Stats.HealthPoints.Total);
            float bonus = System.MathF.Floor(System.Math.Max(0, missing) / Effect(1));
            IncFlatPhysicalDamageMod(owner, System.Math.Min(Effect(2), bonus));
        }
    }

    // Mercury's Treads: the engine applies the tenacity from the data.
    public class ItemID_3111 : ItemScript
    {
    }
}

namespace Buffs
{
    public class ColdSteel : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ColdSteel",
            BuffTextureName = "3082_Wardens_Mail.dds",
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeAttackSpeedMod(owner, -0.15f);
    }

    public class ItemSunfireAura : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemSunfireCapeAura",
            BuffTextureName = "3068_SunfireCape.dds",
            AutoBuffActivateEffect = new[] { "Global_Item_SunfireCape_Aura.troy" },
        };
    }

    public class GuardianAngelCooldown : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GuardianAngel",
            BuffTextureName = "3026_Guardian_Angel.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class GuardianAngelStasis : BuffScript
    {
        private readonly float restored;

        public GuardianAngelStasis(float restored = 0.3f) => this.restored = restored;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GuardianAngelStasis",
            BuffTextureName = "3026_Guardian_Angel.dds",
            AutoBuffActivateEffect = new[] { "LifeAura.troy" },
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            Buff.SetStatusEffect(StatusFlags.Targetable | StatusFlags.CanAttack | StatusFlags.CanCast | StatusFlags.CanMove, false);
            Buff.SetStatusEffect(StatusFlags.Invulnerable, true);
            SpellBuffRemoveTypesFromOthers(owner, new[]
            {
                BuffType.STUN, BuffType.SLOW, BuffType.SNARE, BuffType.SILENCE, BuffType.SUPPRESSION, BuffType.TAUNT,
                BuffType.FEAR, BuffType.CHARM, BuffType.SLEEP, BuffType.POLYMORPH, BuffType.BLIND, BuffType.POISON,
                BuffType.DAMAGE, BuffType.SHRED, BuffType.COMBAT_DEHANCER,
            });
            PlayAnimation("Death", Buff.Duration, owner, false, false, true);
        }

        public override void OnDeactivate(bool expired)
        {
            UnlockAnimation(owner, false);
            if (owner.Stats.IsDead)
            {
                return;
            }
            PlayAnimation("Idle1", 0, owner, false, false, true);
            UnlockAnimation(owner, false);
            SpellEffectCreate(out _, out _, "GuardianAngel_tar.troy", bindObject: owner, targetObject: owner);
            IncHealth(owner, System.Math.Max(0, owner.Stats.HealthPoints.Total * restored - owner.Stats.CurrentHealth), (ObjAIBase)owner);
            if (owner.Stats.PrimaryAbilityResourceType == PrimaryAbilityResourceType.MANA)
            {
                IncPAR(owner, System.Math.Max(0, owner.Stats.ManaPoints.Total * restored - owner.Stats.CurrentMana));
            }
        }
    }

    // Banshee's Veil spell shield. Broken the same way as Sivir E.
    public class BansheesVeil : BuffScript
    {
        private readonly float refresh;
        private bool broken;

        public BansheesVeil(float refresh = 40f) => this.refresh = refresh;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BansheesVeil",
            BuffTextureName = "066_Sindoran_Shielding_Amulet.dds",
            AutoBuffActivateEffect = new[] { "bansheesveil_buf.troy" },
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            // Once broken, the rest of that ability is still blocked.
            if (broken)
            {
                return attacker == null || attacker.Team == owner.Team;
            }
            // BreakSpellShields marks an incoming ability with this duration.
            if (duration == 37037)
            {
                Break();
                return false;
            }
            return true;
        }

        public override void OnBeingSpellHit(ObjAIBase attacker, Spell spell, SpellScriptMetadata spellVars)
        {
            if (!broken && attacker.Team != owner.Team && !spell.IsAutoAttack && !spell.IsAutoAttackOverride
                && !spellVars.DoesntBreakShields)
            {
                Break();
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            // Attacks go through; the attack damage of a spell (Parrrley) does not.
            if (broken && (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || Spell.Landing != null))
            {
                damageAmount = 0;
            }
        }

        public override void OnUpdateStats()
        {
            if (broken)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        private void Break()
        {
            broken = true;
            SpellEffectCreate(out _, out _, "SpellEffect_proc.troy", bindObject: owner, targetObject: owner);
            AddBuff((ObjAIBase)owner, owner, new BansheesVeilTimer(), 1, 1, refresh,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL);
        }
    }

    public class BansheesVeilTimer : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BansheesVeilTimer",
            BuffTextureName = "066_Sindoran_Shielding_Amulet.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    // Lifeline shield (Hexdrinker and Maw of Malmortius).
    public class Hexdrinker : BuffScript
    {
        private readonly float amount;
        private Shield? shield;

        public Hexdrinker(float amount = 250f) => this.amount = amount;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Hexdrinker",
            BuffTextureName = "3155_Hexdrinker.dds",
            AutoBuffActivateEffect = new[] { "hexTech_dmg_shield_birth.troy" },
        };

        public override void OnActivate()
        {
            shield = new Shield((ObjAIBase)owner, owner, false, true, amount);
            owner.AddShield(shield);
        }

        public override void OnUpdateActions()
        {
            if (shield!.IsConsumed())
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnDeactivate(bool expired) => owner.RemoveShield(shield!);
    }

    // Lifeline cooldown.
    public class HexdrinkerTimer : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HexdrinkerTimer",
            BuffTextureName = "3155_Hexdrinker.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }
}
