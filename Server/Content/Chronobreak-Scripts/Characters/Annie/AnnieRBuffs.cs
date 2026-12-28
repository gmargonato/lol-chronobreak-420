// Local overrides of CBProject-Converted/Spells/InfernalGuardianTimer.cs and
// InfernalGuardianBurning.cs's Buffs-namespace classes.
// Chronobreak-Scripts has no project reference to CBProject-Converted's compiled assembly,
// so AnnieR.cs (in this folder) cannot reference those types by name directly; they are
// re-declared here (unchanged) so the names resolve within this project. These are not
// behavior fixes, just a cross-assembly workaround (same pattern used for Pyromania_particle
// in AnniePassive.cs).
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Buffs
{
    public class InfernalGuardianTimer : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "", },
            BuffName = "InfernalGuardianTimer",
            BuffTextureName = "Annie_GuardianIncinerate.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class InfernalGuardianBurning : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "", },
            BuffName = "Infernal Guardian",
            BuffTextureName = "Annie_GuardianIncinerate.dds",
        };
        float armorAmount;
        float mRAmount;
        float healthAmount;
        float damageAmount;
        float finalDamage;
        float rCooldownEndTime;
        EffectEmitter a;
        float lastTimeExecuted;
        public InfernalGuardianBurning(float armorAmount = default, float mRAmount = default, float healthAmount = default, float finalDamage = default, float rCooldownEndTime = default, float damageAmount = default)
        {
            this.armorAmount = armorAmount;
            this.mRAmount = mRAmount;
            this.healthAmount = healthAmount;
            this.finalDamage = finalDamage;
            this.rCooldownEndTime = rCooldownEndTime;
            this.damageAmount = damageAmount;
        }
        public override void OnActivate()
        {
            // Once: as a per-update current health gain this healed Tibbers to full every tick.
            IncPermanentFlatHPPoolMod(owner, healthAmount);
            // No distinct Frost Queen Annie (skin05) aura particle exists in ContentCache.json
            // ("sunfirecapeaura_tar.troy" is the only resolvable variant); use the same
            // particle for all skins to avoid a silent "Could not find ParticleData" failure.
            SpellEffectCreate(out a, out _, "SunfireCapeAura_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, default, default, false, false);
        }
        public override void OnDeactivate(bool expired)
        {
            ApplyDamage((ObjAIBase)owner, owner, 10000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 1, 0, false, false, attacker);
            SpellEffectRemove(a);
            SpellBuffRemove(attacker, nameof(Buffs.InfernalGuardianTimer), attacker, 0);
            if (attacker != null)
            {
                SetSpell(attacker, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.InfernalGuardian));
                float remainingCooldown = System.Math.Max(0f, rCooldownEndTime - (Time.GameTime / 1000f));
                attacker.Spells.R.SetCooldown(remainingCooldown);
            }
        }
        public override void OnUpdateStats()
        {
            IncFlatPhysicalDamageMod(owner, damageAmount);
            IncFlatArmorMod(owner, armorAmount);
            IncFlatSpellBlockMod(owner, mRAmount);
        }
        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1, ref lastTimeExecuted, false))
            {
                foreach (AttackableUnit unit in GetUnitsInArea((ObjAIBase)owner, owner.Position3D, 350, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
                {
                    ApplyDamage(attacker, unit, finalDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                }
            }
            if (IsDead(attacker))
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }
}
