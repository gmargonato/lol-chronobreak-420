namespace Spells
{
    public class MalzaharVoidlingBasicAttack : SpellScript
    {
        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID,
            ref HitResult hitResult)
        {
            TeamId teamID = GetTeamID_CS(owner);
            Champion other1 = GetChampionBySkinName("Malzahar", teamID);
            float dmg = GetTotalAttackDamage(owner);
            // The voidling's own attack: it wears down wards and can miss or be dodged. Everything else is dealt
            // through Malzahar, not as an attack, so that it neither uses his on-hit effects nor his life steal.
            if (Chronobreak.GameServer.API.ApiFunctionManager.IsWard(target)
                || hitResult is HitResult.HIT_Miss or HitResult.HIT_Dodge)
            {
                ApplyDamage(attacker, target, dmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
                return;
            }
            ApplyDamage(other1, target, dmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 1, false, false, attacker);
        }
    }
}