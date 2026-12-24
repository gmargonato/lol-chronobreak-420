#nullable enable
namespace Spells;

// Azir's basic attack while a Sand Soldier can reach the target (CharScriptAzir swaps it in).
// Azir plays his "command" animation and the soldiers do the stabbing.
public class AzirBasicAttackSoldier : SpellScript
{
    public override SpellScriptMetadata MetaData { get; } = new()
    {
        OverrideFlags = (SpellDataFlags)252928,
        TriggersSpellCasts = true,
        IsDamagingSpell = true,
        NotSingleTargetSpell = false,
    };

    public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
    {
        Azir.Kit.Strike(owner, target);
    }
}
