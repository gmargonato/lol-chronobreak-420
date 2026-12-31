using GameServerCore;
using Syndra;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace CharScripts
{
    public class CharScriptSyndra : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [0, 2, 1, 3];
        public override int[]? BotSkillOrder => [0, 2, 1];
        public override float BotManaReserve => 0.22f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        private SyndraFollower? syndraFollower;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.SyndraPassive(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);

            if (syndraFollower is null)
            {
                syndraFollower = new SyndraFollower(owner);
                syndraFollower.OnActivate();
            }
        }

        public override void OnLevelUpSpell(int slot)
        {
            // Transcendent max-rank upgrades:
            // E rank 5: swap to SyndraE5 (+50% cone width)
            if (slot == 2)
            {
                int eRank = GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (eRank >= 5 && GetSlotSpellName(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) == "SyndraE")
                {
                    float cd = owner.Spells.E.CurrentCooldown;
                    SetSpell(owner, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, "SyndraE5");
                    owner.Spells.E.SetCooldown(cd);
                }
            }
            // R rank 3: +75 cast range (675 -> 750)
            else if (slot == 3)
            {
                int rRank = GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (rRank >= 3 && owner.Spells.R is not null)
                {
                    // Data is shared by every Syndra: only the rank 3 entry may change. A display override
                    // would give a Syndra who is below rank 3 the long range too.
                    owner.Spells.R.Data.CastRange[3] = 750f;
                }
            }
        }

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie)
        {
            syndraFollower?.OnDeath();
            SyndraPackage.ClearHeld(owner);
        }

        public override void OnResurrect()
        {
            owner.PlayAnimation("Respawn", 0, 0, 1, (AnimationFlags)230);
            syndraFollower?.OnResurrect();
        }
    }
}

namespace Buffs
{
    public class SyndraHit : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SyndraHit",
        };
    }

    public class SyndraPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SyndraPassive",
            BuffTextureName = "SyndraPassive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }
}
