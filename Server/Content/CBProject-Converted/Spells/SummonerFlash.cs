using Chronobreak.GameServer.API;
using GameServerCore;

namespace Spells
{
    public class SummonerFlash : SpellScript
    {
        private const float BaseCooldown = 300;
        private const float Range = 400;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void UpdateTooltip(int spellSlot)
        {
            SetSpellToolTipVar(AdjustCooldown(), 1, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);
        }

        public override float AdjustCooldown() => avatarVars.SummonerCooldown(BaseCooldown);

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void SelfExecute()
        {
            Vector3 origin = owner.Position3D;
            Vector3 castPos = GetSpellTargetPos(spell);
            FaceDirection(owner, castPos);
            if (DistanceBetweenPoints(origin, castPos) > Range)
            {
                castPos = GetPointByUnitFacingOffset(owner, Range, 0);
            }
            StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Move);
            // One effect stays where the champion left, the other follows them (and carries the arrival sound).
            SpellEffectCreate(out _, out _, "global_ss_flash.troy", pos: origin, targetObject: owner);
            ApiFunctionManager.TeleportTo(owner, castPos.ToVector2(), clearMovement: false);
            SpellEffectCreate(out _, out _, "global_ss_flash_02.troy", bindObject: owner, targetObject: owner);
            SpellEffectCreate(out _, out _, "Summoner_Cast.troy", bindObject: owner, targetObject: owner);
        }
    }
}
