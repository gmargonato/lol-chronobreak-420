namespace Spells
{
    public class SummonerRevive : SpellScript
    {
        private const float BaseCooldown = 540;
        private const float SpeedBonus = 1.25f;
        private const float SpeedDuration = 12;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void UpdateTooltip(int spellSlot)
        {
            SetSpellToolTipVar(AdjustCooldown(), 2, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(SpeedBonus * 100, 3, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
        }

        public override float AdjustCooldown() => avatarVars.SummonerCooldown(BaseCooldown);

        public override bool CanCast() => IsDead(owner);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            ReincarnateHero(owner);
            SpellEffectCreate(out _, out _, "Global_SS_Revive.troy", bindObject: owner, targetObject: owner);
            AddBuff(owner, owner, new Buffs.SummonerReviveSpeedBoost(SpeedBonus, SpeedDuration), 1, 1, SpeedDuration, BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }
}
