using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Content;
using GameServerCore.Enums;
using LeaguePackets.Game;
using LeaguePackets.Game.Common;
using DeathData = Chronobreak.GameServer.GameObjects.AttackableUnits.DeathData;
using static Check;

/// <summary>Visuals, targeting and charges of Karthus, Kassadin, Katarina, Kayle, Kennen, Lux, Malzahar and Brand.</summary>
internal static class ChampionsKarthusToMalzaharTests
{
    private static readonly Vector2 Spot = new(6900, 6900);

    public static void Run()
    {
        KarthusWallLinksTheTwoPosts();
        KassadinBladeGlowSitsOnTheHand();
        KassadinCountsNearbyCasts();
        KatarinaWPlaysItsAnimation();
        KayleWAndRLandOnKayle();
        KennenHidesInsideTheBall();
        LuxSingularityExplodes();
        LuxBeamFiresWithItsDamage();
        MalzaharPortalsAndZone();
        BrandMarkerIsAtTheTarget();
    }

    private readonly record struct Fx(int Tick, int Index, uint Bone, FXCreateData Data);

    private static List<Fx> Effects(WireSim sim, int from, string name)
    {
        uint hash = HashFunctions.HashString(name);
        return sim.Log.Select((s, i) => (s, i)).Skip(from)
            .Where(e => e.s.Packet is FX_Create_Group)
            .SelectMany(e => ((FX_Create_Group)e.s.Packet).FXCreateGroup.Where(g => g.EffectNameHash == hash)
                .SelectMany(g => g.FXCreateData.Select(d => new Fx(e.s.Tick, e.i, g.BoneNameHash, d))))
            .ToList();
    }

    private static bool Killed(WireSim sim, Fx fx) =>
        sim.Log.Any(s => s.Packet is FX_Kill kill && kill.NetID == fx.Data.NetAssignedNetID);

    private static bool Creates(object packet, uint id) =>
        packet is SpawnMinionS2C m && m.SenderNetID == id || packet is OnEnterVisibilityClient v && v.SenderNetID == id;

    private static Vector2 World(short x, short z) => new(
        x * 2 + Game.Map.NavigationGrid.MapWidth / 2, z * 2 + Game.Map.NavigationGrid.MapHeight / 2);

    private static Vector3 Ground(Vector2 point) => new(point.X, 0, point.Y);

    private static void Cast(Spell spell, Vector2 point, string what) =>
        That(spell.TryCast(null, Ground(point), Ground(point)), what);

    private static void KarthusWallLinksTheTwoPosts()
    {
        var sim = new WireSim([("Karthus", "BLUE"), ("Garen", "RED")]);
        var karthus = WireSim.Champion("Karthus");
        var w = WireSim.Learn(karthus, 1);
        WireSim.Place(karthus, Spot);
        sim.Run(0.5f);
        int start = sim.Log.Count;
        Cast(w, Spot + new Vector2(600, 0), "Karthus casts W.");
        sim.Run(1);

        var walls = Effects(sim, start, "Karthus_Base_W_Wall.troy");
        That(walls.Count == 1, $"One wall is sent to an ally, not {walls.Count}.");
        var wall = walls[0].Data;
        That(wall.BindNetID != 0 && wall.TargetNetID != 0 && wall.BindNetID != wall.TargetNetID, "The wall links two units.");
        var ends = new[] { wall.BindNetID, wall.TargetNetID }.Select(id => Game.ObjectManager.GetObjectById(id)!).ToArray();
        float width = w.Data.Effect2Amount[1];
        var wanted = new[] { Spot + new Vector2(600, -width / 2), Spot + new Vector2(600, width / 2) };
        That(wanted.All(point => ends.Any(end => Vector2.Distance(end.Position, point) < 20)),
            $"The wall's ends are {width} apart: {ends[0].Position} and {ends[1].Position}.");
        That(new[] { wall.BindNetID, wall.TargetNetID }.All(id => sim.Log.Take(walls[0].Index).Any(s => Creates(s.Packet, id))),
            "Both ends exist before the wall.");

        var posts = Effects(sim, start, "Karthus_Base_W_Post.troy");
        That(posts.Count == 2 && posts.Select(p => p.Data.BindNetID).Order().SequenceEqual(
            new[] { wall.BindNetID, wall.TargetNetID }.Order()), "A post on each end of the wall.");
        sim.Run(3.5f);
        That(!Killed(sim, walls[0]), "The wall stands for its duration.");
        // Terrain pushes a hidden unit out; the client must never hear of it.
        That(sim.Log.Skip(start).Select(s => s.Packet).OfType<WaypointGroup>().SelectMany(g => g.Movements)
            .Where(m => m.TeleportNetID == wall.BindNetID || m.TeleportNetID == wall.TargetNetID)
            .All(m => wanted.Any(p => Vector2.Distance(World(m.Waypoints[0].X, m.Waypoints[0].Y), p) < 20)),
            "The client sees both ends where the wall is.");
        sim.Run(1.5f);
        That(Killed(sim, walls[0]) && posts.All(p => Killed(sim, p)), "Wall and posts are removed.");
        That(Game.ObjectManager.GetObjectById(wall.BindNetID) is null or AttackableUnit { Stats.IsDead: true }
            && Game.ObjectManager.GetObjectById(wall.TargetNetID) is null or AttackableUnit { Stats.IsDead: true },
            "The hidden units are gone.");
    }

    private static void KassadinBladeGlowSitsOnTheHand()
    {
        var sim = new WireSim([("Kassadin", "BLUE"), ("Garen", "RED")]);
        var kassadin = WireSim.Champion("Kassadin");
        var w = WireSim.Learn(kassadin, 1);
        WireSim.Place(kassadin, Spot);
        sim.Run(0.5f);
        int start = sim.Log.Count;
        That(w.TryCast(null, kassadin.Position3D, kassadin.Position3D), "Kassadin casts W.");
        sim.Run(0.5f);
        var glow = Effects(sim, start, "Kassadin_Base_W_buf.troy");
        That(glow.Count == 1 && glow[0].Bone == HashFunctions.HashString("R_hand"), "The blade glow is on R_hand.");
        sim.Run(5);
        That(Killed(sim, glow[0]), "The glow ends with the buff.");
    }

    private static void KassadinCountsNearbyCasts()
    {
        var sim = new WireSim([("Kassadin", "BLUE"), ("Garen", "BLUE"), ("Garen", "RED")]);
        var kassadin = WireSim.Champion("Kassadin");
        var ally = WireSim.Champion("Garen");
        var enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        // The far spot is within tower range.
        WireSim.MakeDummy(ally);
        WireSim.MakeDummy(enemy);
        var e = WireSim.Learn(kassadin, 2);
        WireSim.Place(kassadin, Spot);
        WireSim.Place(ally, Spot + new Vector2(1500, 0));
        WireSim.Place(enemy, Spot + new Vector2(-1500, 0));
        sim.Run(1.5f);
        That(e.Sealed, "E is locked without charges.");

        int Charges() => kassadin.Buffs.Count("ForcePulseCounter");
        void Press(ObjAIBase unit, int slot)
        {
            var spell = WireSim.Learn(unit, slot);
            sim.Run(0.1f);
            That(spell.TryCast(null, unit.Position3D, unit.Position3D), $"{unit.Team} {unit.Model} casts {spell.SpellName}.");
            sim.Run(1);
        }

        int start = sim.Log.Count;
        Press(ally, 1);
        That(Charges() == 1, $"An ally's cast counts (charges {Charges()}).");
        Press(enemy, 1);
        That(Charges() == 2, $"An enemy's cast counts (charges {Charges()}).");
        Press(kassadin, 1);
        That(Charges() == 3, $"His own cast counts (charges {Charges()}).");

        uint hash = HashFunctions.HashString("ForcePulseCounter");
        var added = sim.Log.Skip(start).Select(s => s.Packet).OfType<NPC_BuffAdd2>().FirstOrDefault(p => p.BuffNameHash == hash);
        That(added is not null && added.BuffType != (byte)BuffType.INTERNAL && !added.IsHidden, "The client is shown the count.");
        That(sim.Log.Skip(start).Any(s => s.Packet is NPC_BuffUpdateCount { Count: 3 } p && p.SenderNetID == kassadin.NetId),
            "The shown count goes up with each cast.");

        WireSim.Place(enemy, Spot + new Vector2(-2600, 0));
        sim.Run(1.5f);
        Press(enemy, 1);
        That(Charges() == 3, "A cast out of range does not count.");
        WireSim.Place(enemy, Spot + new Vector2(-1500, 0));
        sim.Run(1);

        Press(ally, 1);
        Press(enemy, 1);
        Press(ally, 1);
        That(Charges() == 6 && !e.Sealed, $"E unlocks at six (charges {Charges()}).");
        Press(enemy, 1);
        That(Charges() == 6, "The count stops at six.");

        That(e.TryCast(null, ally.Position3D, ally.Position3D), "Kassadin casts E.");
        sim.Run(1);
        That(Charges() == 0 && e.Sealed, "Force Pulse uses the charges.");
    }

    private static void KatarinaWPlaysItsAnimation()
    {
        var sim = new WireSim([("Katarina", "BLUE"), ("Garen", "RED")]);
        var katarina = WireSim.Champion("Katarina");
        var enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(enemy);
        var w = WireSim.Learn(katarina, 1);
        var r = WireSim.Learn(katarina, 3);
        WireSim.Place(katarina, Spot);
        WireSim.Place(enemy, Spot + new Vector2(300, 0));
        sim.Run(0.5f);

        List<string> Animations(int from) => sim.Log.Skip(from).Select(s => s.Packet).OfType<S2C_PlayAnimation>()
            .Where(p => p.SenderNetID == katarina.NetId).Select(p => p.AnimationName).ToList();

        int start = sim.Log.Count;
        That(w.TryCast(null, katarina.Position3D, katarina.Position3D), "Katarina casts W.");
        sim.Run(0.5f);
        That(Animations(start).Count(a => a == "Spell2") == 1, "W plays Spell2 once.");

        w.SetCooldown(0);
        That(r.TryCast(null, katarina.Position3D, katarina.Position3D), "Katarina casts R.");
        sim.Run(0.5f);
        That(katarina.ChannelSpell?.SpellName == "KatarinaR", "Death Lotus is channelling.");
        start = sim.Log.Count;
        w.TryCast(null, katarina.Position3D, katarina.Position3D);
        sim.Run(0.2f);
        bool channelling = katarina.ChannelSpell?.SpellName == "KatarinaR";
        That(!channelling || Animations(start).All(a => a != "Spell2"), "W leaves the Death Lotus pose alone.");
    }

    private static void KayleWAndRLandOnKayle()
    {
        var sim = new WireSim([("Kayle", "BLUE"), ("Garen", "BLUE"), ("Garen", "RED")]);
        var kayle = WireSim.Champion("Kayle");
        var ally = WireSim.Champion("Garen");
        var enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        var w = WireSim.Learn(kayle, 1);
        var r = WireSim.Learn(kayle, 3);
        WireSim.Place(kayle, Spot);
        WireSim.Place(ally, Spot + new Vector2(300, 0));
        WireSim.Place(enemy, Spot + new Vector2(3000, 0));
        sim.Run(0.5f);

        int Told(int from, int slot) => sim.Log.Skip(from).Select(s => s.Packet).OfType<ChangeSlotSpellData>().Count(p =>
            p.ChangeSpellData is ChangeSpellDataTargetingType t && t.SpellSlot == slot && t.TargetingType == (byte)TargetingType.Self);
        That(w.TargetingType == TargetingType.Self && r.TargetingType == TargetingType.Self, "W and R are self casts once learned.");
        That(Told(0, 1) == 1 && Told(0, 3) == 1, "The client is told once per slot.");
        w.SetLevel(2);
        sim.Run(0.2f);
        That(w.TargetingType == TargetingType.Self && Told(0, 1) == 1, "A rank-up keeps it.");
        int start = sim.Log.Count;
        Game.ObjectManager.OnReconnect(0, kayle.Team, true);
        That(Told(start, 1) == 1 && Told(start, 3) == 1, "A reconnecting client is told again.");

        var hints = (IBotSpellHints)w.Script;
        var saveHints = (IBotSpellHints)r.Script;
        That(hints.BotWantsCast(ally) == false && saveHints.BotWantsCast(ally) == false, "A healthy bot Kayle keeps W and R.");

        kayle.Stats.CurrentHealth = kayle.Stats.HealthPoints.Total * 0.2f;
        ally.Stats.CurrentHealth = 100;
        That(hints.BotWantsCast(ally) == true, "A hurt bot Kayle wants W.");
        float health = kayle.Stats.CurrentHealth;
        float speed = kayle.Stats.MoveSpeed.Total;
        That(w.TryCast(ally, ally.Position3D, ally.Position3D), "W pressed on an ally casts.");
        sim.Run(0.6f);
        That(kayle.Stats.CurrentHealth > health + 50 && ally.Stats.CurrentHealth < 150, "W heals Kayle, not the ally.");
        That(kayle.HasBuff("JudicatorDivineBlessing") && !ally.HasBuff("JudicatorDivineBlessing")
            && kayle.Stats.MoveSpeed.Total > speed, "W speeds Kayle up.");

        WireSim.Place(enemy, Spot + new Vector2(600, 0));
        sim.Run(0.1f);
        kayle.Stats.CurrentHealth = kayle.Stats.HealthPoints.Total * 0.2f;
        That(saveHints.BotWantsCast(ally) == true, "A low bot Kayle with an enemy near wants R.");
        That(r.TryCast(ally, ally.Position3D, ally.Position3D), "R pressed on an ally casts.");
        sim.Run(0.6f);
        That(kayle.HasBuff("JudicatorIntervention") && !ally.HasBuff("JudicatorIntervention")
            && kayle.Status.HasFlag(StatusFlags.Invulnerable), "R makes Kayle invulnerable.");
        sim.Run(3);
        That(!kayle.Status.HasFlag(StatusFlags.Invulnerable), "Invulnerability ends.");
    }

    private static void KennenHidesInsideTheBall()
    {
        var sim = new WireSim([("Kennen", "BLUE"), ("Garen", "RED")]);
        var kennen = WireSim.Champion("Kennen");
        WireSim.Place(kennen, Spot);
        sim.Run(0.5f);

        void Rush()
        {
            var e = WireSim.Learn(kennen, 2);
            sim.Run(0.1f);
            kennen.Stats.CurrentMana = kennen.Stats.ManaPoints.Total;
            That(e.TryCast(null, kennen.Position3D, kennen.Position3D), "Kennen casts E.");
            sim.Run(0.3f);
            That(kennen.HasBuff("KennenLightningRush") && kennen.GetOpacity() < 0.01f
                && kennen.Status.HasFlag(StatusFlags.ForceRenderParticles), "The model is hidden, the ball renders.");
        }

        float Sent(int from) => sim.Log.Skip(from).Select(s => s.Packet).OfType<S2C_SetFadeOut>()
            .Last(p => p.SenderNetID == kennen.NetId).FadeTargetValue;

        void Shown(string when)
        {
            sim.Run(1.5f);
            That(!kennen.HasBuff("KennenLightningRush") && kennen.GetOpacity() > 0.99f
                && !kennen.Status.HasFlag(StatusFlags.ForceRenderParticles), $"The model is back {when}.");
        }

        int start = sim.Log.Count;
        Rush();
        That(Sent(start) == 0, "The client is told to hide him.");
        sim.Run(0.5f);
        That(kennen.Spells[2].TryCast(null, kennen.Position3D, kennen.Position3D), "Kennen ends E early.");
        Shown("after the early recast");
        That(Sent(start) == 1, "The client is told to show him.");

        Rush();
        sim.Run(1);
        Shown("after the timeout");

        Rush();
        kennen.Die(new DeathData
        {
            Unit = kennen,
            Killer = WireSim.Champion("Garen", TeamId.TEAM_CHAOS),
            DieType = DieType.MINION_DIE,
            DamageType = DamageType.DAMAGE_TYPE_TRUE,
            DamageSource = DamageSource.DAMAGE_SOURCE_RAW,
        });
        Shown("after death");
    }

    private static void LuxSingularityExplodes()
    {
        var sim = new WireSim([("Lux", "BLUE"), ("Garen", "RED")]);
        var lux = WireSim.Champion("Lux");
        var enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(enemy);
        WireSim.Place(lux, Spot);
        var target = Spot + new Vector2(800, 0);
        WireSim.Place(enemy, target);
        sim.Run(0.5f);

        foreach (bool recast in new[] { true, false })
        {
            var e = WireSim.Learn(lux, 2);
            sim.Run(0.1f);
            int start = sim.Log.Count;
            Cast(e, target, "Lux casts E.");
            sim.RunUntil(() => lux.Spells[2].SpellName == "LuxLightstrikeToggle", 3);
            sim.Run(0.3f);
            That(sim.Log.Skip(start).Any(s => s.Packet is MissileReplication), "The orb travels.");
            var zone = Effects(sim, start, "LuxLightstrike_tar_green.troy").Concat(Effects(sim, start, "LuxLightstrike_mis.troy")).ToList();
            That(zone.Count == 2 && zone.All(f => !Killed(sim, f)
                && Vector2.Distance(World(f.Data.PositionX, f.Data.PositionZ), target) < 10), "The zone and its orb sit at the target.");
            That(enemy.HasBuff("LuxLightStrikeKugelSlow"), "The zone slows.");

            float health;
            if (recast)
            {
                sim.Run(0.5f);
                health = enemy.Stats.CurrentHealth;
                That(lux.Spells[2].TryCast(null, lux.Position3D, lux.Position3D), "Lux presses E again.");
                sim.Run(0.6f);
            }
            else
            {
                sim.Run(4);
                That(Effects(sim, start, "LuxBlitz_nova.troy").Count == 0, "The zone waits for its time.");
                health = enemy.Stats.CurrentHealth;
                sim.Run(1);
            }
            string how = recast ? "recast" : "timeout";
            var nova = Effects(sim, start, "LuxBlitz_nova.troy");
            That(nova.Count == 1 && Vector2.Distance(World(nova[0].Data.PositionX, nova[0].Data.PositionZ), target) < 10,
                $"One explosion at the zone on {how}.");
            That(zone.All(f => Killed(sim, f)), $"The zone is removed on {how}.");
            float dealt = health - enemy.Stats.CurrentHealth;
            That(dealt > 20 && dealt <= e.Data.Effect2Amount[1], $"The explosion hurts once on {how}, dealt {dealt}.");
            That(lux.Spells[2].SpellName == "LuxLightStrikeKugel", $"E is back after {how}.");
            sim.Run(7);
        }
    }

    private static void LuxBeamFiresWithItsDamage()
    {
        var sim = new WireSim([("Lux", "BLUE"), ("Garen", "RED")]);
        var lux = WireSim.Champion("Lux");
        var enemy = WireSim.Champion("Garen", TeamId.TEAM_CHAOS);
        WireSim.MakeDummy(enemy);
        WireSim.Place(lux, Spot);
        WireSim.Place(enemy, Spot + new Vector2(800, 0));
        sim.Run(0.5f);
        var r = WireSim.Learn(lux, 3);
        sim.Run(0.1f);
        float health = enemy.Stats.CurrentHealth;
        int start = sim.Log.Count, pressed = sim.Tick;
        Cast(r, Spot + new Vector2(500, 0), "Lux casts R.");
        sim.RunUntil(() => enemy.Stats.CurrentHealth < health - 100, 4);
        int hit = sim.Tick;

        var beam = Effects(sim, start, "LuxMaliceCannon_beam.troy");
        That(beam.Count == 1, "One beam.");
        var data = beam[0].Data;
        That(Vector2.Distance(World(data.PositionX, data.PositionZ), Spot) < 10
            && Vector2.Distance(World(data.TargetPositionX, data.TargetPositionZ), Spot + new Vector2(3340, 0)) < 10,
            "The beam runs from Lux along the cast direction.");
        That(MathF.Abs((hit - pressed) / 60f - 0.5f) < 0.1f, "The damage still lands after half a second.");
        // The particle warns for its first second and only then shows the beam.
        sim.Run(2);
        That(!Killed(sim, beam[0]), "The beam is left to show after the damage.");
        sim.Run(1);
        That(Killed(sim, beam[0]), "The beam is removed.");
    }

    private static void MalzaharPortalsAndZone()
    {
        var sim = new WireSim([("Malzahar", "BLUE"), ("Garen", "RED")]);
        var malzahar = WireSim.Champion("Malzahar");
        WireSim.Place(malzahar, Spot);
        sim.Run(0.5f);
        var target = Spot + new Vector2(600, 0);
        var q = WireSim.Learn(malzahar, 0);
        sim.Run(0.1f);
        int start = sim.Log.Count;
        Cast(q, target, "Malzahar casts Q.");
        sim.Run(2);
        var portals = Effects(sim, start, "voidportal_green.troy");
        var at = portals.Select(f => World(f.Data.PositionX, f.Data.PositionZ)).ToList();
        That(at.Count == 2 && MathF.Abs(Vector2.Distance(at[0], at[1]) - 400) < 10
            && Vector2.Distance((at[0] + at[1]) / 2, target) < 10, "A portal at each end of Q.");
        That(Effects(sim, start, "AlzaharVoidPortal_flat_green.troy").Count == 0
            && Effects(sim, start, "AlzaharVoidPortal_flat.troy").Count == 0, "Q has no Null Zone visuals.");

        sim.Run(3);
        AreaStartsAtTheTarget(sim, WireSim.Learn(malzahar, 1), Spot + new Vector2(0, 500), "Malzahar");
    }

    private static void BrandMarkerIsAtTheTarget()
    {
        var sim = new WireSim([("Brand", "BLUE"), ("Garen", "RED")]);
        WireSim.Place(WireSim.Champion("Brand"), Spot);
        sim.Run(0.5f);
        AreaStartsAtTheTarget(sim, WireSim.Learn(WireSim.Champion("Brand"), 1), Spot + new Vector2(500, 0), "Brand");
    }

    /// <summary>The marker is created at the target, before its effects, and nothing moves it there.</summary>
    private static void AreaStartsAtTheTarget(WireSim sim, Spell spell, Vector2 target, string name)
    {
        sim.Run(0.1f);
        int start = sim.Log.Count;
        Cast(spell, target, $"{name} casts W.");
        sim.Run(0.5f);
        var spawns = sim.Log.Select((s, i) => (s.Packet, i)).Skip(start)
            .Where(p => p.Packet is SpawnMinionS2C or OnEnterVisibilityClient).ToList();
        That(spawns.Count == 1, $"{name}: one marker.");
        uint marker = spawns[0].Packet is SpawnMinionS2C spawned ? spawned.SenderNetID
            : ((OnEnterVisibilityClient)spawns[0].Packet).SenderNetID;
        That(Vector2.Distance(Game.ObjectManager.GetObjectById(marker)!.Position, target) < 10, $"{name}: the marker is at the target.");
        var onMarker = sim.Log.Select((s, i) => (s.Packet, i)).Skip(start).Where(p => p.Packet is FX_Create_Group)
            .SelectMany(p => ((FX_Create_Group)p.Packet).FXCreateGroup.SelectMany(g => g.FXCreateData.Select(d => (d, p.i))))
            .Where(f => f.d.BindNetID == marker || f.d.TargetNetID == marker).ToList();
        That(onMarker.Count > 0 && onMarker.All(f => f.i > spawns[0].i
            && Vector2.Distance(World(f.d.PositionX, f.d.PositionZ), target) < 10), $"{name}: its effects start there, after it.");
        That(sim.Log.Skip(start).Select(s => s.Packet).OfType<WaypointGroup>()
            .All(g => g.Movements.All(m => m.TeleportNetID != marker || m.Waypoints.Count == 1)), $"{name}: the marker does not slide.");
    }
}
