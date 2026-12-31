#nullable enable
using GameServerCore;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells;

// W: Arise! Summons an autonomous Sand Servant (2/2/3/3/4 charges & active cap by rank; starts at 1).
// Servants never expire on a timer outside enemy turret range — they vanish past 950u leash, on death,
// when replaced above cap, or after 2.5s inside an enemy turret's range.
public class AzirW : SpellScript
{
    public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
        Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
    public override float BotRange => 650f; // SummonRange (450) + StabRange (325) effective reach
    public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
    public override float? BotDamage(AttackableUnit target)
    {
        int lvl = System.Math.Clamp(GetLevel(owner), 1, 18);
        float singleStab = Azir.Kit.SoldierDamage[lvl - 1] + Azir.Kit.SoldierAPRatio * Azir.Kit.AP(owner);
        int active = Azir.Kit.For(owner).Soldiers.Count(x => !x.Unit.Stats.IsDead);
        float mult = 1f + System.Math.Min(active, 2) * Azir.Kit.ExtraSoldierPercent;
        return singleStab * mult * 2f; // ~2 autonomous stabs in a skirmish window
    }

    public override bool? BotWantsCast(AttackableUnit target)
    {
        if (target == owner || target.Team == owner.Team) return false;
        var s = Azir.Kit.For(owner);
        int active = s.Soldiers.Count(x => !x.Unit.Stats.IsDead);
        if (active >= Azir.Kit.WMaxAmmo(owner)) return false;
        // Avoid wasting W charges inside enemy turret crumble range (2.5s) on lane minions.
        Vector2 dir = Azir.Kit.Direction(owner.Position, target.Position, Azir.Kit.Facing(owner));
        Vector2 summonPos = owner.Position + dir * System.Math.Min(Vector2.Distance(owner.Position, target.Position), Azir.Kit.SummonRange);
        if (target is not Champion && Azir.Kit.InEnemyTurretRange(owner, summonPos)) return false;
        return !s.Soldiers.Any(x => !x.Unit.Stats.IsDead
            && Vector2.Distance(x.Pos, target.Position) <= Azir.Kit.StabRange);
    }

    public override SpellScriptMetadata MetaData { get; } = new()
    {
        TriggersSpellCasts = true,
        IsDamagingSpell = false,
        OverrideFlags = (SpellDataFlags)262144,
        DropRefusedCast = true,
    };

    public override void OnActivate()
    {
        spell.ConfigureAmmo(
            maxAmmoByRank: [0, 2, 2, 3, 3, 4, 4],
            initialAmmo: 1);
    }

    public override void SelfExecute()
    {
        Vector2 from = owner.Position;
        Vector2 target = GetCastSpellTargetPos(spell).ToVector2();
        Vector2 dir = Azir.Kit.Direction(from, target, Azir.Kit.Facing(owner));
        float distance = System.Math.Min(Vector2.Distance(from, target), Azir.Kit.SummonRange);
        Vector2 pos = from + dir * distance;

        Azir.Kit.SpawnSoldier(owner, pos);
    }
}
