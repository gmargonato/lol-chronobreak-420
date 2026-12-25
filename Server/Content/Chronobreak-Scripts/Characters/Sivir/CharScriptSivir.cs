// Sivir CharScript & Passive - Fleet of Foot (patch 4.20)
// Self-contained in Chronobreak-Scripts (no CBProject-Converted SivirPassive dependency).
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace CharScripts
{
    public class CharScriptSivir : CharScript
    {
        private float lastTime2Executed;

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1, ref lastTime2Executed, true))
            {
                int qLevel = GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (qLevel > 0)
                {
                    int rank = System.Math.Clamp(qLevel, 1, 5);
                    float totalDamage = GetTotalAttackDamage(owner);
                    float adRatio = owner.Spells.Q.Data.Effect4Amount[rank];
                    SetSpellToolTipVar(totalDamage * adRatio, 1, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
                }
            }
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            spellName = GetSpellName(spell);
            if (spellName == nameof(Spells.SivirQ))
            {
                charVars.PercentOfAttack = 1;
            }
        }

        // Here and not on the Ricochet buff: every stack of it would listen and spend one each.
        public override void OnLaunchAttack(AttackableUnit target)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.Ricochet)) > 0)
            {
                SpellBuffRemoveStacks(owner, owner, nameof(Buffs.Ricochet), 1);
            }
        }

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.SivirPassive(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.SivirOnTheHuntPassive(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}

namespace Buffs
{
    // Fleet of Foot (4.20): hitting an enemy champion with basic attacks or abilities grants
    // flat Movement Speed (30/35/40/50 at levels 1/6/11/16, matching Sivir.ini Passive1Level1-4)
    // for 2 seconds.
    public class SivirPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SivirPassive",
            BuffTextureName = "Sivir_Sprint.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public static float GetMoveSpeedBonus(ObjAIBase unit)
        {
            int level = GetLevel(unit);
            if (level >= 16) return 50f;
            if (level >= 11) return 40f;
            if (level >= 6) return 35f;
            return 30f;
        }

        public override void OnActivate()
        {
            SetBuffToolTipVar(1, GetMoveSpeedBonus((ObjAIBase)owner));
        }

        public override void OnUpdateStats()
        {
            SetBuffToolTipVar(1, GetMoveSpeedBonus((ObjAIBase)owner));
        }

        private void TriggerHaste(AttackableUnit target)
        {
            if (target is Champion && target.Team != owner.Team)
            {
                float msBonus = GetMoveSpeedBonus((ObjAIBase)owner);
                AddBuff((ObjAIBase)owner, owner, new SivirPassiveSpeed(msBonus), 1, 1, 2f,
                    BuffAddType.RENEW_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            TriggerHaste(target);
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            if (damageSource == DamageSource.DAMAGE_SOURCE_SPELL ||
                damageSource == DamageSource.DAMAGE_SOURCE_SPELLAOE ||
                damageSource == DamageSource.DAMAGE_SOURCE_PROC)
            {
                TriggerHaste(target);
            }
        }
    }

    public class SivirPassiveSpeed : BuffScript
    {
        private readonly float moveSpeedBonus;

        public SivirPassiveSpeed(float moveSpeedBonus = 30f)
        {
            this.moveSpeedBonus = moveSpeedBonus;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "spine" },
            // Verified in ContentCache.json (old CBProject "Sivir_PassiveHaste.troy" did not exist).
            AutoBuffActivateEffect = new[] { "Sivir_Base_passivehaste.troy" },
            BuffName = "SivirPassiveSpeed",
            BuffTextureName = "Sivir_Sprint.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatMovementSpeedMod(owner, moveSpeedBonus);
        }
    }
}
