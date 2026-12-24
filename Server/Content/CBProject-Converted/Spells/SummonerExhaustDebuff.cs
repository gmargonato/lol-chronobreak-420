namespace Buffs
{
    public class SummonerExhaustDebuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SummonerExhaustDebuff",
            BuffTextureName = "Summoner_Exhaust.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, -10);
            IncFlatSpellBlockMod(owner, -10);
        }
    }
}
