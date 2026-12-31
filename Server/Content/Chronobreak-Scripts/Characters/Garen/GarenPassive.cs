using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerLib.Services;

namespace CharScripts
{
    // Wires up Garen's permanent passive (Perseverance) and, via OnLevelUpSpell, Courage's passive
    // bonus-Armor/bonus-MR buff (GarenWPassive, see Garen/GarenW.cs) - active as soon as W is put
    // into a rank, not only after the active is first cast.
    //
    // APBonusDamageToTowers and GarenRunCycleManager (preload: apbonusdamagetotowers,
    // garenruncyclemanager) are NOT implemented here:
    //  - APBonusDamageToTowers is a shared/global buff (used by many champions, not Garen-specific
    //    bonus damage) that belongs to the engine/shared script set, not a Garen-owned file; Garen
    //    has no AP scaling on towers in 4.20, so there is nothing Garen-specific to add.
    //  - GarenRunCycleManager only drives the visual run-cycle animation blending tied to
    //    GarenQHaste's speed buff (purely cosmetic animation state machine, no gameplay effect);
    //    omitted to keep this change focused on passive mechanics/particles. Flagged for a follow-up
    //    if animation blending during GarenQ's speed buff looks wrong in-game.
    public class CharScriptGaren : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [3, 0, 2]; // R -> Q -> E; W reserved for defense
        public override int[]? BotSkillOrder => [0, 2, 1];   // Max Q -> E -> W
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.30f;

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.GarenPassive(), 1, 1, 999999f,
                BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0.25f, true, false, true);
        }

        public override void OnLevelUpSpell(int slot)
        {
            // Spell slot 1 = W (Q=0, W=1, E=2, R=3), matching GarenE.cs's own slot-2-for-E convention.
            if (slot != 1) return;
            if (SpellBuffCount(owner, nameof(Buffs.GarenWPassive), owner) > 0) return;

            AddBuff(owner, owner, new Buffs.GarenWPassive(), 1, 1, 999999f,
                BuffAddType.REPLACE_EXISTING, BuffType.COUNTER, 0, true);
        }
    }
}

namespace Buffs
{
    // Perseverance (patch 4.20 / post-4.15 rework):
    //   Levels  1-10: 9s cooldown, 0.4% max HP/s (2% per 5s).
    //   Levels 11-15: 6s cooldown, 0.8% max HP/s (4% per 5s).
    //   Levels 16-18: 4s cooldown, 2.0% max HP/s (10% per 5s).
    // Custom: at every level only champions, towers and epic monsters break it (4.20: jungle camps did until level 11).
    public class GarenPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GarenPassive",
            BuffTextureName = "Garen_Passive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private float lastResetDamageTime = -999f;

        public static float GetCooldownSeconds(ObjAIBase unit)
        {
            int level = GetLevel(unit);
            if (level >= 16) return 4f;
            if (level >= 11) return 6f;
            return 9f;
        }

        public static float GetRegenPercentPerSecond(ObjAIBase unit)
        {
            int level = GetLevel(unit);
            if (level >= 16) return 0.020f;
            if (level >= 11) return 0.008f;
            return 0.004f;
        }

        private static bool IsEpicMonster(AttackableUnit unit)
        {
            string model = unit.Model?.ToLowerInvariant() ?? "";
            return model.Contains("dragon") || model.Contains("baron") || model.Contains("worm") || model.Contains("spiderboss");
        }

        public override void OnActivate()
        {
            // Allow the passive to proc shortly after spawning in, same as taking no damage yet.
            lastResetDamageTime = (Time.GameTime / 1000f) - GetCooldownSeconds((ObjAIBase)owner);
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (attacker == null || attacker.Team == owner.Team) return;

            // Check NeutralMinion BEFORE Minion because NeutralMinion inherits from Minion.
            if (attacker is Chronobreak.GameServer.GameObjects.NeutralMinion)
            {
                if (!IsEpicMonster(attacker))
                {
                    return;
                }
            }
            else if (attacker is Chronobreak.GameServer.GameObjects.AttackableUnits.AI.Minion)
            {
                // Lane minion damage never interrupts Perseverance.
                return;
            }

            lastResetDamageTime = Time.GameTime / 1000f;
            SpellBuffClear(owner, nameof(GarenPassiveHeal));
        }

        public override void OnUpdateActions()
        {
            if (owner.Stats.IsDead) return;

            var ai = (ObjAIBase)owner;
            float cooldown = GetCooldownSeconds(ai);
            float regenPerSec = GetRegenPercentPerSecond(ai);
            float maxHealth = GetMaxHealth(owner);
            SetBuffToolTipVar(1, maxHealth * regenPerSec * 5f);
            SetBuffToolTipVar(2, cooldown);
            SetBuffToolTipVar(3, regenPerSec * 5f * 100f);

            float now = Time.GameTime / 1000f;
            bool conditionHolds = now - lastResetDamageTime >= cooldown;

            if (conditionHolds)
            {
                if (owner.HasBuff(nameof(GarenPassiveCooldown)))
                {
                    SpellBuffClear(owner, nameof(GarenPassiveCooldown));
                }
                if (!owner.HasBuff(nameof(GarenPassiveHeal)))
                {
                    AddBuff(ai, owner, new GarenPassiveHeal(), 1, 1, 999999f,
                        BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 1f, true, false, false);
                }
            }
            else
            {
                if (owner.HasBuff(nameof(GarenPassiveHeal)))
                {
                    SpellBuffClear(owner, nameof(GarenPassiveHeal));
                }
                if (!owner.HasBuff(nameof(GarenPassiveCooldown)))
                {
                    AddBuff(ai, owner, new GarenPassiveCooldown(), 1, 1, 999999f,
                        BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
                }
            }
        }
    }

    // Continuous heal-over-time ticking once per second with the garen_base_p_heal.troy beam
    // particle, for as long as the no-damage condition keeps holding (shown as "Perseverance
    // Active"/regenerating in the buff tooltip).
    public class GarenPassiveHeal : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GarenPassiveHeal",
            BuffTextureName = "Garen_Passive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private EffectEmitter beam;

        public override void OnActivate()
        {
            beam = new EffectEmitter("Garen", "garen_base_p_heal.troy", owner, owner, owner,
                boneName: "root", flags: FXFlags.BindDirection, lifetime: 999999f);
            SpecialEffectService.SpawnFx([beam], owner.NetId);
        }

        public override void OnUpdateActions() => Tick();

        private void Tick()
        {
            if (owner.Stats.IsDead) return;
            float maxHealth = GetMaxHealth(owner);
            IncHealth(owner, maxHealth * GarenPassive.GetRegenPercentPerSecond((ObjAIBase)owner), owner);
        }

        public override void OnDeactivate(bool expired)
        {
            beam?.SetToRemove();
        }
    }

    // Shown while Perseverance's 10s no-damage timer is still counting down ("Perseverance
    // Inactive" in the buff tooltip).
    public class GarenPassiveCooldown : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GarenPassiveCooldown",
            BuffTextureName = "Garen_PerseveranceCD.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }
}
