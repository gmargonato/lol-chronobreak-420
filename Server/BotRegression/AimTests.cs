using System.Numerics;
using System.Runtime.CompilerServices;
using Chronobreak.GameServer;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using static Check;

/// <summary>Skillshot leads, what a spell is for, and the deliberate mistake.</summary>
internal static class AimTests
{
    private const float TargetRadius = 65f;

    public static void Run()
    {
        var tfShot = new BotShot(Missile: "SealFateMissile", Fan: 28, Launch: 30);
        var wildCards = Spell("WildCards");
        var sealFate = Spell("SealFateMissile");
        var cards = GenericBot.BuildProfile(wildCards, tfShot, sealFate, 1, 0.283f, 2500f);
        That(cards is { Shape: ShotShape.Line, Speed: 1000f, HalfWidth: 40f, Range: 1450f, Fan: 28f },
            "Wild Cards is aimed with the card's speed, width and reach, not the wrapper's.");
        Intercepts(cards);
        Motion();
        Rejections(cards);
        Purpose(wildCards, sealFate, tfShot);
        Mistakes(cards);
    }

    private static string Data([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "../Content/GameClient/DATA"));

    private static SpellData Spell(string name)
    {
        var file = Directory.EnumerateFiles(Data(), name + ".ini", SearchOption.AllDirectories).First();
        return new SpellData(new INIContentFile(file));
    }

    private static bool Hits(ShotProfile shot, Vector2 aim, TargetMotion target) =>
        ShotMath.Closest(shot, Vector2.Zero, aim, target.At) <= shot.HalfWidth + TargetRadius;

    private static void Intercepts(ShotProfile cards)
    {
        foreach (float distance in new[] { 600f, 1000f, 1400f })
        {
            var target = new TargetMotion([new(distance, 0), new(distance, 4000)], 340f);
            That(ShotMath.TryIntercept(Vector2.Zero, cards, target, out var point, out float arrival)
                && MathF.Abs(point.Length() - (cards.Launch + cards.Speed * (arrival - cards.Windup))) < 1f,
                $"The intercept at {distance} is where the card and the target meet.");
            That(GenericBot.TryPlanShot(cards, Vector2.Zero, target, TargetRadius, out var aim)
                && Hits(cards, aim, target),
                $"A constant mover at {distance} is hit.");
        }

        var corner = new TargetMotion([new(700, 0), new(700, 100), new(1100, 100)], 340f);
        That(ShotMath.TryIntercept(Vector2.Zero, cards, corner, out var turned, out _) && turned.X > 750
            && turned.Y == 100 && GenericBot.TryPlanShot(cards, Vector2.Zero, corner, TargetRadius, out var led)
            && Hits(cards, led, corner), "The lead follows the path round a corner.");
        var still = new TargetMotion([new(900, 300)], 340f);
        That(GenericBot.TryPlanShot(cards, Vector2.Zero, still, TargetRadius, out var body) && body == new Vector2(900, 300),
            "A standing target is aimed at directly.");
        var pinned = new TargetMotion([new(900, 0), new(900, 2000)], 340f, Hold: 5f);
        That(GenericBot.TryPlanShot(cards, Vector2.Zero, pinned, TargetRadius, out var held) && held == new Vector2(900, 0),
            "A target held past the arrival is aimed at where it stands.");

        var longDash = new TargetMotion([new(1000, 0), new(1000, 600)], 400f, DashFor: 1.5f);
        That(!GenericBot.TryPlanShot(cards, Vector2.Zero, longDash, TargetRadius, out _),
            "A shot that would land mid-dash is held.");
        var shortDash = new TargetMotion([new(1000, 0), new(1000, 200)], 1000f, DashFor: 0.2f);
        That(GenericBot.TryPlanShot(cards, Vector2.Zero, shortDash, TargetRadius, out var landing)
            && landing == new Vector2(1000, 200), "A shot landing after a dash aims at its end.");

        var lob = new ShotProfile(ShotShape.Ground, 0.28f, 0, 250, 950) { Delay = 0.625f };
        var walker = new TargetMotion([new(600, 0), new(600, 3000)], 340f);
        That(GenericBot.TryPlanShot(lob, Vector2.Zero, walker, TargetRadius, out var circle) && Hits(lob, circle, walker)
            && Hits(lob, circle, new TargetMotion([new(600, 0), new(600, 150)], 340f)),
            "A delayed area covers a target that keeps walking and one that stops short.");
        var cone = new ShotProfile(ShotShape.Cone, 0.28f, 0, 0, 600) { ConeHalfAngle = 25 };
        That(Hits(cone, new(400, 0), new TargetMotion([new(500, 100)], 0))
            && !Hits(cone, new(400, 0), new TargetMotion([new(200, 400)], 0)), "A cone hits by angle.");
    }

    /// <summary>Reading a real unit's movement.</summary>
    private static void Motion()
    {
        var unit = Blank<Champion>();
        var stats = new Stats(new CharData());
        stats.MoveSpeed.Flat = 340f;
        Set(unit, "Stats", stats);
        Set(unit, "Position", new Vector2(500, 100));
        Set(unit, "Waypoints", new List<Vector2> { new(500, 0), new(500, 100), new(900, 100) });
        Set(unit, "CurrentWaypointKey", 2);
        var motion = TargetMotion.Of(unit);
        That(motion.Path.SequenceEqual(new Vector2[] { new(500, 100), new(900, 100) }) && motion.At(0.5f).X > 600,
            "Waypoints already passed are not led back to.");
    }

    private static void Rejections(ShotProfile cards)
    {
        var far = new TargetMotion([new(1800, 0)], 0);
        That(!GenericBot.TryPlanShot(cards, Vector2.Zero, far, TargetRadius, out _),
            "A target past the reach is refused instead of being clamped to it.");
        var fleeing = new TargetMotion([new(1300, 0), new(5000, 0)], 380f);
        That(!GenericBot.TryPlanShot(cards, Vector2.Zero, fleeing, TargetRadius, out _),
            "A target that will have left the reach is refused.");

        var line = cards with { Stops = BotStops.Units, Fan = 0 };
        (TargetMotion, float) At(float x, float y) => (new TargetMotion([new(x, y)], 0), 48f);
        Vector2 point = new(900, 0);
        That(GenericBot.Blocked(line, Vector2.Zero, point, [At(450, 30)]), "A minion on the line blocks it.");
        That(!GenericBot.Blocked(line, Vector2.Zero, point, [At(450, 200), At(1000, 0), At(-100, 0)]),
            "Units beside, behind the target or behind us do not block.");
        That(!GenericBot.Blocked(line with { Pierces = 1 }, Vector2.Zero, point, [At(450, 0)])
            && GenericBot.Blocked(line with { Pierces = 1 }, Vector2.Zero, point, [At(300, 0), At(600, 0)]),
            "A shot that passes through one unit is only blocked by two.");
    }

    private static void Purpose(SpellData wildCards, SpellData sealFate, BotShot tfShot)
    {
        var flags = GenericBot.PurposeFlags(wildCards, tfShot, null, sealFate);
        That(!wildCards.Flags.HasFlag(SpellDataFlags.AffectEnemies) && flags.HasFlag(SpellDataFlags.AffectEnemies)
            && flags.HasFlag(SpellDataFlags.AffectHeroes) && flags.HasFlag(SpellDataFlags.AffectMinions),
            "Wild Cards is an attack although its own data only lists allies.");
        That(!GenericBot.HelpsAllies(wildCards, null), "Wild Cards is never thrown as an ally buff.");
        foreach (var attack in new[] { "GravesClusterShot", "GravesSmokeGrenade", "AatroxQ", "AatroxE",
                     "DravenDoubleShot", "GragasR", "LuxLightStrikeKugel" })
        {
            That(!GenericBot.HelpsAllies(Spell(attack), null), $"{attack} is not an ally buff.");
        }
        foreach (var buff in new[] { "BloodBoil", "SorakaW", "EyeOfTheStorm", "Imbue", "JudicatorDivineBlessing",
                     "JudicatorIntervention", "KarmaSolKimShield", "OrianaRedactCommand", "BlackShield" })
        {
            That(GenericBot.HelpsAllies(Spell(buff), null), $"{buff} still goes on allies.");
        }
        That(GenericBot.HelpsAllies(Spell("LuxPrismaticWave"), true) && GenericBot.HelpsAllies(Spell("NamiW"), true),
            "A script can vouch for an area shield or a spell that also hurts.");
    }

    private static void Mistakes(ShotProfile cards)
    {
        float hitWidth = cards.HalfWidth + TargetRadius;
        foreach (var (level, expected) in new[] { (0, 0.15f), (1, 0.08f), (2, 0.04f) })
        {
            float chance = BotSkill.For(level).MistakeChance;
            That(chance == expected, $"Skill {level} makes a mistake {expected:P0} of the time.");
            var random = new Random(921);
            var target = new TargetMotion([new(900, 0), new(900, 3000)], 340f);
            That(GenericBot.TryPlanShot(cards, Vector2.Zero, target, TargetRadius, out var aim), "Setup shot.");
            const int casts = 3000;
            int wide = 0, wrong = 0;
            for (int i = 0; i < casts; i++)
            {
                var shot = ShotMath.ApplyError(random, chance, 60, cards, Vector2.Zero, aim, hitWidth, target.At,
                    out bool deliberate);
                if (deliberate) wide++;
                if (Hits(cards, shot, target) == deliberate) wrong++;
            }
            That(MathF.Abs(wide / (float)casts - expected) < 0.015f, $"Skill {level} mistake rate: {wide}/{casts}.");
            That(wrong == 0, "A mistake always misses and the ordinary wobble never does.");
        }
        That(BotSettings.Parse("{ \"aimMistakeChance\": [0.3, 0.2, 0] }").AimMistakeChance.SequenceEqual(new[] { 0.3f, 0.2f, 0f }),
            "The mistake rates can be tuned.");
        foreach (var bad in new[] { "{ \"aimMistakeChance\": [0.3, 0.2] }", "{ \"aimMistakeChance\": [2, 0, 0] }",
                     "{ \"aimMistakeMargin\": 0 }" })
        {
            bool refused = false;
            try { BotSettings.Parse(bad); }
            catch (Newtonsoft.Json.JsonException) { refused = true; }
            That(refused, $"Invalid tuning is refused: {bad}");
        }
    }
}
