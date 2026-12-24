namespace Spells
{
    public class SummonerClairvoyance : SpellScript
    {
        private const float BaseCooldown = 60;
        private const float Duration = 5;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };

        public override void UpdateTooltip(int spellSlot)
        {
            SetSpellToolTipVar(Duration, 1, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(AdjustCooldown(), 2, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
        }

        public override float AdjustCooldown() => avatarVars.SummonerCooldown(BaseCooldown);

        public override void SelfExecute()
        {
            SpellEffectCreate(out _, out _, "Summoner_Cast.troy", bindObject: owner, targetObject: owner);
            Vector3 targetPos = GetSpellTargetPos(spell);
            TeamId teamID = GetTeamID_CS(owner);
            SpellEffectCreate(out EffectEmitter allyEffect, out EffectEmitter enemyEffect, "Global_SS_Clairvoyance_Green.troy", "Global_SS_Clairvoyance_Red.troy", teamID, pos: targetPos, targetObject: owner);
            Region bubble = AddPosPerceptionBubble(teamID, 1200, targetPos, Duration, default, false);
            AddBuff(attacker, owner, new Buffs.SummonerClairvoyance(allyEffect, enemyEffect, bubble), 1, 1, Duration, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class SummonerClairvoyance : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            PersistsThroughDeath = true,
        };

        readonly EffectEmitter allyEffect;
        readonly EffectEmitter enemyEffect;
        readonly Region bubble;

        public SummonerClairvoyance(EffectEmitter allyEffect = default, EffectEmitter enemyEffect = default, Region bubble = default)
        {
            this.allyEffect = allyEffect;
            this.enemyEffect = enemyEffect;
            this.bubble = bubble;
        }

        public override void OnDeactivate(bool expired)
        {
            RemovePerceptionBubble(bubble);
            SpellEffectRemove(allyEffect);
            SpellEffectRemove(enemyEffect);
        }
    }
}
