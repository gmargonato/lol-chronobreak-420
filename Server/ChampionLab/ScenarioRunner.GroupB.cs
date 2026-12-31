using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.Scripting.CSharp;
using Chronobreak.GameServer.Scripting.CSharp.Converted;
using GameServerCore.Enums;

namespace ChampionLab;

internal static partial class ScenarioRunner
{
    // ---- GROUP B: Champion Intent (S10 - S15b) ----

    // S10: Gap-closer safety (Aatrox Q)
    // Variant A: Low HP or enemy under turret -> never leaps blindly into death.
    // Variant B: Healthy Aatrox vs open-field valid target -> casts AatroxQ cleanly.
    private static (bool, string) RunS10(string content, char part)
    {
        // Variant A: Aatrox at 22% HP near enemy under enemy turret -> must NOT cast Q.
        if (part == 'A')
        {
            var wA = Boot(content, [
                new("Aatrox", "BLUE", "TOP", IsBot: true, Level: 6, Pos: new Vector2(2200, 11800), HpRatio: 0.22f),
                new("Maokai", "RED", "TOP", IsBot: false, Level: 6, Pos: new Vector2(2500, 12100), HpRatio: 0.80f),
            ]);
            var redTop = LaneTurret.GetTurret(TeamId.TEAM_CHAOS, Lane.LANE_L, 3)!;
            wA.Champ("Maokai").TeleportTo(redTop.Position + new Vector2(-200, 0));
            wA.Champ("Aatrox").TeleportTo(redTop.Position + new Vector2(-650, 0));
            wA.StepSeconds(4f);
            bool leapedDangerously = wA.Casts.Any(c => c.Model == "Aatrox" && c.Slot == 0);
            Console.WriteLine($"  Variant A (low HP / turret): leapedDangerously={leapedDangerously}");
            return (!leapedDangerously, $"leapedDangerously={leapedDangerously}");
        }

        // Variant B: Healthy Aatrox vs open-field enemy in a real fight -> SHOULD cast AatroxQ.
        var mid = new Vector2(7400, 7400);
        var wB = Boot(content, [
            new("Aatrox", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid, HpRatio: 1.0f),
            new("Maokai", "RED", "MID", IsBot: false, Level: 6, Pos: mid + new Vector2(320, 320), HpRatio: 0.40f),
        ]);
        var aatroxB = wB.Champ("Aatrox");
        wB.StepSeconds(6f);
        wB.PrintCasts("Aatrox");
        bool leapedOpen = wB.Casts.Any(c => c.Model == "Aatrox" && c.Slot == 0);
        Console.WriteLine($"  Variant B (open field): leapedOpen={leapedOpen}, aatroxPos=({aatroxB.Position.X:0},{aatroxB.Position.Y:0})");
        return (leapedOpen, $"leapedOpen={leapedOpen}");
    }

    // S11: Reserve escape (Fizz E)
    // Variant A: Light trade vs full-HP enemy -> holds E (does not spend E in light trade).
    // Variant B: Taking burst from enemy -> uses E as defensive escape-dash OR finishes lethal target.
    private static (bool, string) RunS11(string content, char part)
    {
        var mid = new Vector2(7400, 7400);
        // Variant A: Fizz vs healthy full-HP Malphite (light trade) -> should hold E.
        if (part == 'A')
        {
            var wA = Boot(content, [
                new("Fizz", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid, HpRatio: 1.0f),
                new("Malphite", "RED", "MID", IsBot: false, Level: 6, Pos: mid + new Vector2(450, 450), HpRatio: 1.0f),
            ]);
            wA.StepSeconds(4f);
            wA.PrintCasts("Fizz");
            bool wastedEInLightTrade = wA.Casts.Any(c => c.Model == "Fizz" && c.Slot == 2 && c.Reason == "offense");
            Console.WriteLine($"  Variant A (light trade vs 100% HP): wastedEInLightTrade={wastedEInLightTrade}");
            return (!wastedEInLightTrade, $"wastedEInLightTrade={wastedEInLightTrade}");
        }

        // Variant B: Fizz takes sudden heavy burst from Annie -> uses E defensively (escape-dash)!
        var wB = Boot(content, [
            new("Fizz", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid, HpRatio: 1.0f),
            new("Annie", "RED", "MID", IsBot: true, Level: 11, Pos: mid + new Vector2(320, 320)),
        ]);
        var fizzB = wB.Champ("Fizz");
        var annieB = wB.Champ("Annie");
        wB.StepSeconds(0.8f);
        fizzB.TakeDamage(annieB, fizzB.Stats.HealthPoints.Total * 0.35f, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, false);
        wB.StepSeconds(3f);
        wB.PrintCasts("Fizz");
        bool usedEDefensively = wB.Casts.Any(c => c.Model == "Fizz" && c.Slot == 2 && c.Reason == "defence");
        Console.WriteLine($"  Variant B (burst defence): usedEDefensively={usedEDefensively}");
        return (usedEDefensively, $"usedEDefensively={usedEDefensively}");
    }

    // S12: Multi-choice card (Twisted Fate W)
    // Sub-cases: (a) fight -> Gold, (b) multi-minion wave -> Red, (c) low mana -> Blue.
    private static (bool, string) RunS12(string content, char part)
    {
        var mid = new Vector2(7400, 7400);
        // (a) Fight -> Gold card
        if (part == 'A')
        {
            var wA = Boot(content, [
                new("TwistedFate", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid, ManaRatio: 0.90f),
                new("Lux", "RED", "MID", IsBot: false, Level: 6, Pos: mid + new Vector2(400, 400), HpRatio: 0.65f),
            ]);
            var tfA = wA.Champ("TwistedFate");
            bool gotGold = false;
            wA.StepSeconds(4f, _ =>
            {
                if (tfA.Spells[1]?.SpellName == "GoldCardLock" || tfA.GetBuffsWithName("GoldCardPreAttack").Count > 0) gotGold = true;
            });
            Console.WriteLine($"  (a) Fight: gotGold={gotGold}, W={tfA.Spells[1]?.SpellName}");
            return (gotGold, $"Gold={gotGold}");
        }

        if (part == 'B')
        {
            // (b) Multi-minion wave (no enemy champ) -> Red card
            var wB = Boot(content, [
                new("TwistedFate", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid, ManaRatio: 0.90f),
            ]);
            var tfB = wB.Champ("TwistedFate");
            wB.SpawnWave(TeamId.TEAM_CHAOS, Lane.LANE_C, mid + new Vector2(300, 300), melee: 3, ranged: 3);
            bool gotRed = false;
            // Only a card locked in play counts.
            wB.StepSeconds(12f, _ =>
            {
                if (tfB.Spells[1]?.SpellName == "RedCardLock" || tfB.GetBuffsWithName("RedCardPreAttack").Count > 0) gotRed = true;
            });
            Console.WriteLine($"  (b) Wave clear: gotRed={gotRed}, W={tfB.Spells[1]?.SpellName}");
            return (gotRed, $"Red={gotRed}");
        }

        // (c) Low mana (<30%) -> Blue card
        var wC = Boot(content, [
            new("TwistedFate", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid, ManaRatio: 0.20f),
            new("Lux", "RED", "MID", IsBot: false, Level: 6, Pos: mid + new Vector2(400, 400)),
        ]);
        var tfC = wC.Champ("TwistedFate");
        bool gotBlue = false;
        wC.StepSeconds(12f, _ =>
        {
            if (tfC.Spells[1]?.SpellName == "BlueCardLock" || tfC.GetBuffsWithName("BlueCardPreAttack").Count > 0) gotBlue = true;
        });
        Console.WriteLine($"  (c) Low mana: gotBlue={gotBlue}, W={tfC.Spells[1]?.SpellName}");

        return (gotBlue, $"Blue={gotBlue}");
    }

    // S13: Two-phase ult (TF R1/R2)
    // (a) Taking burst (no roam) -> R1 NEVER spent as defence.
    // (b) Low-HP side-lane pick opportunity -> casts Destiny (macro) -> casts Gate (macro).
    private static (bool, string) RunS13(string content, char part)
    {
        var mid = new Vector2(7400, 7400);
        var botLane = new Vector2(10600, 2600);
        // (a) Burst in mid -> Destiny never cast as defence
        if (part == 'A')
        {
            var wA = Boot(content, [
                new("TwistedFate", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid),
                new("Annie", "RED", "MID", IsBot: true, Level: 11, Pos: mid + new Vector2(300, 300)),
            ]);
            var tfA = wA.Champ("TwistedFate");
            var annieA = wA.Champ("Annie");
            wA.StepSeconds(0.5f);
            tfA.TakeDamage(annieA, tfA.Stats.HealthPoints.Total * 0.35f, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, false);
            wA.StepSeconds(3f);
            bool r1AsDefence = wA.Casts.Any(c => c.Model == "TwistedFate" && c.Slot == 3 && c.Reason == "defence");
            Console.WriteLine($"  (a) Burst defence: r1AsDefence={r1AsDefence}");
            return (!r1AsDefence, $"r1AsDefence={r1AsDefence}");
        }

        // (b) Pick opportunity in bot lane (~4800u away, enemy ADC 35% HP, allied ADC near)
        var wB = Boot(content, [
            new("TwistedFate", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid, HpRatio: 1.0f),
            new("Caitlyn", "BLUE", "ADC", IsBot: true, Level: 6, Pos: botLane + new Vector2(-350, 0)),
            new("MissFortune", "RED", "ADC", IsBot: false, Level: 6, Pos: botLane, HpRatio: 0.35f),
        ]);
        var tfB = wB.Champ("TwistedFate");
        float startDistToBot = Vector2.Distance(tfB.Position, botLane);
        wB.StepSeconds(6f);
        wB.PrintCasts("TwistedFate");
        float endDistToBot = Vector2.Distance(tfB.Position, botLane);
        bool castDestiny = wB.Casts.Any(c => c.Model == "TwistedFate" && c.Spell == "Destiny" && c.Reason == "macro");
        bool castGate = wB.Casts.Any(c => c.Model == "TwistedFate" && c.Spell == "Gate" && c.Reason == "macro");
        Console.WriteLine($"  (b) Roam pick: castDestiny={castDestiny}, castGate={castGate}, distToBot={startDistToBot:0}->{endDistToBot:0}");
        return (castDestiny && castGate, $"destiny={castDestiny}, gate={castGate}, dist={startDistToBot:0}->{endDistToBot:0}");
    }

    // S14: Positive regression (Lee Sin) -- Q1->Q2 rate, skirmish survival & damage.
    private static (bool, string) RunS14(string content)
    {
        var mid = new Vector2(7400, 7400);
        var w = Boot(content, [
            new("LeeSin", "BLUE", "JUNGLE", IsBot: true, Level: 6, Pos: mid, HpRatio: 1.0f),
            new("Rammus", "RED", "JUNGLE", IsBot: true, Level: 6, Pos: mid + new Vector2(220, 100), HpRatio: 0.90f),
        ]);
        var lee = w.Champ("LeeSin");
        var rammus = w.Champ("Rammus");
        float startHp = rammus.Stats.CurrentHealth;
        bool enemyDied = false;
        w.StepSeconds(8f, _ => { if (rammus.Stats.IsDead) enemyDied = true; });
        w.PrintCasts("LeeSin");
        bool q1 = w.Casts.Any(c => c.Model == "LeeSin" && c.Spell == "BlindMonkQOne");
        bool q2 = w.Casts.Any(c => c.Model == "LeeSin" && c.Spell == "BlindMonkQTwo");
        Console.WriteLine($"  LeeSin hp={lee.Stats.CurrentHealth:0}/{lee.Stats.HealthPoints.Total:0}, dead={lee.Stats.IsDead}, Rammus hp={rammus.Stats.CurrentHealth:0}/{startHp:0} died={enemyDied}");
        bool ok = !lee.Stats.IsDead && q1 && q2 && (enemyDied || rammus.Stats.CurrentHealth < startHp * 0.65f);
        return (ok, $"leeDead={lee.Stats.IsDead}, q1={q1}, q2={q2}, rammusHp={rammus.Stats.CurrentHealth:0}/{startHp:0}");
    }

    // S15: Missing / throwing guide fallback -- Champion with no guide + dummy spell throwing exception.
    private sealed class ThrowingSpellScript : CSpellScript
    {
        public override BotIntent BotIntent => throw new InvalidOperationException("intentional test throw");
        public override bool? BotWantsCast(AttackableUnit target) => throw new InvalidOperationException("intentional test throw");
        public override bool? BotWantsRecast(AttackableUnit? target) => throw new InvalidOperationException("intentional test throw");
        public override float? BotDamage(AttackableUnit target) => throw new InvalidOperationException("intentional test throw");
        public override bool BotUsesRecast => throw new InvalidOperationException("intentional test throw");
    }

    private static (bool, string) RunS15(string content)
    {
        var mid = new Vector2(7400, 7400);
        var w = Boot(content, [
            new("Annie", "BLUE", "MID", IsBot: true, Level: 6, Pos: mid),
            new("Lux", "RED", "MID", IsBot: false, Level: 6, Pos: mid + new Vector2(450, 450)),
        ]);
        var annie = w.Champ("Annie");
        var lux = w.Champ("Lux");
        var spell = annie.Spells[0]!;
        var origScript = spell.Script;
        var throwing = new ThrowingSpellScript();
        // Inject throwing script into spell to verify every Safe* wrapper catches & falls back cleanly
        spell.Script = throwing;
        try
        {
            var intent = GenericBot.SafeIntent(spell);
            var wants = GenericBot.SafeWantsCast(spell, lux);
            var recast = GenericBot.SafeWantsRecast(spell, lux);
            var dmg = GenericBot.SafeDamage(spell, lux);
            var usesRecast = GenericBot.SafeUsesRecast(spell);
            // Also step live AI ticks with the throwing script installed!
            w.StepSeconds(3f);
            bool ok = intent == BotIntent.None && wants == null && recast == null && dmg == null && usesRecast;
            return (ok, $"survived throwing guide cleanly (intent={intent}, wants={wants}, recast={recast}, dmg={dmg}, usesRecast={usesRecast})");
        }
        finally
        {
            spell.Script = origScript;
        }
    }

    // S15b: Build fallback sanity (B9) -- AP mage without recommended JSON gets AP items, NOT pure AD.
    private static (bool, string) RunS15b(string content)
    {
        var w = Boot(content, [
            new("Lux", "BLUE", "MID", IsBot: true, Level: 1),
            new("Malphite", "BLUE", "TOP", IsBot: true, Level: 1),
            new("Janna", "BLUE", "SUP", IsBot: true, Level: 1),
        ]);
        var luxItems = w.BotOf(w.Champ("Lux")).FallbackBuildOrder();
        var malphItems = w.BotOf(w.Champ("Malphite")).FallbackBuildOrder();
        var jannaItems = w.BotOf(w.Champ("Janna")).FallbackBuildOrder();
        Console.WriteLine($"  Fallback builds: Lux=[{string.Join(",", luxItems)}], Malphite=[{string.Join(",", malphItems)}], Janna=[{string.Join(",", jannaItems)}]");
        bool ok = !luxItems.Contains(1055) && !luxItems.Contains(3071) && luxItems.Contains(1056)
            && malphItems.Contains(1054) && jannaItems.Any(i => i is 3301 or 3302 or 3303);
        return (ok, $"LuxAP={!luxItems.Contains(1055)}, MalphTank={malphItems.Contains(1054)}, JannaSup={jannaItems.Any(i => i is 3301 or 3302 or 3303)}");
    }
}
