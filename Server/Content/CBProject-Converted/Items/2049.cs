namespace ItemPassives
{
    // Sightstone / Ruby Sightstone charges (patch 4.20): 4 / 5 ward charges, refilled at the shop.
    // Charges are the stacks of Buffs.ItemGhostWardCharge; Spells.ItemGhostWard consumes them.
    public abstract class SightstoneChargesBase : ItemScript
    {
        protected abstract int MaxCharges { get; }
        float lastTimeExecuted;

        public override void OnActivate()
        {
            FillCharges();
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(0.5f, ref lastTimeExecuted, false) && owner is Champion champion && champion.ShopEnabled)
            {
                FillCharges();
            }
        }

        public override void OnDeactivate()
        {
            // Keep the charges if the player still holds a Sightstone (e.g. two of them).
            if (!owner.ItemInventory.HasItem(2049) && !owner.ItemInventory.HasItem(2045))
            {
                SpellBuffClear(owner, nameof(Buffs.ItemGhostWardCharge));
            }
        }

        private void FillCharges()
        {
            int max = MaxCharges;
            // With both Sightstones held, use the larger maximum.
            if (owner.ItemInventory.HasItem(2045))
            {
                max = Math.Max(max, 5);
            }
            int current = GetBuffCountFromAll(owner, nameof(Buffs.ItemGhostWardCharge));
            for (int i = current; i < max; i++)
            {
                AddBuff(owner, owner, new Buffs.ItemGhostWardCharge(), max, 1, 25000, BuffAddType.STACKS_AND_RENEWS, BuffType.COUNTER, 0, true, false, false);
            }
        }
    }

    public class ItemID_2049 : SightstoneChargesBase
    {
        protected override int MaxCharges => 4;
    }

    public class ItemID_2045 : SightstoneChargesBase
    {
        protected override int MaxCharges => 5;
    }
}
