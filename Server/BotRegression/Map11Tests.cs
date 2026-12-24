using Chronobreak.GameServer;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using Newtonsoft.Json.Linq;
using static Check;

internal static class Map11Tests
{
    public static void Run()
    {
        var section = JObject.Parse("""
        {
            "firstMinionsSeconds": 20,
            "firstBuffsSeconds": 45,
            "firstSmallCampsSeconds": 45,
            "firstDragonSeconds": 150,
            "firstBaronSeconds": 600,
            "passiveGoldStartSeconds": 20
        }
        """);

        var map11 = PacingConfig.Parse(section, 11);
        That(map11.FirstMinionsSeconds == 20f && map11.PassiveGoldStartSeconds == 20f,
            "Map 11 applies custom minion and passive gold pacing timers.");
        That(map11.FirstCampSpawn("Camp", 1) == 45f
            && map11.FirstCampSpawn("LesserCamp", 2) == 45f
            && map11.FirstCampSpawn("Dragon", 6) == 150f
            && map11.FirstCampSpawn("Baron", 12) == 600f,
            "Map 11 applies custom pacing timers to buff, small, Dragon and Baron camps.");
        That(map11.FirstCampSpawn("LesserCamp", 15) is null
            && map11.FirstCampSpawn("LesserCamp", 16) is null,
            "Map 11 Scuttle Crabs (indices 15 and 16) keep their native river spawn timer.");

        var map1 = PacingConfig.Parse(section, 1);
        That(map1.FirstCampSpawn("LesserCamp", 15) == 45f,
            "Scuttle Crab exemption only applies to map 11.");

        var other = PacingConfig.Parse(section, 12);
        That(other.FirstMinionsSeconds is null && other.FirstCampSpawn("Camp", 1) is null,
            "Non-Summoner's Rift maps ignore Summoner's Rift pacing timers.");

        ObjectiveSchedule.Reset();
        var defaultPacing = PacingConfig.Default;
        That(!ObjectiveSchedule.Due(TeamId.TEAM_ORDER, 12, 870f, defaultPacing, 1200f)
            && ObjectiveSchedule.Due(TeamId.TEAM_ORDER, 12, 1170f, defaultPacing, 1200f),
            "Map 11 Baron preparation window defaults to 20:00 (1200s) when pacing does not override it.");
        That(ObjectiveSchedule.Due(TeamId.TEAM_ORDER, 12, 870f, defaultPacing),
            "Map 1 Baron preparation window still defaults to 15:00 (900s).");
    }
}
