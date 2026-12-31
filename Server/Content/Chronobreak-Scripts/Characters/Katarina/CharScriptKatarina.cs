using System;
using GameServerCore;
using Katarina;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace CharScripts
{
    public class CharScriptKatarina : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [0, 2, 1, 3]; // Q -> E -> W -> R
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.35f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.Voracity(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (target is Champion && target.Team != owner.Team && damageAmount > 0)
            {
                KatarinaPackage.RecordChampionDamage(owner, target);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            if (target is Champion && target.Team != owner.Team)
            {
                KatarinaPackage.TriggerVoracity(owner, target);
            }
        }

        public override void OnAssist(ObjAIBase killer, AttackableUnit target)
        {
            if (target is Champion && target.Team != owner.Team && KatarinaPackage.DamagedRecently(owner, target))
            {
                KatarinaPackage.TriggerVoracity(owner, target);
            }
        }
    }
}

namespace Buffs
{
    public class Voracity : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Voracity",
            BuffTextureName = "Katarina_Voracity.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }
}
