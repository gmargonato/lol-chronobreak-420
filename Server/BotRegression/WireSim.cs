using System.Numerics;
using System.Reflection;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using LeaguePackets;
using LeaguePackets.Game;
using Newtonsoft.Json.Linq;

/// <summary>
/// A real Map 11 game without a client: one viewer on blue whose outgoing packets are recorded in send order.
/// </summary>
internal sealed class WireSim
{
    internal readonly record struct Sent(int Tick, BasePacket Packet);

    private static readonly MethodInfo UpdateGame =
        typeof(Game).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly Game _game;
    public readonly List<Sent> Log = [];
    public int Tick { get; private set; }

    /// <param name="players">Champion and team. The first blue one is the viewer.</param>
    public WireSim(params (string Champion, string Team)[] players)
    {
        string root = Directory.GetCurrentDirectory();
        while (!Directory.Exists(Path.Combine(root, "Server", "Content", "GameClient")))
        {
            root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("Run the suite from the Game folder.");
        }
        var config = new JObject
        {
            ["gameId"] = 1,
            ["game"] = new JObject { ["map"] = 11, ["gameMode"] = "CLASSIC" },
            ["gameInfo"] = new JObject
            {
                ["TICK_RATE"] = 60,
                ["USE_CACHE"] = true,
                ["SUPRESS_SCRIPT_NOT_FOUND_LOGS"] = true,
                ["MINION_SPAWNS_ENABLED"] = false,
                ["CONTENT_PATH"] = Path.Combine(root, "Server", "Content", "GameClient"),
                ["scriptAssemblies"] = new JArray("ScriptsCore", "CBProject-Converted", "Chronobreak-Scripts")
            },
            ["players"] = new JArray(players.Select((p, i) => new JObject
            {
                ["playerId"] = i + 1,
                ["blowfishKey"] = "17BLOhi6KZsTtldTsizvHg==",
                ["name"] = "Player" + i,
                ["champion"] = p.Champion,
                ["team"] = p.Team,
                ["skin"] = 0,
                ["summoner1"] = "SummonerDot",
                ["summoner2"] = "SummonerFlash",
                ["runes"] = new JObject(),
                ["talents"] = new JObject()
            }))
        };
        // Both are static: without this, the champions of an earlier simulation would still be in the game.
        Check.Set(typeof(Game), "ObjectManager", new ObjectManager());
        Check.Set(typeof(Game), "PlayerManager", new PlayerManager());
        // Port 0: any free one. Nobody connects.
        _game = new Game(new Config(config.ToString()), 0);
        Game.Map.LoadMapObjects();
        Game.Map.OnLevelLoad();
        Game.PlayerManager.AddPlayers(Game.Config.Players);
        Game.StateHandler.Start();
        Game.PacketServer.PacketHandlerManager.PacketSink = (user, packet, _) =>
        {
            // The notifier reuses the movement list after sending, so keep a copy.
            if (user <= 0) Log.Add(new Sent(Tick, packet is WaypointGroup g ? new WaypointGroup { SyncID = g.SyncID, Movements = [.. g.Movements] } : packet));
        };
        Run(0.5f);
        foreach (var champion in Champions)
        {
            // Champions on auto pilot would attack each other on their own.
            champion.PauseAI(true);
            champion.UpdateMoveOrder(OrderType.Hold);
        }
    }

    public static List<Champion> Champions => Game.ObjectManager.GetAllChampions().ToList();
    public static Champion Champion(string name, TeamId team = TeamId.TEAM_ORDER) =>
        Champions.First(c => c.Model == name && c.Team == team);

    public void Step()
    {
        Tick++;
        Game.Time.Update(Game.Time.TickRate);
        UpdateGame.Invoke(null, null);
    }

    public void Run(float seconds)
    {
        for (int i = (int)MathF.Round(seconds * 60); i > 0; i--) Step();
    }

    /// <summary>Ticks until the condition holds, or fails the run after the time limit.</summary>
    public void RunUntil(Func<bool> done, float limit = 10)
    {
        for (int i = (int)(limit * 60); !done(); i--)
        {
            if (i <= 0) throw new InvalidOperationException("Wire scenario timed out at tick " + Tick);
            Step();
        }
    }

    public static void Place(AttackableUnit unit, Vector2 position)
    {
        unit.TeleportTo(position);
    }

    /// <summary>A target that neither dies nor fights back.</summary>
    public static void MakeDummy(AttackableUnit unit)
    {
        unit.Stats.HealthPoints.FlatBonus = 1_000_000;
        unit.Stats.CurrentHealth = unit.Stats.HealthPoints.Total;
        unit.SetStatus(StatusFlags.CanAttack, false);
    }

    /// <summary>Unlocks a spell at rank 1 with full mana.</summary>
    public static Spell Learn(ObjAIBase unit, int slot)
    {
        var spell = unit.Spells[slot];
        spell.SetLevel(1);
        spell.Sealed = false;
        spell.SetCooldown(0);
        unit.Stats.CurrentMana = unit.Stats.ManaPoints.Total;
        return spell;
    }

    public static void Attack(ObjAIBase unit, AttackableUnit target) =>
        unit.IssueOrDelayOrder(OrderType.AttackTo, target, target.Position, null, true);
    public static void MoveTo(ObjAIBase unit, Vector2 point) =>
        unit.IssueOrDelayOrder(OrderType.MoveTo, null, point, null, true);
    public static void Stop(ObjAIBase unit) =>
        unit.IssueOrDelayOrder(OrderType.Stop, null, unit.Position, null, true);

    /// <summary>The packets about one unit since the given log index: attacks, casts, stops, paths and missiles.</summary>
    public List<(int Tick, string Kind, BasePacket Packet)> About(GameObject unit, int from = 0)
    {
        var result = new List<(int, string, BasePacket)>();
        foreach (var (tick, packet) in Log.Skip(from))
        {
            string? kind = packet switch
            {
                WaypointGroup group => group.Movements.FirstOrDefault(m => m.TeleportNetID == unit.NetId) is { } m
                    ? (m.Waypoints.Count == 1 ? "Path:stop" : $"Path:{m.Waypoints.Count}pts") : null,
                Basic_Attack p when p.SenderNetID == unit.NetId => "Basic_Attack",
                Basic_Attack_Pos p when p.SenderNetID == unit.NetId => "Basic_Attack_Pos",
                NPC_InstantStop_Attack p when p.SenderNetID == unit.NetId => $"InstantStop(destroy={(p.DestroyMissile ? 1 : 0)})",
                NPC_CastSpellAns p when p.SenderNetID == unit.NetId => $"CastSpellAns(slot={p.CastInfo.SpellSlot})",
                MissileReplication p when p.CastInfo.CasterNetID == unit.NetId =>
                    $"Missile(slot={p.CastInfo.SpellSlot},age={p.TimeFromCreation:0.00},vel=({p.Velocity.X:0},{p.Velocity.Z:0}))",
                S2C_FaceDirection p when p.SenderNetID == unit.NetId => "Face",
                _ => null
            };
            if (kind != null) result.Add((tick, kind, packet));
        }
        return result;
    }

    /// <summary>One line per tick, with runs of identical ticks folded together.</summary>
    public string Dump(GameObject unit, int from = 0)
    {
        var ticks = About(unit, from).GroupBy(e => e.Tick)
            .Select(g => (Tick: g.Key, Text: string.Join("  ", g.Select(e => e.Kind)))).ToList();
        var lines = new List<string>();
        for (int i = 0; i < ticks.Count; i++)
        {
            int j = i;
            while (j + 1 < ticks.Count && ticks[j + 1].Text == ticks[i].Text && ticks[j + 1].Tick == ticks[j].Tick + 1) j++;
            lines.Add(j > i ? $"  t{ticks[i].Tick}..{ticks[j].Tick} (each)  {ticks[i].Text}" : $"  t{ticks[i].Tick}  {ticks[i].Text}");
            i = j;
        }
        return string.Join('\n', lines);
    }
}
