using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Logging;
using Chronobreak.GameServer.Packets.PacketHandlers;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using LeaguePackets.Game;
using log4net;
using Newtonsoft.Json.Linq;

namespace ChampionLab;

/// <summary>The running match: sets the scenario up and carries out its actions.</summary>
internal sealed class World
{
    private const string Waiting = "idle";

    public static Vector2 Origin;

    public Observer Observer;
    public int ExpectFailed, ExpectPassed;
    private Scenario _scenario;
    private Game _game;
    private float _start;
    private int _mark, _spawned;
    private readonly Dictionary<Champion, long> _players = [];
    private readonly Dictionary<AttackableUnit, (string Stats, HashSet<string> Buffs, Dictionary<int, (string Name, bool Sealed, bool Enabled)> Slots, StatusFlags Status)> _before = [];

    public Champion Me => (Champion)Unit("me");

    public static World Start(Scenario scenario, string content)
    {
        var world = new World { _scenario = scenario };
        Origin = scenario.Origin;
        SynchronizationContext.SetSynchronizationContext(new InlineContext());
        SeedRandom(scenario.Seed);

        LoggerProvider.GetLogger(); // lets the engine configure log4net first
        var repository = LogManager.GetRepository(Assembly.GetEntryAssembly());
        repository.ResetConfiguration();
        log4net.Config.BasicConfigurator.Configure(repository, new Log.Appender());
        Log.Clock = () => world._start == 0 ? 0 : (Game.Time.GameTime - world._start) / 1000f;

        world.Observer = new Observer(Directory.EnumerateFiles(content, "*.troy", SearchOption.AllDirectories)
            .Select(f => Path.GetFileName(f).ToLowerInvariant()).ToHashSet());
        world.Launch(content);
        return world;
    }

    private void Launch(string content)
    {
        var players = new JArray();
        var names = new Dictionary<long, string>();
        foreach (var line in _scenario.Champions)
        {
            string name = line.Arg(0), champion = line.Arg(1 - (line.Verb == "champion" && line.Args.Count < 2 ? 1 : 0));
            if (names.ContainsValue(name)) throw new ScenarioError($"line {line.Number}: unit \"{name}\" is declared twice");
            long id = players.Count + 1;
            names[id] = name;
            var summoners = line.Key("summoners", "SummonerFlash,SummonerHeal").Split(',');
            players.Add(new JObject
            {
                ["playerId"] = id, ["name"] = name, ["champion"] = champion,
                ["team"] = line.Verb == "enemy" ? "RED" : "BLUE",
                ["summoner1"] = summoners[0], ["summoner2"] = summoners[^1],
                ["blowfishKey"] = "17BLOhi6KZsTtldTsizvHg=="
            });
        }

        var config = new Config(new JObject
        {
            ["gameId"] = 1,
            ["game"] = new JObject { ["map"] = 11, ["gameMode"] = "CLASSIC", ["mutators"] = new JArray(Enumerable.Repeat("", 8)) },
            ["gameInfo"] = new JObject
            {
                ["TICK_RATE"] = _scenario.TickRate,
                ["USE_CACHE"] = false,
                ["SUPRESS_SCRIPT_NOT_FOUND_LOGS"] = true,
                ["MANACOSTS_ENABLED"] = _scenario.ManaCosts,
                ["COOLDOWNS_ENABLED"] = _scenario.Cooldowns,
                ["MINION_SPAWNS_ENABLED"] = false,
                ["DRAVEN_PASSIVE"] = "WickedBlades",
                ["CONTENT_PATH"] = content,
                ["scriptAssemblies"] = new JArray("ScriptsCore", "CBProject-Converted", "Chronobreak-Scripts")
            },
            ["pacing"] = new JObject
            {
                // No jungle camps during a scenario.
                ["firstBuffsSeconds"] = 100000, ["firstSmallCampsSeconds"] = 100000,
                ["firstDragonSeconds"] = 100000, ["firstBaronSeconds"] = 100000
            },
            ["players"] = players
        }.ToString());

        _game = new Game(config, 0);
        var unknown = _game.GetUnknownChampions();
        if (unknown.Count > 0) throw new ScenarioError($"unknown champion(s): {string.Join(", ", unknown)}");

        Game.ObjectManager.ObjectAdded += o =>
        {
            if (o is Champion c && names.TryGetValue(c.ClientInfo.PlayerId, out var name))
            {
                _players[c] = c.ClientInfo.PlayerId;
                Observer.Track(c, name);
            }
            else Observer.Added(o);
        };
        Game.ObjectManager.ObjectRemoved += Observer.Removed;
        _game.StartHeadless();

        foreach (var unit in Game.ObjectManager.GetObjects().Values.OfType<ObjAIBase>()) unit.PauseAI(true);
        PadExpCurve();
        Tick();

        foreach (var line in _scenario.Champions) Prepare((Champion)Unit(line.Arg(0)), line);
        // Units declared before the first action are part of the setup.
        while (_scenario.Actions.Count > 0 && _scenario.Actions[0].Verb is "minion" or "monster" or "ward" or "turret")
        {
            Spawn(_scenario.Actions[0]);
            _scenario.Actions.RemoveAt(0);
        }
        Advance(1f);

        foreach (var (name, unit) in Observer.Units.ToArray())
        {
            if (unit is ObjAIBase) unit.Stats.CurrentHealth = unit.Stats.HealthPoints.Total;
            if (unit is Champion) unit.Stats.CurrentMana = unit.Stats.ManaPoints.Total;
        }
        foreach (var line in _scenario.Champions.Where(l => l.Keys.ContainsKey("hp")))
            SetResource(Unit(line.Arg(0)), "hp", line.Key("hp"));
        Tick();

        Observer.Armed = true;
        Log.Loading = false;
        _start = Game.Time.GameTime;
        foreach (var (name, unit) in Observer.Units.ToArray()) Remember(unit);
        foreach (var (name, unit) in Observer.Units.ToArray()) Log.Plain($"UNIT  {Describe(unit)}");

        foreach (var line in _scenario.Champions.Where(l => l.Keys.ContainsKey("attacks")))
            Attack((ObjAIBase)Unit(line.Arg(0)), Unit(line.Key("attacks")));
    }

    // Engine bug: the curve read from ExpCurve.ini has no entry at index 18, so killing a level 18 champion throws in
    // Experience.GetEXPGrantedFromChampion and the victim never dies. Scenarios need deaths, so the lab adds the entry.
    private static void PadExpCurve()
    {
        var curve = Game.Map.MapData.ExpCurve;
        if (curve.Count != Game.Map.GameMode.MapScriptMetadata.MaxLevel) return;
        curve.Add(curve[^1] + (curve[^1] - curve[^2]));
        Log.Plain("NOTE  added the missing level 18 entry to the experience curve (engine bug: killing a level 18 champion throws)");
    }

    private void Prepare(Champion champion, Line line)
    {
        string name = line.Arg(0);
        var mine = _scenario.Champions.First(l => l.Verb == "champion");
        int level = (int)line.Float("level", mine.Float("level", 18));
        if (level > 1) champion.Experience.LevelUp((byte)(level - 1));
        RankUp(champion, name, line.Key("ranks", "max"));

        foreach (var id in line.Key("items", "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var item = ContentManager.GetItemData((int)Line.Num(id));
            if (item is null || !champion.ItemInventory.AddItem(item)) throw new ScenarioError($"line {line.Number}: cannot give item {id}");
        }

        var bonus = new StatsModifier();
        bonus.AbilityPower.FlatBonus = line.Float("ap", 0);
        bonus.AttackDamage.FlatBonus = line.Float("ad", 0);
        bonus.CriticalChance.IncPercentBonusPerm(line.Float("crit", 0));
        bonus.CooldownReduction.IncPercentBonusPerm(line.Float("cdr", 0));
        bonus.Armor.FlatBonus = line.Float("armor", 0);
        bonus.MagicResist.FlatBonus = line.Float("mr", 0);
        bonus.HealthPoints.FlatBonus = line.Float("bonushp", 0);
        bonus.AttackSpeedMultiplier.PercentBonus = line.Float("as", 0);
        champion.AddStatModifier(bonus);

        var at = line.Keys.TryGetValue("at", out var text) ? Point(text) : Origin + DefaultOffset(line.Verb, _scenario.Champions.IndexOf(line));
        Place(champion, at);
    }

    private static Vector2 DefaultOffset(string kind, int index) => kind switch
    {
        "enemy" => new(500, 120 * (index - 1)),
        "ally" => new(-300, 120 * (index - 1)),
        _ => Vector2.Zero
    };

    private static void Place(AttackableUnit unit, Vector2 at)
    {
        unit.TeleportTo(at);
        unit.StopMovement();
        (unit as ObjAIBase)?.UpdateMoveOrder(OrderType.Stop);
        if (!Game.Map.NavigationGrid.IsWalkable(at))
            Log.Plain($"NOTE  ({at.X - Origin.X:0},{at.Y - Origin.Y:0}) is not walkable terrain");
    }

    private void RankUp(Champion champion, string name, string ranks)
    {
        var wanted = ranks == "max" ? null : ranks.Split(',').Select(r => (int)Line.Num(r)).ToArray();
        if (wanted != null && wanted.Length != 4) throw new ScenarioError($"ranks needs four values, Q,W,E,R: \"{ranks}\"");
        foreach (byte slot in new byte[] { 3, 0, 1, 2 })
        {
            var spell = champion.Spells[slot];
            if (spell is null) continue;
            int target = wanted?[slot] ?? 5;
            while (spell.Level < target && CanLevel(champion, slot) && champion.LevelUpSpell(slot) != null) { }
            if (wanted != null && spell.Level < wanted[slot])
                Log.Plain($"NOTE  {name} {Observer.SlotNames[slot]} rank capped at {spell.Level} by champion level {champion.Experience.Level}");
        }
    }

    private static bool CanLevel(ObjAIBase unit, int slot)
    {
        var levels = unit.CharData.SpellsUpLevels;
        return slot < levels.Length && unit.Spells[slot].Level < levels[slot].Length
            && ObjAIBase.CanLevelUpSpell(unit, slot);
    }

    // ---- units ----

    public AttackableUnit Unit(string name)
    {
        if (name == "pet" && Unit("me") is Champion c && c.GetPet() is { } pet) return pet;
        foreach (var (known, unit) in Observer.Units)
            if (known.Equals(name, StringComparison.OrdinalIgnoreCase)) return unit;
        throw new ScenarioError($"no unit called \"{name}\" (known: {string.Join(", ", Observer.Units.Select(u => u.Name))})");
    }

    public bool Has(string name) => Observer.Units.Any(u => u.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private Vector2 Point(string text)
    {
        if (Line.TryPoint(text, out var offset)) return Origin + offset;
        var parts = text.Split('+', 2);
        var position = Unit(parts[0]).Position;
        if (parts.Length == 1) return position;
        return Line.TryPoint(parts[1], out var by) ? position + by : throw new ScenarioError($"bad position \"{text}\"");
    }

    private string Describe(AttackableUnit unit)
    {
        var s = unit.Stats;
        var text = $"{Observer.Name(unit),-8} {unit.Model} {unit.Team.ToString()[5..]} at ({unit.Position.X - Origin.X:0},{unit.Position.Y - Origin.Y:0})"
            + $" hp {s.CurrentHealth:0}/{s.HealthPoints.Total:0} mana {s.CurrentMana:0} AD {s.AttackDamage.Total:0.0}(+{s.AttackDamage.TotalBonus:0.0})"
            + $" AP {s.AbilityPower.Total:0} armor {s.Armor.Total:0.0} MR {s.MagicResist.Total:0.0} MS {s.MoveSpeed.Total:0} AS {s.GetTotalAttackSpeed():0.00} range {s.Range.Total:0}";
        if (unit is Champion c)
            text += $" level {c.Experience.Level} | " + string.Join(" ", Enumerable.Range(0, 6).Where(i => c.Spells[i] != null)
                .Select(i => $"{Observer.SlotNames[i]}={c.Spells[i].SpellName}:{c.Spells[i].Level}"));
        return text;
    }

    private void Spawn(Line line)
    {
        string name = line.Arg(0);
        if (Observer.Units.Any(u => u.Name == name)) throw new ScenarioError($"line {line.Number}: unit \"{name}\" already exists");
        var at = line.Keys.TryGetValue("at", out var text) ? Point(text) : Origin + new Vector2(400, -150 - 80 * _spawned);
        _spawned++;
        AttackableUnit unit;
        switch (line.Verb)
        {
            case "minion":
            {
                var team = TeamOf(line, 1);
                string type = line.Args.Count > 2 ? line.Args[2].ToLowerInvariant() : "melee";
                string model = $"SRU_{(team == TeamId.TEAM_ORDER ? "Order" : "Chaos")}Minion" + type switch
                {
                    "melee" => "Melee", "ranged" or "caster" => "Ranged", "siege" or "cannon" => "Siege", "super" => "Super",
                    _ => throw new ScenarioError($"line {line.Number}: minion type melee|ranged|siege|super")
                };
                var minion = new LaneMinion(name, model, at, Barrack.GetBarrack(team, Lane.LANE_R), new MinionData(), 0, 1);
                Observer.Track(minion, name);
                Game.ObjectManager.AddObject(minion);
                unit = minion;
                break;
            }
            case "monster":
            {
                string model = line.Arg(1);
                if (ContentManager.GetCharData(model) is null) throw new ScenarioError($"line {line.Number}: unknown monster {model}");
                var ground = new Vector3(at.X, Game.Map.NavigationGrid.GetHeightAtLocation(at), at.Y);
                var camp = new NeutralMinionCamp($"LabCamp_{name}", ground, "Camp", "Camp", 900 + _spawned);
                Game.ObjectManager.AddObject(camp);
                var monster = new NeutralMinion(name, model, ground, ground + new Vector3(1, 0, 0), camp);
                camp.Minions.Add(monster);
                Observer.Track(monster, name);
                Game.ObjectManager.AddObject(monster);
                unit = monster;
                break;
            }
            case "ward":
            {
                var team = TeamOf(line, 1);
                var owner = Observer.Units.Select(u => u.Unit).OfType<Champion>().FirstOrDefault(c => c.Team == team);
                bool stealth = line.Args.Contains("stealth");
                string model = stealth ? "YellowTrinket" : "VisionWard";
                var ward = new Minion(owner, at, model, name, team, isWard: true);
                ward.IsPlacedWard = true;
                Observer.Track(ward, name);
                Game.ObjectManager.AddObject(ward);
                ward.PauseAI(true);
                if (owner != null) ward.Buffs.Add(stealth ? "RelicYellowWard" : "TrinketTotemLvl3B", 25000f, 1, null, ward, owner);
                unit = ward;
                break;
            }
            default:
            {
                var team = TeamOf(line, 1);
                string model = $"SRUAP_Turret_{(team == TeamId.TEAM_ORDER ? "Order" : "Chaos")}1";
                var turret = new LaneTurret($"Turret_Lab_C_{_spawned}", model, at, 1, team, Lane.LANE_C);
                Observer.Track(turret, name);
                unit = turret;
                break;
            }
        }
        Place(unit, at);
        (unit as ObjAIBase)?.PauseAI(true);
        if (line.Keys.TryGetValue("level", out var level))
        {
            if (unit is NeutralMinion monster) monster.SetLevel((int)Line.Num(level));
            else if (unit is Minion minion) minion.LevelUp((int)Line.Num(level) - 1);
        }
        if (line.Keys.TryGetValue("hp", out var hp)) SetResource(unit, "hp", hp);
        else unit.Stats.CurrentHealth = unit.Stats.HealthPoints.Total;
        if (line.Keys.TryGetValue("attacks", out var victim))
        {
            Tick();
            Attack((ObjAIBase)unit, Unit(victim));
        }
        if (Observer.Armed)
        {
            Remember(unit);
            Log.Event($"SPAWN {Describe(unit)}");
        }
    }

    private static TeamId TeamOf(Line line, int arg) => line.Arg(arg).ToLowerInvariant() switch
    {
        "enemy" => TeamId.TEAM_CHAOS,
        "ally" => TeamId.TEAM_ORDER,
        _ => throw new ScenarioError($"line {line.Number}: expected enemy or ally")
    };

    // ---- time ----

    public void Tick()
    {
        try { Game.Step(); }
        catch (Exception e) { Log.Exception("in the game loop: ", e); }
        Observer.Poll();
    }

    public void Advance(float seconds)
    {
        int ticks = Math.Max(1, (int)MathF.Round(seconds * _scenario.TickRate));
        for (int i = 0; i < ticks; i++) Tick();
    }

    private static bool Busy(ObjAIBase unit) => unit.MovementParameters != null || unit.SpellToCast != null
        || Enumerable.Range(0, 13).Any(i => unit.Spells[i]?.State is SpellState.CASTING or SpellState.CHANNELING);

    public void WaitIdle(ObjAIBase unit, float timeout = 10)
    {
        float until = Game.Time.GameTime + timeout * 1000;
        Tick();
        while (Busy(unit) && Game.Time.GameTime < until) Tick();
        if (Busy(unit)) Log.Event($"NOTE  {Observer.Name(unit)} still busy after {timeout}s of waiting");
    }

    // ---- actions ----

    public void Run(Line line)
    {
        try { Execute(line); }
        catch (ScenarioError) { throw; }
        catch (Exception e) { Log.Exception($"in \"{line.Text}\": ", e); }
    }

    private void Execute(Line line)
    {
        switch (line.Verb)
        {
            case "wait":
                if (line.Arg(0) == Waiting) WaitIdle((ObjAIBase)Unit(line.Actor), line.Float("max", 10));
                else Advance(Line.Num(line.Arg(0)));
                return;
            case "expect": Expect(line); return;
            case "note": Log.Event($"NOTE  {line.Text[4..].Trim()}"); return;
            case "mark": _mark = Observer.Hits.Count; Log.Event("MARK"); return;
            case "minion" or "monster" or "ward" or "turret": Spawn(line); break;
            case "cast" or "recast": Cast(line); break;
            case "attack": Attack(Actor(line), Unit(line.Arg(0))); break;
            case "move": Move(Actor(line), Point(line.Arg(0))); break;
            case "stop":
                Log.Event($"ORDER {line.Actor} stop");
                Actor(line).IssueOrDelayOrder(OrderType.Stop, null, Vector2.Zero);
                break;
            case "level":
            {
                var champion = (Champion)Unit(line.Actor);
                byte slot = (byte)SlotIndex(line.Arg(0));
                var done = CanLevel(champion, slot) ? champion.LevelUpSpell(slot) : null;
                Log.Event($"LEVEL {line.Actor} {line.Arg(0)}: {(done is null ? "REFUSED (no point or level too low)" : $"now rank {done.Level}")}");
                break;
            }
            case "cc": Control(line); break;
            case "buff":
            {
                var unit = Unit(line.Arg(0));
                var source = (ObjAIBase)Unit(line.Key("from", line.Actor));
                ApiFunctionManager.AddBuff(line.Arg(1), Line.Num(line.Arg(2)), (byte)line.Float("stacks", 1), null, unit, source);
                break;
            }
            case "unbuff": Unit(line.Arg(0)).Buffs.RemoveAllStacks(line.Arg(1)); break;
            case "kill":
            {
                var unit = Unit(line.Arg(0));
                Damage(unit, line.Keys.ContainsKey("from") ? Unit(line.Key("from")) : Opponent(unit), 1e9f,
                    DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW);
                break;
            }
            case "damage":
            {
                var unit = Unit(line.Arg(0));
                var type = line.Args.Count > 2 ? line.Args[2].ToLowerInvariant() : "true";
                Damage(unit, line.Keys.ContainsKey("from") ? Unit(line.Key("from")) : Opponent(unit), Line.Num(line.Arg(1)),
                    type switch
                    {
                        "physical" => DamageType.DAMAGE_TYPE_PHYSICAL, "magic" or "magical" => DamageType.DAMAGE_TYPE_MAGICAL,
                        "true" => DamageType.DAMAGE_TYPE_TRUE, _ => throw new ScenarioError($"line {line.Number}: physical|magic|true")
                    },
                    line.Key("source", "spell") == "attack" ? DamageSource.DAMAGE_SOURCE_ATTACK : DamageSource.DAMAGE_SOURCE_SPELL);
                break;
            }
            case "respawn":
            {
                var champion = (Champion)Unit(line.Arg(0));
                if (!champion.Stats.IsDead) { Log.Event($"NOTE  {line.Arg(0)} is not dead"); break; }
                champion.Stats.RespawnTimer = 1;
                Advance(0.25f);
                break;
            }
            case "set": SetResource(Unit(line.Arg(0)), line.Arg(1), line.Arg(2)); break;
            case "shield":
            {
                var unit = Unit(line.Arg(0));
                ApiFunctionManager.AddShield((ObjAIBase)Unit(line.Key("from", line.Arg(0))), unit, Line.Num(line.Arg(1)));
                break;
            }
            case "teleport": Place(Unit(line.Arg(0)), Point(line.Arg(1))); break;
            case "reset":
            {
                var unit = Unit(line.Arg(0));
                if (unit is ObjAIBase ai)
                    for (int i = 0; i < 13; i++)
                        if (ai.Spells[i]?.State == SpellState.COOLDOWN) ai.Spells[i].SetCooldown(0);
                unit.Stats.CurrentHealth = unit.Stats.HealthPoints.Total;
                unit.Stats.CurrentMana = unit.Stats.ManaPoints.Total;
                break;
            }
            default: throw new ScenarioError($"line {line.Number}: unknown action \"{line.Verb}\"");
        }
        Observer.Poll();
    }

    private ObjAIBase Actor(Line line) => Unit(line.Actor) as ObjAIBase ?? throw new ScenarioError($"{line.Actor} cannot act");

    private AttackableUnit Opponent(AttackableUnit unit) =>
        Observer.Units.Select(u => u.Unit).OfType<Champion>().FirstOrDefault(c => c.Team != unit.Team) ?? unit;

    private void Damage(AttackableUnit unit, AttackableUnit source, float amount, DamageType type, DamageSource from)
    {
        if (unit.Stats.IsDead) Log.Event($"NOTE  {Observer.Name(unit)} is already dead");
        else unit.TakeDamage(source, amount, type, from, false);
    }

    private void SetResource(AttackableUnit unit, string what, string value)
    {
        float max = what == "hp" ? unit.Stats.HealthPoints.Total : unit.Stats.ManaPoints.Total;
        float amount = value.EndsWith('%') ? max * Line.Num(value[..^1]) / 100f : Line.Num(value);
        if (what == "hp")
        {
            // More health than the unit has: raise the maximum, so a dummy survives the whole scenario.
            if (amount > max)
            {
                var bonus = new StatsModifier();
                bonus.HealthPoints.FlatBonus = amount - max;
                unit.AddStatModifier(bonus);
            }
            unit.Stats.CurrentHealth = amount;
        }
        else if (what == "mana") unit.Stats.CurrentMana = amount;
        else throw new ScenarioError("set <unit> hp|mana <value|percent%>");
        if (Observer.Armed) Log.Event($"SET   {Observer.Name(unit)} {what} {amount:0}");
    }

    private void Control(Line line)
    {
        var unit = Unit(line.Arg(0));
        var source = (ObjAIBase)(line.Keys.ContainsKey("from") ? Unit(line.Key("from")) : Opponent(unit));
        string kind = line.Arg(1).ToLowerInvariant();
        float duration = Line.Num(line.Arg(2));
        if (kind == "slow")
        {
            var script = Game.ScriptEngine.CreateObject<IBuffScript>("Buffs", "Slow");
            script.GetType().GetField("moveSpeedMod", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(script, -(line.Args.Count > 3 ? Line.Num(line.Args[3]) : 0.4f));
            unit.Buffs.Add(source, script, 100, 1, duration, BuffAddType.STACKS_AND_OVERLAPS, BuffType.SLOW);
            return;
        }
        string buff = kind switch
        {
            "stun" => "Stun", "root" => "Root", "silence" => "Silence",
            "knockup" => "Pulverize", // Alistar's: thrown up, then a 0.5s stun when it ends
            _ => throw new ScenarioError($"line {line.Number}: cc stun|root|silence|slow|knockup")
        };
        ApiFunctionManager.AddBuff(buff, duration, 1, null, unit, source);
    }

    private void Attack(ObjAIBase actor, AttackableUnit target)
    {
        if (Observer.Armed) Log.Event($"ORDER {Observer.Name(actor)} attack {Observer.Name(target)}");
        actor.IssueOrDelayOrder(OrderType.AttackTo, target, target.Position);
    }

    private void Move(ObjAIBase actor, Vector2 to)
    {
        Log.Event($"ORDER {Observer.Name(actor)} move to ({to.X - Origin.X:0},{to.Y - Origin.Y:0})");
        List<Vector2> path = [actor.Position, to];
        new HandleMove().ValidateAndFixWaypoints(path, actor);
        actor.IssueOrDelayOrder(OrderType.MoveTo, null, to, path);
    }

    public static int SlotIndex(string slot)
    {
        int i = Array.FindIndex(Observer.SlotNames, s => s.Equals(slot, StringComparison.OrdinalIgnoreCase));
        return i >= 0 ? i : throw new ScenarioError($"unknown slot \"{slot}\" (q w e r d f item1..item6 trinket)");
    }

    /// <summary>What a client would not let the player click: the server does not check these itself.</summary>
    public static string ClientRefusal(ObjAIBase actor, Spell spell, int slot, AttackableUnit target)
    {
        if (spell is null) return "the slot is empty";
        if (slot < 4 && spell.Level == 0) return "not learned";
        // The engine disables a sealed slot, so the client greys it out and the server will not cast it.
        if (spell.Sealed) return "the slot is sealed";
        if (target is null || target == actor || !spell.SpellData.TargetingType.ShouldOnlyHaveTargetUnit()) return null;
        var flags = spell.Script.MetaData.OverrideFlags > 0 ? spell.Script.MetaData.OverrideFlags : spell.SpellData.Flags;
        if (target.Stats.IsDead) return "the target is dead";
        if (!target.Status.HasFlag(StatusFlags.Targetable)) return "the target is untargetable";
        if (!target.IsVisibleByTeam(actor.Team)) return "the target is not visible";
        const SpellDataFlags Sides = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectFriends | SpellDataFlags.AffectNeutral
            | SpellDataFlags.AffectAllSides;
        return (flags & Sides) != 0 && !Spell.IsValidTarget(actor, target, flags) ? $"this spell cannot target that unit ({flags})" : null;
    }

    private static List<string> Blockers(ObjAIBase actor, Spell spell, AttackableUnit target, Vector2 point)
    {
        List<string> why = [];
        if (spell.State != SpellState.READY) why.Add($"spell is {spell.State} (cooldown {spell.CurrentCooldown:0.00}s)");
        if (actor.Stats.CurrentMana < spell.ManaCost) why.Add($"not enough mana/resource ({actor.Stats.CurrentMana:0.0} < {spell.ManaCost:0.0})");
        if (spell.CurrentAmmo < spell.AmmoCost) why.Add("no ammo");
        if (actor.Stats.IsDead) why.Add("caster is dead");
        const StatusFlags Disabling = StatusFlags.Charmed | StatusFlags.Feared | StatusFlags.Pacified | StatusFlags.Silenced
            | StatusFlags.Sleep | StatusFlags.Stunned | StatusFlags.Suppressed | StatusFlags.Taunted | StatusFlags.Rooted;
        if ((actor.Status & Disabling) != 0) why.Add($"caster is {actor.Status & Disabling}");
        if (!actor.Status.HasFlag(StatusFlags.CanCast)) why.Add("caster has CanCast off");
        if (!spell.Enabled) why.Add("the slot is disabled");
        if (!spell.Script.CanCast()) why.Add("the script's CanCast() is false");
        var other = actor.CastSpell ?? actor.ChannelSpell;
        if (other != null && other != spell) why.Add($"busy with {other.SpellName} ({other.State})");
        var at = target?.Position ?? point;
        float reach = spell.CastRange + (target?.CollisionRadius ?? 0), distance = Vector2.Distance(actor.Position, at);
        if (target != actor && distance > reach) why.Add($"out of range ({distance:0} > {spell.CastRange:0})");
        return why;
    }

    public enum CastResult { Accepted, Queued, Refused }

    private CastResult Cast(Line line)
    {
        var actor = Unit(line.Actor) as Champion ?? throw new ScenarioError($"line {line.Number}: only champions can cast");
        int slot = SlotIndex(line.Arg(0));
        AttackableUnit target = null;
        Vector2? point = null;
        if (line.Args.Count > 1 && line.Args[1] != "force")
        {
            if (Has(line.Args[1]) || line.Args[1] == "pet") target = Unit(line.Args[1]);
            point = Point(line.Args[1]);
        }
        return Cast(actor, slot, target, point, line.Keys.TryGetValue("end", out var end) ? Point(end) : null, line.Args.Contains("force"), line.Verb);
    }

    public CastResult Cast(Champion actor, int slot, AttackableUnit target, Vector2? point, Vector2? end, bool force, string verb = "cast")
    {
        var spell = actor.Spells[slot];
        if (target is null && point is null)
        {
            target = actor;
            point = actor.Position + new Vector2(10, 0);
        }
        var at = point ?? target.Position;
        string what = $"REQUEST {Observer.Name(actor)} {verb} {Observer.SlotNames[slot]} {spell?.SpellName} -> "
            + (target is null ? $"({at.X - Origin.X:0},{at.Y - Origin.Y:0})" : Observer.Name(target));

        string client = ClientRefusal(actor, spell, slot, target);
        if (client != null && !(force && spell != null))
        {
            Log.Event($"{what}: REFUSED (client rule: {client})");
            return CastResult.Refused;
        }
        if (spell.SpellData.TargetingType.ShouldOnlyHaveTargetUnit() && target is null)
        {
            Log.Event($"{what}: REFUSED ({spell.SpellName} needs a unit target)");
            return CastResult.Refused;
        }

        var why = Blockers(actor, spell, target, at);
        float mana = actor.Stats.CurrentMana;
        Log.Event($"{what} [{spell.SpellData.TargetingType}, rank {spell.Level}, cost {spell.ManaCost:0}]");
        bool accepted = false;
        try
        {
            accepted = new HandleSpells().HandlePacket(actor.ClientId, new NPC_CastSpellReq
            {
                Slot = (byte)slot,
                TargetNetID = target?.NetId ?? 0,
                Position = at,
                EndPosition = end ?? at
            });
        }
        catch (Exception e) { Log.Exception($"casting {spell.SpellName}: ", e); }

        var result = accepted ? CastResult.Accepted : actor.SpellToCast == spell ? CastResult.Queued : CastResult.Refused;
        Log.Event(result switch
        {
            CastResult.Accepted => $"  -> ACCEPTED (resource {mana:0} -> {actor.Stats.CurrentMana:0})",
            CastResult.Queued => $"  -> QUEUED, not cast yet: the champion walks into range or waits ({string.Join("; ", why)})",
            _ => $"  -> REFUSED ({(why.Count > 0 ? string.Join("; ", why) : "no reason identified")})"
        });
        Observer.Poll();
        return result;
    }

    // ---- expectations ----

    private void Expect(Line line)
    {
        bool ok;
        string actual;
        string what = line.Arg(0).ToLowerInvariant();
        switch (what)
        {
            case "damage":
            {
                var unit = Unit(line.Arg(1));
                var hits = Observer.Hits.Skip(_mark).Where(h => h.Target == unit
                    && (!line.Keys.ContainsKey("by") || (h.Script ?? "").Contains(line.Key("by"), StringComparison.OrdinalIgnoreCase))
                    && (!line.Keys.ContainsKey("from") || h.Attacker == Unit(line.Key("from")))
                    && (!line.Keys.ContainsKey("type") || h.Type.ToString().Contains(line.Key("type"), StringComparison.OrdinalIgnoreCase))).ToList();
                float total = hits.Sum(h => line.Args.Contains("raw") ? h.Raw : line.Args.Contains("health") ? h.ToHealth : h.Mitigated);
                ok = Compare(total, line.Arg(2), line.Float("tol", 2));
                actual = $"{total:0.0} in {hits.Count} hit(s)";
                break;
            }
            case "buff":
            {
                var unit = Unit(line.Arg(1));
                int count = unit.Buffs.Count(line.Arg(2));
                ok = line.Keys.TryGetValue("stacks", out var stacks) ? count == (int)Line.Num(stacks)
                    : (count > 0) != line.Args.Contains("absent");
                actual = $"{count} stack(s); buffs: {string.Join(", ", unit.Buffs.All().Select(b => b.Name))}";
                break;
            }
            case "slot":
            {
                var spell = ((ObjAIBase)Unit(line.Arg(1))).Spells[SlotIndex(line.Arg(2))];
                actual = $"{spell.SpellName} {spell.State} cd {spell.CurrentCooldown:0.00} rank {spell.Level}{(spell.Sealed ? " sealed" : "")}";
                if (line.Keys.TryGetValue("name", out var name)) ok = spell.SpellName.Equals(name, StringComparison.OrdinalIgnoreCase);
                else if (line.Keys.TryGetValue("cooldown", out var cd)) ok = Compare(spell.CurrentCooldown, cd, line.Float("tol", 0.1f));
                else if (line.Keys.TryGetValue("rank", out var rank)) ok = spell.Level == (int)Line.Num(rank);
                else ok = line.Arg(3).ToLowerInvariant() switch
                {
                    "ready" => spell.State == SpellState.READY && !spell.Sealed,
                    "cooldown" => spell.State == SpellState.COOLDOWN,
                    "casting" => spell.State == SpellState.CASTING,
                    "channeling" => spell.State == SpellState.CHANNELING,
                    "sealed" => spell.Sealed,
                    "unsealed" => !spell.Sealed,
                    _ => throw new ScenarioError($"line {line.Number}: ready|cooldown|casting|channeling|sealed|unsealed or name=/cooldown=/rank=")
                };
                break;
            }
            case "pos" or "distance":
            {
                Vector2 from = Unit(line.Arg(1)).Position, to = Point(line.Arg(2));
                float distance = Vector2.Distance(from, to);
                ok = what == "pos" ? distance <= line.Float("r", 50) : Compare(distance, line.Arg(3), line.Float("tol", 25));
                actual = $"at ({from.X - Origin.X:0},{from.Y - Origin.Y:0}), {distance:0} away";
                break;
            }
            case "alive" or "dead":
            {
                bool dead = Unit(line.Arg(1)).Stats.IsDead;
                ok = dead == (what == "dead");
                actual = dead ? "dead" : "alive";
                break;
            }
            case "hp" or "mana":
            {
                var stats = Unit(line.Arg(1)).Stats;
                float value = what == "hp" ? stats.CurrentHealth : stats.CurrentMana;
                ok = Compare(value, line.Arg(2), line.Float("tol", 2));
                actual = $"{value:0.0}";
                break;
            }
            case "stat":
            {
                var s = Unit(line.Arg(1)).Stats;
                float value = line.Arg(2).ToLowerInvariant() switch
                {
                    "ad" => s.AttackDamage.Total, "bonusad" => s.AttackDamage.TotalBonus, "ap" => s.AbilityPower.Total,
                    "armor" => s.Armor.Total, "mr" => s.MagicResist.Total, "movespeed" => s.MoveSpeed.Total,
                    "attackspeed" => s.GetTotalAttackSpeed(), "maxhp" => s.HealthPoints.Total, "range" => s.Range.Total,
                    "cdr" => s.CooldownReduction.Total, "crit" => s.CriticalChance.Total,
                    _ => throw new ScenarioError($"line {line.Number}: unknown stat")
                };
                ok = Compare(value, line.Arg(3), line.Float("tol", 0.5f));
                actual = $"{value:0.##}";
                break;
            }
            case "status":
            {
                var unit = Unit(line.Arg(1));
                if (!Enum.TryParse<StatusFlags>(line.Arg(2), true, out var flag)) throw new ScenarioError($"line {line.Number}: unknown status flag");
                ok = unit.Status.HasFlag(flag) == (line.Arg(3) == "on");
                actual = unit.Status.ToString();
                break;
            }
            default: throw new ScenarioError($"line {line.Number}: expect damage|buff|slot|pos|distance|alive|dead|hp|mana|stat|status");
        }
        if (ok) ExpectPassed++; else ExpectFailed++;
        Log.Event($"EXPECT {(ok ? "PASS" : "FAIL")} line {line.Number}: {line.Text} (actual {actual})");
    }

    private static bool Compare(float actual, string expected, float tolerance) => expected[0] switch
    {
        '>' => actual > Line.Num(expected[1..]),
        '<' => actual < Line.Num(expected[1..]),
        _ => MathF.Abs(actual - Line.Num(expected.TrimStart('='))) <= tolerance
    };

    // ---- summary ----

    private static string Stats(AttackableUnit unit)
    {
        var s = unit.Stats;
        return $"hp {s.CurrentHealth:0}/{s.HealthPoints.Total:0} mana {s.CurrentMana:0} AD {s.AttackDamage.Total:0.0} AP {s.AbilityPower.Total:0}"
            + $" armor {s.Armor.Total:0.0} MR {s.MagicResist.Total:0.0} MS {s.MoveSpeed.Total:0} AS {s.GetTotalAttackSpeed():0.00}";
    }

    private void Remember(AttackableUnit unit)
    {
        var slots = new Dictionary<int, (string, bool, bool)>();
        if (unit is Champion c)
            for (int i = 0; i < 13; i++)
                if (c.Spells[i] is { } s) slots[i] = (s.SpellName, s.Sealed, s.Enabled);
        _before[unit] = (Stats(unit), unit.Buffs.All().Select(b => b.Name).ToHashSet(), slots, unit.Status);
    }

    public readonly List<string> Stuck = [];
    public readonly List<string> SlotIssues = [];

    public void Summary()
    {
        Observer.Poll();
        Log.Plain("");
        Log.Plain($"==== SUMMARY at {Log.Clock():0.000}s ====");
        foreach (var (name, unit) in Observer.Units.ToArray())
        {
            if (!_before.TryGetValue(unit, out var was))
            {
                Log.Plain($"{name}: created during the scenario, {(unit.Stats.IsDead || unit.IsToRemove() ? "gone" : "still alive: " + Stats(unit))}");
                continue;
            }
            Log.Plain($"{name} ({unit.Model}){(unit.Stats.IsDead ? " DEAD" : "")}");
            Log.Plain($"  before {was.Stats}");
            Log.Plain($"  after  {Stats(unit)}");
            var buffs = unit.Buffs.All().ToList();
            var left = buffs.Where(b => !was.Buffs.Contains(b.Name)).Select(b => $"{b.Name}({(b.IsInfiniteDuration ? "permanent" : $"{b.RemainingDuration:0.0}s left")})").ToList();
            if (left.Count > 0) Log.Plain($"  buffs not present at start: {string.Join(", ", left)}");
            var lost = was.Buffs.Where(b => buffs.All(x => x.Name != b)).ToList();
            if (lost.Count > 0) Log.Plain($"  buffs lost since start: {string.Join(", ", lost)}");
            if (unit.Stats.IsDead) continue;

            var ai = unit as ObjAIBase;
            var off = new[] { StatusFlags.CanAttack, StatusFlags.CanCast, StatusFlags.CanMove, StatusFlags.CanMoveEver, StatusFlags.Targetable }
                .Where(f => was.Status.HasFlag(f) && !unit.Status.HasFlag(f)).Select(f => "-" + f)
                .Concat(Enum.GetValues<StatusFlags>().Where(f => f != StatusFlags.None && unit.Status.HasFlag(f) && !was.Status.HasFlag(f)).Select(f => "+" + f))
                .ToList();
            if (off.Count > 0)
            {
                bool orphan = left.Count == 0 && ai?.MovementParameters is null;
                string text = $"{name} status {string.Join(" ", off)}";
                Log.Plain($"  {(orphan ? "STUCK" : "status")} {string.Join(" ", off)}{(orphan ? " with no new buff to explain it" : " (buffs above may explain it)")}");
                if (orphan) Stuck.Add(text);
            }
            if (ai is null) continue;
            if (ai.MovementParameters != null) Log.Plain("  still dashing");
            for (int i = 0; i < 13; i++)
            {
                var spell = ai.Spells[i];
                if (spell is null) continue;
                if (spell.State is SpellState.CASTING or SpellState.CHANNELING)
                {
                    Stuck.Add($"{name} {Observer.SlotNames[i]} {spell.State}");
                    Log.Plain($"  STUCK {Observer.SlotNames[i]} {spell.SpellName} is still {spell.State}");
                }
                if (!was.Slots.TryGetValue(i, out var slot)) continue;
                List<string> issues = [];
                if (spell.SpellName != slot.Name) issues.Add($"swapped {slot.Name} -> {spell.SpellName}");
                if (spell.Sealed && !slot.Sealed) issues.Add("sealed");
                if (!spell.Enabled && slot.Enabled && !spell.Sealed) issues.Add("disabled (script CanCast false)");
                if (issues.Count == 0) continue;
                SlotIssues.Add($"{name} {Observer.SlotNames[i]} {string.Join(", ", issues)}");
                Log.Plain($"  SLOT {Observer.SlotNames[i]}: {string.Join(", ", issues)}");
            }
        }
        if (Observer.MissingParticles.Count > 0) Log.Plain($"particles with no .troy in content: {string.Join(", ", Observer.MissingParticles)}");
        foreach (var (problem, count) in Log.Problems) Log.Plain($"{count,5}x {problem}");
        foreach (var (exception, count) in Log.Exceptions) Log.Plain($"{count,5}x EXCEPTION {exception}");
        Log.Plain($"expect: {ExpectPassed} passed, {ExpectFailed} failed; exceptions: {Log.Exceptions.Count}");
    }

    public int ExitCode => Log.Exceptions.Count > 0 ? 2 : ExpectFailed > 0 ? 1 : 0;

    // ---- repeatable random ----

    // The engine and scripts keep their generators in readonly statics, which reflection refuses to set.
    private static void SeedRandom(int seed)
    {
        var engine = typeof(Game).Assembly;
        Seed(typeof(Random), "<Shared>k__BackingField", new Random(seed));
        Seed(typeof(ApiFunctionManager), "rng", new Random(seed + 1));
        foreach (var (type, field) in new[] { ("Converted.CAIScript", "random"), ("Converted.Functions_CS", "random") })
            if (engine.GetType($"Chronobreak.GameServer.Scripting.CSharp.{type}") is { } t) Seed(t, field, new Random(seed + 2));
        foreach (var type in engine.GetTypes().Where(t => t.Name == "Functions"))
            if (type.GetField("random", BindingFlags.NonPublic | BindingFlags.Static) != null) Seed(type, "random", new Random(seed + 3));
    }

    private static void Seed(Type type, string name, Random value)
    {
        var field = type.GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
        if (field is null) return;
        var set = new DynamicMethod("set", null, [typeof(object)], typeof(World).Module, true);
        var il = set.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Stsfld, field);
        il.Emit(OpCodes.Ret);
        set.Invoke(null, [value]);
    }

    /// <summary>Attack rolls (crits) and the choice of attack animation come from a generator in each unit.</summary>
    public void SeedUnits()
    {
        int i = 0;
        var field = typeof(ObjAIBase).GetField("_random", BindingFlags.NonPublic | BindingFlags.Instance);
        foreach (var (_, unit) in Observer.Units)
            if (unit is ObjAIBase) field?.SetValue(unit, new Random(_scenario.Seed * 1000 + i++));
    }
}
