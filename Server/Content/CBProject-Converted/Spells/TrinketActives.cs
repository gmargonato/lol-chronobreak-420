// Sweeping Lens / Oracle's Lens (3341 / 3364) and Scrying Orb / Farsight Orb (3342 / 3363).
// These trinket spells had no server script. Radii, ranges and cooldowns follow their DATA/Spells/*.ini.
namespace Spells
{
    public abstract class TrinketSweeperBase : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            NotSingleTargetSpell = true,
        };
        protected abstract Buffs.TrinketSweeperArea CreateSweepBuff();

        public override void SelfExecute()
        {
            // Sweeps around the champion for 6 seconds, revealing stealthed wards and units in range.
            AddBuff(attacker, attacker, CreateSweepBuff(), 1, 1, 6, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    public class TrinketSweeperLvl1 : TrinketSweeperBase
    {
        protected override Buffs.TrinketSweeperArea CreateSweepBuff() => new Buffs.TrinketSweeperLvl1();
    }

    public class TrinketSweeperLvl3 : TrinketSweeperBase
    {
        protected override Buffs.TrinketSweeperArea CreateSweepBuff() => new Buffs.TrinketSweeperLvl3();
    }

    public abstract class TrinketOrbBase : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CastingBreaksStealth = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            // Reveals the target area for 2 seconds. Cast range (2500 / 4000) is enforced by the spell's ini.
            Vector3 targetPos = GetSpellTargetPos(spell);
            TeamId casterID = GetTeamID_CS(owner);
            AddPosPerceptionBubble(casterID, 1200, targetPos, 2, default, false);
            SpellEffectCreate(out _, out _, "Global_Trinket_ItemMiniClairvoyance.troy", "", casterID, 1200, pos: targetPos, targetPos: targetPos);
        }
    }

    public class TrinketOrbLvl1 : TrinketOrbBase
    {
    }

    public class TrinketOrbLvl3 : TrinketOrbBase
    {
    }
}
namespace Buffs
{
    // Buff names match the client's TrinketSweeperLvl1/3.lua so the buff hash resolves.
    public abstract class TrinketSweeperArea : BuffScript
    {
        protected abstract float radius { get; }
        Region bubbleID;
        EffectEmitter particle;

        public override void OnActivate()
        {
            TeamId casterID = GetTeamID_CS(attacker);
            bubbleID = AddUnitPerceptionBubble(casterID, radius, owner, 6, default, default, true);
            SpellEffectCreate(out particle, out _, "Odin_HextechSweeper_tar_green.troy", "", casterID, radius, bindObject: owner, targetObject: owner);
        }

        public override void OnDeactivate(bool expired)
        {
            RemovePerceptionBubble(bubbleID);
            SpellEffectRemove(particle);
        }
    }

    public class TrinketSweeperLvl1 : TrinketSweeperArea
    {
        protected override float radius => 450f;
    }

    public class TrinketSweeperLvl3 : TrinketSweeperArea
    {
        protected override float radius => 600f;
    }
}
