using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.Content.Navigation;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Handlers;
using Chronobreak.GameServer.Scripting.CSharp.Converted;
using GameServerCore.Enums;
using static Chronobreak.GameServer.Scripting.Lua.Functions;
using static Check;
using Api = Chronobreak.GameServer.API.ApiFunctionManager;

/// <summary>Shared engine behaviour champion scripts rely on: shields, buff status flags, ticks, AD, death, geometry.</summary>
internal static class EngineTests
{
    private const TeamId Order = TeamId.TEAM_ORDER;
    private const TeamId Chaos = TeamId.TEAM_CHAOS;
    private static readonly Vector2 Center = new(2050, 2050);

    public static void Run()
    {
        var oldMap = Game.Map;
        var oldConfig = Game.Config;
        var oldNotifier = Get<object?>(typeof(Game), "PacketNotifier");
        var oldClock = Game.Time.GameTime;
        try
        {
            Game.Time.GameTime = 60_000;
            var config = Blank<Config>();
            Set(config, "BotBuffs", BotBuffConfig.Disabled);
            Set(typeof(Game), "Config", config);
            Set(typeof(Game), "Map", Map());
            Set(typeof(Game), "PacketNotifier", SilentNotifier());

            ShieldRemoval();
            BuffStatus();
            CrowdControlActionState();
            BuffCampExperience();
            Classification();
            SecondsTicks();
            TotalAttackDamage();
            LethalDamage();
            WardDamage();
            EmptySlots();
            SlotTargeting();
            PassablePosition();
            Geometry();
            Sight();
        }
        finally
        {
            Set(typeof(Game), "Map", oldMap);
            Set(typeof(Game), "Config", oldConfig);
            Set(typeof(Game), "PacketNotifier", oldNotifier);
            Game.Time.GameTime = oldClock;
        }
    }

    private static void ShieldRemoval()
    {
        var unit = Unit<Champion>(Order);
        unit.IncShield(true, true, 500);
        RemoveShield(unit, 200, true, true);
        That(unit.GetShield(true, true) == 300, "Removing one shield leaves the rest of the pool");
        RemoveShield(unit, 900, true, true);
        That(unit.GetShield(true, true) == 0, "Removing more than is left empties the pool without going negative");
    }

    private class Stun : CBuffScript
    {
        public override void OnActivate() => SetStunned(owner, true);
        public override void OnDeactivate(bool expired) => SetStunned(owner, false);
    }

    private sealed class OtherStun : Stun;

    private sealed class Root : CBuffScript
    {
        public override void OnActivate()
        {
            SetCanMove(owner, false);
            // A buff that adds a buff: what it writes afterwards is still its own.
            owner.Buffs.Add((ObjAIBase)owner, new OtherStun(), 1, 1, 10);
            SetCanAttack(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
            SetCanAttack(owner, true);
        }
    }

    private sealed class Stealth : CBuffScript
    {
        public bool Hidden = true;
        public override void OnActivate()
        {
            SetStealthed(owner, true);
            ApiEventManager.OnLevelUp.AddListener(this, owner, _ => SetStealthed(owner, false));
        }
        public override void OnUpdateActions() => SetStealthed(owner, Hidden);
    }

    private sealed class StunsOther(AttackableUnit other) : CBuffScript
    {
        public override void OnActivate() => SetStunned(other, true);
        public override void OnDeactivate(bool expired) => SetStunned(other, false);
    }

    private sealed class Releases : CBuffScript
    {
        public override void OnDeactivate(bool expired) => SetRooted(owner, false);
    }

    private sealed class Hide : CBuffScript
    {
        public override void OnActivate() => SetNoRender(owner, true);
    }

    private static void BuffStatus()
    {
        var unit = Unit<Champion>(Order);
        bool Has(StatusFlags flag) => unit.Status.HasFlag(flag);
        void Add(CBuffScript buff) => unit.Buffs.Add(unit, buff, 1, 1, 10);
        void Remove(string name)
        {
            unit.RemoveBuff(name);
            Invoke(unit.Buffs, "Update");
        }

        Add(new Stun());
        Add(new OtherStun());
        Remove(nameof(Stun));
        That(Has(StatusFlags.Stunned), "A buff ending leaves the stun another buff holds");
        Remove(nameof(OtherStun));
        That(!Has(StatusFlags.Stunned), "The stun ends with the last buff holding it");

        Add(new Stun());
        Add(new Stun());
        Invoke(unit.Buffs, "Update");
        That(Has(StatusFlags.Stunned), "A replaced buff does not take the new one's stun with it");
        Remove(nameof(Stun));
        That(!Has(StatusFlags.Stunned), "The replacement's stun ends with it");

        Add(new Root());
        That(!Has(StatusFlags.CanMove) && !Has(StatusFlags.CanAttack) && Has(StatusFlags.Stunned), "Nested buffs both apply");
        Remove(nameof(Root));
        That(Has(StatusFlags.CanMove) && Has(StatusFlags.CanAttack) && Has(StatusFlags.Stunned),
            "What a buff wrote after adding another ends with it, not with the other");
        Remove(nameof(OtherStun));
        That(!Has(StatusFlags.Stunned), "The nested buff's stun ends with it");

        var stealth = new Stealth();
        Add(stealth);
        stealth.Hidden = false;
        Invoke(unit.Buffs, "Update");
        That(!Has(StatusFlags.Stealthed), "A buff can lift its own flag while it runs");
        stealth.Hidden = true;
        Invoke(unit.Buffs, "Update");
        That(Has(StatusFlags.Stealthed), "and put it back");
        stealth.Hidden = false;
        ApiEventManager.OnLevelUp.Publish(unit);
        That(!Has(StatusFlags.Stealthed), "A buff's event callback lifts its flag");
        Remove(nameof(Stealth));

        SetRooted(unit, true);
        Add(new Releases());
        Remove(nameof(Releases));
        That(!Has(StatusFlags.Rooted), "A buff ending clears a flag set outside buffs");

        Add(new Stun());
        SetStunned(unit, false);
        That(!Has(StatusFlags.Stunned), "A script outside buffs still lifts a flag");
        Remove(nameof(Stun));

        var other = Unit<Champion>(Chaos);
        Add(new StunsOther(other));
        That(other.Status.HasFlag(StatusFlags.Stunned) && !Has(StatusFlags.Stunned), "A buff can stun another unit");
        Remove(nameof(StunsOther));
        That(!other.Status.HasFlag(StatusFlags.Stunned), "and its end releases that unit");

        var dummy = Unit<Minion>(Order);
        dummy.Buffs.Add(unit, new Hide(), 1, 1, 10);
        dummy.RemoveBuff(nameof(Hide));
        Invoke(dummy.Buffs, "Update");
        That(dummy.Status.HasFlag(StatusFlags.NoRender), "A dummy stays hidden after the buff that set it up");
    }

    private static void CrowdControlActionState()
    {
        var unit = Unit<Champion>(Order);
        bool HasAction(ActionState state) => unit.Stats.ActionState.HasFlag(state);

        // Positive and negative movement/attack flags must never both be set, and CanCast reflects CC.
        StatusFlags[] allCc =
        [
            StatusFlags.Rooted,
            StatusFlags.Netted,
            StatusFlags.Stunned,
            StatusFlags.Sleep,
            StatusFlags.Suppressed,
            StatusFlags.Charmed,
            StatusFlags.Feared,
            StatusFlags.Taunted,
            StatusFlags.Disarmed,
            StatusFlags.Silenced,
            StatusFlags.Pacified,
        ];

        foreach (var flag in allCc)
        {
            unit.SetStatus(flag, true);
            bool canMove = HasAction(ActionState.CAN_MOVE);
            bool canNotMove = HasAction(ActionState.CAN_NOT_MOVE);
            bool canAttack = HasAction(ActionState.CAN_ATTACK);
            bool canNotAttack = HasAction(ActionState.CAN_NOT_ATTACK);
            That(canMove != canNotMove, $"{flag}: CAN_MOVE and CAN_NOT_MOVE are mutually exclusive");
            That(canAttack != canNotAttack, $"{flag}: CAN_ATTACK and CAN_NOT_ATTACK are mutually exclusive");

            if (flag is StatusFlags.Rooted or StatusFlags.Netted or StatusFlags.Stunned
                or StatusFlags.Sleep or StatusFlags.Suppressed)
            {
                That(canNotMove, $"{flag}: sets CAN_NOT_MOVE");
                That(!unit.CanChangeWaypoints(), $"{flag}: blocks CanChangeWaypoints()");
                var path = new List<Vector2> { unit.Position, unit.Position + new Vector2(100, 0) };
                That(!unit.SetWaypoints(path), $"{flag}: blocks SetWaypoints()");
            }
            if (flag is StatusFlags.Charmed or StatusFlags.Feared or StatusFlags.Taunted)
            {
                That(canMove, $"{flag}: keeps CAN_MOVE true for forced movement");
            }
            if (flag is StatusFlags.Stunned or StatusFlags.Silenced or StatusFlags.Suppressed
                or StatusFlags.Charmed or StatusFlags.Feared or StatusFlags.Taunted
                or StatusFlags.Sleep or StatusFlags.Pacified)
            {
                That(!HasAction(ActionState.CAN_CAST), $"{flag}: clears CAN_CAST");
            }
            else
            {
                That(HasAction(ActionState.CAN_CAST), $"{flag}: keeps CAN_CAST");
            }
            if (flag is StatusFlags.Rooted or StatusFlags.Netted or StatusFlags.Silenced)
            {
                That(canAttack, $"{flag}: keeps CAN_ATTACK");
            }
            unit.SetStatus(flag, false);
        }

        // CanMoveEver = false must not be overwritten by the CC CAN_NOT_MOVE calculation.
        unit.SetStatus(StatusFlags.CanMoveEver, false);
        That(HasAction(ActionState.CAN_NOT_MOVE) && !HasAction(ActionState.CAN_MOVE),
            "CanMoveEver=false sets CAN_NOT_MOVE and clears CAN_MOVE");
        unit.SetStatus(StatusFlags.CanMoveEver, true);

        // Applying Root while walking stops movement immediately (no 1-tick client slide).
        var walk = new List<Vector2> { unit.Position, unit.Position + new Vector2(200, 0) };
        That(unit.SetWaypoints(walk) && unit.Waypoints.Count == 2, "Unit accepts waypoints while free to move");
        unit.SetStatus(StatusFlags.Rooted, true);
        That(unit.Waypoints.Count == 1 && unit.Waypoints[0] == unit.Position,
            "Applying Root while walking clears active waypoints immediately");
        unit.SetStatus(StatusFlags.Rooted, false);

        // Immovable is treated consistently across IsImmobilized and GetCanMove.
        unit.SetStatus(StatusFlags.Immovable, true);
        That(!GetCanMove(unit) && HasAction(ActionState.CAN_NOT_MOVE), "Immovable blocks GetCanMove and sets CAN_NOT_MOVE");
        unit.SetStatus(StatusFlags.Immovable, false);

        // NeutralMinion.CanChangeWaypoints respects immobilization.
        var monster = Unit<NeutralMinion>(TeamId.TEAM_NEUTRAL);
        monster.SetStatus(StatusFlags.Rooted, true);
        That(!monster.CanChangeWaypoints(), "Rooted NeutralMinion cannot change waypoints");
        monster.SetStatus(StatusFlags.Rooted, false);
    }

    private static void BuffCampExperience()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        // When run from TEMP artifacts dir, fall back to the working directory.
        if (!Directory.Exists(Path.Combine(root, "Server", "Content")))
        {
            root = Directory.GetCurrentDirectory();
        }
        int ReadExp(string name)
        {
            string path = Path.Combine(root, "Server", "Content", "GameClient", "DATA", "Characters", name, $"{name}.ini");
            var line = File.ReadLines(path).First(l => l.StartsWith("ExpGivenOnDeath=", StringComparison.Ordinal));
            return int.Parse(line.Split('=')[1].Trim());
        }
        int redTotal = ReadExp("SRU_Red") + ReadExp("SRU_RedMini") * 2;
        int blueTotal = ReadExp("SRU_Blue") + ReadExp("SRU_BlueMini") + ReadExp("SRU_BlueMini2");
        string curvePath = Path.Combine(root, "Server", "Content", "GameClient", "LEVELS", "map11", "ExpCurve.ini");
        int level2 = int.Parse(File.ReadLines(curvePath).First(l => l.StartsWith("Level2=", StringComparison.Ordinal)).Split('=')[1].Trim());
        That(redTotal >= level2, $"Red camp ({redTotal}) grants at least Level2 XP ({level2})");
        That(blueTotal >= level2, $"Blue camp ({blueTotal}) grants at least Level2 XP ({level2})");
    }

    private static void Classification()
    {
        var me = Unit<Champion>(Order);
        var enemy = Unit<Champion>(Chaos);
        var turret = Unit<LaneTurret>(Chaos);
        var ward = Unit<Minion>(Chaos);
        ward.IsPlacedWard = true;
        That(Api.IsStructure(turret) && !Api.IsStructure(enemy) && Api.IsWard(ward) && !Api.IsWard(enemy),
            "Structures and wards are told apart from units");
        That(Api.IsValidEnemyTarget(me, enemy) && !Api.IsValidEnemyTarget(me, me)
            && !Api.IsValidEnemyTarget(me, turret) && !Api.IsValidEnemyTarget(me, ward),
            "Allies, structures and wards are not enemy unit targets");
        That(Api.IsValidEnemyTarget(me, turret, allowStructures: true)
            && Api.IsValidEnemyTarget(me, ward, allowWards: true), "Structures and wards can be asked for");
        enemy.SetStatus(StatusFlags.Targetable, false);
        That(!Api.IsValidEnemyTarget(me, enemy), "An untargetable enemy is not a target");
    }

    private static void SecondsTicks()
    {
        Game.Time.GameTime = 60_000;
        float last = GetGameTime();
        That(!Functions_CS.ExecutePeriodicallySeconds(1, ref last, true), "A tick started at the current time waits");
        int ticks = 0;
        for (int frame = 1; frame <= 121; frame++)
        {
            Game.Time.GameTime = 60_000 + frame * 1000f / 30f;
            if (Functions_CS.ExecutePeriodicallySeconds(1, ref last)) ticks++;
        }
        That(ticks == 4, "Four one-second ticks in four seconds of frames");
        float fresh = 0;
        That(Functions_CS.ExecutePeriodicallySeconds(1, ref fresh, true)
            && !Functions_CS.ExecutePeriodicallySeconds(1, ref fresh, true), "An immediate tick fires once");
    }

    private static void TotalAttackDamage()
    {
        var unit = Unit<Champion>(Order);
        var ad = unit.Stats.AttackDamage;
        ad.BaseValue = 100;
        ad.IncFlatBonus(50);
        IncPercentPhysicalDamageMod(unit, 0.2f);
        That(Math.Abs(ad.Total - 160) < 0.01f, "The old percent mod still raises bonus AD only");
        Invoke(unit.Stats, "ResetToPermanent");
        ad.IncFlatBonus(50);
        IncPercentTotalAttackDamage(unit, 0.2f);
        That(Math.Abs(ad.Total - 180) < 0.01f && ad.TotalBase == 100 && Math.Abs(ad.TotalBonus - 80) < 0.01f,
            "Total AD percent raises base and bonus, and counts as bonus");
        Invoke(unit.Stats, "ResetToPermanent");
        That(ad.Total == 100, "It lasts one stats update");
    }

    private sealed class CheatDeath : CBuffScript
    {
        public int Saves;
        public override void OnLethalDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            Saves++;
            damageAmount = owner.Stats.CurrentHealth - 1;
        }
    }

    // Placed wards count hits: no attack is stronger than another and abilities do nothing.
    private static void WardDamage()
    {
        var attacker = Unit<LaneMinion>(Chaos);
        var ward = Unit<Minion>(Order);
        ward.IsPlacedWard = true;
        ward.Stats.CurrentHealth = 3;
        void Hit(DamageSource source, DamageResultType result = DamageResultType.RESULT_NORMAL) =>
            ward.TakeDamage(attacker, 500, DamageType.DAMAGE_TYPE_TRUE, source, result);

        Hit(DamageSource.DAMAGE_SOURCE_SPELL);
        Hit(DamageSource.DAMAGE_SOURCE_PERIODIC);
        Hit(DamageSource.DAMAGE_SOURCE_RAW);
        That(ward.Stats.CurrentHealth == 3, "Abilities do not damage a placed ward");
        Hit(DamageSource.DAMAGE_SOURCE_ATTACK);
        Hit(DamageSource.DAMAGE_SOURCE_ATTACK, DamageResultType.RESULT_CRITICAL);
        That(ward.Stats.CurrentHealth == 1, "Every basic attack takes exactly 1 health from a placed ward");
    }

    // Scripts ask about the slots of whoever killed or cast; a minion or monster has none of them.
    private static void EmptySlots()
    {
        var unit = Unit<LaneMinion>(Order);
        Set(unit, "Spells", new SpellInventory(unit));
        That(GetSlotSpellName(unit, 0) == "" && GetSlotSpellCooldownTime(unit, 0) == 0
            && GetSlotSpellLevel(unit, 0) == 0 && GetCastRange(unit, 0, SpellSlotType.SpellSlots) == 0,
            "An empty spell slot reads as no name, cooldown, level or range");
    }

    private static void LethalDamage()
    {
        var attacker = Unit<LaneMinion>(Chaos);
        var victim = Unit<LaneMinion>(Order);
        var saver = new CheatDeath();
        victim.Buffs.Add(victim, saver, 1, 1, 10);
        void Hit(float damage) => victim.TakeDamage(attacker, damage, DamageType.DAMAGE_TYPE_TRUE,
            DamageSource.DAMAGE_SOURCE_SPELL, DamageResultType.RESULT_NORMAL);

        victim.AddShield(new Shield(victim, victim, true, true, 1000));
        Hit(900);
        That(saver.Saves == 0 && victim.Stats.CurrentHealth == 500, "A lethal-sized hit the shield absorbs is not lethal");
        Hit(900);
        That(saver.Saves == 1 && victim.Stats.CurrentHealth == 1 && !victim.Stats.IsDead,
            "A hit lethal after the shield can be survived");
    }

    private static void SlotTargeting()
    {
        var unit = Unit<Champion>(Order);
        unit.Spells[0] = Blank<Spell>();
        SetTargetingType(0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, TargetingType.Self, unit);
        That(unit.Spells[0].TargetingType == TargetingType.Self, "A slot's targeting type changes on the server");
    }

    private static void PassablePosition()
    {
        var unit = Unit<Champion>(Order);
        var open = new Vector3(Center.X, 77, Center.Y);
        That(GetNearestPassablePosition(unit, open) == open, "An open spot is kept, height included");
        var walled = new Vector3(1050, 0, 1050);
        var spot = GetNearestPassablePosition(unit, walled);
        var grid = Game.Map.NavigationGrid;
        That(spot != walled && grid.IsWalkable(new Vector2(spot.X, spot.Z), unit.PathfindingRadius)
            && Vector2.Distance(new(spot.X, spot.Z), new(1050, 1050)) < 600, "A spot in a wall moves to open ground beside it");
    }

    private static void Geometry()
    {
        var me = Unit<Champion>(Order);
        Set(me, "Direction", new Vector3(1, 0, 0));
        var target = Unit<Champion>(Chaos);
        bool Cone(float x, float y)
        {
            Set(target, "Position", Center + new Vector2(x, y));
            return Functions_CS.IsInCone(me, target, MathF.PI / 6, 500);
        }
        That(Cone(400, 0) && Cone(400, 200) && !Cone(400, 300) && !Cone(-200, 0) && !Cone(600, 0),
            "A cone is limited by angle, side and range");

        // Runs from the unit 800 ahead, 100 wide to each side.
        var corner = Unit<Champion>(Chaos, Center + new Vector2(790, 90));
        var beside = Unit<Champion>(Chaos, Center + new Vector2(400, 180));
        var past = Unit<Champion>(Chaos, Center + new Vector2(880, 0));
        foreach (var unit in new[] { corner, beside, past }) Game.Map.CollisionHandler.AddObject(unit);
        var hit = Functions_CS.GetUnitsInRectangle(me, new Vector3(Center.X + 400, 0, Center.Y), 100, 400,
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes).ToList();
        That(hit.Contains(corner), "A unit in the far corner of a rectangle is hit");
        That(!hit.Contains(beside) && !hit.Contains(past), "Units beside or past the rectangle are not");
    }

    private static void Sight()
    {
        var me = Unit<Champion>(Order);
        var enemy = Unit<Champion>(Chaos);
        That(CanSeeTarget(me, enemy), "A visible enemy is seen");
        enemy.SetVisibleByTeam(Order, false);
        That(!CanSeeTarget(me, enemy) && CanSeeTarget(enemy, enemy), "A hidden enemy is not, its own team still is");
    }

    private static T Unit<T>(TeamId team, Vector2? position = null) where T : AttackableUnit
    {
        T unit = Blank<T>();
        Vector2 at = position ?? Center;
        Set(unit, "Team", team);
        Set(unit, "Position", at);
        Set(unit, "Model", typeof(T).Name);
        Set(unit, "CharData", new CharData());
        Set(unit, "Stats", new Stats(new CharData { BaseHp = 500, BaseMoveSpeed = 325 }));
        Set(unit, "CollisionRadius", 40f);
        Set(unit, "PathfindingRadius", 40f);
        var teams = Enum.GetValues<TeamId>().ToDictionary(t => t, _ => true);
        Set(unit, "_visibleByTeam", teams);
        Set(unit, "_visibleForPlayers", new Dictionary<int, bool>());
        Set(unit, "Waypoints", new List<Vector2> { at });
        Set(unit, "Shields", new List<Shield>());
        Set(unit, "_shields", new float[4]);
        Set(unit, "Buffs", Activator.CreateInstance(typeof(Buff).Assembly.GetType(
            "Chronobreak.GameServer.GameObjects.BuffManager", true)!, unit));
        if (unit is ObjAIBase ai)
            Set(ai, "Spells", Activator.CreateInstance(typeof(SpellInventory), ai));
        unit.Stats.CurrentHealth = 500;
        unit.SetStatus(StatusFlags.CanAttack | StatusFlags.CanCast | StatusFlags.CanMove |
                       StatusFlags.CanMoveEver | StatusFlags.Targetable, true);
        return unit;
    }

    // 4000 x 4000 of open ground with one walled block around (1050, 1050).
    private static MapHandler Map()
    {
        const int width = 40;
        const float size = 100;
        var grid = Blank<NavigationGrid>();
        var cells = new NavigationGridCell[width * width];
        for (int y = 0; y < width; y++)
        for (int x = 0; x < width; x++)
        {
            var cell = Blank<NavigationGridCell>();
            Set(cell, "ID", y * width + x);
            Set(cell, "Locator", new NavigationGridLocator((short)x, (short)y));
            if (x is >= 8 and <= 12 && y is >= 8 and <= 12)
                cell.SetFlags(NavigationGridCellFlags.NOT_PASSABLE);
            cells[y * width + x] = cell;
        }
        Set(grid, "CellSize", size);
        Set(grid, "CellCountX", (uint)width);
        Set(grid, "CellCountY", (uint)width);
        Set(grid, "Cells", cells);
        Set(grid, "MaxGridPosition", new Vector3(width * size, 0, width * size));
        Set(grid, "_adjacentClearance", new Dictionary<float, byte[]>());
        Set(grid, "_adjacentClearanceLock", new object());

        var map = Blank<MapHandler>();
        Set(map, "NavigationGrid", grid);
        Set(map, "CollisionHandler", Activator.CreateInstance(typeof(MapHandler).Assembly.GetType(
            "Chronobreak.GameServer.Handlers.CollisionHandler", true)!,
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, [map], null));
        return map;
    }

    // The real notifier with nobody connected.
    private static PacketDefinitions420.PacketNotifier SilentNotifier()
    {
        var notifier = Blank<PacketDefinitions420.PacketNotifier>();
        var managerField = typeof(PacketDefinitions420.PacketNotifier).GetField("_packetHandlerManager",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var manager = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(managerField.FieldType);
        foreach (var name in new[] { "_peers", "_blowfishes" })
        {
            var field = managerField.FieldType.GetField(name,
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            field.SetValue(manager, Array.CreateInstance(field.FieldType.GetElementType()!, 0));
        }
        managerField.SetValue(notifier, manager);
        return notifier;
    }
}
