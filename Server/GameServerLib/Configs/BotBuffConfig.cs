using System;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Logging;
using Chronobreak.GameServer.Scripting.CSharp;
using log4net;
using Newtonsoft.Json.Linq;

namespace Chronobreak.GameServer;

/// <summary>
/// A flat handicap given only to bot champions, to make up for what the AI can't do (positioning, trading, recall
/// timing). Read from the "aiBuffs" section of GameInfo.json; every number is a percentage (10 = +10%), except where
/// the name says otherwise, and 0 means "no change". Negative values are allowed (e.g. damageTakenPercent: -10 means
/// bots take 10% less damage; respawnTimePercent: -20 means bots respawn 20% faster).
/// The exception is the two jungle values, which apply to every champion carrying Smite, human players included.
/// When the section is missing or "enabled" is false, bots play with no bonus at all.
/// </summary>
public sealed class BotBuffConfig
{
    private static readonly ILog _logger = LoggerProvider.GetLogger();

    public bool Enabled { get; private init; }

    // Stats applied once when the bot spawns (they persist through death and level-ups).
    public float HealthPercent { get; private init; }
    public float AttackDamagePercent { get; private init; }
    public float AbilityPowerPercent { get; private init; }
    public float ArmorFlat { get; private init; }
    public float MagicResistFlat { get; private init; }
    public float AttackSpeedPercent { get; private init; }
    public float MoveSpeedFlat { get; private init; }
    /// <summary>Cooldown reduction in percentage points, added on top of items/runes (10 = 10% CDR).</summary>
    public float CooldownReductionPercent { get; private init; }
    public float HealthRegenPercent { get; private init; }
    public float ManaRegenPercent { get; private init; }
    /// <summary>Extra passive gold every 10 seconds (the base game gives 19 gold per 10 s on Summoner's Rift).</summary>
    public float GoldPer10Seconds { get; private init; }

    // Applied as the game runs.
    /// <summary>Damage bots (and their pets) deal, after armor/magic resist.</summary>
    public float DamageDealtPercent { get; private init; }
    /// <summary>Damage bots take, after armor/magic resist.</summary>
    public float DamageTakenPercent { get; private init; }
    public float ExperiencePercent { get; private init; }
    public float RespawnTimePercent { get; private init; }
    /// <summary>Extra non-true damage Smite carriers, bot or human (and their pets), deal to neutral jungle monsters (compensates for no leash).</summary>
    public float JungleDamageDealtPercent { get; private init; }
    /// <summary>Damage change Smite carriers, bot or human, take from neutral jungle monsters (negative = less damage taken).</summary>
    public float JungleDamageTakenPercent { get; private init; }

    /// <summary>No bonus at all.</summary>
    public static BotBuffConfig Disabled { get; } = new();

    /// <summary>Parses the "aiBuffs" section of GameInfo.json (null or missing: disabled).</summary>
    public static BotBuffConfig Parse(JToken? section)
    {
        if (section is not JObject s)
        {
            return Disabled;
        }
        float F(string key) => s.Value<float?>(key) ?? 0f;
        var config = new BotBuffConfig
        {
            Enabled = s.Value<bool?>("enabled") ?? false,
            HealthPercent = F("healthPercent"),
            AttackDamagePercent = F("attackDamagePercent"),
            AbilityPowerPercent = F("abilityPowerPercent"),
            ArmorFlat = F("armorFlat"),
            MagicResistFlat = F("magicResistFlat"),
            AttackSpeedPercent = F("attackSpeedPercent"),
            MoveSpeedFlat = F("moveSpeedFlat"),
            CooldownReductionPercent = F("cooldownReductionPercent"),
            HealthRegenPercent = F("healthRegenPercent"),
            ManaRegenPercent = F("manaRegenPercent"),
            GoldPer10Seconds = F("goldPer10Seconds"),
            DamageDealtPercent = F("damageDealtPercent"),
            DamageTakenPercent = Math.Max(-90f, F("damageTakenPercent")),
            ExperiencePercent = F("experiencePercent"),
            RespawnTimePercent = Math.Max(-90f, F("respawnTimePercent")),
            JungleDamageDealtPercent = F("jungleDamageDealtPercent"),
            JungleDamageTakenPercent = Math.Max(-90f, F("jungleDamageTakenPercent")),
        };
        _logger.Info(config.Enabled ? $"AI buffs: {config.FormatActiveSummary()}" : "AI buffs: off");
        _logger.Debug(config.Enabled ? $"AI buffs detail: {config}" : "AI buffs OFF (aiBuffs.enabled is false).");
        return config;
    }

    /// <summary>The stat part of the buff, added to a bot champion once at spawn.</summary>
    internal StatsModifier CreateStatsModifier()
    {
        var m = new StatsModifier();
        m.HealthPoints.PercentBonus = HealthPercent / 100f;
        m.AttackDamage.PercentBonus = AttackDamagePercent / 100f;
        m.AbilityPower.PercentBonus = AbilityPowerPercent / 100f;
        m.Armor.FlatBonus = ArmorFlat;
        m.MagicResist.FlatBonus = MagicResistFlat;
        m.AttackSpeedMultiplier.PercentBonus = AttackSpeedPercent / 100f;
        m.MoveSpeed.FlatBonus = MoveSpeedFlat;
        m.CooldownReduction.PercentBonus = CooldownReductionPercent / 100f;
        m.HealthRegeneration.PercentBonus = HealthRegenPercent / 100f;
        m.ManaRegeneration.PercentBonus = ManaRegenPercent / 100f;
        // Champion.Update pays GoldPerSecond.Total * AmbientGoldInterval every AmbientGoldInterval milliseconds,
        // i.e. 1000 * Total gold per real second. So +N gold per 10 s is a stat of N / 10 / 1000.
        m.GoldPerSecond.FlatBonus = GoldPer10Seconds / 10000f;
        return m;
    }

    /// <summary>Gives a bot champion its stat bonus. Call once, when the bot is created.</summary>
    internal void ApplyTo(Champion bot)
    {
        if (!Enabled || !bot.IsBot)
        {
            return;
        }
        bot.AddStatModifier(CreateStatsModifier());
    }

    /// <summary>
    /// Name of the buff that shows the handicap icon on bots. The game client only displays buffs it has data for, so
    /// GameServerConsole installs DATA/Spells/BotAdvantage.luaobj and its tooltip into the client at launch
    /// (see BotBuffHud). The buff itself does nothing: the bonuses are applied by <see cref="ApplyTo"/> and the hooks.
    /// </summary>
    public const string IconBuffName = "BotAdvantage";

    /// <summary>Adds the (purely visual) handicap buff icon to a bot champion.</summary>
    internal void ShowIcon(Champion bot)
    {
        if (Enabled && bot.IsBot)
        {
            API.ApiFunctionManager.AddBuff(IconBuffName, 25000f, 1, null, bot, bot);
        }
    }

    /// <summary>Tooltip lines describing the active bonuses (only the non-zero ones), for the client tooltip.</summary>
    public string DescribeForTooltip()
    {
        var lines = new System.Collections.Generic.List<string>();
        void Add(float v, string text) { if (v != 0) lines.Add(text); }
        Add(DamageDealtPercent, $"{DamageDealtPercent:+0;-0}% damage dealt");
        Add(DamageTakenPercent, $"{DamageTakenPercent:+0;-0}% damage taken");
        Add(HealthPercent, $"{HealthPercent:+0;-0}% maximum Health");
        Add(AttackDamagePercent, $"{AttackDamagePercent:+0;-0}% Attack Damage");
        Add(AbilityPowerPercent, $"{AbilityPowerPercent:+0;-0}% Ability Power");
        Add(ArmorFlat, $"{ArmorFlat:+0;-0} Armor");
        Add(MagicResistFlat, $"{MagicResistFlat:+0;-0} Magic Resist");
        Add(AttackSpeedPercent, $"{AttackSpeedPercent:+0;-0}% Attack Speed");
        Add(MoveSpeedFlat, $"{MoveSpeedFlat:+0;-0} Movement Speed");
        Add(CooldownReductionPercent, $"{CooldownReductionPercent:+0;-0}% Cooldown Reduction");
        Add(HealthRegenPercent, $"{HealthRegenPercent:+0;-0}% Health Regen");
        Add(ManaRegenPercent, $"{ManaRegenPercent:+0;-0}% Mana Regen");
        Add(GoldPer10Seconds, $"{GoldPer10Seconds:+0;-0} gold every 10 seconds");
        Add(ExperiencePercent, $"{ExperiencePercent:+0;-0}% Experience");
        Add(RespawnTimePercent, $"{RespawnTimePercent:+0;-0}% respawn time");
        Add(JungleDamageDealtPercent, $"Jungler: {JungleDamageDealtPercent:+0;-0}% damage to monsters");
        Add(JungleDamageTakenPercent, $"Jungler: {JungleDamageTakenPercent:+0;-0}% damage taken from monsters");
        return lines.Count == 0 ? "No bonuses." : string.Join("<br>", lines);
    }

    /// <summary>Final damage multiplier for <paramref name="attacker"/> hitting <paramref name="target"/>.</summary>
    internal float DamageMultiplier(AttackableUnit? attacker, AttackableUnit target, DamageType damageType = DamageType.DAMAGE_TYPE_PHYSICAL)
    {
        if (!Enabled)
        {
            return 1f;
        }
        float multiplier = 1f;
        if (IsBot(attacker))
        {
            multiplier *= 1f + DamageDealtPercent / 100f;
        }
        if (target is Champion { IsBot: true })
        {
            multiplier *= 1f + DamageTakenPercent / 100f;
        }
        // Jungle bonus for anyone carrying Smite, bot or human (compensates for solo clear with no leash; excludes true
        // damage so Smite stays fair).
        if (JungleDamageDealtPercent != 0 && target is NeutralMinion && damageType != DamageType.DAMAGE_TYPE_TRUE
            && IsJungler(attacker))
        {
            multiplier *= 1f + JungleDamageDealtPercent / 100f;
        }
        if (JungleDamageTakenPercent != 0 && attacker is NeutralMinion && target is Champion jungler && GenericBot.HasSmite(jungler))
        {
            multiplier *= 1f + JungleDamageTakenPercent / 100f;
        }
        return Math.Max(0f, multiplier);
    }

    /// <summary>Experience multiplier for a unit gaining experience.</summary>
    internal float ExperienceMultiplier(AttackableUnit unit) =>
        Enabled && unit is Champion { IsBot: true } ? Math.Max(0f, 1f + ExperiencePercent / 100f) : 1f;

    /// <summary>Respawn time multiplier for a champion.</summary>
    internal float RespawnMultiplier(Champion champion) =>
        Enabled && champion.IsBot ? 1f + RespawnTimePercent / 100f : 1f;

    /// <summary>A bot champion, or a pet/minion owned by one (e.g. a summoned pet).</summary>
    private static bool IsBot(AttackableUnit? unit) => unit switch
    {
        Champion c => c.IsBot,
        Minion { Owner: Champion owner } => owner.IsBot,
        _ => false
    };

    /// <summary>A champion carrying Smite (bot or human), or a pet/minion owned by one.</summary>
    private static bool IsJungler(AttackableUnit? unit) => unit switch
    {
        Champion c => GenericBot.HasSmite(c),
        Minion { Owner: Champion owner } => GenericBot.HasSmite(owner),
        _ => false
    };

    /// <summary>Compact summary showing only non-zero modifiers, for the startup console line.</summary>
    public string FormatActiveSummary()
    {
        var parts = new System.Collections.Generic.List<string>();
        void Add(float v, string text) { if (v != 0) parts.Add(text); }
        Add(HealthPercent, $"HP {HealthPercent:+0;-0}%");
        Add(AttackDamagePercent, $"AD {AttackDamagePercent:+0;-0}%");
        Add(AbilityPowerPercent, $"AP {AbilityPowerPercent:+0;-0}%");
        Add(ArmorFlat, $"armor {ArmorFlat:+0;-0}");
        Add(MagicResistFlat, $"MR {MagicResistFlat:+0;-0}");
        Add(AttackSpeedPercent, $"AS {AttackSpeedPercent:+0;-0}%");
        Add(MoveSpeedFlat, $"MS {MoveSpeedFlat:+0;-0}");
        Add(CooldownReductionPercent, $"CDR {CooldownReductionPercent:+0;-0}%");
        Add(HealthRegenPercent, $"HP regen {HealthRegenPercent:+0;-0}%");
        Add(ManaRegenPercent, $"mana regen {ManaRegenPercent:+0;-0}%");
        Add(GoldPer10Seconds, $"gold {GoldPer10Seconds:+0;-0}/10s");
        Add(DamageDealtPercent, $"damage dealt {DamageDealtPercent:+0;-0}%");
        Add(DamageTakenPercent, $"damage taken {DamageTakenPercent:+0;-0}%");
        Add(ExperiencePercent, $"XP {ExperiencePercent:+0;-0}%");
        Add(RespawnTimePercent, $"respawn {RespawnTimePercent:+0;-0}%");
        Add(JungleDamageDealtPercent, $"jungle dealt {JungleDamageDealtPercent:+0;-0}%");
        Add(JungleDamageTakenPercent, $"jungle taken {JungleDamageTakenPercent:+0;-0}%");
        return parts.Count == 0 ? "defaults (all 0)" : string.Join(", ", parts);
    }

    public override string ToString() =>
        $"health +{HealthPercent}%, AD +{AttackDamagePercent}%, AP +{AbilityPowerPercent}%, armor +{ArmorFlat}, MR +{MagicResistFlat}, " +
        $"attack speed +{AttackSpeedPercent}%, move speed +{MoveSpeedFlat}, CDR +{CooldownReductionPercent}%, " +
        $"health regen +{HealthRegenPercent}%, mana regen +{ManaRegenPercent}%, gold +{GoldPer10Seconds}/10s, " +
        $"damage dealt {DamageDealtPercent:+0;-0;0}%, damage taken {DamageTakenPercent:+0;-0;0}%, " +
        $"XP {ExperiencePercent:+0;-0;0}%, respawn time {RespawnTimePercent:+0;-0;0}%, " +
        $"jungle dealt {JungleDamageDealtPercent:+0;-0;0}%, jungle taken {JungleDamageTakenPercent:+0;-0;0}%";
}
