namespace MapScripts.Map1.GameModes;

class CLASSIC : DefaultGamemode
{
    public override MapScriptMetadata MapScriptMetadata { get; } = new() { InitialLevel = 1 };

    public override void OnLevelLoad()
    {
        base.OnLevelLoad();

        AddSurrender(1200000.0f, 300000.0f, 30.0f);

        CreateLevelProps.CreateProps();

        CreateTimedEvent(() => AnnounceStartGameMessage(1, 1), 10); // Welcome to Summoner's Rift
        // CreateTimedEvent(() => { AnnounceStartGameMessage(2, 1); }, 20); // 30 seconds until minions spawn
        CreateTimedEvent(() => AnnounceMinionsSpawn(), LevelScript.InitialSpawnTime); // "pacing" in GameInfo.json
        CreateTimedEvent(() => AnnouceNexusCrystalStart(), 90);
    }

    public override void OnMatchStart()
    {
        (LevelScript as LuaLevelScript)?.InitializeNeutralMinionInfo();
    }
}
