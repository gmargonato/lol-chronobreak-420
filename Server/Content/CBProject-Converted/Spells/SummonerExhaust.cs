namespace Spells
{
    public class SummonerExhaust : SpellScript
    {
        private const float BaseCooldown = 210;
        private const float Duration = 2.5f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void UpdateTooltip(int spellSlot)
        {
            SetSpellToolTipVar(AdjustCooldown(), 1, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(40, 2, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(30, 3, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(10, 4, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
        }

        public override float AdjustCooldown() => avatarVars.SummonerCooldown(BaseCooldown);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            SpellEffectCreate(out _, out _, "Summoner_Cast.troy", bindObject: owner, targetObject: owner);
            AddBuff(attacker, target, new Buffs.SummonerExhaustSlow(), 1, 1, Duration, BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            AddBuff(attacker, target, new Buffs.SummonerExhaust(), 1, 1, Duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            AddBuff(attacker, target, new Buffs.SummonerExhaustDebuff(), 1, 1, Duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, true);
        }
    }
}

namespace Buffs
{
    public class SummonerExhaust : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "Buffbone_Glb_Ground_Loc", },
            AutoBuffActivateEffect = new[] { "Global_SS_Exhaust.troy", },
            BuffName = "SummonerExhaustDebuff",
            BuffTextureName = "Summoner_Exhaust.dds",
        };

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType != DamageType.DAMAGE_TYPE_TRUE && damageSource != DamageSource.DAMAGE_SOURCE_INTERNALRAW)
            {
                damageAmount *= 0.6f;
            }
        }
    }
}
