using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Buffs;

public class Sru_CrabSpeedBoost : BuffScript
{
    public override BuffScriptMetadataUnmutable MetaData { get; } = new()
    {
        BuffName = "Sru_CrabSpeedBoost"
    };

    public override void OnUpdateStats()
    {
        // Matches Sru_CrabShrineStats.ini Effect2=0.3 (+30% MoveSpeed).
        IncPercentMovementSpeedMod(owner, 0.3f);
    }
}
