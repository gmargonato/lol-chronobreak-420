using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Content;
using GameServerCore.Enums;
using LeaguePackets.Game;
using LeaguePackets.Game.Common;
using static Check;

/// <summary>Maokai W/E/R, Master Yi Q, Miss Fortune E/R and Mordekaiser's custom passive, W, E and R effects.</summary>
internal static class ChampionsMaokaiToMordekaiserTests
{
    private static readonly Vector2 Spot = new(6900, 6900);
    private static readonly Vector2 Away = new(2500, 2500);

    private static WireSim _sim = null!;
    private static Champion _enemy = null!;
    private static Champion _other = null!;

    public static void Run()
    {
        _sim = new WireSim(("Maokai", "BLUE"), ("MasterYi", "BLUE"), ("MissFortune", "BLUE"), ("Mordekaiser", "BLUE"),
            ("Garen", "RED"), ("Annie", "RED"));
        var maokai = WireSim.Champion("Maokai");
        var yi = WireSim.Champion("MasterYi");
        var mf = WireSim.Champion("MissFortune");
        var morde = WireSim.Champion("Mordekaiser");
        _enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        _other = WireSim.Champion("Annie", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(_enemy);
        WireSim.MakeDummy(_other);
        Park(maokai, yi, mf, morde, _enemy, _other);
        _sim.Run(0.5f);

        MaokaiDash(maokai);
        MaokaiSapling(maokai);
        MaokaiRing(maokai);
        Park(maokai);
        YiStrike(yi);
        Park(yi);
        MakeItRain(mf);
        BulletTime(mf);
        Park(mf);
        MordePassiveAndQ(morde);
        MordeWStorm(morde);
        MordeChildren(morde);
        // Its own game, with Mordekaiser as the viewer, to verify stock E cone and no Vel'Koz preload.
        MordeECone();
    }

    private static LaneMinion LaneMinionAt(TeamId team, Vector2 at)
    {
        var minion = new LaneMinion("t" + Guid.NewGuid(), team == TeamId.TEAM_ORDER ? "SRU_OrderMinionMelee" : "SRU_ChaosMinionMelee",
            at, Barrack.Manager[team][0], new MinionData(), 0, 1);
        Game.ObjectManager.AddObject(minion);
        return minion;
    }

    private static NeutralMinion MonsterAt(string model, Vector2 at)
    {
        var ground = new Vector3(at.X, 0, at.Y);
        var camp = new NeutralMinionCamp("TestCamp_" + model, ground, "Camp", "Camp", 900);
        Game.ObjectManager.AddObject(camp);
        var monster = new NeutralMinion("Test_" + model, model, ground, ground + new Vector3(1, 0, 0), camp);
        camp.Minions.Add(monster);
        Game.ObjectManager.AddObject(monster);
        return monster;
    }

    private static void MordeECone()
    {
        _sim = new WireSim(("Mordekaiser", "BLUE"), ("Garen", "RED"), ("Sivir", "RED"));
        var morde = WireSim.Champion("Mordekaiser");
        var garen = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        var sivir = WireSim.Champion("Sivir", TeamId.TEAM_CHAOS);
        foreach (var dummy in new[] { garen, sivir }) WireSim.MakeDummy(dummy);
        var parked = new Vector2(10500, 2500);
        WireSim.Place(garen, parked);
        WireSim.Place(sivir, parked + new Vector2(0, 600));
        WireSim.Place(morde, Spot);
        _sim.Run(1);

        // No Vel'Koz preload and no line-targeting override.
        That(!_sim.Log.Any(s => s.Packet is S2C_PreloadCharacterData { SkinName: "Velkoz" }), "Vel'Koz is not preloaded.");
        var e = WireSim.Learn(morde, 2);
        _sim.Run(0.1f);
        That(e.TargetingType == TargetingType.Cone, $"E uses stock cone targeting ({e.TargetingType}).");
        That(!_sim.Log.Any(s => s.Packet is ChangeSlotSpellData { ChangeSpellData: ChangeSpellDataRangeDisplay { SpellSlot: 2, OverrideCastRangeDisplay: 700 } }),
            "No line arrow override is sent.");

        // E HP cost, cone damage, Iron Man shield (35% post-mitigation), no pull, stock VFX.
        WireSim.Learn(morde, 1);
        WireSim.Place(garen, Spot + new Vector2(300, 0));
        _sim.Run(0.2f);
        Heal(morde, garen);
        morde.Stats.CurrentMana = 0;
        float hpBefore = morde.Stats.CurrentHealth;
        float distBefore = Vector2.Distance(garen.Position, morde.Position);
        int start = _sim.Log.Count;
        var aim = new Vector3(Spot.X + 400, 0, Spot.Y);
        That(e.TryCast(null, aim, aim), "E casts.");
        _sim.Run(0.6f);
        float expectedDmg = AfterResist(e.Data.Effect3Amount[1] + morde.Stats.AbilityPower.Total * e.Data.Coefficient, garen.Stats.MagicResist.Total);
        That(MathF.Abs(Lost(garen) - expectedDmg) < 1.5f, $"Stock E deals {expectedDmg:0.0} ({Lost(garen):0.0}).");
        That(MathF.Abs(hpBefore - morde.Stats.CurrentHealth - 24f) < 1f, $"E costs 24 HP at rank 1 ({hpBefore - morde.Stats.CurrentHealth:0.0}).");
        That(MathF.Abs(Vector2.Distance(garen.Position, morde.Position) - distBefore) < 15f, "E does not pull.");
        That(MathF.Abs(morde.Stats.CurrentMana - Lost(garen) * 0.35f) < 1.5f, $"E feeds Iron Man 35% post-mitigation ({morde.Stats.CurrentMana:0.0}).");
        That(morde.Buffs.Count("MordekaiserCreepingDeathStacks", morde) == 1, "E gives 1 W stack.");
        That(Fx(start, "mordakaiser_siphonOfDestruction_tar.troy").Count == 1, "Stock E target effect plays.");
        That(Fx(start, "Velkoz_Base_W_Explode.troy").Count == 0, "No Vel'Koz explosion.");

        // Spell shield blocks E damage and shield gain.
        WireSim.Place(garen, parked);
        WireSim.Place(sivir, Spot + new Vector2(300, 0));
        _sim.Run(0.2f);
        Heal(morde, sivir);
        e.SetCooldown(0);
        morde.Stats.CurrentMana = 0;
        WireSim.Learn(sivir, 2).TryCast(null, sivir.Position3D, sivir.Position3D);
        _sim.Run(0.1f);
        That(e.TryCast(null, aim, aim), "E casts at Sivir.");
        _sim.Run(0.6f);
        That(Lost(sivir) == 0 && morde.Stats.CurrentMana < 1f, $"Spell shield blocks E ({Lost(sivir)}, {morde.Stats.CurrentMana}).");
    }

    private static void Park(params Champion[] units)
    {
        for (int i = 0; i < units.Length; i++)
        {
            WireSim.Stop(units[i]);
            WireSim.Place(units[i], Away + new Vector2(units[i].Team == TeamId.TEAM_ORDER ? 0 : 8000, 600 * i));
        }
    }

    private static List<uint> Fx(int from, string name)
    {
        uint hash = HashFunctions.HashString(name);
        return _sim.Log.Skip(from).Select(s => s.Packet).OfType<FX_Create_Group>()
            .SelectMany(p => p.FXCreateGroup).Where(g => g.EffectNameHash == hash)
            .SelectMany(g => g.FXCreateData).Select(d => d.NetAssignedNetID).ToList();
    }

    private static bool Killed(int from, IEnumerable<uint> ids)
    {
        var killed = _sim.Log.Skip(from).Select(s => s.Packet).OfType<FX_Kill>().Select(k => k.NetID).ToHashSet();
        return ids.All(killed.Contains);
    }

    private static List<string> Animations(int from, AttackableUnit unit) =>
        _sim.Log.Skip(from).Select(s => s.Packet).OfType<S2C_PlayAnimation>()
            .Where(p => p.SenderNetID == unit.NetId).Select(p => p.AnimationName).ToList();

    private static void Heal(params Champion[] units)
    {
        foreach (var unit in units)
        {
            unit.Stats.HealthRegeneration.BaseValue = 0;
            unit.Stats.CurrentHealth = unit.Stats.HealthPoints.Total;
        }
    }

    private static float Lost(Champion unit) => unit.Stats.HealthPoints.Total - unit.Stats.CurrentHealth;

    private static float AfterResist(float raw, float resist) => raw * 100f / (100f + resist);

    private static void Ready(ObjAIBase unit, Spell spell)
    {
        spell.SetCooldown(0);
        unit.Stats.CurrentMana = unit.Stats.ManaPoints.Total;
    }

    private static void MaokaiDash(Champion maokai)
    {
        var w = WireSim.Learn(maokai, 1);
        WireSim.Place(maokai, Spot);
        WireSim.Place(_enemy, Spot + new Vector2(500, 0));
        _sim.Run(0.2f);
        Heal(_enemy);
        int start = _sim.Log.Count;
        That(w.TryCast(_enemy, _enemy.Position3D, _enemy.Position3D), "Maokai casts W.");
        _sim.RunUntil(() => maokai.HasBuff("MaokaiUnstableGrowthDash"), 1);
        That(!maokai.Status.HasFlag(StatusFlags.Targetable), "He is untargetable on the way.");
        That(!maokai.Status.HasFlag(StatusFlags.NoRender), "He stays visible on the way.");
        That(Animations(start, maokai).Contains("Spell2c_BASE"), "The travel pose plays.");

        // Targeted champion spell cannot be cast at untargetable Maokai.
        var annieQ = WireSim.Learn(_other, 0);
        WireSim.Place(_other, maokai.Position + new Vector2(200, 0));
        Ready(_other, annieQ);
        That(!annieQ.TryCast(maokai, maokai.Position3D, maokai.Position3D),
            "Targeted champion spell is refused while Maokai is untargetable.");
        Park(_other);

        maokai.FaceDirection(new Vector3(-1, 0, 0));
        _sim.Run(0.05f);
        That(maokai.Direction.X > 0.9f, "He faces his target on the way.");
        _sim.RunUntil(() => !maokai.HasBuff("MaokaiUnstableGrowthDash"), 2);
        That(Animations(start, maokai).Contains("Spell2b"), "The arrival animation plays.");
        That(maokai.Status.HasFlag(StatusFlags.Targetable), "Targetable again.");
        That(Lost(_enemy) > 0, "The arrival still hurts.");
        _sim.Run(2);

        // W crosses a turret without snapping back and stalling untargetable for 2 s.
        var turret = Game.ObjectManager.GetObjects().Values.OfType<LaneTurret>().First(t => t.Team == maokai.Team);
        Vector2 across = Vector2.Normalize(new Vector2(1, 1));
        Vector2 startSide = turret.Position - across * 200f;
        Vector2 farSide = turret.Position + across * 200f;
        Ready(maokai, w);
        WireSim.Place(maokai, startSide);
        WireSim.Place(_enemy, farSide);
        _sim.Run(0.2f);
        Heal(_enemy);
        That(w.TryCast(_enemy, _enemy.Position3D, _enemy.Position3D), "Maokai casts W across a turret.");
        _sim.RunUntil(() => maokai.HasBuff("MaokaiUnstableGrowthDash"), 1);
        int launchTick = _sim.Tick;
        _sim.RunUntil(() => !maokai.HasBuff("MaokaiUnstableGrowthDash"), 2);
        float elapsed = (_sim.Tick - launchTick) / 60f;
        That(elapsed < 1.0f, $"W crosses a turret quickly instead of stalling ({elapsed:0.00}s).");
        That(maokai.Status.HasFlag(StatusFlags.Targetable), "Targetable again after crossing turret.");
        That(Lost(_enemy) > 0, "Crossing a turret still delivers arrival damage.");
        That(_enemy.HasBuff("MaokaiUnstableGrowthRoot"), "Crossing a turret still roots the target.");
        _sim.Run(2);

        // W arriving on a target that went untargetable mid-travel does not damage or root it.
        Ready(maokai, w);
        WireSim.Place(maokai, Spot);
        WireSim.Place(_enemy, Spot + new Vector2(500, 0));
        _sim.Run(0.2f);
        Heal(_enemy);
        That(w.TryCast(_enemy, _enemy.Position3D, _enemy.Position3D), "Maokai casts W at soon-untargetable enemy.");
        _sim.RunUntil(() => maokai.HasBuff("MaokaiUnstableGrowthDash"), 1);
        _enemy.SetStatus(StatusFlags.Targetable, false);
        _sim.RunUntil(() => !maokai.HasBuff("MaokaiUnstableGrowthDash"), 2);
        That(maokai.Status.HasFlag(StatusFlags.Targetable), "Maokai becomes targetable again after untargetable arrival.");
        That(Lost(_enemy) == 0, "Untargetable enemy takes no W arrival damage.");
        That(!_enemy.HasBuff("MaokaiUnstableGrowthRoot"), "Untargetable enemy is not rooted on arrival.");
        _enemy.SetStatus(StatusFlags.Targetable, true);

        // A targeted champion spell already winding up is cancelled if its target goes untargetable mid-cast.
        WireSim.Place(_other, Spot);
        WireSim.Place(maokai, Spot + new Vector2(300, 0));
        Ready(_other, annieQ);
        _sim.Run(0.1f);
        Heal(maokai);
        That(annieQ.TryCast(maokai, maokai.Position3D, maokai.Position3D), "Annie starts casting targeted Q.");
        _sim.Run(0.05f);
        maokai.SetStatus(StatusFlags.Targetable, false);
        _sim.Run(0.8f);
        That(Lost(maokai) == 0, "Targeted spell cancelled when target turns untargetable mid-cast.");
        maokai.SetStatus(StatusFlags.Targetable, true);
        Park(_other);
        _sim.Run(0.2f);
    }

    private static void MaokaiSapling(Champion maokai)
    {
        var e = WireSim.Learn(maokai, 2);
        WireSim.Place(maokai, Spot);
        var landing = Spot + new Vector2(800, 0);
        WireSim.Place(_enemy, landing + new Vector2(0, 420));
        _sim.Run(0.2f);
        Heal(_enemy);
        var ground = new Vector3(landing.X, maokai.Position3D.Y, landing.Y);
        int start = _sim.Log.Count;
        That(e.TryCast(null, ground, ground), "Maokai casts E.");
        _sim.RunUntil(() => _sim.Log.Skip(start).Any(s => s.Packet is MissileReplication m && m.CastInfo.CasterNetID == maokai.NetId), 1);
        int thrown = _sim.Tick;
        That(Fx(start, "Maokai_Base_E_Explo.troy").Count == 0, "Nothing lands while the sapling flies.");
        _sim.RunUntil(() => Fx(start, "Maokai_Base_E_Explo.troy").Count > 0, 2);
        float flight = (_sim.Tick - thrown) / 60f;
        That(flight is > 0.75f and < 0.95f, $"The sapling flies 0.85 s, not {flight:0.00}.");
        That(Lost(_enemy) == 0, "Landing 420 away does not hurt.");

        Minion Sapling() => Chronobreak.GameServer.Game.ObjectManager.GetObjects().Values.OfType<Minion>()
            .First(m => m.Model == "MaokaiSproutling" && !m.Stats.IsDead);
        var sapling = Sapling();
        var landed = sapling.Position;
        _sim.RunUntil(() => Animations(start, sapling).Contains("Run"), 1);
        _sim.Run(0.3f);
        That(Vector2.Distance(sapling.Position, landed) > 60, "The sapling walks at its target.");
        _sim.RunUntil(() => Fx(start, "Maokai_Base_E_Tar.troy").Count > 0, 4);
        _sim.Run(1);
        var data = e.Data;
        float boom = AfterResist(data.Effect2Amount[1] + maokai.Stats.AbilityPower.Total * data.Coefficient2, _enemy.Stats.MagicResist.Total);
        That(MathF.Abs(Lost(_enemy) - boom) < 1, $"The burst deals {boom:0.0}, not {Lost(_enemy):0.0}.");
        That(Fx(start, "Maokai_Base_E_Tar.troy").Count == 1 && Fx(start, "Maokai_Base_E_Explo.troy").Count == 1, "Each effect once.");

        // A direct hit on landing.
        Ready(maokai, e);
        WireSim.Place(_enemy, landing);
        _sim.Run(0.2f);
        Heal(_enemy);
        start = _sim.Log.Count;
        e.TryCast(null, ground, ground);
        _sim.RunUntil(() => Fx(start, "Maokai_Base_E_Explo.troy").Count > 0, 2);
        float hit = AfterResist(data.Effect1Amount[1] + maokai.Stats.AbilityPower.Total * data.Coefficient, _enemy.Stats.MagicResist.Total);
        That(MathF.Abs(Lost(_enemy) - hit) < 1, $"Landing deals {hit:0.0}, not {Lost(_enemy):0.0}.");
        _sim.Run(3);
        WireSim.Place(_enemy, Away + new Vector2(8000, 0));
    }

    private static void MaokaiRing(Champion maokai)
    {
        var r = WireSim.Learn(maokai, 3);
        WireSim.Place(maokai, Spot);
        _sim.Run(0.2f);
        int start = _sim.Log.Count;
        That(r.TryCast(null, maokai.Position3D, maokai.Position3D), "Maokai casts R.");
        _sim.Run(1);
        var ring = Fx(start, "Maokai_Base_R_TeamID_Blue.troy");
        That(ring.Count == 1, "His team sees the blue edge once.");
        That(Fx(start, "Maokai_Base_R_TeamID_Red.troy").Count == 0, "The red edge is not for his team.");
        SpellRemove(maokai, "MaokaiDrain3");
        _sim.Run(0.3f);
        That(Killed(start, ring), "The edge goes when R ends.");

        Ready(maokai, maokai.Spells.R);
        start = _sim.Log.Count;
        That(maokai.Spells.R.TryCast(null, maokai.Position3D, maokai.Position3D), "Maokai casts R again.");
        _sim.Run(0.5f);
        ring = Fx(start, "Maokai_Base_R_TeamID_Blue.troy");
        Die(maokai, _enemy);
        _sim.Run(0.3f);
        That(ring.Count == 1 && Killed(start, ring), "The edge goes when he dies.");
    }

    private static void SpellRemove(AttackableUnit unit, string buff) =>
        Chronobreak.GameServer.Scripting.Lua.Functions.SpellBuffClear(unit, buff);

    private static void Die(Champion unit, Champion killer)
    {
        unit.TakeDamage(killer, 10_000_000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, false);
    }

    private static void YiStrike(Champion yi)
    {
        var q = WireSim.Learn(yi, 0);
        WireSim.Place(yi, Spot);
        WireSim.Place(_enemy, Spot + new Vector2(400, 0));
        WireSim.Place(_other, Spot + new Vector2(450, 150));
        _sim.Run(0.2f);
        Heal(_enemy, _other);
        int start = _sim.Log.Count;
        That(q.TryCast(_enemy, _enemy.Position3D, _enemy.Position3D), "Yi casts Q.");
        _sim.RunUntil(() => yi.HasBuff("AlphaStrike"), 1);
        That(Fx(start, "MasterYi_Base_Q_Tar.troy").Count == 0, "No hit effect before the damage.");
        _sim.RunUntil(() => !yi.HasBuff("AlphaStrike"), 3);
        That(Lost(_enemy) > 0 && Lost(_other) > 0, "Both are struck.");
        That(Fx(start, "MasterYi_Base_Q_Tar.troy").Count == 2, "Each target struck shows a hit effect.");
        WireSim.Stop(yi);
        WireSim.Place(_other, Away + new Vector2(8000, 3000));
    }

    private static void MakeItRain(Champion mf)
    {
        var e = WireSim.Learn(mf, 2);
        WireSim.Place(mf, Spot);
        var target = Spot + new Vector2(500, 0);
        WireSim.Place(_enemy, target);
        _sim.Run(0.2f);
        Heal(_enemy);
        var ground = new Vector3(target.X, mf.Position3D.Y, target.Y);
        int start = _sim.Log.Count;
        That(e.TryCast(null, ground, ground), "Miss Fortune casts E.");
        _sim.RunUntil(() => Fx(start, "missFortune_makeItRain_incoming.troy").Count > 0, 1);
        var floor = Fx(start, "missFortune_makeItRain_tar_green.troy");
        var rain = Fx(start, "missFortune_makeItRain_incoming.troy");
        _sim.Run(2.5f);
        That(floor.Count == 1 && rain.Count == 1, "Floor and rain show once.");
        That(!_sim.Log.Skip(start).Any(s => s.Packet is FX_Kill k && (floor.Contains(k.NetID) || rain.Contains(k.NetID))), "They last the whole zone.");
        _sim.Run(1.5f);
        That(Killed(start, floor) && Killed(start, rain), "They end with the zone.");
        That(Lost(_enemy) > 0, "The rain still hurts.");
        _sim.Run(1);
    }

    private static void BulletTime(Champion mf)
    {
        var r = WireSim.Learn(mf, 3);
        var aim = Spot + new Vector2(600, 0);
        var ground = new Vector3(aim.X, 0, aim.Y);
        bool Channelling() => mf.ChannelSpell == r;
        void Start()
        {
            WireSim.Stop(mf);
            Ready(mf, r);
            WireSim.Place(mf, Spot);
            _sim.Run(0.2f);
            That(r.TryCast(null, ground, ground), "Miss Fortune casts R.");
            _sim.RunUntil(Channelling, 1);
        }
        void Press() => r.TryCast(null, ground, ground);
        void FreeToMove(string after)
        {
            _sim.Run(0.05f);
            That(!mf.HasBuff("MissFortuneBulletTime"), $"The hold ends {after}.");
            var from = mf.Position;
            WireSim.MoveTo(mf, from + new Vector2(0, 600));
            _sim.Run(0.5f);
            That(Vector2.Distance(mf.Position, from) > 100, $"She can move {after}.");
        }
        WireSim.Place(_enemy, Spot + new Vector2(400, 0));
        _sim.Run(0.2f);

        Start();
        var held = mf.Position;
        Press();
        _sim.Run(0.1f);
        That(Channelling(), "A double tap does not cancel it.");
        WireSim.MoveTo(mf, Spot + new Vector2(0, 600));
        _sim.Run(0.3f);
        WireSim.Attack(mf, _enemy);
        _sim.Run(0.3f);
        WireSim.Stop(mf);
        _sim.Run(0.3f);
        That(Channelling() && Vector2.Distance(mf.Position, held) < 5, "Move, attack and stop orders do not end it.");
        That(((Chronobreak.GameServer.Scripting.CSharp.Converted.CSpellScript)r.Script).BotWantsCast(_enemy) == false, "A bot does not press it again.");
        _sim.RunUntil(() => !Channelling(), 2);
        That(r.State == SpellState.COOLDOWN, "A full channel goes on cooldown.");
        FreeToMove("after a full channel");

        Start();
        _sim.Run(0.5f);
        Press();
        _sim.Run(0.05f);
        That(!Channelling(), "A second press ends it.");
        That(r.State == SpellState.COOLDOWN && r.CurrentCooldown > 30, $"The recast leaves R on cooldown ({r.State} {r.CurrentCooldown}).");
        Press();
        _sim.Run(0.5f);
        That(!Channelling() && r.CurrentCooldown > 30, "A third press does nothing.");
        FreeToMove("after the recast");

        Start();
        _sim.Run(0.4f);
        mf.SetStatus(StatusFlags.Stunned, true);
        _sim.Run(0.1f);
        That(!Channelling(), "A stun interrupts it.");
        mf.SetStatus(StatusFlags.Stunned, false);
        _sim.Run(0.1f);
        FreeToMove("after a stun");

        Start();
        _sim.Run(0.4f);
        mf.SetStatus(StatusFlags.Silenced, true);
        _sim.Run(0.1f);
        That(!Channelling(), "A silence interrupts it.");
        mf.SetStatus(StatusFlags.Silenced, false);
        _sim.Run(0.1f);

        Start();
        _sim.Run(0.4f);
        Die(mf, _enemy);
        _sim.Run(0.1f);
        That(!Channelling() && !mf.HasBuff("MissFortuneBulletTime"), "Death ends it.");
    }

    private static void Morde(Champion morde)
    {
        Heal(morde, _enemy);
        morde.Stats.CurrentMana = 0;
    }

    private static void MordePassiveAndQ(Champion morde)
    {
        WireSim.Place(morde, Spot);
        _sim.Run(0.5f);
        Morde(morde);

        // P: Iron Man cap is 90 + 30 * level, starts empty, auto-absorbs damage, decays 3%/s.
        float maxShield = 90f + 30f * morde.Experience.Level;
        That(MathF.Abs(morde.Stats.ManaPoints.Total - maxShield) < 1f, $"Iron Man cap is {maxShield} ({morde.Stats.ManaPoints.Total}).");
        That(morde.Stats.CurrentMana == 0, "Iron Man starts empty.");
        That(morde.Spells.W.Sealed, "W slot is sealed (passive).");

        // Auto-absorption.
        morde.Stats.CurrentMana = 60f;
        Heal(morde);
        float hpBefore = morde.Stats.CurrentHealth;
        morde.TakeDamage(_enemy, 40f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, false);
        That(MathF.Abs(morde.Stats.CurrentMana - 20f) < 0.5f && MathF.Abs(morde.Stats.CurrentHealth - hpBefore) < 0.5f,
            $"Iron Man absorbs 40 damage ({morde.Stats.CurrentMana}, {hpBefore - morde.Stats.CurrentHealth}).");
        _sim.Run(1.2f);
        That(morde.Stats.CurrentMana < 20f - 2f, $"Iron Man decays 3% of max/s ({morde.Stats.CurrentMana}).");

        // Q HP cost (25 at rank 1) and W is unlearned so hits do not stack W.
        var q = WireSim.Learn(morde, 0);
        Heal(morde);
        morde.Stats.HealthRegeneration.BaseValue = 0;
        hpBefore = morde.Stats.CurrentHealth = morde.Stats.HealthPoints.Total - 100f;
        _sim.Run(0.1f);
        That(q.TryCast(null, morde.Position3D, morde.Position3D), "Q casts.");
        _sim.Run(0.2f);
        That(MathF.Abs(hpBefore - morde.Stats.CurrentHealth - 25f) < 1f, $"Q costs 25 HP at rank 1 ({hpBefore - morde.Stats.CurrentHealth:0.0}).");
        SpellRemove(morde, "MordekaiserMaceOfSpades");
        _sim.Run(0.2f);

        // E HP cost (24 at rank 1).
        var e = WireSim.Learn(morde, 2);
        _sim.Run(0.1f);
        hpBefore = morde.Stats.CurrentHealth;
        var aim = new Vector3(Spot.X + 400, 0, Spot.Y);
        That(e.TryCast(null, aim, aim), "E casts at nothing.");
        _sim.Run(0.5f);
        That(MathF.Abs(hpBefore - morde.Stats.CurrentHealth - 24f) < 1f, $"E costs 24 HP at rank 1 ({hpBefore - morde.Stats.CurrentHealth:0.0}).");
        That(morde.Buffs.Count("MordekaiserCreepingDeathStacks", morde) == 0, "No W stacks before W is learned.");
    }

    private static void MordeWStorm(Champion morde)
    {
        var w = WireSim.Learn(morde, 1);
        var e = WireSim.Learn(morde, 2);
        var ground = new Vector3(Spot.X + 300, 0, Spot.Y);
        WireSim.Place(morde, Spot);
        WireSim.Place(_enemy, Spot + new Vector2(200, 0));
        _sim.Run(0.5f);
        Morde(morde);
        int Stacks() => morde.Buffs.Count("MordekaiserCreepingDeathStacks", morde);
        void CastE()
        {
            Heal(morde);
            e.SetCooldown(0);
            WireSim.Place(morde, Spot);
            WireSim.Place(_enemy, Spot + new Vector2(200, 0));
            if (Vector2.Distance(_other.Position, Spot) < 1000) WireSim.Place(_other, Spot + new Vector2(250, 0));
            That(e.TryCast(null, ground, ground), "E casts.");
            _sim.Run(0.6f);
        }
        CastE();
        That(Stacks() == 1, $"A spell hit on a champion gives one W stack ({Stacks()}).");
        WireSim.Place(_other, Spot + new Vector2(250, 0));
        CastE();
        That(Stacks() == 2, $"One W stack per cast, however many it hits ({Stacks()}).");
        WireSim.Place(_other, Away + new Vector2(8000, 3000));
        _sim.Run(4.2f);
        That(Stacks() == 0, "W stacks last 4 s.");

        CastE();
        CastE();
        int start = _sim.Log.Count;
        That(!morde.HasBuff("MordekaiserCreepingDeath"), "No storm at two stacks.");
        CastE();
        That(morde.HasBuff("MordekaiserCreepingDeath"), "Three stacks raise the storm.");
        var aura = Fx(start, "mordekaiser_creepingDeath_aura.troy");
        That(aura.Count == 1, "With the old cloud visual.");

        // Storm damage at W rank 1 (24 + 0.2 AP), 4% MS, and DOES NOT feed Iron Man.
        morde.Stats.CurrentMana = 0;
        Heal(_enemy);
        _sim.Run(1.05f);
        float fast1 = morde.Stats.MoveSpeed.Total;
        var data = w.Data;
        float Tick(float raw) => AfterResist(raw + morde.Stats.AbilityPower.Total * data.Coefficient, _enemy.Stats.MagicResist.Total);
        That(MathF.Abs(Lost(_enemy) - Tick(24)) < 1f, $"One tick of {Tick(24):0.0} at W rank 1 ({Lost(_enemy):0.0}).");
        That(morde.Stats.CurrentMana < 0.5f, $"W storm does not feed Iron Man ({morde.Stats.CurrentMana}).");
        _sim.Run(4);
        That(!morde.HasBuff("MordekaiserCreepingDeath") && Stacks() == 0, "The storm does not keep itself up.");
        That(Killed(start, aura), "Its visual goes with it.");
        float normal = morde.Stats.MoveSpeed.Total;
        That(MathF.Abs(fast1 - normal * 1.04f) < 1f, $"4% movement speed at W rank 1 ({fast1} / {normal}).");

        // W rank 5: 80 + 0.2 AP, 8% MS.
        w.SetLevel(5);
        CastE();
        CastE();
        CastE();
        Heal(_enemy);
        _sim.Run(1.05f);
        float fast5 = morde.Stats.MoveSpeed.Total;
        That(MathF.Abs(Lost(_enemy) - Tick(80)) < 1f, $"One tick of {Tick(80):0.0} at W rank 5 ({Lost(_enemy):0.0}).");
        That(MathF.Abs(fast5 - normal * 1.08f) < 1f, $"8% movement speed at W rank 5 ({fast5} / {normal}).");
        _sim.Run(4.2f);
        That(morde.Spells.W.Sealed, "W stays sealed.");

        // Basic attack gives a stack.
        WireSim.Attack(morde, _enemy);
        _sim.RunUntil(() => Stacks() == 1, 3);
        WireSim.Stop(morde);
        That(Stacks() == 1, "A basic attack gives a W stack.");
        _sim.Run(4.2f);
    }

    private static void MordeChildren(Champion morde)
    {
        var r = WireSim.Learn(morde, 3);
        WireSim.Place(morde, Spot);
        WireSim.Place(_other, Spot + new Vector2(300, 0));
        _other.Stats.CurrentHealth = _other.Stats.HealthPoints.Total;
        _other.Stats.HealthPoints.FlatBonus = 0;
        _sim.Run(0.2f);
        int start = _sim.Log.Count;
        That(r.TryCast(_other, _other.Position3D, _other.Position3D), "Mordekaiser casts R.");
        _sim.Run(0.6f);
        var mark = Fx(start, "mordekeiser_cotg_tar.troy");
        That(mark.Count == 1, "The cursed champion wears the helmet.");
        Die(_other, morde);
        _sim.Run(0.5f);
        That(Killed(start, mark), "The helmet goes with the curse.");
        var skin = Fx(start, "mordekeiser_cotg_skin.troy");
        var ring = Fx(start, "mordekaiser_cotg_ring.troy");
        That(skin.Count == 1 && ring.Count == 1, $"The ghost wears its skin and ring ({skin.Count}, {ring.Count}).");
        var ghost = morde.GetPet();
        ghost.TakeDamage(_enemy, 10_000_000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, false);
        _sim.Run(0.5f);
        That(Killed(start, skin) && Killed(start, ring), "Both go with the ghost.");
    }
}
