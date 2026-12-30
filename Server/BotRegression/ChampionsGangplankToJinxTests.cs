using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using GameServerCore.Content;
using GameServerCore.Enums;
using LeaguePackets.Game;
using LeaguePackets.Game.Common;
using static Check;

/// <summary>Visual and timing fixes for Gangplank, Garen, Gragas, Heimerdinger, Janna, Jarvan IV, Jax and Jinx.</summary>
internal static class ChampionsGangplankToJinxTests
{
    private static readonly Vector2 Spot = new(6900, 6900);

    public static void Run()
    {
        GangplankBarrageIsSentAsGangplanks();
        GarenSpinPlaysOnceAndIsStopped();
        GragasRecastIcon();
        GragasWAttackOverride();
        HeimerdingerRocketsReachTheShownRange();
        JannaKnockupAndShield();
        JarvanKnockupAndWalls();
        JarvanArenaHoldsWalkers();
        JaxCounterStrikeAnimations();
        JinxWeapons();
    }

    private static Vector3 At(float dx, float dy = 0) => new(Spot.X + dx, 0, Spot.Y + dy);

    private static List<FXCreateGroupData> Fx(WireSim sim, int from, string name)
    {
        uint hash = HashFunctions.HashString(name);
        return sim.Log.Skip(from).Select(s => s.Packet).OfType<FX_Create_Group>()
            .SelectMany(g => g.FXCreateGroup).Where(g => g.EffectNameHash == hash).ToList();
    }

    private static List<(int Tick, string Name)> Animations(WireSim sim, ObjAIBase unit, int from) =>
        sim.Log.Skip(from).Select(s => (s.Tick, Name: s.Packet switch
        {
            S2C_PlayAnimation p when p.SenderNetID == unit.NetId => "+" + p.AnimationName,
            S2C_StopAnimation s2 when s2.SenderNetID == unit.NetId => "-" + s2.AnimationName,
            _ => null
        })).Where(a => a.Name != null).Select(a => (a.Tick, a.Name!)).ToList();

    private static void GangplankBarrageIsSentAsGangplanks()
    {
        var sim = new WireSim([("Gangplank", "BLUE"), ("Garen", "RED")]);
        var gangplank = WireSim.Champion("Gangplank");
        var r = WireSim.Learn(gangplank, 3);
        WireSim.Place(gangplank, Spot);
        sim.Run(1);
        int start = sim.Log.Count;
        That(r.TryCast(null, At(500), At(500)), "Gangplank casts R.");
        sim.Run(2);

        uint package = HashFunctions.HashStringNorm("[Character]Gangplank00");
        foreach (var name in new[] { "pirate_cannonBarrage_point.troy", "pirate_cannonBarrage_tar.troy" })
        {
            var sent = Fx(sim, start, name);
            That(sent.Count >= 3, $"{name} is sent for each ball, got {sent.Count}.");
            That(sent.All(g => g.PackageHash == package), $"{name} belongs to Gangplank, not to the marker unit.");
        }
    }

    private static void GarenSpinPlaysOnceAndIsStopped()
    {
        var sim = new WireSim([("Garen", "BLUE"), ("Olaf", "RED")]);
        var garen = WireSim.Champion("Garen");
        var e = WireSim.Learn(garen, 2);
        WireSim.Place(garen, Spot);
        sim.Run(1);

        foreach (var ending in new[] { "runs out", "is cancelled", "ends with his death" })
        {
            e = garen.Spells.E;
            e.SetCooldown(0);
            int start = sim.Log.Count;
            That(e.TryCast(garen, garen.Position3D, garen.Position3D), "Garen casts E.");
            sim.Run(1.2f);
            if (ending == "is cancelled")
            {
                That(garen.Spells.E.TryCast(garen, garen.Position3D, garen.Position3D), "Garen cancels E.");
            }
            else if (ending == "ends with his death")
            {
                garen.Die(Death(garen));
            }
            sim.Run(3);

            var animations = Animations(sim, garen, start);
            int plays = animations.Count(a => a.Name == "+Spell3");
            // The clip is as long as the spin. Starting it again showed only its first frames.
            That(plays == 1, $"Spin {ending}: Spell3 plays once, got {plays}.");
            That(animations.Count > 0 && animations[^1].Name == "-Spell3", $"Spin {ending}: the last word is stop Spell3.");
        }
    }

    private static Chronobreak.GameServer.GameObjects.AttackableUnits.DeathData Death(ObjAIBase unit) => new()
    {
        Unit = unit,
        Killer = unit,
        DamageType = DamageType.DAMAGE_TYPE_TRUE,
        DamageSource = DamageSource.DAMAGE_SOURCE_INTERNALRAW
    };

    private static void GragasRecastIcon()
    {
        var sim = new WireSim([("Gragas", "BLUE"), ("Garen", "RED")]);
        var gragas = WireSim.Champion("Gragas");
        var q = WireSim.Learn(gragas, 0);
        WireSim.Place(gragas, Spot);
        sim.Run(1);
        That(q.TryCast(null, At(600), At(600)), "Gragas casts Q.");
        sim.Run(0.5f);
        That(gragas.Spells.Q.SpellName == "GragasQToggle" && gragas.Spells.Q.IconIndex == 1, "The recast button shows its own icon.");
        That(gragas.HasBuff("GragasQ"), "The buff the client lights the button for is on him.");
        sim.Run(1);
        var recast = gragas.Spells.Q;
        That(recast.TryCast(gragas, gragas.Position3D, gragas.Position3D), "Gragas detonates.");
        sim.Run(0.5f);
        That(recast.IconIndex == 0 && gragas.Spells.Q.SpellName == "GragasQ", "The icon is reset with the swap back.");
        That(!gragas.HasBuff("GragasQ"), "The button light goes out.");
    }

    private static void GragasWAttackOverride()
    {
        var sim = new WireSim([("Gragas", "BLUE"), ("Garen", "RED")]);
        var gragas = WireSim.Champion("Gragas");
        var garen = WireSim.Champion("Garen");
        var w = WireSim.Learn(gragas, 1);
        WireSim.Place(gragas, Spot);
        WireSim.Place(garen, Spot + new Vector2(120, 0));
        sim.Run(1);

        // Empowered attack replaces normal AA after the W channel finishes, deals physical + bonus magic dmg, and restores normal AA.
        That(w.TryCast(gragas, gragas.Position3D, gragas.Position3D), "Gragas casts W.");
        sim.Run(1.2f);
        That(gragas.HasBuff("GragasWAttackBuff"), "W channel grants GragasWAttackBuff.");
        That(gragas.AutoAttackSpell.SpellName == "GragasWAttack", $"W buff overrides auto-attack to GragasWAttack, got {gragas.AutoAttackSpell.SpellName}.");

        float hpBefore = garen.Stats.CurrentHealth;
        float physical = 0, magical = 0;
        ApiEventManager.OnDealDamage.AddListener(gragas, gragas, data =>
        {
            if (data.Target != garen) return;
            if (data.DamageType == DamageType.DAMAGE_TYPE_PHYSICAL) physical += data.Damage;
            if (data.DamageType == DamageType.DAMAGE_TYPE_MAGICAL) magical += data.Damage;
        });

        int start = sim.Log.Count;
        gragas.UpdateMoveOrder(OrderType.AttackTo, true);
        gragas.SetTargetUnit(garen, true);
        sim.RunUntil(() => !gragas.HasBuff("GragasWAttackBuff"), 2);
        sim.Run(0.1f);

        var wCasts = sim.Log.Skip(start).Select(s => s.Packet).OfType<NPC_CastSpellAns>()
            .Where(c => c.SenderNetID == gragas.NetId && c.CastInfo.SpellSlot == (byte)SpellSlotType.ExtraSlots + 2)
            .ToList();
        That(wCasts.Count == 1, $"GragasWAttack cast packet sent once, got {wCasts.Count}.");
        That(Fx(sim, start, "Gragas_Base_W_Tar.troy").Count == 1, "W hit VFX sent once.");
        That(physical > 0 && magical > 0, $"Empowered W attack deals physical ({physical}) and magical ({magical}) damage.");
        That(garen.Stats.CurrentHealth < hpBefore, "Garen takes damage from empowered W attack.");
        That(gragas.AutoAttackSpell.IsAutoAttack, $"Auto-attack reverts to normal after W hit, got {gragas.AutoAttackSpell.SpellName}.");

        // Letting W expire without hitting also reverts the auto-attack override.
        gragas.SetTargetUnit(null, true);
        gragas.UpdateMoveOrder(OrderType.Stop, true);
        w.SetCooldown(0);
        gragas.Stats.CurrentMana = gragas.Stats.ManaPoints.Total;
        That(w.TryCast(gragas, gragas.Position3D, gragas.Position3D), "Gragas casts W again.");
        sim.Run(1.2f);
        That(gragas.AutoAttackSpell.SpellName == "GragasWAttack", "Second W overrides auto-attack again.");
        sim.Run(5.5f);
        That(!gragas.HasBuff("GragasWAttackBuff"), "W buff expires.");
        That(gragas.AutoAttackSpell.IsAutoAttack, $"Auto-attack reverts to normal on W expiry, got {gragas.AutoAttackSpell.SpellName}.");
    }

    private static void HeimerdingerRocketsReachTheShownRange()
    {
        var sim = new WireSim([("Heimerdinger", "BLUE"), ("Garen", "RED")]);
        var heimer = WireSim.Champion("Heimerdinger");
        var w = WireSim.Learn(heimer, 1);
        var spot = new Vector2(3000, 3000);
        foreach (float cursor in new[] { 100f, 700f, 2500f })
        {
            w.SetCooldown(0);
            heimer.Stats.CurrentMana = heimer.Stats.ManaPoints.Total;
            WireSim.Place(heimer, spot);
            sim.Run(1);
            var aim = new Vector3(spot.X + cursor, 0, spot.Y);
            That(w.TryCast(null, aim, aim), "Heimerdinger casts W.");
            var reached = new Dictionary<SpellMissile, float>();
            for (int i = 0; i < 90; i++)
            {
                sim.Step();
                foreach (var missile in Game.ObjectManager.GetObjects().Values.OfType<SpellMissile>())
                {
                    reached[missile] = Vector2.Distance(missile.Position, spot);
                }
            }
            // 1325 is the range the client draws (CastRangeDisplayOverride).
            That(reached.Count == 5 && reached.Values.Max() >= 1325 && reached.Values.Min() >= 1300,
                $"Cursor at {cursor}: rockets end {string.Join(", ", reached.Values.Select(d => d.ToString("0")))} from him.");
        }
    }

    /// <summary>Waits for a knock-up and returns how long it lasted, how long the unit moved and how far.</summary>
    private static (float Buff, float Moved, float Distance) Knockup(WireSim sim, Champion victim, string buff)
    {
        sim.RunUntil(() => victim.HasBuff(buff), 4);
        var from = victim.Position;
        int buffTicks = 0, moveTicks = 0;
        while (victim.HasBuff(buff))
        {
            if (victim.MovementParameters != null) moveTicks++;
            buffTicks++;
            sim.Step();
        }
        return (buffTicks / 60f, moveTicks / 60f, Vector2.Distance(from, victim.Position));
    }

    private static void JannaKnockupAndShield()
    {
        var sim = new WireSim([("Janna", "BLUE"), ("Garen", "RED")]);
        var janna = WireSim.Champion("Janna");
        var enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(enemy);
        var q = WireSim.Learn(janna, 0);
        var e = WireSim.Learn(janna, 2);
        WireSim.Place(janna, Spot);
        WireSim.Place(enemy, Spot + new Vector2(500, 0));
        sim.Run(1);

        That(q.TryCast(null, At(900), At(900)), "Janna casts Q.");
        sim.Run(0.3f);
        var recast = janna.Spells.Q;
        That(recast.TryCast(janna, janna.Position3D, janna.Position3D), "Janna releases the gale.");
        var up = Knockup(sim, enemy, "JannaKnockup");
        That(up.Buff > 0.4f && MathF.Abs(up.Moved - up.Buff) < 0.1f && up.Distance is > 5 and < 15,
            $"Gale lifts for the whole knock-up: buff {up.Buff:0.00} s, moving {up.Moved:0.00} s over {up.Distance:0}.");

        int start = sim.Log.Count;
        That(e.TryCast(janna, janna.Position3D, janna.Position3D), "Janna shields herself.");
        sim.Run(0.5f);
        var shield = Fx(sim, start, "EyeoftheStorm_buf.troy");
        That(shield.Count == 1 && shield[0].BoneNameHash == HashFunctions.HashString("C_BUFFBONE_GLB_CENTER_LOC"),
            "The shield is bound at body height.");
    }

    private static void JarvanKnockupAndWalls()
    {
        var sim = new WireSim([("JarvanIV", "BLUE"), ("Garen", "RED")]);
        var jarvan = WireSim.Champion("JarvanIV");
        var enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(enemy);
        var q = WireSim.Learn(jarvan, 0);
        var e = WireSim.Learn(jarvan, 2);
        var r = WireSim.Learn(jarvan, 3);
        WireSim.Place(jarvan, Spot);
        WireSim.Place(enemy, Spot + new Vector2(400, 0));
        sim.Run(1);

        That(e.TryCast(null, At(600), At(600)), "Jarvan throws the flag.");
        sim.Run(1);
        jarvan.Stats.CurrentMana = jarvan.Stats.ManaPoints.Total;
        That(q.TryCast(null, At(600), At(600)), "Jarvan strikes toward it.");
        var up = Knockup(sim, enemy, "JarvanIVKnockup");
        That(MathF.Abs(up.Buff - 0.75f) < 0.05f && MathF.Abs(up.Moved - up.Buff) < 0.1f && up.Distance is > 5 and < 15,
            $"E+Q lifts for the whole knock-up: buff {up.Buff:0.00} s, moving {up.Moved:0.00} s over {up.Distance:0}.");
    }

    private static void JarvanArenaHoldsWalkers()
    {
        var sim = new WireSim([("JarvanIV", "BLUE"), ("Garen", "RED"), ("Olaf", "RED")]);
        var jarvan = WireSim.Champion("JarvanIV");
        var enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        var other = WireSim.Champion("Olaf", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(enemy);
        WireSim.MakeDummy(other);
        WireSim.Learn(jarvan, 3);
        sim.Run(1);

        List<Minion> Walls() => Game.ObjectManager.GetObjects().Values.OfType<Minion>()
            .Where(m => m.Model == "JarvanIVWall" && !m.Stats.IsDead).ToList();
        Vector2 center = default;
        float From(Champion unit) => Vector2.Distance(unit.Position, center);
        // 'onRing' is where a bystander stands, from the target, when the arena comes down.
        void Arena(Vector2? onRing = null)
        {
            sim.RunUntil(() => Walls().Count == 0 && !jarvan.HasBuff("JarvanIVCataclysm"), 5);
            WireSim.Stop(enemy);
            WireSim.Stop(jarvan);
            WireSim.Place(jarvan, Spot);
            WireSim.Place(enemy, Spot + new Vector2(150, 0));
            WireSim.Place(other, onRing is Vector2 offset ? Spot + new Vector2(150, 0) + offset : new Vector2(3000, 3000));
            sim.Run(0.3f);
            jarvan.Spells.R.SetCooldown(0);
            jarvan.Stats.CurrentMana = jarvan.Stats.ManaPoints.Total;
            That(jarvan.Spells.R.TryCast(enemy, enemy.Position3D, enemy.Position3D), "Jarvan casts R.");
            sim.RunUntil(() => Walls().Count == 12, 2);
            var walls = Walls();
            center = walls.Aggregate(Vector2.Zero, (sum, w) => sum + w.Position) / walls.Count;
            sim.Run(0.1f);
        }

        Arena(new Vector2(0, 340));
        That(Walls().All(w => !w.Status.HasFlag(StatusFlags.Ghosted)), "Twelve solid walls.");
        float bystander = From(other);
        That(MathF.Abs(bystander - 350) is > 100 and < 200, $"A unit on the ring is put to one face of it, at {bystander:0}.");

        var gaps = Walls().OrderBy(w => MathF.Atan2(w.Position.Y - center.Y, w.Position.X - center.X)).ToList();
        var atWall = Vector2.Normalize(gaps[0].Position - center);
        var atGap = Vector2.Normalize((gaps[0].Position + gaps[1].Position) / 2 - center);
        foreach (var (label, direction) in new[] { ("at a wall", atWall), ("at a gap", atGap) })
        {
            Arena();
            WireSim.MoveTo(enemy, center + direction * 800);
            WireSim.MoveTo(jarvan, center - direction * 800);
            sim.Run(3);
            That(Walls().Count == 12, "The arena is still up.");
            That(From(enemy) is > 100 and < 300 && From(jarvan) is > 100 and < 300,
                $"Walking out {label}: the enemy and Jarvan stay inside, at {From(enemy):0} and {From(jarvan):0}.");

            Arena(direction * 700);
            WireSim.MoveTo(other, center);
            sim.Run(3);
            That(From(other) is > 400 and < 500, $"Walking in {label} stays outside, at {From(other):0}.");
            WireSim.Stop(other);
        }

        void Dash(Champion unit, Vector2 to)
        {
            unit.DashToLocation(to, 2000, 0, false, false);
            sim.RunUntil(() => unit.MovementParameters == null, 2);
        }

        void Flash(Champion unit, Vector2 to)
        {
            var flash = unit.Spells[5];
            flash.Sealed = false;
            flash.SetCooldown(0);
            sim.Run(0.1f);
            var target = new Vector3(to.X, 0, to.Y);
            That(flash.TryCast(null, target, target), "Flash across the wall.");
            sim.Run(0.1f);
        }

        foreach (var (label, cross) in new (string, Action<Champion, Vector2>)[] { ("A dash", Dash), ("Flash", Flash) })
        {
            Arena();
            var direction = new Vector2(0, 1);
            WireSim.Place(enemy, center + direction * 180);
            sim.Run(0.1f);
            cross(enemy, center + direction * (label == "Flash" ? 580 : 650));
            That(From(enemy) > 380, $"{label} crosses outward, to {From(enemy):0}.");
            WireSim.MoveTo(enemy, center);
            sim.Run(0.8f);
            That(From(enemy) is > 400 and < 500, $"{label} out, then held outside at {From(enemy):0}.");
            WireSim.Stop(enemy);
            cross(enemy, center + direction * (label == "Flash" ? 200 : 100));
            That(From(enemy) < 320, $"{label} crosses inward, to {From(enemy):0}.");
            WireSim.MoveTo(enemy, center + direction * 800);
            sim.Run(0.8f);
            That(Walls().Count == 12 && From(enemy) is > 150 and < 300, $"{label} in, then held inside at {From(enemy):0}.");
        }

        foreach (var (ending, end) in new (string, Action)[]
        {
            ("recast", () => That(jarvan.Spells.R.TryCast(jarvan, jarvan.Position3D, jarvan.Position3D), "Jarvan collapses the arena.")),
            ("running out", () => sim.RunUntil(() => !jarvan.HasBuff("JarvanIVCataclysm"), 5)),
            ("his death", () => jarvan.Die(Death(jarvan)))
        })
        {
            Arena();
            sim.Run(1);
            end();
            sim.Run(0.2f);
            WireSim.MoveTo(enemy, center + new Vector2(0, 800));
            sim.Run(3);
            That(From(enemy) > 600, $"After {ending} everyone walks freely, at {From(enemy):0}.");
        }
    }

    private static void JaxCounterStrikeAnimations()
    {
        var sim = new WireSim([("Jax", "BLUE"), ("Garen", "RED")]);
        var jax = WireSim.Champion("Jax");
        var e = WireSim.Learn(jax, 2);
        WireSim.Place(jax, Spot);
        sim.Run(1);

        foreach (bool early in new[] { true, false })
        {
            jax.Spells.E.SetCooldown(0);
            jax.Stats.CurrentMana = jax.Stats.ManaPoints.Total;
            int start = sim.Log.Count;
            That(jax.Spells.E.TryCast(jax, jax.Position3D, jax.Position3D), "Jax casts E.");
            sim.Run(1.2f);
            if (early) That(jax.Spells.E.TryCast(jax, jax.Position3D, jax.Position3D), "Jax ends E early.");
            sim.Run(1.5f);

            var animations = Animations(sim, jax, start).Select(a => a.Name).ToList();
            That(animations.SequenceEqual(["+Spell3", "+Spell3B"]), $"Spin then burst, got {string.Join(" ", animations)}.");
            var casts = sim.Log.Skip(start).Select(s => s.Packet).OfType<NPC_CastSpellAns>().Where(c => c.SenderNetID == jax.NetId).ToList();
            That(casts.Count >= 2 && casts.All(c => !c.CastInfo.IsForceCastingOrChannel), "The burst leaves no forced cast behind.");

            var from = jax.Position;
            WireSim.MoveTo(jax, from + new Vector2(early ? 300 : -300, 0));
            sim.Run(0.5f);
            That(Vector2.Distance(from, jax.Position) > 100, "Jax can walk after E.");
            WireSim.Stop(jax);
            sim.Run(1);
        }
    }

    private static List<int> Attacks(WireSim sim, ObjAIBase unit, int from) =>
        sim.Log.Skip(from).Where(s =>
            (s.Packet is Basic_Attack a && a.SenderNetID == unit.NetId)
            || (s.Packet is Basic_Attack_Pos b && b.SenderNetID == unit.NetId)
            || (s.Packet is NPC_CastSpellAns c && c.SenderNetID == unit.NetId && c.CastInfo.IsAutoAttack))
        .Select(s => s.Tick).ToList();

    private static List<float> Intervals(WireSim sim, ObjAIBase unit, AttackableDummy dummy, float seconds)
    {
        int start = sim.Log.Count;
        WireSim.Attack(unit, dummy.Unit);
        sim.Run(seconds);
        var ticks = Attacks(sim, unit, start);
        return ticks.Zip(ticks.Skip(1), (a, b) => (b - a) / 60f).ToList();
    }

    private readonly record struct AttackableDummy(Champion Unit);

    private static void JinxWeapons()
    {
        var sim = new WireSim([("Jinx", "BLUE"), ("Garen", "RED")]);
        var jinx = WireSim.Champion("Jinx");
        var enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(enemy);
        var dummy = new AttackableDummy(enemy);
        var q = WireSim.Learn(jinx, 0);
        q.SetLevel(5);
        ApiEventManager.OnUnitLevelUpSpell.Publish(jinx, q);
        WireSim.Place(jinx, Spot);
        WireSim.Place(enemy, Spot + new Vector2(400, 0));
        sim.Run(1);

        void Toggle()
        {
            jinx.Spells.Q.SetCooldown(0);
            jinx.Stats.CurrentMana = jinx.Stats.ManaPoints.Total;
            That(jinx.Spells.Q.TryCast(null, jinx.Position3D, jinx.Position3D), "Jinx swaps weapons.");
            sim.Run(0.5f);
        }

        var minigun = Intervals(sim, jinx, dummy, 8);
        float ramped = minigun[^1];

        int start = sim.Log.Count;
        Toggle();
        var states = sim.Log.Skip(start).Select(s => s.Packet).OfType<S2C_SetAnimStates>().Last().AnimationOverrides;
        That(states.GetValueOrDefault("Run") == "R_Run" && states.GetValueOrDefault("Idle1") == "R_idle1"
            && states.GetValueOrDefault("Attack1") == "R_Attack1" && states.GetValueOrDefault("Attack2") == "R_Attack2",
            "Rockets use the launcher's clips.");
        That(Animations(sim, jinx, start).Any(a => a.Name == "+Minigun_To_Rlauncher"), "She takes out the launcher.");

        var switched = Intervals(sim, jinx, dummy, 8);
        That(!jinx.HasBuff("JinxQRamp"), "The minigun's ramp is gone.");
        // The first gap still carries the ramp: the tooltip gives it to one attack.
        That(switched.Skip(1).All(i => i > 1.5f) && ramped < 0.8f,
            $"Minigun every {ramped:0.00} s, rockets every {string.Join(" ", switched.Select(i => i.ToString("0.00")))} s.");

        start = sim.Log.Count;
        Toggle();
        states = sim.Log.Skip(start).Select(s => s.Packet).OfType<S2C_SetAnimStates>().Last().AnimationOverrides;
        That(states.Count == 0, "The minigun's clips come back.");
        That(Animations(sim, jinx, start).Any(a => a.Name == "+Rlauncher_To_Minigun"), "She takes out the minigun.");

        WireSim.Place(jinx, Spot);
        WireSim.Place(enemy, Spot + new Vector2(800, 0));
        WireSim.Stop(jinx);
        sim.Run(1);

        var ground = At(800);
        int tick = 0;
        int Cast(int slot)
        {
            var spell = WireSim.Learn(jinx, slot);
            sim.Run(0.1f);
            int from = sim.Log.Count;
            tick = sim.Tick;
            That(spell.TryCast(null, ground, ground), $"Jinx casts slot {slot}.");
            sim.Run(2);
            return from;
        }

        start = Cast(1);
        var zap = sim.Log.Skip(start).First(s => s.Packet is MissileReplication);
        float delay = (zap.Tick - tick) / 60f;
        That(MathF.Abs(delay - 0.6f) < 0.05f, $"Zap leaves after its 0.6 s cast, not later: {delay:0.00}.");

        start = Cast(2);
        int grenades = sim.Log.Skip(start).Count(s => s.Packet is MissileReplication);
        That(grenades == 3, $"Three grenades fly, got {grenades}.");

        enemy.Stats.CurrentHealth = enemy.Stats.HealthPoints.Total;
        float health = enemy.Stats.CurrentHealth;
        start = Cast(3);
        That(enemy.Stats.CurrentHealth < health, "The rocket hits.");
        That(Fx(sim, start, "Jinx_R_Tar.troy").Count == 1, "One explosion where it hits.");

        Toggle();
        start = sim.Log.Count;
        jinx.Die(Death(jinx));
        sim.Run(0.5f);
        states = sim.Log.Skip(start).Select(s => s.Packet).OfType<S2C_SetAnimStates>().Last().AnimationOverrides;
        That(states.Count == 0 && !Animations(sim, jinx, start).Any(a => a.Name.EndsWith("To_Minigun")),
            "Death clears the clips without a swap animation.");
    }
}
