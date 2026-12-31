// Nunu CharScript & Passive - Visionary (patch 4.20)
// Ported from CBProject-Converted/Characters/Nunu/Scripts/CharScriptNunu.cs + Visionary*.cs
// so Nunu has no fallback dependency on CBProject-Converted.
// 4.20 tooltip: "After 5 basic attacks, Nunu's next spell will cost no Mana."
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace CharScripts
{
    public class CharScriptNunu : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [2, 1, 3];    // E -> W -> R (Q consume is minion/heal only)
        public override int[]? BotSkillOrder => [2, 0, 1];      // Max E -> Q -> W
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.Visionary)) == 0)
            {
                AddBuff(owner, owner, new Buffs.Visionary_Counter(), 5, 1, 25000, BuffAddType.STACKS_AND_RENEWS, BuffType.AURA, 0, true, false, false);
            }
        }

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.Visionary_marker(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}

namespace Buffs
{
    public class Visionary_marker : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Visionary",
            BuffTextureName = "Yeti_FrostNova.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class Visionary_Counter : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Visionary Counter",
            BuffTextureName = "Yeti_FrostNova_Charging.dds",
        };

        public override void OnActivate()
        {
            int count = GetBuffCountFromCaster(owner, owner, nameof(Buffs.Visionary_Counter));
            if (count >= 5)
            {
                AddBuff((ObjAIBase)owner, owner, new Buffs.Visionary(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                SpellBuffRemoveStacks(owner, (ObjAIBase)owner, nameof(Buffs.Visionary_Counter), 0);
            }
        }
    }

    public class Visionary : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Visionary_buf.troy" },
            BuffName = "Visions",
            BuffTextureName = "Yeti_FrostNova.dds",
            NonDispellable = true,
        };

        private static void ApplyFreeSpellCosts(ObjAIBase ai)
        {
            for (int slot = 0; slot < 4; slot++)
            {
                var s = ai.Spells[slot];
                if (s != null && s.Level > 0)
                {
                    int rank = System.Math.Clamp(s.Level, 1, 5);
                    float manaCost = s.Data.ManaCost[rank];
                    if (manaCost > 0)
                    {
                        SetPARCostInc(ai, slot, SpellSlotType.SpellSlots, -manaCost, PrimaryAbilityResourceType.MANA);
                    }
                }
            }
        }

        public override void OnActivate()
        {
            ApplyFreeSpellCosts((ObjAIBase)owner);
        }

        public override void OnUpdateStats()
        {
            // Keep costs at 0 even if Nunu levels up a spell while Visionary is ready.
            ApplyFreeSpellCosts((ObjAIBase)owner);
        }

        public override void OnDeactivate(bool expired)
        {
            var ai = (ObjAIBase)owner;
            for (int slot = 0; slot < 4; slot++)
            {
                SetPARCostInc(ai, slot, SpellSlotType.SpellSlots, 0, PrimaryAbilityResourceType.MANA);
            }
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellName == nameof(Spells.AbsoluteZero2))
            {
                return;
            }
            if (!spellVars.DoesntTriggerSpellCasts)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }
}
