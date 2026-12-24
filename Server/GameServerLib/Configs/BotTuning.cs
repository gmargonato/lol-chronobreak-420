namespace Chronobreak.GameServer;

/// <summary>
/// Per-role baselines for survival, fighting and farming.
/// </summary>
public sealed record BotTuning
{
    public BotRole Role { get; init; } = BotRole.Mid;

    // Survival
    /// <summary>Health share at which the bot goes home (laners use their own recall logic on top).</summary>
    public float RecallHealth { get; init; } = 0.25f;
    /// <summary>Share of max HP lost in 2 s that makes the bot back off for a moment.</summary>
    public float BurstRetreat { get; init; } = 0.29f;

    // Fighting
    /// <summary>Health-ratio lead (plus 0.15 per extra ally) needed to start a fight with a champion.</summary>
    public float EngageAdvantage { get; init; } = 0f;
    /// <summary>Enemy health share under which the bot treats a target as killable and commits.</summary>
    public float KillThreshold { get; init; } = 0.33f;
    /// <summary>Extra distance beyond attack range the bot will walk to start a fight.</summary>
    public float ChaseReach { get; init; } = 400f;
    /// <summary>The ultimate is held unless the target is under this health share (or the bot is in danger).</summary>
    public float UltimateHoldHealth { get; init; } = 0.65f;

    // Farming
    /// <summary>Whether the bot spends abilities on minion waves (and needs this mana share to do so).</summary>
    public bool AbilityFarm { get; init; } = false;
    public float AbilityFarmMana { get; init; } = 0.7f;

    // Jungle
    /// <summary>Bonus added to the value of invading an enemy camp.</summary>
    public float InvadeChance { get; init; } = 0.15f;

    /// <summary>The tuning for a role.</summary>
    public static BotTuning For(BotRole role) => BotSettings.Current.ForRole(role);

    internal static BotTuning DefaultsFor(BotRole role) => role switch
    {
        // Frozen: the values the jungle plan was built and tested with.
        BotRole.Jungle => new BotTuning
        {
            Role = role,
            RecallHealth = 0.20f,
            BurstRetreat = 0.40f,
            EngageAdvantage = -0.15f,
            KillThreshold = 0.40f,
            ChaseReach = 660f,
            UltimateHoldHealth = 0.55f,
            InvadeChance = 0.30f,
            AbilityFarm = false,
            AbilityFarmMana = 0.7f
        },
        BotRole.Adc => new BotTuning
        {
            Role = role,
            RecallHealth = 0.25f,
            BurstRetreat = 0.26f,
            KillThreshold = 0.35f,
            ChaseReach = 300f,
            UltimateHoldHealth = 0.55f,
            AbilityFarm = true,
            AbilityFarmMana = 0.6f
        },
        BotRole.Support => new BotTuning
        {
            Role = role,
            RecallHealth = 0.25f,
            BurstRetreat = 0.28f,
            EngageAdvantage = 0.05f,
            KillThreshold = 0.35f,
            ChaseReach = 300f,
            UltimateHoldHealth = 0.55f,
            AbilityFarm = false
        },
        BotRole.Top => new BotTuning
        {
            Role = role,
            RecallHealth = 0.22f,
            BurstRetreat = 0.34f,
            KillThreshold = 0.35f,
            ChaseReach = 480f,
            UltimateHoldHealth = 0.6f,
            AbilityFarm = true,
            AbilityFarmMana = 0.6f
        },
        _ => new BotTuning
        {
            Role = role,
            RecallHealth = 0.25f,
            BurstRetreat = 0.29f,
            KillThreshold = 0.35f,
            ChaseReach = 400f,
            UltimateHoldHealth = 0.6f,
            AbilityFarm = true,
            AbilityFarmMana = 0.6f
        }
    };

    public override string ToString() => Role.ToString();
}
