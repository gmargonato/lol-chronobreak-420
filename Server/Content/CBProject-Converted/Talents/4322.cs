namespace Talents
{
    /// <summary>Summoner's Insight (4.20): summoner spell cooldowns reduced by 4/7/10%.</summary>
    public class Talent_4322 : TalentScript
    {
        static readonly float[] bonus = { 0, 0.04f, 0.07f, 0.1f };

        public override void SetVarsByLevel()
        {
            avatarVars.SummonerCooldownBonus = bonus[Math.Clamp(talentLevel, 0, 3)];
        }
    }
}
