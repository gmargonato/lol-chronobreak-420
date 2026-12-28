using System.Numerics;
using System.Runtime.CompilerServices;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content.Navigation;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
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
        That(map1.FirstMinionsSeconds is null && map1.FirstCampSpawn("Camp", 1) is null,
            "Map 1 (old Summoner's Rift) is disabled and ignores Summoner's Rift pacing timers.");

        var other = PacingConfig.Parse(section, 12);
        That(other.FirstMinionsSeconds is null && other.FirstCampSpawn("Camp", 1) is null,
            "Non-Summoner's Rift maps ignore Summoner's Rift pacing timers.");

        ObjectiveSchedule.Reset();
        var defaultPacing = PacingConfig.Default;
        That(!ObjectiveSchedule.Due(TeamId.TEAM_ORDER, 12, 870f, defaultPacing)
            && ObjectiveSchedule.Due(TeamId.TEAM_ORDER, 12, 1170f, defaultPacing),
            "Map 11 Baron preparation window defaults to 20:00 (1200s) when pacing does not override it.");

        PathsIgnoreSavedSearchState();
        TurretsKnowEveryMinionKind();
        That(File.Exists(Path.Combine(GameClient(), "DATA/Characters/SRU_Murkwolf/SRU_Murkwolf.ini")),
            "The Map 11 wolf camp's big wolf has its own character data.");
        ScuttleCrabAssetsAndVectorMath();
        SuperMinionSpawnLogic();
        BaseTurretLaserConfigs();
        TeamTargetabilityCheck();
    }

    private static void ScuttleCrabAssetsAndVectorMath()
    {
        var v = new Chronobreak.GameServer.Scripting.Lua.LVector3(1f, 2f, 3f);
        var scaledLeft = 600f * v;
        var scaledRight = v * 600f;
        That(scaledLeft.x == scaledRight.x && scaledLeft.y == scaledRight.y && scaledLeft.z == scaledRight.z && scaledLeft.x == 600f,
            "LVector3 supports both left and right scalar multiplication (needed by AIComponentSkittishMonster.lua).");

        That(File.Exists(Path.Combine(GameClient(), "DATA/Characters/Sru_Crab/Sru_Crab.ini"))
            && File.Exists(Path.Combine(GameClient(), "DATA/Scripts/RiverCrab.lua"))
            && File.Exists(Path.Combine(GameClient(), "DATA/Shared/Scripts/RiverRegions.lua")),
            "Map 11 Scuttle Crab data, AI script, and river region definitions are present.");
    }

    // Map 11's grid file still holds the costs of the original engine's last search. They must not steer ours.
    private static void PathsIgnoreSavedSearchState()
    {
        var grid = new NavigationGrid(Path.Combine(GameClient(), "LEVELS/map11/AIPath.aimesh_ngrid"));
        That(grid.Cells.Any(c => c.Heuristic > 10000), "The Map 11 grid file holds leftover search costs.");

        Vector2[] points = [new(1500, 1500), new(13300, 13300), new(1800, 12500), new(12500, 1800), new(7862, 4111), new(3781, 6444)];
        List<Vector2>?[] Paths() => (from a in points from b in points where a != b select grid.GetPath(a, b, 35)).ToArray();
        var paths = Paths();
        foreach (var cell in grid.Cells)
        {
            Set(cell, "ArrivalCost", 0f);
            Set(cell, "Heuristic", 0f);
            Set(cell, "AdditionalCost", 0f);
        }
        var clean = Paths();
        That(paths.All(p => p is { Count: > 1 }), "Map 11 has a path between the bases, lanes and jungle.");
        That(paths.Zip(clean).All(p => p.First!.SequenceEqual(p.Second!)), "Leftover search costs do not change Map 11 paths.");
    }

    private static void TurretsKnowEveryMinionKind()
    {
        var turret = Blank<BaseTurret>();
        int Priority(string waveType)
        {
            var minion = Blank<LaneMinion>();
            Set(minion, "Kind", LaneMinion.KindOf(waveType));
            Set(minion, "MinionSpawnType", 4); // Map 11's raw cannon number, unknown to Map 1's numbering
            return turret.GetTargetPriority(minion);
        }
        That(Priority("Super") == 3 && Priority("Cannon") == 3 && Priority("Melee") == 4 && Priority("Caster") == 5,
            "Turrets rank super, cannon, melee and caster minions by kind, not by the map's raw number.");
    }

    private static void SuperMinionSpawnLogic()
    {
        var lua = File.ReadAllText(Path.Combine(GameClient(), "LEVELS/map11/Scripts/LevelScript.lua"));
        That(lua.Contains("if r == TEAM_ORDER and totalNumberOfChaosBarracks == 0 then")
            && lua.Contains("elseif r == TEAM_CHAOS and totalNumberOfOrderBarracks == 0 then"),
            "Map 11 LevelScript.lua uses fixed if/elseif logic for Order and Chaos super minion counts.");
    }

    private static void BaseTurretLaserConfigs()
    {
        string[] models =
        [
            "SRUAP_Turret_Order3_Test",
            "SRUAP_Turret_Order4",
            "SRUAP_Turret_Chaos3_Test",
            "SRUAP_Turret_Chaos4"
        ];
        foreach (var model in models)
        {
            var ini = File.ReadAllText(Path.Combine(GameClient(), $"DATA/Characters/{model}/Spells/{model}BasicAttack.ini"));
            That(ini.Contains("CastType=0") && !ini.Contains("MissileSpeed=0\r") && !ini.Contains("MissileSpeed=0\n"),
                $"{model} basic attack uses CastType=0 and a non-zero MissileSpeed.");
        }
    }

    private static void TeamTargetabilityCheck()
    {
        var target = Blank<LaneTurret>();
        var stats = new Chronobreak.GameServer.GameObjects.StatsNS.Stats(new Chronobreak.GameServer.Content.CharData());
        Set(target, "Stats", stats);
        Set(target, "Team", TeamId.TEAM_CHAOS);
        Set(target, "Status", StatusFlags.Targetable);
        target.SetIsTargetableToTeam(TeamId.TEAM_ORDER, false);
        That(!target.GetIsTargetableToTeam(TeamId.TEAM_ORDER),
            "SetIsTargetableToTeam(false) blocks enemy targeting even when StatusFlags.Targetable is set.");
        target.SetIsTargetableToTeam(TeamId.TEAM_ORDER, true);
        That(target.GetIsTargetableToTeam(TeamId.TEAM_ORDER),
            "SetIsTargetableToTeam(true) restores enemy targeting.");
    }

    private static string GameClient([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "../Content/GameClient"));
}
