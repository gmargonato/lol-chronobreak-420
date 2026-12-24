namespace Spells
{
    public class SummonerDot : SpellScript
    {
        private const float BaseCooldown = 210;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
        };

        public override void UpdateTooltip(int spellSlot)
        {
            SetSpellToolTipVar(5 * Buffs.SummonerDot.DamagePerTick(GetLevel(owner)), 1, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(AdjustCooldown(), 2, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
        }

        public override float AdjustCooldown() => avatarVars.SummonerCooldown(BaseCooldown);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            SpellEffectCreate(out _, out _, "Summoner_Cast.troy", bindObject: owner, targetObject: owner);
            AddBuff(attacker, target, new Buffs.SummonerDot(GetLevel(owner)), 1, 1, 5, BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
            AddBuff((ObjAIBase)target, target, new Buffs.Internal_50MS(), 1, 1, 5, BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            AddBuff(attacker, target, new Buffs.GrievousWound(), 1, 1, 5, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class SummonerDot : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SummonerIgnite",
            BuffTextureName = "SummonerIgnite.dds",
        };

        readonly int level;
        EffectEmitter dotPart;
        Region vision;
        float lastTimeExecuted;

        public SummonerDot(int level = 1)
        {
            this.level = level;
        }

        public static float DamagePerTick(int level) => 10 + 4 * level;

        public override void OnActivate()
        {
            SpellEffectCreate(out dotPart, out _, "Global_SS_Ignite.troy", bindObject: owner, boneName: "C_BUFFBONE_GLB_CHEST_LOC", targetObject: owner);
            // Shows the target through fog of war, but not through stealth.
            vision = AddUnitPerceptionBubble(GetTeamID_CS(attacker), 100, owner, 5, default, default, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(dotPart);
            RemovePerceptionBubble(vision);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1, ref lastTimeExecuted, true))
            {
                ApplyDamage(attacker, owner, DamagePerTick(level), DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_DEFAULT, 1, 0, 1, false, false, attacker);
            }
        }
    }
}
