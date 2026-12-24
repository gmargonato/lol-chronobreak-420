namespace Spells
{
    public class SummonerBoost : SpellScript
    {
        private const float BaseCooldown = 210;
        private const float Duration = 3;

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

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            SpellEffectCreate(out _, out _, "Summoner_Cast.troy", bindObject: owner, targetObject: owner);
            SpellEffectCreate(out _, out _, "Global_SS_Cleanse.troy", bindObject: owner, targetObject: owner);
            SpellEffectCreate(out _, out _, "Global_SS_Cleanse_Avatar.troy", bindObject: owner, targetObject: owner);
            SpellBuffRemoveType(owner, BuffType.BLIND);
            SpellBuffRemoveType(owner, BuffType.SILENCE);
            SpellBuffRemoveType(owner, BuffType.STUN);
            SpellBuffRemoveType(owner, BuffType.TAUNT);
            SpellBuffRemoveType(owner, BuffType.SLOW);
            SpellBuffRemoveType(owner, BuffType.SNARE);
            SpellBuffRemoveType(owner, BuffType.SLEEP);
            SpellBuffRemoveType(owner, BuffType.FEAR);
            SpellBuffRemoveType(owner, BuffType.CHARM);
            SpellBuffClear(target, nameof(Buffs.SummonerExhaust));
            SpellBuffClear(target, nameof(Buffs.SummonerExhaustSlow));
            SpellBuffClear(target, nameof(Buffs.SummonerExhaustDebuff));
            SpellBuffClear(target, nameof(Buffs.SummonerDot));
            AddBuff(attacker, target, new Buffs.SummonerBoost(), 1, 1, Duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class SummonerBoost : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Cleanse",
            BuffTextureName = "Summoner_boost.dds",
        };

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            if (owner.Team != attacker.Team && type
                is BuffType.SNARE
                or BuffType.SLOW
                or BuffType.FEAR
                or BuffType.CHARM
                or BuffType.SLEEP
                or BuffType.STUN
                or BuffType.TAUNT
                or BuffType.BLIND
                or BuffType.SILENCE)
            {
                duration = Math.Max(0.3f, duration * 0.35f);
            }
            return true;
        }
    }
}
