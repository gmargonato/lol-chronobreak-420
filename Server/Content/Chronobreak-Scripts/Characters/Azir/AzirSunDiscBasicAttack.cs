#nullable enable
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerLib.Services;

namespace Spells;

public class AzirSunDiscBasicAttack : SpellScript
{
    public override SpellScriptMetadata MetaData { get; } = new()
    {
        TriggersSpellCasts = false,
        IsDamagingSpell = true,
        NotSingleTargetSpell = false,
    };

    public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
    {
        if (target is null || target.Stats.IsDead) return;
        ObjAIBase credit = (owner as Minion)?.Owner ?? owner;
        float dmg = GetTotalAttackDamage(owner);

        var tar = new EffectEmitter(
            "Azir",
            "Azir_Base_P_Turret_tar.troy",
            credit,
            target,
            target,
            "C_Buffbone_Glb_Chest_Loc",
            "C_Buffbone_Glb_Chest_Loc",
            target.Position,
            target.Direction,
            target.Position,
            lifetime: 0.6f,
            team: owner.Team);
        SpecialEffectService.SpawnFx([tar], credit.NetId);

        ApplyDamage(credit, target, dmg, DamageType.DAMAGE_TYPE_PHYSICAL,
            DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, true, credit);
    }
}
