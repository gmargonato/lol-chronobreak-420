namespace Buffs;

public class SRU_DragonResistantSkin : BuffScript
{
    public override BuffScriptMetaData BuffMetaData { get; } = new()
    {
        BuffType = BuffType.AURA,
        BuffAddType = BuffAddType.RENEW_EXISTING,
        MaxStacks = 1
    };

    public override BuffScriptMetadataUnmutable MetaData { get; } = new()
    {
        BuffName = "Resistant Skin Dragon",
        BuffTextureName = "GreenTerror_ChitinousExoplates.dds",
        NonDispellable = true
    };

    public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
    {
        if (owner == null || attacker == null || owner.Team == attacker.Team)
        {
            return true;
        }

        if (scriptName == "GlobalWallPush")
        {
            return false;
        }

        return type is not (
            BuffType.FEAR
            or BuffType.CHARM
            or BuffType.SILENCE
            or BuffType.SLEEP
            or BuffType.SLOW
            or BuffType.SNARE
            or BuffType.STUN
            or BuffType.TAUNT
            or BuffType.BLIND
            or BuffType.SUPPRESSION
            or BuffType.SHRED
            or BuffType.KNOCKUP
            or BuffType.KNOCKBACK
            or BuffType.FLEE);
    }
}
