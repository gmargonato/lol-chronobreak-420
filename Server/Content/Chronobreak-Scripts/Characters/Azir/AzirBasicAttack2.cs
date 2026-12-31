#nullable enable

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
        Azir.Kit.FireBasicAttack(owner, attacker, target);
    }
}
