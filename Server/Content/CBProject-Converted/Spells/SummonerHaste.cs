namespace Spells
{
    public class SummonerHaste : SpellScript
    {
        private const float BaseCooldown = 210;
        private const float SpeedBonus = 0.27f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void UpdateTooltip(int spellSlot)
        {
            SetSpellToolTipVar(SpeedBonus * 100, 1, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(AdjustCooldown(), 2, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
        }

        public override float AdjustCooldown() => avatarVars.SummonerCooldown(BaseCooldown);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            SpellEffectCreate(out _, out _, "Summoner_Cast.troy", bindObject: owner, targetObject: owner);
            AddBuff(owner, target, new Buffs.SummonerHaste(SpeedBonus), 1, 1, 10, BuffAddType.RENEW_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class SummonerHaste : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_SS_Ghost.troy", "Global_SS_Ghost_cas.troy", },
            BuffName = "Haste",
            BuffTextureName = "Summoner_haste.dds",
        };

        readonly float moveSpeedMod;

        public SummonerHaste(float moveSpeedMod = default)
        {
            this.moveSpeedMod = moveSpeedMod;
        }

        public override void OnActivate()
        {
            SetGhosted(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            SetGhosted(owner, false);
        }

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, moveSpeedMod);
            SetGhosted(owner, true);
        }
    }
}
