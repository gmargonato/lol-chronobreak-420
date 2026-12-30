// Sivir Q - Boomerang Blade (4.20).
// Fixes vs. the CBProject-Converted baseline (Spells/SpiralBlade.cs, SpiralBladeMissile.cs):
//  - The return trip never fired: the blade flew out and simply vanished instead of flying
//    back through Sivir, hitting enemies a second time (SivirQMissileReturn, ExtraSpell4).
//  - Damage numbers were stale/placeholder (didn't match SivirQ.ini / SivirQMissile.ini /
//    SivirQMissileReturn.ini Effect1Level amounts and Coefficients for 4.20).
//  - The hit particle name ("SpiralBlade_tar.troy") doesn't exist in ContentCache.json;
//    the real 4.20 particle is "Sivir_Base_Q_tar.troy".
// Numbers are read straight from each spell slot's data so an AI (or a designer) can
// re-tune Sivir.ini without touching this file.
// GetSpellTargetPos lives in the "Converted" Functions_CS helper, which Chronobreak-Scripts'
// Globals.cs doesn't statically import (unlike CBProject-Converted's Global.cs).
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Cast spell (Spell1/Q slot): sends the crossblade out along Sivir's facing, capped at the
    // displayed cast range. A bot casts this with a target position (Location-type cast).
    public class SivirQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Delay: 0.25f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            PhysicalDamageRatio = 0.5f,
            SpellDamageRatio = 0.5f,
        };

        public override void SelfExecute()
        {
            Vector3 targetPos = GetSpellTargetPos(spell);
            Vector3 ownerPos = GetUnitPosition(owner);
            float distance = DistanceBetweenPoints(ownerPos, targetPos);
            FaceDirection(owner, targetPos);

            // CastRangeDisplayOverride (SivirQ.ini) is the real/displayed max range; CastRange
            // itself is set absurdly high (10000) so the blade can always reach that point.
            float maxRange = spell.Data.CastRangeDisplayOverride > 0 ? spell.Data.CastRangeDisplayOverride : 1200;
            if (distance > maxRange)
            {
                targetPos = GetPointByUnitFacingOffset(owner, maxRange, 0);
            }

            // Fresh out-and-back chain: each cast starts a new falloff sequence.
            charVars.PercentOfAttack = 1f;

            // ExtraSpell2 = SivirQMissile (outbound leg).
            SpellCast(owner, default, targetPos, targetPos, 1, SpellSlotType.ExtraSlots, level, true, false, false, false, false, false);
        }
    }

    // Shared damage/falloff math for every leg of Boomerang Blade so the out-and-back passes
    // stay consistent (falloff carries over from the outbound leg into the return leg via
    // charVars.PercentOfAttack, which SivirQ.SelfExecute resets to 1 on each fresh cast).
    public abstract class SivirQMissileBase : SpellScript
    {
        protected void DealBoomerangDamage(AttackableUnit target)
        {
            // All 4.20 Boomerang Blade numbers live on SivirQ.ini (1-indexed Effect arrays):
            //   Effect1 = 25/45/65/85/105 base damage
            //   Effect2 = 15% reduced damage per subsequent target
            //   Effect3 = 40% minimum damage floor
            //   Effect4 = 0.7/0.8/0.9/1.0/1.1 Total AD ratio
            //   Coefficient = 0.5 AP ratio
            int rank = System.Math.Clamp(level, 1, 5);
            var qData = owner.Spells.Q.Data;
            float baseDamage = qData.Effect1Amount[rank];
            float totalAd = GetTotalAttackDamage(owner);
            float adRatio = qData.Effect4Amount[rank];
            float ap = GetFlatMagicDamageMod(owner);
            float apRatio = qData.Coefficient;

            float damage = baseDamage + totalAd * adRatio + ap * apRatio;

            float falloffStep = 1f - qData.Effect2Amount[rank] / 100f;
            float falloffFloor = qData.Effect3Amount[rank] / 100f;

            float percent = charVars.PercentOfAttack;
            damage *= percent;
            charVars.PercentOfAttack = System.Math.Max(percent * falloffStep, falloffFloor);

            BreakSpellShields(target);
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);

            SpellEffectCreate(out _, out _, "Sivir_Base_Q_tar.troy", default, GetTeamID_CS(owner),
                10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, "spine", default, target, default, default,
                true, false, false, false, false);
        }
    }

    // Outbound leg (ExtraSpell2 / ExtraSlot index 1). Flies from Sivir out to its destination,
    // damaging everything in its path, then (via OnMissileEnd) launches the return leg so the
    // blade flies back through Sivir hitting enemies again on the way home.
    public class SivirQMissile : SivirQMissileBase
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            PhysicalDamageRatio = 0.75f,
            SpellDamageRatio = 0.5f,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            DealBoomerangDamage(target);
        }

        // When the outbound blade reaches the end of its path (max range or terrain), send it
        // back the way it came so it hits enemies again on the return trip.
        public override void OnMissileEnd(SpellMissile missile)
        {
            Vector3 endPos = missile?.Position3D ?? GetSpellTargetPos(spell);
            Vector3 ownerPos = GetUnitPosition(owner);
            // ExtraSpell4 = SivirQMissileReturn (ExtraSlot index 3). Owner may be dead; the return
            // leg's ini (CanCastWhileDisabled=1) still lets it resolve and finish the chain.
            // The return is a unit-targeted homing missile (TargettingType=1), so it needs Sivir as
            // its target; the cast-position override makes it start where the outbound blade ended.
            SpellCast(owner, owner, endPos, ownerPos, 3, SpellSlotType.ExtraSlots, level, true, true, false, false, false, true, endPos);
        }
    }

    // Return leg (ExtraSpell4 / ExtraSlot index 3): the blade flying back towards Sivir.
    public class SivirQMissileReturn : SivirQMissileBase
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            PhysicalDamageRatio = 0.6f,
            SpellDamageRatio = 0.5f,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            DealBoomerangDamage(target);
        }
    }

    // Dead/disconnected variant used while Sivir is dead (SivirQMissileReturnDead, ExtraSpell5);
    // same math as the normal return leg so a kill mid-flight still resolves correctly.
    public class SivirQMissileReturnDead : SivirQMissileBase
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            PhysicalDamageRatio = 0.6f,
            SpellDamageRatio = 0.5f,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            DealBoomerangDamage(target);
        }
    }
}
