namespace Buffs
{
    public class SummonerExhaustSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow_buf.troy", },
            BuffName = "SummonerExhaustSlow",
            BuffTextureName = "Summoner_Exhaust.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed", },
        };

        public override void OnActivate()
        {
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -0.3f);
            IncPercentMultiplicativeAttackSpeedMod(owner, -0.3f);
        }
    }
}
