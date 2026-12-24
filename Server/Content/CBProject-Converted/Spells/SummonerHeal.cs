namespace Spells
{
    public class SummonerHeal : SpellScript
    {
        private const float BaseCooldown = 240;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void UpdateTooltip(int spellSlot)
        {
            SetSpellToolTipVar(HealAmount, 1, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(AdjustCooldown(), 3, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
        }

        public override float AdjustCooldown() => avatarVars.SummonerCooldown(BaseCooldown);

        private float HealAmount => 75 + 15 * GetLevel(owner);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            // The engine passes the clicked or most wounded ally, or the caster when there is none.
            Heal(owner);
            if (target != owner)
            {
                Heal(target);
                ApplyAssistMarker(attacker, target, 10);
            }
        }

        private void Heal(AttackableUnit unit)
        {
            bool recentlyHealed = GetBuffCountFromCaster(unit, unit, nameof(Buffs.SummonerHealCheck)) > 0;
            string effect = unit == owner ? "global_ss_heal.troy" : "global_ss_heal_02.troy";
            SpellEffectCreate(out _, out _, effect, bindObject: unit, targetObject: unit);
            IncHealth(unit, recentlyHealed ? HealAmount * 0.5f : HealAmount, owner);
            AddBuff(owner, unit, new Buffs.SummonerHeal(), 1, 1, 1, BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            AddBuff((ObjAIBase)unit, unit, new Buffs.SummonerHealCheck(), 1, 1, 35, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class SummonerHeal : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SummonerHeal",
            BuffTextureName = "Summoner_heal.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, 0.3f);
        }
    }
}
