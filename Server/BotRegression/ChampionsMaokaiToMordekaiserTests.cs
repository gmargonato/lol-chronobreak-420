using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Content;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static Check;

/// <summary>Maokai W/E/R, Master Yi Q, Miss Fortune E/R and Mordekaiser's effects and custom passive and W.</summary>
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
        MordeEffects(morde);
        MordeBar(morde);
        MordeStorm(morde);
        MordeChildren(morde);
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
        _sim.RunUntil(() => !maokai.HasBuff("MaokaiUnstableGrowthDash"), 2);
        That(Animations(start, maokai).Contains("Spell2b"), "The arrival animation plays.");
        That(maokai.Status.HasFlag(StatusFlags.Targetable), "Targetable again.");
        That(Lost(_enemy) > 0, "The arrival still hurts.");
        _sim.Run(2);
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
        That(Fx(start, "Maokai_Base_E_Tar.troy").Count == 0, "Nothing lands while the sapling flies.");
        _sim.RunUntil(() => Fx(start, "Maokai_Base_E_Tar.troy").Count > 0, 2);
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
        _sim.RunUntil(() => Fx(start, "Maokai_Base_E_Explo.troy").Count > 0, 4);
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
        _sim.RunUntil(() => Fx(start, "Maokai_Base_E_Tar.troy").Count > 0, 2);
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

    private static void MordeEffects(Champion morde)
    {
        var e = WireSim.Learn(morde, 2);
        WireSim.Place(_enemy, Away + new Vector2(8000, 0));
        WireSim.Place(_other, Away + new Vector2(8000, 3000));
        WireSim.Place(morde, Spot);
        _sim.Run(1);
        int start = _sim.Log.Count;
        var ground = new Vector3(Spot.X + 400, morde.Position3D.Y, Spot.Y);
        That(e.TryCast(null, ground, ground), "Mordekaiser casts E at nothing.");
        _sim.Run(0.6f);
        That(Fx(start, "mordekaiser_siphonOfDestruction_cas.troy").Count == 1, "The cone shows on a miss.");
        That(!morde.HasBuff("MordekaiserIronMan"), "A miss gives no stack.");
        Heal(morde);
    }

    private static void MordeBar(Champion morde)
    {
        var w = WireSim.Learn(morde, 1);
        WireSim.Place(morde, Spot);
        _sim.Run(6);
        Morde(morde);
        _sim.Run(0.1f);
        float max = morde.Stats.HealthPoints.Total;
        That(MathF.Abs(morde.Stats.ManaPoints.Total - max * 0.3f) < 1, $"The bar holds 30% of health ({morde.Stats.ManaPoints.Total} of {max}).");
        That(morde.Stats.CurrentMana == 0, "It starts empty.");
        That(w.TargetingType == TargetingType.Self, "W is self cast.");

        _enemy.TakeDamage(morde, 100, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, false);
        That(MathF.Abs(morde.Stats.CurrentMana - 45) < 0.5f, $"45% of damage dealt is stored ({morde.Stats.CurrentMana}).");
        float before = morde.Stats.CurrentHealth;
        morde.TakeDamage(_enemy, 200, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, false);
        float taken = before - morde.Stats.CurrentHealth;
        That(taken < 200 && MathF.Abs(morde.Stats.CurrentMana - 45 - taken * 0.15f) < 0.5f, "15% of the damage taken after reductions is stored.");
        _enemy.TakeDamage(morde, 5000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, false);
        That(MathF.Abs(morde.Stats.CurrentMana - max * 0.3f) < 1, "The bar stops at the cap.");
        float full = morde.Stats.CurrentMana;
        _sim.Run(3);
        That(MathF.Abs(morde.Stats.CurrentMana - full) < 1, "No decay while in combat.");
        _sim.Run(4);
        That(morde.Stats.CurrentMana < full - 1, "It drains slowly out of combat.");

        // Q and E health costs are not damage taken.
        float bar = morde.Stats.CurrentMana;
        Heal(morde);
        morde.Spells.E.SetCooldown(0);
        morde.Spells.E.TryCast(null, new Vector3(Spot.X + 400, 0, Spot.Y), new Vector3(Spot.X + 400, 0, Spot.Y));
        _sim.Run(1.2f);
        That(morde.Stats.CurrentMana <= bar, "Health costs store nothing.");

        // Shield, recast heal, cooldown from the first cast.
        Heal(morde);
        morde.Stats.CurrentMana = 100;
        float health = morde.Stats.CurrentHealth;
        That(w.TryCast(null, morde.Position3D, morde.Position3D), "W casts.");
        _sim.Run(0.5f);
        That(MathF.Abs(morde.TotalShield - 100) < 1, $"The bar becomes the shield ({morde.TotalShield}).");
        That(morde.Stats.CurrentMana < 1 && morde.Stats.CurrentHealth >= health - 1, "The bar empties and W costs no health.");
        That(w.State == SpellState.READY, "W stays pressable.");
        morde.TakeDamage(_enemy, 40, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, false);
        That(MathF.Abs(morde.TotalShield - 60) < 1, "The shield absorbs.");
        That(morde.Stats.CurrentMana < 1, "Absorbed damage is not stored.");
        morde.Stats.CurrentHealth = 100;
        That(w.TryCast(null, morde.Position3D, morde.Position3D), "W recast.");
        _sim.Run(0.1f);
        That(morde.TotalShield == 0 && MathF.Abs(morde.Stats.CurrentHealth - 100 - 60 * 0.35f) < 1.5f,
            $"The recast heals 35% of what was left ({morde.Stats.CurrentHealth - 100}).");
        That(w.State == SpellState.COOLDOWN && w.CurrentCooldown is > 10.5f and < 11.6f, $"12 s from the first cast ({w.CurrentCooldown}).");

        // Empty bar: the minimum. Expiry.
        Morde(morde);
        w.SetCooldown(0);
        w.TryCast(null, morde.Position3D, morde.Position3D);
        _sim.Run(0.5f);
        That(MathF.Abs(morde.TotalShield - morde.Stats.HealthPoints.Total * 0.05f) < 1, "An empty bar gives 5% of maximum health.");
        _sim.Run(3.7f);
        That(morde.TotalShield == 0, "The shield ends after 4 s.");
        That(w.State == SpellState.COOLDOWN && w.CurrentCooldown is > 7 and < 8, $"Expiry leaves the rest of the cooldown ({w.CurrentCooldown}).");

        // Broken by damage.
        Morde(morde);
        w.SetCooldown(0);
        w.TryCast(null, morde.Position3D, morde.Position3D);
        _sim.Run(0.5f);
        morde.TakeDamage(_enemy, 300, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, false);
        _sim.Run(0.1f);
        That(!morde.HasBuff("MordekaiserCreepingDeathShield") && w.CurrentCooldown > 10, "A broken shield starts the cooldown.");
    }

    private static void MordeStorm(Champion morde)
    {
        var e = morde.Spells.E;
        var ground = new Vector3(Spot.X + 300, 0, Spot.Y);
        WireSim.Place(morde, Spot);
        WireSim.Place(_enemy, Spot + new Vector2(200, 0));
        _sim.Run(6);
        Morde(morde);
        int Stacks() => morde.Buffs.Count("MordekaiserIronMan", morde);
        void CastE()
        {
            Heal(morde);
            e.SetCooldown(0);
            WireSim.Place(morde, Spot);
            That(e.TryCast(null, ground, ground), "E casts.");
            _sim.Run(0.5f);
        }
        CastE();
        That(Stacks() == 1, $"A spell hit on a champion gives one stack ({Stacks()}).");
        WireSim.Place(_other, Spot + new Vector2(250, 0));
        CastE();
        That(Stacks() == 2, $"One stack per cast, however many it hits ({Stacks()}).");
        WireSim.Place(_other, Away + new Vector2(8000, 3000));
        _sim.Run(4.2f);
        That(Stacks() == 0, "Stacks last 4 s.");

        CastE();
        CastE();
        int start = _sim.Log.Count;
        That(!morde.HasBuff("MordekaiserCreepingDeath"), "No storm at two stacks.");
        CastE();
        That(morde.HasBuff("MordekaiserCreepingDeath"), "Three stacks raise the storm.");
        var aura = Fx(start, "mordekaiser_creepingDeath_aura.troy");
        That(aura.Count == 1, "With the old cloud visual.");

        // Storm damage: W rank 1, once a second, and no stacks or renewal from itself.
        Heal(_enemy);
        _sim.Run(1.05f);
        var data = morde.Spells.W.Data;
        float tick = AfterResist(data.Effect2Amount[1] + morde.Stats.AbilityPower.Total * data.Coefficient, _enemy.Stats.MagicResist.Total);
        That(MathF.Abs(Lost(_enemy) - tick) < 2, $"One tick of {tick:0.0} a second ({Lost(_enemy):0.0}).");
        _sim.Run(4);
        That(!morde.HasBuff("MordekaiserCreepingDeath") && Stacks() == 0, "The storm does not keep itself up.");
        That(Killed(start, aura), "Its visual goes with it.");

        // New hits refresh it.
        CastE();
        CastE();
        CastE();
        _sim.Run(2.5f);
        CastE();
        _sim.Run(2.5f);
        That(morde.HasBuff("MordekaiserCreepingDeath") && Stacks() == 3, "A new hit refreshes the storm.");
        _sim.Run(3);
        That(!morde.HasBuff("MordekaiserCreepingDeath"), "Then it ends.");

        // A basic attack counts; damage over time and items do not.
        _enemy.TakeDamage(morde, 50, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PERIODIC, false);
        _enemy.TakeDamage(morde, 50, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, false);
        That(Stacks() == 0, "Periodic and item damage give none.");
        WireSim.Attack(morde, _enemy);
        _sim.RunUntil(() => Stacks() == 1, 3);
        WireSim.Stop(morde);
        That(Stacks() == 1, "A basic attack gives a stack.");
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
