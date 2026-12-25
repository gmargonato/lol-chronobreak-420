using System;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

// Rengar's Bonetooth Necklaces. Rengar's own kit is not implemented, so only the parts that do not need it work:
// trophies, the speed at 3 trophies and the better trinket at 6. The leap and ultimate bonuses are missing.
// The Black Spear (3599) has no script: Kalista is not playable.
namespace ItemPassives
{
    public abstract class BonetoothNecklace : TrinketItem
    {
        // The trinket the necklace's active turns into, as on the item's third stage in the data.
        protected abstract string UpgradedSpell { get; }
        private float lastCombat = float.MinValue;

        private int Trophies => GetBuffCountFromAll(owner, nameof(Buffs.RengarTrophyStacks));

        public override void OnActivate()
        {
            base.OnActivate();
            Upgrade();
        }

        // A purchase sets the item's own spell again after OnActivate.
        public override void OnUpdateActions() => Upgrade();

        public override void OnKill(AttackableUnit target) => Collect(target);

        public override void OnAssist(ObjAIBase killer, AttackableUnit target) => Collect(target);

        private void Collect(AttackableUnit dead)
        {
            if (dead is Champion)
            {
                AddBuff(owner, owner, new Buffs.RengarTrophyStacks(), 20, 1, 25000, BuffAddType.STACKS_AND_RENEWS, BuffType.COUNTER, 0, true, false, false);
                Upgrade();
            }
        }

        private void Upgrade()
        {
            if (Trophies >= 6)
            {
                SwapSpell(UpgradedSpell);
            }
        }

        public override void OnTakeDamage(ObjAIBase source, ref float damageAmount, DamageType damageType, DamageSource damageSource)
            => lastCombat = GetGameTime();

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
            => lastCombat = GetGameTime();

        public override void OnUpdateStats()
        {
            if (Trophies >= 3 && (GetGameTime() - lastCombat >= 5 || IsInBrush(owner)))
            {
                IncFlatMovementSpeedMod(owner, 25);
            }
        }
    }

    public class ItemID_3166 : BonetoothNecklace
    {
        protected override string UpgradedSpell => "TrinketTotemLvl2";
    }

    public class ItemID_3405 : BonetoothNecklace
    {
        protected override string UpgradedSpell => nameof(Spells.RelicSpotter);
    }

    public class ItemID_3411 : BonetoothNecklace
    {
        protected override string UpgradedSpell => nameof(Spells.TrinketOrbLvl2);
    }
}

namespace Buffs
{
    public class RengarTrophyStacks : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RengarTrophyStacks",
            BuffTextureName = "3166_Bonetooth_Necklace_Y_1.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }
}
