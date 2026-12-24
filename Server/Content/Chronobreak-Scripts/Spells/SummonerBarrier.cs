using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerLib.Services;

namespace Spells
{
    /// <summary>
    /// Barrier (4.20): "Shields your champion for 115-455 (depending on champion level) for 2 seconds." 210 s cooldown
    /// (from SummonerBarrier.ini). The engine consumes the shield as damage lands and the buff removes what is left of it
    /// when it ends, without touching other shields.
    /// </summary>
    public class SummonerBarrier : SpellScript
    {
        public const float Duration = 2f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public static float ShieldAmount(AttackableUnit unit) => 95f + 20f * GetLevel(unit);

        public override void UpdateTooltip(int spellSlot)
        {
            SetSpellToolTipVar(ShieldAmount(owner), 1, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
            SetSpellToolTipVar(AdjustCooldown(), 2, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
        }

        public override float AdjustCooldown() => avatarVars.SummonerCooldown(210);

        public override void SelfExecute()
        {
            var cast = new EffectEmitter("", "global_ss_barrier_activate.troy", owner, owner, owner, lifetime: 1f);
            SpecialEffectService.SpawnFx([cast], owner.NetId);
            AddBuff(owner, owner, new Buffs.SummonerBarrier(ShieldAmount(owner)), 1, 1, Duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true);
        }
    }
}

namespace Buffs
{
    public class SummonerBarrier : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SummonerBarrier",
            BuffTextureName = "SummonerBarrier.dds",
        };

        private readonly float amount;
        private EffectEmitter? bubble;
        private Shield? shield;

        public SummonerBarrier(float amount = 0)
        {
            this.amount = amount;
        }

        public override void OnActivate()
        {
            shield = AddShield((ObjAIBase)owner, owner, amount, true, true);
            bubble = new EffectEmitter("", "global_ss_barrier.troy", owner, owner, owner);
            SpecialEffectService.SpawnFx([bubble], owner.NetId);
        }

        public override void OnUpdateActions()
        {
            if (shield is { Amount: <= 0 })
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (shield != null)
            {
                RemoveShield(owner, shield);
            }
            bubble?.SetToRemove();
        }
    }
}
