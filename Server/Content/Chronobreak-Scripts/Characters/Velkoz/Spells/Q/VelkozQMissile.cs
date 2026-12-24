using GameServerCore;
using VelKoz;

namespace Spells
{
    public class VelkozQMissile : SpellScript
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

        public override void OnMissileUpdate(SpellMissile missile)
        {
            VelkozPackage.RegisterQMissile(caster, missile);
        }

        public override void OnMissileEnd(SpellMissile missile)
        {
            var state = VelkozPackage.GetQState(caster);
            if (state is null || state.SplitDone)
            {
                return;
            }
            VelkozPackage.TriggerQSplit(caster, missile, missile.EndPoint, missile.Direction, false);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (target is null)
            {
                return;
            }
            VelkozPackage.ApplyQDamageAndSlow(caster, target);
            Vector3 splitPos = target.GetPosition3D();
            Vector3 dir = missileNetworkID?.Direction ?? caster.Direction;
            VelkozPackage.TriggerQSplit(caster, missileNetworkID, splitPos, dir, true);
        }
    }
}
