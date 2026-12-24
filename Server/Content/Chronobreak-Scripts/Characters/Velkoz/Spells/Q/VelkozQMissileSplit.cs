using GameServerCore;
using VelKoz;

namespace Spells
{
    public class VelkozQMissileSplit : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            MissileParameters = new MissileParameters()
            {
                MaximumHits = 1,
                CanHitSameTargetConsecutively = false,
                CanHitSameTarget = false,
            },
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (target is null)
            {
                return;
            }
            var state = VelkozPackage.GetQState(caster);
            if (state is not null && state.HitTargets.Contains(target.NetId))
            {
                return;
            }
            VelkozPackage.ApplyQDamageAndSlow(caster, target);
            if (missileNetworkID is not null)
            {
                ApiHandlers.PacketNotifier.NotifyDestroyClientMissile(missileNetworkID);
            }
        }
    }
}
