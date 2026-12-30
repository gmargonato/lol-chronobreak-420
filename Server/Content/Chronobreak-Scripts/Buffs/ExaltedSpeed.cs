namespace Buffs;

public class ExaltedSpeed : BuffScript
{
    public override BuffScriptMetaData BuffMetaData { get; } = new()
    {
        BuffType = BuffType.HASTE,
        BuffAddType = BuffAddType.RENEW_EXISTING,
        MaxStacks = 1
    };

    public override BuffScriptMetadataUnmutable MetaData { get; } = new()
    {
        BuffName = "BootsHomeguardSpeed",
        BuffTextureName = "Summoner_haste.dds",
        AutoBuffActivateEffect = ["Exalted_speed.troy"],
        AutoBuffActivateEffectFlags = EffCreate.UPDATE_ORIENTATION
    };

    public override void OnUpdateStats()
    {
        if (owner == null || owner.Stats.IsDead)
        {
            return;
        }

        IncPercentMovementSpeedMod(owner, 0.5f);
    }
}
