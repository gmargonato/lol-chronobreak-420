// Annie Passive - Pyromania (patch 4.20)
// Tooltip: "After casting 4 spells, Annie's next offensive spell will stun the target."
// Fix vs CBProject-Converted/Spells/Pyromania.cs: the converted buff required 5 stacks
// (meaning a 6th cast would be the one that stuns) instead of 4. Max stacks lowered to 4
// to match, and all casters (Q/W/E/R, in this folder) now add the buff with maxStack=4.
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Buffs
{
    // Re-declared here (same namespace+name as CBProject-Converted/Spells/Pyromania_particle.cs)
    // because Chronobreak-Scripts has no project reference to CBProject-Converted's assembly,
    // so its compiled type can't be referenced by name from this project.
    public class Pyromania_marker : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Pyromania Marker",
            BuffTextureName = "Annie_Brilliance.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            SetBuffToolTipVar(1, charVars.StunDuration);
        }

        public override void OnUpdateStats()
        {
            SetBuffToolTipVar(1, charVars.StunDuration);
        }
    }

    public class Pyromania_particle : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "StunReady.troy", },
            BuffName = "Energized",
            BuffTextureName = "Annie_Brilliance.dds",
        };
    }

    public class Pyromania : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Pyromania",
            BuffTextureName = "Annie_Brilliance_Charging.dds",
        };
        public override void OnActivate()
        {
            int count = GetBuffCountFromCaster(owner, owner, nameof(Buffs.Pyromania));
            if (count >= 4)
            {
                AddBuff((ObjAIBase)owner, owner, new Buffs.Pyromania_particle(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                SpellBuffRemoveStacks(owner, (ObjAIBase)owner, nameof(Buffs.Pyromania), 0);
            }
        }
    }
}
