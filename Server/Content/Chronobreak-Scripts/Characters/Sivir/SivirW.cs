// Sivir W - Ricochet (4.20).
// Fixes vs. the CBProject-Converted baseline (Spells/Ricochet.cs, Spells/RicochetAttack.cs):
//  - Buffs.Ricochet requested "SivirRicochetBuff.troy", which doesn't exist in
//    ContentCache.json; the real 4.20 particle is "Sivir_Base_W_Buff.troy".
//  - RicochetAttack's per-level damage table {20,35,50,65,80} was actually copy-pasted from
//    the orphaned/unused SivirWMarker.ini (not referenced by any spell/extraspell slot on
//    Sivir.ini) instead of the real W spell, SivirW.ini. The live data (Effect3Level =
//    50/55/60/65/70, matching the tooltip's "@Effect3Amount@% of total Attack Damage" for
//    bounced hits) is used instead.
// GetSpellTargetsHitPlusOne lives in the "Converted" Functions_CS helper, which
// Chronobreak-Scripts' Globals.cs doesn't statically import (unlike CBProject-Converted's).
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using Chronobreak.GameServer.API;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    public class SivirW : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            // Effect4 = 3 empowered attacks (SivirW.ini, 1-indexed).
            int attacks = (int)spell.Data.Effect4Amount[rank];
            if (attacks <= 0) attacks = 3;

            // Put the spell on cooldown once all empowered attacks are consumed (or window expires).
            SetSlotSpellCooldownTimeVer2(0, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            float fullCooldown = spell.GetCooldown(rank); // CDR already applied
            AddBuff(owner, owner, new Buffs.Ricochet(fullCooldown), attacks, attacks, 6f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // Shared TargetExecute logic for both the empowered attack and its bounces (ExtraSpell1 /
    // ExtraSpell3: SivirWAttack / SivirWAttackBounce only differ in missile speed/animation
    // data, not in damage math).
    public abstract class SivirWAttackBase : SpellScript
    {
        protected void DealRicochetDamage(AttackableUnit target)
        {
            int targetNum = GetSpellTargetsHitPlusOne(spell);
            float totalAd = GetTotalAttackDamage(owner);

            if (targetNum == 1)
            {
                // First target: a normal basic attack (ApplyAttackDamage=0 in the ini means the
                // engine won't apply it automatically, so the script must).
                ApplyDamage(attacker, target, totalAd, DamageType.DAMAGE_TYPE_PHYSICAL,
                    DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
            }
            else if (ApiFunctionManager.IsValidEnemyTarget(owner, target))
            {
                // The missile can still pick allies, wards or structures to bounce to; they take nothing.
                // Bounced targets: SivirW.ini Effect3Level1-5 = 50/55/60/65/70% of total AD (1-indexed).
                int rank = System.Math.Clamp(level, 1, 5);
                float percent = owner.Spells.W.Data.Effect3Amount[rank] / 100f;
                ApplyDamage(attacker, target, totalAd * percent, DamageType.DAMAGE_TYPE_PHYSICAL,
                    DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, attacker);
            }
        }
    }

    public class SivirWAttack : SivirWAttackBase
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            ChainMissileParameters = new()
            {
                CanHitCaster = false,
                CanHitEnemies = true,
                CanHitFriends = false,
                CanHitSameTarget = false,
                CanHitSameTargetConsecutively = false,
                MaximumHits = 6,
            },
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        // The blade leaves her hand: a cancelled wind-up costs no stack. Here and not on the Ricochet buff,
        // where every stack would listen and spend one each.
        public override void SelfExecute()
        {
            SpellBuffRemoveStacks(owner, owner, nameof(Buffs.Ricochet), 1);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            DealRicochetDamage(target);
        }
    }

    public class SivirWAttackBounce : SivirWAttackBase
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            ChainMissileParameters = new()
            {
                CanHitCaster = false,
                CanHitEnemies = true,
                CanHitFriends = false,
                CanHitSameTarget = false,
                CanHitSameTargetConsecutively = false,
                MaximumHits = 6,
            },
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            DealRicochetDamage(target);
        }
    }
}

namespace Buffs
{
    public class Ricochet : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "weapon", "" },
            // Was "SivirRicochetBuff.troy" (doesn't exist); real 4.20 particle below.
            AutoBuffActivateEffect = new[] { "Sivir_Base_W_Buff.troy", "" },
            BuffName = "Ricochet",
            BuffTextureName = "Sivir_Ricochet.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private readonly float spellCooldown;

        public Ricochet(float spellCooldown = default)
        {
            this.spellCooldown = spellCooldown;
        }

        public override void OnActivate()
        {
            int wLevel = GetSlotSpellLevel((ObjAIBase)owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, wLevel, false);
            SealSpellSlot(1, SpellSlotType.SpellSlots, (ObjAIBase)owner, true, SpellbookType.SPELLBOOK_CHAMPION);
            CancelAutoAttack(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            // Each stack is its own instance: only the last one to go ends Ricochet.
            if (GetBuffCountFromCaster(owner, owner, nameof(Ricochet)) > 1) // this one still counts
            {
                return;
            }
            SetSlotSpellCooldownTimeVer2(spellCooldown, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, (ObjAIBase)owner, false);
            RemoveOverrideAutoAttack(owner, false);
            SealSpellSlot(1, SpellSlotType.SpellSlots, (ObjAIBase)owner, false, SpellbookType.SPELLBOOK_CHAMPION);
        }
    }
}
