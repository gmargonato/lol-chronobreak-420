using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerLib.Services;

namespace Spells;

/// <summary>
/// SRU_Dragon's basic attack (ExtraAttack1, slot 65). DragonFireball.ini has CastType=0 and
/// AnimationName=Spell1 (SRU_Dragon_Flying_Spell1.anm with mouth fire particles), so after the
/// 0.8s windup finishes, IBasicAttackProjectile launches DragonFireBall2 (slot 3) as the actual
/// homing fireball missile.
/// </summary>
public class DragonFireBall : SpellScript, IBasicAttackProjectile
{
    public Spell SelectProjectile(AttackableUnit victim, HitResult result)
    {
        var shot = owner.Spells[3]; // Spell4 = DragonFireBall2
        if (shot.Level < 1)
        {
            shot.SetLevel(1);
        }

        return shot;
    }
}

/// <summary>
/// SRU_Dragon's fireball projectile (Spell4, slot 3). Flies SRU_Dragon_BA2_Projectile.troy from
/// buffbone_Cstm_fireStart (0.34s fixed travel time) and explodes on impact into an AoE fire blast
/// (SRU_Dragon_BA2_Impact.troy + SRU_Dragon_BA2_tar.troy), dealing uniform physical damage.
/// </summary>
public class DragonFireBall2 : SpellScript
{
    private const float SplashRadius = 250f;

    public override SpellScriptMetadata MetaData { get; } = new()
    {
        DoesntBreakShields = false,
        IsDamagingSpell = true
    };

    public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
    {
        if (owner == null || target == null)
        {
            return;
        }

        if (owner is Champion)
        {
            ShyvanaKit.FireballHit(owner, target, missile, ref hitResult);
            return;
        }

        // SRU_Dragon_BA2_Impact.troy's Conemesh (p-quadrot=0 180 0), Burnout/ground_fire (p-offset=0 0 -240),
        // and ground_flames (p-vel=0 50 -200) all extend along local -Z. Orienting +Z toward Dragon makes
        // the fire blast spray forward past the impact target away from Dragon.
        Vector2 toDragon = owner.Position - target.Position;
        Vector3 orientation;
        if (toDragon.LengthSquared() > 0.001f)
        {
            Vector2 dir = Vector2.Normalize(toDragon);
            orientation = new Vector3(dir.X, 0f, dir.Y);
        }
        else
        {
            orientation = -owner.Direction;
        }

        var impactFx = new EffectEmitter(
            "SRU_Dragon_BA2_Impact.troy",
            owner,
            position: target.Position,
            orientation: orientation,
            flags: FXFlags.GivenDirection);
        SpecialEffectService.SpawnFx([impactFx], owner.NetId);

        float damage = GetTotalAttackDamage(owner);
        var hitUnits = new HashSet<AttackableUnit>();

        void Hit(AttackableUnit unit, DamageSource source)
        {
            if (unit == null || unit.Stats.IsDead || !hitUnits.Add(unit))
            {
                return;
            }

            var tarFx = new EffectEmitter("SRU_Dragon_BA2_tar.troy", owner, bindObj: unit, position: unit.Position);
            SpecialEffectService.SpawnFx([tarFx], owner.NetId);
            ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, source, 1f, 0f, 0f, false, false, owner);
        }

        Hit(target, DamageSource.DAMAGE_SOURCE_ATTACK);

        foreach (var unit in OldAPI.GetUnitsInRange(target, SplashRadius, true))
        {
            if (unit == owner || unit == target || unit.Team == owner.Team || unit.Stats.IsDead)
            {
                continue;
            }

            if (unit is BaseTurret or ObjBuilding)
            {
                continue;
            }

            if (unit is Minion m && (m.IsWard || (m is NeutralMinion && m.Owner == null)))
            {
                continue;
            }

            Hit(unit, DamageSource.DAMAGE_SOURCE_SPELLAOE);
        }
    }
}
