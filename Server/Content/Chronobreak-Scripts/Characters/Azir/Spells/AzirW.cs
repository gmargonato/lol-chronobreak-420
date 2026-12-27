#nullable enable
using GameServerCore;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells;

// W: Arise! Summons a Sand Soldier (2/2/3/3/4 charges by rank, recharging over time via Buffs.AzirW / AzirWRecharge).
// Cast on an enemy turret: the soldier is spent to damage the turret instead.
public class AzirW : SpellScript
{
    // Bots: the data doesn't say this is for enemies. One soldier within stabbing range of the target is enough.
    public override float BotRange => 650f;
    public override bool? BotWantsCast(AttackableUnit target) => target != owner && target.Team != owner.Team
        && !Azir.Kit.For(owner).Soldiers.Any(s => !s.Unit.Stats.IsDead
            && Vector2.Distance(s.Pos, target.Position) <= Azir.Kit.StabRange);

    public override SpellScriptMetadata MetaData { get; } = new()
    {
        TriggersSpellCasts = true,
        IsDamagingSpell = false,
        OverrideFlags = (SpellDataFlags)262144,
        // Refused for mana or charges, it must not fire later and stop him where he is by then.
        DropRefusedCast = true,
    };

    public override bool CanCast() => Azir.Kit.WCharges(owner) >= 1;

    public override void SelfExecute()
    {
        if (Azir.Kit.WCharges(owner) < 1)
        {
            return;
        }
        SpellBuffRemove(owner, nameof(Buffs.AzirW), owner, 0);
        if (Azir.Kit.WCharges(owner) < Azir.Kit.WMaxAmmo(owner)
            && GetBuffCountFromAll(owner, nameof(Buffs.AzirWRecharge)) == 0)
        {
            AddBuff(owner, owner, new Buffs.AzirWRecharge(), 1, 1, Azir.Kit.WRechargeSeconds(owner),
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
        }

        Vector2 from = owner.Position;
        Vector2 target = GetCastSpellTargetPos(spell).ToVector2();
        Vector2 dir = Azir.Kit.Direction(from, target, Azir.Kit.Facing(owner));
        float distance = System.Math.Min(Vector2.Distance(from, target), Azir.Kit.SummonRange);
        Vector2 pos = from + dir * distance;

        var turret = GetUnitsInArea(owner, Azir.Kit.V3(pos), Azir.Kit.TurretSummonRadius, Azir.Kit.EnemyTurrets)
            .OfType<BaseTurret>().FirstOrDefault();
        if (turret is not null)
        {
            float damage = Azir.Kit.TurretDamage(owner);
            ApplyDamage(owner, turret, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, true, owner);
            Azir.Kit.Fx(owner, "Azir_base_W_TowerSandbib.troy", turret, lifetime: 1.5f);
            return;
        }

        Azir.Kit.SpawnSoldier(owner, pos);
    }
}
