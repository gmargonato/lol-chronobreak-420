namespace Spells
{
    public class SummonerReviveSpeedBoost : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };
    }
}

namespace Buffs
{
    public class SummonerReviveSpeedBoost : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_SS_Revive_buf.troy", },
            BuffName = "SummonerReviveSpeedBoost",
            BuffTextureName = "Summoner_revive.dds",
        };

        readonly float moveSpeedMod;
        readonly float fadeDuration;
        float startTime;

        public SummonerReviveSpeedBoost(float moveSpeedMod = default, float fadeDuration = 12)
        {
            this.moveSpeedMod = moveSpeedMod;
            this.fadeDuration = fadeDuration;
        }

        public override void OnActivate()
        {
            startTime = GetGameTime();
        }

        public override void OnUpdateStats()
        {
            float remaining = 1 - (GetGameTime() - startTime) / fadeDuration;
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeedMod * Math.Clamp(remaining, 0, 1));
        }
    }
}
