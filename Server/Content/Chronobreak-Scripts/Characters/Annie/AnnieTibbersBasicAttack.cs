using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    // Replaces the CBProject-Converted script, which dealt magic proc damage in the name of whichever
    // champion called "Annie" it found first. Tibbers attacks as himself; kills still go to his owner.
    public class AnnieTibbersBasicAttack : SpellScript
    {
        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            float damage = GetTotalAttackDamage(owner);
            if (target is Champion)
            {
                // 80 / 105 / 130 is what champions take: undo the engine's lane minion reduction against them.
                damage /= GlobalData.DamageRatios.UnitToHero;
            }
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, owner);
        }
    }
}
