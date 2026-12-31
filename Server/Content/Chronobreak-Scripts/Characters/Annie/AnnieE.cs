// Annie E - Molten Shield (patch 4.20)
// Fix vs CBProject-Converted/Spells/MoltenShield.cs:
//  - Armor/MR amount corrected to match DATA/Characters/Annie/Spells/MoltenShield.ini
//    Effect1LevelXAmount (20/30/40/50/60); converted script used a wrong array (10..50).
//  - Shield duration corrected to ini Effect3 (5 seconds); converted script hardcoded 15.
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    public class MoltenShield : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };
        int[] effect0 = { 20, 30, 40, 50, 60 };
        int[] effect1 = { 20, 30, 40, 50, 60 };
        const float DURATION = 5f;
        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID,
            ref HitResult hitResult)
        {
            float nextBuffVars_DamageReturn = effect1[level - 1];
            float nextBuffVars_ArmorAmount = effect0[level - 1];
            AddBuff(attacker, target, new Buffs.MoltenShield(nextBuffVars_DamageReturn, nextBuffVars_ArmorAmount), 1, 1, DURATION, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false);
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.Pyromania_particle)) == 0)
            {
                AddBuff(owner, owner, new Buffs.Pyromania(), 4, 1, 25000, BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false);
            }
        }
    }
}
namespace Buffs
{
    public class MoltenShield : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "GhastlyShield_buf.troy", },
            BuffName = "Molten Shield",
            BuffTextureName = "Annie_GhastlyShield.dds",
        };
        float damageReturn;
        float armorAmount;
        public MoltenShield(float damageReturn = default, float armorAmount = default)
        {
            this.damageReturn = damageReturn;
            this.armorAmount = armorAmount;
        }
        public override void OnActivate()
        {
        }
        public override void OnUpdateStats()
        {
            IncFlatSpellBlockMod(owner, armorAmount);
            IncFlatArmorMod(owner, armorAmount);
        }
        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (owner.Team != attacker.Team && damageSource == DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                SpellEffectCreate(out _, out _, "AnnieSparks.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, attacker, default, default, owner, default, default, false);
                ApplyDamage((ObjAIBase)owner, attacker, damageReturn, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0.2f, 1, false, false, (ObjAIBase)owner);
            }
        }
    }
}
