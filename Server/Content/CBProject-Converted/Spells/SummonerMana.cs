namespace Spells
{
    public class SummonerMana : SpellScript
    {
        private const float BaseCooldown = 180;
        private const float ManaPercent = 0.4f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void UpdateTooltip(int spellSlot)
        {
            SetSpellToolTipVar(ManaPercent * 100, 1, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(AdjustCooldown(), 3, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
        }

        public override float AdjustCooldown() => avatarVars.SummonerCooldown(BaseCooldown);

        public override void SelfExecute()
        {
            SpellEffectCreate(out _, out _, "Summoner_Cast.troy", bindObject: owner, targetObject: owner);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 600, SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes, default, true))
            {
                string effect = unit == owner ? "global_ss_clarity.troy" : "global_ss_clarity_02.troy";
                SpellEffectCreate(out _, out _, effect, bindObject: unit, targetObject: unit);
                IncPAR(unit, GetMaxPAR(unit, PrimaryAbilityResourceType.MANA) * ManaPercent, PrimaryAbilityResourceType.MANA);
            }
        }
    }
}
