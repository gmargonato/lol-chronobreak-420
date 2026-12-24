namespace Buffs
{
    /// <summary>
    /// Icon-only buff shown on bot champions when "aiBuffs" is enabled in GameInfo.json. The bonuses themselves are
    /// applied by the engine (GameServerLib/Configs/BotBuffConfig.cs); this buff only makes them visible in game.
    /// </summary>
    internal class BotAdvantage : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BotAdvantage",
            BuffTextureName = "Blitzcrank_Overdrive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override BuffScriptMetaData BuffMetaData { get; } = new()
        {
            BuffType = BuffType.AURA,
            BuffAddType = BuffAddType.REPLACE_EXISTING
        };
    }
}
