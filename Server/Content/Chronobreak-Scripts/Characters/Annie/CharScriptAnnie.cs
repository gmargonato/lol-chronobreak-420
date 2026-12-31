// Annie CharScript (patch 4.20)
// Ported from CBProject-Converted/Characters/Annie/Scripts/CharScriptAnnie.cs so Annie
// has no fallback dependency on CBProject-Converted.
// Fix vs CBProject-Converted: Pyromania stun duration in 4.20 scales by champion level:
//   Levels  1-5 : 1.25s
//   Levels  6-10: 1.50s
//   Levels 11-18: 1.75s
// (CBProject-Converted hardcoded 1.75s at all levels.)
using Chronobreak.GameServer.API;

namespace CharScripts
{
    public class CharScriptAnnie : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [3, 0, 1]; // R -> Q -> W; E (Molten Shield) omitted from offense
        public override int[]? BotSkillOrder => [0, 1, 2];
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        private static readonly float[] StunDurationByLevel =
        {
            1.25f, 1.25f, 1.25f, 1.25f, 1.25f, // Levels 1-5
            1.50f, 1.50f, 1.50f, 1.50f, 1.50f, // Levels 6-10
            1.75f, 1.75f, 1.75f, 1.75f, 1.75f, 1.75f, 1.75f, 1.75f, // Levels 11-18
        };

        public override void SetVarsByLevel()
        {
            int idx = System.Math.Clamp(level, 1, StunDurationByLevel.Length) - 1;
            charVars.StunDuration = StunDurationByLevel[idx];
        }

        public override void OnActivate()
        {
            int idx = System.Math.Clamp(GetLevel(owner), 1, StunDurationByLevel.Length) - 1;
            charVars.StunDuration = StunDurationByLevel[idx];

            AddBuff(owner, owner, new Buffs.Pyromania_marker(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
