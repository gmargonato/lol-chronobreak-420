using Chronobreak.GameServer;
using Newtonsoft.Json;
using static Check;

internal static class TuningTests
{
    public static void Run()
    {
        var defaults = BotSettings.Parse("{}");
        That(defaults.DecisionInterval == 0.1f && defaults.SightRange == 1200f
            && defaults.LastHitWalk == 160f && defaults.TradeCooldown == 3.5f
            && defaults.LostTradeCooldown == 7f && defaults.WardTripSeconds == 9f
            && defaults.SupportSpacingScale == 80f && defaults.RotationRange == 3300f
            && defaults.DangerLimit == 0.5f && defaults.CommitmentSeconds == 0.45f
            && defaults.SwitchMargin == 4f, "An empty tuning file keeps the built-in values.");
        That(defaults.ForRole(BotRole.Top).RecallHealth == 0.22f
            && defaults.ForRole(BotRole.Mid).ChaseReach == 400f
            && defaults.ForRole(BotRole.Adc).AbilityFarm
            && !defaults.ForRole(BotRole.Support).AbilityFarm
            && defaults.ForRole(BotRole.Jungle).InvadeChance == 0.30f, "Every role keeps its built-in profile.");

        var tuned = BotSettings.Parse("""
            {
                "decisionInterval": 0.2,
                "sightRange": 1450,
                "lastHitWalk": 150,
                "tradeCooldown": 4,
                "lostTradeCooldown": 8,
                "wardTripSeconds": 5,
                "supportSpacingScale": 72,
                "rotationRange": 3000,
                "dangerLimit": 0.6,
                "commitmentSeconds": 0.7,
                "switchMargin": 6,
                "roles": {
                    "Adc": { "abilityFarm": false, "chaseReach": 250 },
                    "Jungle": { "engageAdvantage": -0.25 }
                }
            }
            """);
        That(tuned.DecisionInterval == 0.2f && tuned.SightRange == 1450f && tuned.LastHitWalk == 150f
            && tuned.TradeCooldown == 4f && tuned.LostTradeCooldown == 8f && tuned.WardTripSeconds == 5f
            && tuned.SupportSpacingScale == 72f && tuned.RotationRange == 3000f && tuned.DangerLimit == 0.6f
            && tuned.CommitmentSeconds == 0.7f && tuned.SwitchMargin == 6f, "Global numbers load as specified.");
        That(tuned.ForRole(BotRole.Adc) == defaults.ForRole(BotRole.Adc) with { AbilityFarm = false, ChaseReach = 250f },
            "Each role override patches only the requested values.");
        That(tuned.ForRole(BotRole.Mid) == defaults.ForRole(BotRole.Mid)
            && tuned.ForRole(BotRole.Jungle).EngageAdvantage == -0.25f, "Role overrides are independent.");

        Reject("""{"sightRnage":1200}""", "sightRnage");
        Reject("""{"dangerLimit":1.2}""", "dangerLimit");
        Reject("""{"dangerLimit":NaN}""", "dangerLimit");
        Reject("""{"wardTripSeconds":Infinity}""", "wardTripSeconds");
        Reject("""{"switchMargin":99999999999999999999999999999}""", "switchMargin");
        Reject("""{"lastHitWalk":"160"}""", "lastHitWalk");
        Reject("""{"commitmentSeconds":null}""", "commitmentSeconds");
        Reject("""{"tradeCooldown":8}""", "lostTradeCooldown");
        Reject("""{"sightRange":1400,"sightRange":1500}""", "sightRange");
        Reject("""{"roles":[]}""", "roles");
        Reject("""{"roles":{"Carry":{"chaseReach":250}}}""", "Carry");
        Reject("""{"roles":{"2":{"chaseReach":250}}}""", "2");
        Reject("""{"roles":{"Adc":{"wrong":250}}}""", "roles.Adc.wrong");
        Reject("""{"roles":{"Adc":{"chaseReach":-10}}}""", "roles.Adc.chaseReach");
        Reject("""{"roles":{"Adc":{"abilityFarm":1}}}""", "roles.Adc.abilityFarm");
    }

    private static void Reject(string json, string setting)
    {
        try
        {
            BotSettings.Parse(json);
        }
        catch (JsonException error)
        {
            That(error.Message.Contains(setting, StringComparison.Ordinal), $"Invalid tuning identifies '{setting}'.");
            return;
        }
        throw new InvalidOperationException($"Invalid tuning accepted for '{setting}'.");
    }
}
