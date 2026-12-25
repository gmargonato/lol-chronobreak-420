// Cooldown reduction and penetration passives. Unnamed uniques stack across different items, so they need no checks.
namespace ItemPassives
{
    // 10% cooldown reduction, not in the item data
    public class ItemID_3067 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentCooldownMod(owner, -0.1f);
    }

    public class ItemID_3108 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentCooldownMod(owner, -0.1f);
    }

    public class ItemID_3024 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentCooldownMod(owner, -0.1f);
    }

    public class ItemID_3101 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentCooldownMod(owner, -0.1f);
    }

    public class ItemID_3114 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentCooldownMod(owner, -0.1f);
    }

    // The Brutalizer
    public class ItemID_3134 : ItemScript
    {
        public override void OnUpdateStats()
        {
            IncPercentCooldownMod(owner, -0.1f);
            IncFlatArmorPenetrationMod(owner, Effect(2));
        }
    }

    // Last Whisper
    public class ItemID_3035 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentArmorPenetrationMod(owner, Effect(1));
    }

    // Void Staff
    public class ItemID_3135 : ItemScript
    {
        public override void OnUpdateStats() => IncPercentMagicPenetrationMod(owner, Effect(1));
    }

    // Haunting Guise
    public class ItemID_3136 : ItemScript
    {
        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["EyesOfPain"] = 1 };

        public override void OnUpdateStats()
        {
            if (IsUniqueActive("EyesOfPain"))
            {
                IncFlatMagicPenetrationMod(owner, Effect(1));
            }
        }
    }

    // Sorcerer's Shoes: everything is in the item data. Empty to replace the legacy script.
    public class ItemID_3020 : ItemScript
    {
    }
}
