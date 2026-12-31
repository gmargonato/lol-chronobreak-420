// Sivir E - Spell Shield (4.20).
// Fixes vs. the CBProject-Converted baseline (Spells/SpellShield.cs):
//  - The shield bubble itself had no visual (only the generic "SpellBlock_eff.troy" proc flash
//    played on block/expiry); the 4.20 data has a dedicated shield-up particle,
//    "Sivir_Base_E_shield.troy", added here via AutoBuffActivateEffect.
//  - The Mana refund on a successful block was hardcoded to 150 instead of scaling with rank
//    (SivirE.ini Effect2Level1-5 = 80/95/110/125/140, matching the tooltip's
//    "Sivir regains @Effect2Amount@ Mana").
using Chronobreak.GameServer.GameObjects.SpellNS;
// GetIsAttackOverride(Spell) lives in the "Converted" Functions_CS helper, which
// Chronobreak-Scripts' Globals.cs doesn't statically import (unlike CBProject-Converted's).
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    public class SivirE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            // SivirE.ini Effect1Level1-5 = 1.5s shield duration (1-indexed).
            float duration = spell.Data.Effect1Amount[rank];
            if (duration <= 0) duration = 1.5f;
            AddBuff(owner, owner, new Buffs.SpellShield(), 1, 1, duration, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0);
        }
    }
}

namespace Buffs
{
    public class SpellShield : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            // 4.20 shield-up visual; "SpellBlock_eff.troy" below is still used for the block/expiry proc flash.
            AutoBuffActivateEffect = new[] { "Sivir_Base_E_shield.troy" },
            BuffName = "Spell Shield",
            BuffTextureName = "Sivir_SpellBlock.dds",
        };

        private bool willRemove;

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            if (willRemove)
            {
                return owner.Team == attacker.Team;
            }
            if (duration == 37037)
            {
                SpellEffectCreate(out _, out _, "SpellEffect_proc.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, target, default, default, false);
                willRemove = true;
                return false;
            }
            return true;
        }

        // Every tick (not with the slower stat update), so the shield is gone right after the blocked spell.
        public override void OnUpdateActions()
        {
            if (willRemove)
            {
                // SivirE.ini Effect2Level1-5 = 80/95/110/125/140 Mana (1-indexed).
                var ai = (ObjAIBase)owner;
                int rank = System.Math.Clamp(ai.Spells.E.Level, 1, 5);
                float manaRefund = ai.Spells.E.Data.Effect2Amount[rank];
                IncPAR(owner, manaRefund);
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            // Attacks go through; the attack damage of a spell (Parrrley) does not.
            if (willRemove && (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || Spell.Landing != null))
            {
                damageAmount = 0;
            }
        }

        public override void OnBeingSpellHit(ObjAIBase attacker, Spell spell, SpellScriptMetadata spellVars)
        {
            SetTriggerUnit(attacker);
            ObjAIBase shieldOwner = GetBuffCasterUnit();
            if (shieldOwner.Team == attacker.Team)
            {
                return;
            }
            bool isAttack = GetIsAttackOverride(spell);
            if (isAttack || spellVars.DoesntBreakShields)
            {
                return;
            }
            willRemove = true;
            SpellEffectCreate(out _, out _, "SpellEffect_proc.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, shieldOwner, false, shieldOwner, default, default, target, default, default, false);
        }
    }
}
