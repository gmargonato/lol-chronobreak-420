#nullable enable
using GameServerLib.Services;

namespace Spells;

public class AzirBasicAttack2 : SpellScript
{
    public override SpellScriptMetadata MetaData { get; } = new()
    {
        OverrideFlags = (SpellDataFlags)252928,
        TriggersSpellCasts = true,
        IsDamagingSpell = true,
        NotSingleTargetSpell = false
    };

    public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
    {
        var tar = new EffectEmitter(
            "Azir",
            "Azir_base_BA_tar.troy",
            owner,
            target,
            target,
            "",
            "C_Buffbone_Glb_Chest_Loc",
            owner.Position,
            owner.Direction,
            target.Position,
            lifetime: 0.5f,
            flags: (FXFlags)416,
            team: owner.Team);

        var beam = new EffectEmitter(
            "Azir",
            "Azir_Base_BA_Beam.troy",
            owner,
            target,
            owner,
            "C_Buffbone_Glb_Chest_Loc",
            "R_Buffbone_Glb_Hand_Loc",
            owner.Position,
            owner.Direction,
            target.Position,
            lifetime: 0.35f,
            team: owner.Team);

        SpecialEffectService.SpawnFx([[tar], [beam]], owner.NetId);

        ApplyDamage(attacker, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL,
            DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
    }
}
