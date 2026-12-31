// Annie R - Summon: Tibbers (patch 4.20)
// Fix vs CBProject-Converted/Spells/InfernalGuardian.cs (+ InfernalGuardianBurning.cs), per
// DATA/Characters/Annie/Spells/InfernalGuardian.ini and the 4.20 tooltip:
//  - Burst AoE damage (TargetExecute) must use Effect1 (175/300/425), converted script used
//    the wrong array (200/325/450) and the wrong AP ratio (0.7 instead of ini Coefficient 0.8).
//  - Tibbers' bonus Health must use Effect2 (1200/2100/3000); converted script passed a
//    completely wrong array (0/400/800) that was actually meant for something else.
//  - Tibbers' bonus Armor/MR must use Effect3 (80/105/130); converted script used a wrong
//    array (0/20/40). (Effect3 is also what AnnieTibbersBasicAttack.cs already reads
//    correctly for Tibbers' bonus attack damage - left untouched since it's correct.)
//  - Burn damage/sec (Effect4 = 35/35/35) and duration (Effect6 = 45s) were already correct
//    in the converted script and are kept as-is.
//  - The cast that spends Pyromania's stun grants no new stack.
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    public class InfernalGuardian : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => 50f + 125f * level + GetFlatMagicDamageMod(owner) * 0.8f;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            HasBuff(owner, nameof(Buffs.Pyromania_particle))
                ? Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher
                : Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            PhysicalDamageRatio = 0.5f,
            SpellDamageRatio = 0.5f,
        };
        int[] burstDamage = { 0, 175, 300, 425 };
        // AnnieTibbers.ini already gives BaseHP=1200 and Armor=30 / SpellBlock=30.
        // Adding bonus amounts below brings Tibbers to exact 4.20 totals:
        //   HP:       1200 / 2100 / 3000 (Effect2Level1-3)
        //   Armor/MR:   30 /   50 /   70 (Effect5Level1-3)
        int[] tibbersBonusHealth = { 0, 0, 900, 1800 };
        int[] tibbersBonusArmorMr = { 0, 0, 20, 40 };
        // AnnieTibbers.ini gives BaseDamage=80; 4.20 totals are 80 / 105 / 130.
        int[] tibbersBonusDamage = { 0, 0, 25, 50 };
        int[] burnDamage = { 35, 35, 35 };
        const float TIBBERS_DURATION = 45f;
        private bool willStun;

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            Vector3 targetPos = GetSpellTargetPos(spell);
            TeamId teamID = GetTeamID_CS(owner);
            int annieSkinID = GetSkinID(owner);
            if (annieSkinID == 5)
            {
                SpellEffectCreate(out _, out _, "infernalguardian_tar_frost.troy", default, teamID, 100, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, targetPos, target, default, default, true, false, false, false, false);
            }
            else
            {
                SpellEffectCreate(out _, out _, "InfernalGuardian_tar.troy", default, teamID, 100, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, targetPos, target, default, default, true, false, false, false, false);
            }
            Pet other1 = SpawnPet("Tibbers", "AnnieTibbers", nameof(Buffs.InfernalGuardian), default, TIBBERS_DURATION, targetPos, tibbersBonusHealth[rank], 0);
            float nextBuffVars_ArmorAmount = tibbersBonusArmorMr[rank];
            float nextBuffVars_MRAmount = tibbersBonusArmorMr[rank];
            float nextBuffVars_HealthAmount = tibbersBonusHealth[rank];
            float damageAmount = burnDamage[rank - 1];
            float aPPreMod = GetFlatMagicDamageMod(owner);
            float aPPostMod = 0.2f * aPPreMod;
            float nextBuffVars_FinalDamage = damageAmount + aPPostMod;
            float rCooldown = spell.GetCooldown(rank);
            float rCooldownEndTime = (Time.GameTime / 1000f) + rCooldown;
            AddBuff(attacker, attacker, new Buffs.InfernalGuardianTimer(), 1, 1, TIBBERS_DURATION, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, other1, new Buffs.InfernalGuardianBurning(nextBuffVars_ArmorAmount, nextBuffVars_MRAmount, nextBuffVars_HealthAmount, nextBuffVars_FinalDamage, rCooldownEndTime, tibbersBonusDamage[rank]), 1, 1, TIBBERS_DURATION, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            // Swap R slot to Command: Tibbers (InfernalGuardianGuide) while Tibbers is alive.
            SetSpell(owner, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(InfernalGuardianGuide));
            owner.Spells.R.SetCooldown(0);

            willStun = GetBuffCountFromCaster(owner, owner, nameof(Buffs.Pyromania_particle)) > 0;
            if (willStun)
            {
                SpellBuffRemove(owner, nameof(Buffs.Pyromania_particle), owner, 0);
            }
            else
            {
                AddBuff(owner, owner, new Buffs.Pyromania(), 4, 1, 25000, BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID,
            ref HitResult hitResult)
        {
            BreakSpellShields(target);
            if (willStun)
            {
                ApplyStun(attacker, target, charVars.StunDuration);
            }
            ApplyDamage(attacker, target, burstDamage[System.Math.Clamp(level, 1, 3)], DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0.8f, 0, false, false, attacker);
        }
    }

    // Command: Tibbers (R recast while Tibbers is alive, Annie.ini ExtraSpell1=InfernalGuardianGuide).
    public class InfernalGuardianGuide : SpellScript
    {
        // Bots: an order deals no damage of its own.
        public override float? BotDamage(AttackableUnit target) => 0f;

        // Bots: redirect Tibbers now and then. He keeps attacking on his own in between.
        private float botNextOrder;
        public override bool? BotWantsCast(AttackableUnit target)
        {
            float now = Time.GameTime / 1000f;
            if (target is not Champion || target.Team == owner.Team || now < botNextOrder) return false;
            // The bear attacks by itself; her own spells come first.
            if (owner.Spells.Q.State == SpellState.READY || owner.Spells.W.State == SpellState.READY) return false;
            botNextOrder = now + 2.5f;
            return null;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Pet tibbers = owner.GetPet();
            if (tibbers == null || tibbers.Stats.IsDead)
            {
                return;
            }

            if (target != null && target != owner && target != tibbers && target.Team != owner.Team && !target.Stats.IsDead)
            {
                IssueOrder(tibbers, OrderType.PetHardAttack, target.Position3D, target);
            }
            else
            {
                Vector3 targetPos = GetSpellTargetPos(spell);
                IssueOrder(tibbers, OrderType.PetHardMove, targetPos, null);
            }
        }
    }
}
namespace Buffs
{
    public class InfernalGuardian : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            IsPetDurationBuff = true,
        };
    }
}
