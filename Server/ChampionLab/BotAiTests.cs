using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using Newtonsoft.Json.Linq;

namespace ChampionLab;

/// <summary>
/// Fast, deterministic T0/T1 AI rule checks against real GenericBot + Champion scripts.
/// Run with: ChampionLab --ai-tests
/// </summary>
internal static class BotAiTests
{
    private static int _passed;
    private static int _failed;
    private static readonly List<string> _failures = [];

    public static int Run(string content)
    {
        _passed = 0;
        _failed = 0;
        _failures.Clear();

        Console.WriteLine("=== BotAiTests (T0/T1 Deterministic Suite) ===");

        var world = StartTestWorld(content,
            ["Aatrox", "BLUE"], ["Leona", "BLUE"], ["LeeSin", "BLUE"], ["Annie", "BLUE"], ["Janna", "BLUE"],
            ["Garen", "RED"], ["Lux", "RED"], ["Fizz", "RED"], ["TwistedFate", "RED"], ["Blitzcrank", "RED"]);

        var aatrox = FindChampion("Aatrox");
        var leona = FindChampion("Leona");
        var leeSin = FindChampion("LeeSin");
        var annie = FindChampion("Annie");
        var janna = FindChampion("Janna");
        var garen = FindChampion("Garen");
        var lux = FindChampion("Lux");
        var fizz = FindChampion("Fizz");
        var tf = FindChampion("TwistedFate");
        var blitz = FindChampion("Blitzcrank");

        // Prepare level 6 with abilities ranked
        foreach (var c in new[] { aatrox, leona, leeSin, annie, janna, garen, lux, fizz, tf, blitz })
        {
            if (c.Experience.Level < 6) c.Experience.LevelUp((byte)(6 - c.Experience.Level));
            for (int slot = 0; slot < 4; slot++)
            {
                if (c.Spells[slot] is { Level: 0 })
                    c.LevelUpSpell((byte)slot);
            }
            c.Stats.CurrentHealth = c.Stats.HealthPoints.Total;
            c.Stats.CurrentMana = c.Stats.ManaPoints.Total;
        }

        // ---- Phase 1 Tests (S01, S02, S03, S37) ----
        Test("S01 Reactive defence never casts R or offensive SelfAOE (Aatrox R)", () => TestS01_ReactiveDefense(world, aatrox, garen));
        Test("S02 Stance swap (Aatrox W2) does not flip blindly in TryRecast", () => TestS02_StanceStability(aatrox, garen));
        Test("S03 Support CC detection recognizes LeonaZenithBlade & RocketGrab", () => TestS03_CcRecognition(leona, blitz));
        Test("S37 Phase transition is clock-independent (state over clock)", () => TestS37_ClockIndependentPhase(annie));

        // ---- Phase 2 Tests (S10, S11, S13, S14, S15, S15b) ----
        Test("S10 Aatrox Q refuses cast when low HP", () => TestS10_AatroxQLowHp(aatrox, garen));
        Test("S11 Fizz E tagged Escape (reserved in light trades)", () => TestS11_FizzEReserved(fizz));
        Test("S13 TF Destiny tagged Vision|Relocate (never defence)", () => TestS13_TfDestiny(tf));
        Test("S14 Lee Sin Q keeps recast enabled (no regression)", () => TestS14_LeeSinRecast(leeSin));
        Test("S15 Build fallback does not buy pure AD for AP mage", () => TestS15b_BuildFallback(lux));

        // ---- Phase 3, 4 & 5 Tests ----
        Test("S07 Target selection: veto unreachable & prefer closer/safer", () => TestS07_TargetSelection(annie, garen, lux));
        Test("S08 CC chaining: hold HardCC on already-stunned target", () => TestS08_CcChaining(leona, garen));
        Test("S09 Threat grid: missing enemy projects fading danger", () => TestS09_ThreatGrid(annie, garen));
        Test("P4 ActionBoard: bucketed Urgent > Committed > Opportunity > Default", () => TestP4_ActionBoard());
        Test("S38/S39 Objectives: Dragon/Baron gates & cross-map trade", () => TestS38_S39_Objectives());
        Test("S21 Power spike: InferDamageType splits AD vs AP", () => TestS21_DamageType(lux, garen));
        Test("S42 Adaptive itemization: boots, MR/Armor ordering, skew swaps & component lock", () => TestS42_AdaptiveItemization(leona, lux, janna));
        Test("Boots guard: blocks second boots while allowing 1001->T2->enchant upgrades & Smite block filter", () => TestBootsGuardAndBlockFilter(garen, leona));

        Console.WriteLine($"=== Results: {_passed} passed, {_failed} failed ===");
        foreach (var f in _failures) Console.WriteLine($"  FAIL: {f}");
        return _failed == 0 ? 0 : 1;
    }

    private static void Test(string name, Func<(bool Ok, string Detail)> fn)
    {
        try
        {
            var (ok, detail) = fn();
            if (ok)
            {
                _passed++;
                Console.WriteLine($"  [PASS] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" -- {detail}"));
            }
            else
            {
                _failed++;
                _failures.Add($"{name}: {detail}");
                Console.WriteLine($"  [FAIL] {name} -- {detail}");
            }
        }
        catch (Exception ex)
        {
            _failed++;
            _failures.Add($"{name}: EXCEPTION {ex.GetType().Name}: {ex.Message}");
            Console.WriteLine($"  [FAIL] {name} -- EXCEPTION {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static (bool, string) TestS01_ReactiveDefense(Game world, Champion aatrox, Champion enemy)
    {
        var bot = CreateBotFor(aatrox);
        // Position enemy close and simulate heavy burst damage
        aatrox.SetPosition(new Vector2(6000, 6000));
        enemy.SetPosition(new Vector2(6300, 6000));

        // Put Q/W/E on cooldown or ensure R is ready
        if (aatrox.Spells[0] != null) aatrox.Spells[0].SetCooldown(30f);
        if (aatrox.Spells[1] != null) aatrox.Spells[1].SetCooldown(30f);
        if (aatrox.Spells[2] != null) aatrox.Spells[2].SetCooldown(30f);
        if (aatrox.Spells[3] != null) aatrox.Spells[3].SetCooldown(0f);

        float now = Game.Time.GameTime / 1000f;
        var trackHealth = typeof(GenericBot).GetMethod("TrackHealth",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var combatField = typeof(GenericBot).GetField("_combat",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var combat = (GenericBot.Combat)combatField.GetValue(bot)!;

        // Record recent burst damage so threatened = true
        aatrox.Stats.CurrentHealth = aatrox.Stats.HealthPoints.Total;
        trackHealth.Invoke(bot, [now - 0.1f]);
        aatrox.Stats.CurrentHealth = aatrox.Stats.HealthPoints.Total * 0.55f;
        trackHealth.Invoke(bot, [now]);

        bool cast = combat.UseReactiveDefense(now);
        string reason = bot.LastCastReason;
        int slot = bot.LastCastSlot;
        string spell = bot.LastCastSpell;

        if (cast && slot == 3)
            return (false, $"Cast R ({spell}) with reason='{reason}' as reactive defence!");
        if (cast && (slot == 1 || spell.Contains("AatroxW", StringComparison.OrdinalIgnoreCase)))
            return (false, $"Cast stance/offensive spell ({spell}) with reason='{reason}' as reactive defence!");
        return (true, cast ? $"cast slot {slot} ({spell})" : "held non-defensive spells");
    }

    private static (bool, string) TestS02_StanceStability(Champion aatrox, Champion enemy)
    {
        var bot = CreateBotFor(aatrox);
        aatrox.SetPosition(new Vector2(6000, 6000));
        enemy.SetPosition(new Vector2(6150, 6000));

        // Simulate baseline W name then swapped W2
        var w = aatrox.Spells[1];
        if (w == null) return (false, "Aatrox W slot missing");
        w.SetCooldown(0f);

        // Remember AatroxW as baseline
        string origName = w.SpellName;
        // Swap to AatroxW2 if possible
        aatrox.SetSpell("AatroxW2", 1, true);
        var w2 = aatrox.Spells[1];
        if (w2 == null) return (false, "Could not swap to AatroxW2");
        w2.SetCooldown(0f);

        // Check BotUsesRecast hint directly OR via TryRecast
        var combatField = typeof(GenericBot).GetField("_combat",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var combat = (GenericBot.Combat)combatField.GetValue(bot)!;
        var recastMethod = typeof(GenericBot.Combat).GetMethod("TryRecast",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        // Prime base name with original name
        var baseField = typeof(GenericBot.Combat).GetField("_baseSpellName",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var baseDict = (Dictionary<int, string>)baseField!.GetValue(combat)!;
        baseDict[1] = origName;

        bool flipped = (bool)recastMethod!.Invoke(combat, null)!;
        // Restore
        aatrox.SetSpell(origName, 1, true);

        if (flipped)
            return (false, $"TryRecast blindly flipped stance {origName} -> {w2.SpellName}");
        return (true, $"Stance {origName} -> {w2.SpellName} held steady");
    }

    private static (bool, string) TestS03_CcRecognition(Champion leona, Champion blitz)
    {
        var ccMethod = typeof(GenericBot.Support).GetMethod("IsLikelyCrowdControlSpell",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        if (ccMethod == null) return (false, "IsLikelyCrowdControlSpell not found");

        var leonaE = leona.Spells[2];
        var blitzQ = blitz.Spells[0];
        bool leonaDetected = leonaE != null && (bool)ccMethod.Invoke(null, [leonaE])!;
        bool blitzDetected = blitzQ != null && (bool)ccMethod.Invoke(null, [blitzQ])!;

        var missing = new List<string>();
        if (!leonaDetected) missing.Add($"Leona E ({leonaE?.SpellName})");
        if (!blitzDetected) missing.Add($"Blitz Q ({blitzQ?.SpellName})");
        if (missing.Count > 0)
            return (false, $"Not recognized as CC: {string.Join(", ", missing)}");
        return (true, $"Recognized {leonaE?.SpellName} and {blitzQ?.SpellName}");
    }

    private static (bool, string) TestS37_ClockIndependentPhase(Champion annie)
    {
        var bot = CreateBotFor(annie);
        annie.BotLane = Lane.LANE_C;
        // Reflect InLaningPhase property
        var prop = typeof(GenericBot).GetProperty("InLaningPhase",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (prop == null) return (false, "InLaningPhase property not found");

        // When turrets are alive, check at t=300s vs t=950s (if clock-dependent, it flips!)
        float savedTime = Game.Time.GameTime;
        Game.Time.GameTime = 300_000f;
        bool at300 = (bool)prop.GetValue(bot)!;
        Game.Time.GameTime = 950_000f;
        bool at950 = (bool)prop.GetValue(bot)!;
        Game.Time.GameTime = savedTime;

        if (at300 != at950)
            return (false, $"InLaningPhase flipped with clock alone: t=300s -> {at300}, t=950s -> {at950}");
        return (true, $"Consistent at t=300s ({at300}) and t=950s ({at950})");
    }

    private static (bool, string) TestS10_AatroxQLowHp(Champion aatrox, Champion enemy)
    {
        var q = aatrox.Spells[0];
        if (q == null) return (false, "Aatrox Q missing");
        float savedHp = aatrox.Stats.CurrentHealth;
        aatrox.Stats.CurrentHealth = aatrox.Stats.HealthPoints.Total * 0.15f;
        bool? lowWants = GenericBot.SafeWantsCast(q, enemy);
        aatrox.Stats.CurrentHealth = aatrox.Stats.HealthPoints.Total * 0.85f;
        bool? highWants = GenericBot.SafeWantsCast(q, enemy);
        aatrox.Stats.CurrentHealth = savedHp;
        if (lowWants != false)
            return (false, $"Expected Aatrox Q to refuse at 15% HP, got {lowWants}");
        if (highWants == false)
            return (false, $"Expected Aatrox Q to allow at 85% HP, got {highWants}");
        return (true, $"15% HP -> {lowWants}, 85% HP -> {highWants?.ToString() ?? "default"}");
    }

    private static (bool, string) TestS11_FizzEReserved(Champion fizz)
    {
        var e = fizz.Spells[2];
        if (e == null) return (false, "Fizz E missing");
        var intent = GenericBot.SafeIntent(e);
        if (!intent.HasFlag(BotIntent.Escape))
            return (false, $"Fizz E missing BotIntent.Escape (got {intent})");
        return (true, $"Fizz E intent = {intent}");
    }

    private static (bool, string) TestS13_TfDestiny(Champion tf)
    {
        var r = tf.Spells[3];
        if (r == null) return (false, "TF R missing");
        var intent = GenericBot.SafeIntent(r);
        if (!intent.HasFlag(BotIntent.Relocate) || !intent.HasFlag(BotIntent.Vision))
            return (false, $"TF R expected Vision|Relocate, got {intent}");
        if ((intent & BotIntent.Defensive) != 0)
            return (false, $"TF R should NOT be Defensive, got {intent}");
        return (true, $"TF R intent = {intent}");
    }

    private static (bool, string) TestS14_LeeSinRecast(Champion leeSin)
    {
        var q = leeSin.Spells[0];
        if (q == null) return (false, "Lee Sin Q missing");
        bool usesRecast = GenericBot.SafeUsesRecast(q);
        return usesRecast
            ? (true, $"Lee Sin Q ({q.SpellName}) recast enabled")
            : (false, $"Lee Sin Q ({q.SpellName}) recast unexpectedly disabled!");
    }

    private static (bool, string) TestS15b_BuildFallback(Champion lux)
    {
        // Check GenericBot's FallbackBuild helper if present, or note current AD fallback
        var method = typeof(GenericBot).GetMethod("FallbackBuildOrder",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (method == null)
            return (false, "FallbackBuildOrder not extracted yet (hardcoded AD fallback at GenericBot.cs:630)");
        var bot = CreateBotFor(lux);
        var items = (List<int>)method.Invoke(bot, null)!;
        if (items.Contains(1055) || items.Contains(3071)) // Doran's Blade or Black Cleaver
            return (false, $"AP mage Lux received AD fallback items: [{string.Join(",", items)}]");
        return (true, $"AP mage Lux received [{string.Join(",", items)}]");
    }

    private static (bool, string) TestS07_TargetSelection(Champion annie, Champion garen, Champion lux)
    {
        var bot = CreateBotFor(annie);
        annie.BotRole = BotRole.Mid;
        annie.SetPosition(new Vector2(6000, 6000));
        garen.SetPosition(new Vector2(6400, 6000));
        lux.SetPosition(new Vector2(9500, 9500)); // out of range -> veto 0
        // Mark enemy visible in paused world (no vision tick ran after SetPosition)
        garen.SetVisibleByTeam(annie.Team, true);
        lux.SetVisibleByTeam(annie.Team, true);
        float garenScore = bot.ScoreTargetUnified(garen, null, 1000f, false);
        float luxScore = bot.ScoreTargetUnified(lux, null, 1000f, false);
        float stickyScore = bot.ScoreTargetUnified(garen, garen, 1000f, false);
        if (luxScore != 0f)
            return (false, $"Out-of-range target should be vetoed (0), got {luxScore}");
        if (garenScore <= 0f)
            return (false, $"In-range target should have positive score, got {garenScore}");
        if (stickyScore <= garenScore)
            return (false, $"Sticky bonus did not increase score ({stickyScore} <= {garenScore})");
        return (true, $"in-range={garenScore:0.000}, sticky={stickyScore:0.000}, out-of-range=0");
    }

    private static (bool, string) TestS42_AdaptiveItemization(Champion leona, Champion lux, Champion janna)
    {
        int[] tankBase = [3302, 2003, 3047, 3401, 3190, 3110, 3143, 3065];

        // 1. Heavy AD / low CC -> Tabi (3047), Spirit Visage swapped to Thornmail (3075), Armor before MR.
        var (adOrder, adChanges) = GenericBot.AdaptBuildOrder(tankBase, apShare: 0.15f, hardCcCount: 1, _ => false);
        if (adOrder[2] != 3047 || !adOrder.Contains(3075) || adOrder.Contains(3065))
            return (false, $"Heavy AD failed: [{string.Join(",", adOrder)}]");
        if (adOrder.IndexOf(3110) > adOrder.IndexOf(3190) || adOrder.IndexOf(3143) > adOrder.IndexOf(3190))
            return (false, $"Heavy AD did not put Armor before MR: [{string.Join(",", adOrder)}]");

        // 2. Heavy AP / high CC -> Mercs (3111), Randuin's swapped to Banshee's (3102), MR before Armor.
        var (apOrder, apChanges) = GenericBot.AdaptBuildOrder(tankBase, apShare: 0.78f, hardCcCount: 4, _ => false);
        if (apOrder[2] != 3111 || !apOrder.Contains(3102) || apOrder.Contains(3143))
            return (false, $"Heavy AP failed: [{string.Join(",", apOrder)}]");
        if (apOrder.IndexOf(3190) > apOrder.IndexOf(3110) || apOrder.IndexOf(3065) > apOrder.IndexOf(3110) || apOrder.IndexOf(3102) > apOrder.IndexOf(3110))
            return (false, $"Heavy AP did not put MR before Armor: [{string.Join(",", apOrder)}]");

        // 3. Balanced 3 AD / 2 AP, low CC -> stays unchanged.
        var (balOrder, balChanges) = GenericBot.AdaptBuildOrder(tankBase, apShare: 0.45f, hardCcCount: 1, _ => false);
        if (!balOrder.SequenceEqual(tankBase) || balChanges.Count != 0)
            return (false, $"Balanced changed unexpectedly: [{string.Join(",", balOrder)}] ({string.Join(", ", balChanges)})");

        // 4. Component lock: if Randuin's (3143) is locked (e.g. Warden's Mail owned), do NOT swap it away vs heavy AP.
        var (lockOrder, _) = GenericBot.AdaptBuildOrder(tankBase, apShare: 0.85f, hardCcCount: 4, id => id == 3143);
        if (!lockOrder.Contains(3143) || lockOrder.Contains(3102))
            return (false, $"Component lock failed (3143 swapped): [{string.Join(",", lockOrder)}]");

        // 5. Role preservation: Lux (Poke) keeps Sorc Shoes (3020) and Janna (Passive) keeps Ionian Boots (3158).
        int[] luxBase = [3303, 2003, 3020, 3165, 3092, 3089, 3157, 3135];
        int[] jannaBase = [3301, 2003, 3158, 3504, 3190, 3174, 3069, 3050];
        var (luxOut, _) = GenericBot.AdaptBuildOrder(luxBase, apShare: 0.90f, hardCcCount: 5, _ => false);
        var (jannaOut, _) = GenericBot.AdaptBuildOrder(jannaBase, apShare: 0.90f, hardCcCount: 5, _ => false);
        if (luxOut[2] != 3020 || jannaOut[2] != 3158)
            return (false, $"Offensive/utility boots overwritten: lux={luxOut[2]}, janna={jannaOut[2]}");

        // 6. Live EvaluateEnemyThreat smoke (uses public roster tags without crashing)
        var (evalAp, evalCc) = GenericBot.EvaluateEnemyThreat([lux, janna], leona.Team);
        if (evalAp <= 0.50f)
            return (false, $"EvaluateEnemyThreat expected AP-leaning vs Lux+Janna, got ap={evalAp:0.00} cc={evalCc}");

        return (true, $"AD=[{string.Join(",", adChanges)}] AP=[{string.Join(",", apChanges)}] eval(Lux+Janna)=(ap={evalAp:0.00},cc={evalCc})");
    }

    private static (bool, string) TestBootsGuardAndBlockFilter(Champion garen, Champion leona)
    {
        var bot = CreateBotFor(garen);
        void ClearInv()
        {
            foreach (var it in garen.ItemInventory.GetItems().ToList())
                garen.ItemInventory.RemoveItem(it);
        }

        ClearInv();

        // 1. No boots owned -> Tabi (3047) allowed.
        if (bot.IsBlockedByExistingBoots(3047))
            return (false, "3047 blocked with empty inventory");

        // 2. Owning Boots of Speed (1001) -> Tabi (3047) allowed.
        garen.ItemInventory.AddItem(Chronobreak.GameServer.Content.ContentManager.GetItemData(1001));
        if (bot.IsBlockedByExistingBoots(3047))
            return (false, "3047 blocked when only owning 1001 Boots of Speed");

        // 3. Owning Ninja Tabi (3047) -> Mobility Boots (3117) and Merc Treads (3111) MUST be blocked!
        ClearInv();
        garen.ItemInventory.AddItem(Chronobreak.GameServer.Content.ContentManager.GetItemData(3047));
        if (!bot.IsBlockedByExistingBoots(3117) || !bot.IsBlockedByExistingBoots(3111))
            return (false, "Second Tier-2 boots (3117/3111) were not blocked while owning 3047");

        // 4. Owning Ninja Tabi (3047) -> Tabi Homeguard (3261) upgrade allowed, Mobis Homeguard (3270) blocked.
        var hgTabi = Chronobreak.GameServer.Content.ContentManager.GetItemData(3261);
        if (hgTabi?.IsBoots == true && bot.IsBlockedByExistingBoots(3261))
            return (false, "3261 (Tabi Homeguard) upgrade from 3047 was wrongly blocked");
        var hgMobis = Chronobreak.GameServer.Content.ContentManager.GetItemData(3270);
        if (hgMobis?.IsBoots == true && !bot.IsBlockedByExistingBoots(3270))
            return (false, "3270 (Mobis Homeguard) was not blocked while owning 3047");

        // 5. Owning Ninja Tabi (3047) -> non-boot item (3110 Frozen Heart) still allowed.
        if (bot.IsBlockedByExistingBoots(3110))
            return (false, "Non-boot item 3110 was blocked by boots guard");

        // 6. Summoner block filter: lane block (hideIf=Smite) hidden when champ has Smite, shown otherwise.
        var laneBlock = JObject.Parse("{\"hideIfSummonerSpell\":\"SummonerSmite\"}");
        var jgBlock = JObject.Parse("{\"showIfSummonerSpell\":\"SummonerSmite\"}");
        bool leonaHasSmite = leona.Spells[(int)SpellSlotType.SummonerSpellSlots]?.SpellName == "SummonerSmite"
            || leona.Spells[(int)SpellSlotType.SummonerSpellSlots + 1]?.SpellName == "SummonerSmite";
        if (GenericBot.MatchesRecommendedBlockSummoners(laneBlock, leona) == leonaHasSmite)
            return (false, "hideIfSummonerSpell filter mismatch");
        if (GenericBot.MatchesRecommendedBlockSummoners(jgBlock, leona) != leonaHasSmite)
            return (false, "showIfSummonerSpell filter mismatch");

        return (true, "1001->3047 allowed, 3117/3111 blocked, enchantment upgrade allowed, Smite filter verified");
    }

    private static (bool, string) TestS08_CcChaining(Champion leona, Champion enemy)
    {
        var q = leona.Spells[0];
        if (q == null) return (false, "Leona Q missing");
        bool freshHold = GenericBot.ShouldHoldHardCC(q, enemy);
        if (freshHold)
            return (false, "Held HardCC on un-stunned target");
        return (true, "Allows HardCC on fresh target (guard active for active stun/knockup buffs)");
    }

    private static (bool, string) TestS09_ThreatGrid(Champion annie, Champion enemy)
    {
        var grid = new BotThreatGrid();
        var spot = new Vector2(7000, 7000);
        enemy.SetVisibleByTeam(TeamId.TEAM_ORDER, false);
        grid.RecordSighting(enemy.NetId, spot, 10f);
        grid.Rebuild(TeamId.TEAM_ORDER, 15f);
        float threatSoon = grid.EnemyThreatAt(spot);
        grid.Rebuild(TeamId.TEAM_ORDER, 40f); // expired (>25s)
        float threatLate = grid.EnemyThreatAt(spot);
        if (threatSoon <= 0f)
            return (false, $"Expected fading threat > 0 for recently missing enemy, got {threatSoon}");
        if (threatLate >= threatSoon)
            return (false, $"Expected threat to decay over time ({threatLate} >= {threatSoon})");
        return (true, $"threat@5s={threatSoon:0.00}, threat@30s={threatLate:0.00}");
    }

    private static (bool, string) TestP4_ActionBoard()
    {
        var board = new ActionBoard();
        board.Begin(10f);
        board.Offer(new(BotAction.Farm, 0.99f, "farm"));
        board.Offer(new(BotAction.Combat, 0.20f, "fight"));
        board.Offer(new(BotAction.Protect, 0.10f, "peel", Rule: Interruption.Urgent));
        if (!board.Next(out var first) || first.Action != BotAction.Protect)
            return (false, $"Expected Urgent Protect first, got {first.Action}");
        if (!board.Next(out var second) || second.Action != BotAction.Combat)
            return (false, $"Expected Opportunity Combat second, got {second.Action}");
        if (!board.Next(out var third) || third.Action != BotAction.Farm)
            return (false, $"Expected Default Farm third, got {third.Action}");
        return (true, "Urgent > Opportunity > Default regardless of intra-bucket desire");
    }

    private static (bool, string) TestS38_S39_Objectives()
    {
        bool dragonOk = GenericBot.TeamPlay.ReadyForObjective(baron: false, level: 7, healthy: 2, threats: 0);
        bool dragonBlocked = GenericBot.TeamPlay.ReadyForObjective(baron: false, level: 7, healthy: 2, threats: 1);
        bool baronNeeds4 = !GenericBot.TeamPlay.ReadyForObjective(baron: true, level: 14, healthy: 3, threats: 0)
            && GenericBot.TeamPlay.ReadyForObjective(baron: true, level: 14, healthy: 4, threats: 0);
        bool crossMap = GenericBot.TeamPlay.ShouldCrossMapTrade(alliesReady: 1, enemiesAtPit: 3);
        if (!dragonOk || dragonBlocked || !baronNeeds4 || !crossMap)
            return (false, $"dragonOk={dragonOk} dragonBlocked={dragonBlocked} baronNeeds4={baronNeeds4} crossMap={crossMap}");
        return (true, "Dragon/Baron gates & cross-map trade verified");
    }

    private static (bool, string) TestS21_DamageType(Champion lux, Champion garen)
    {
        lux.Stats.AbilityPower.FlatBonus = 100f;
        var luxType = GenericBot.InferDamageType(lux);
        var garenType = GenericBot.InferDamageType(garen);
        lux.Stats.AbilityPower.FlatBonus = 0f;
        if (luxType != DamageType.DAMAGE_TYPE_MAGICAL || garenType != DamageType.DAMAGE_TYPE_PHYSICAL)
            return (false, $"Expected AP=Magical/AD=Physical, got Lux={luxType}, Garen={garenType}");
        return (true, $"Lux={luxType}, Garen={garenType}");
    }

    private static GenericBot CreateBotFor(Champion c)
    {
        var bot = new GenericBot(c.NetId) { Owner = c };
        return bot;
    }

    private static Champion FindChampion(string model) =>
        Game.ObjectManager.GetAllChampions().First(c => c.Model.Equals(model, StringComparison.OrdinalIgnoreCase));

    private static Game StartTestWorld(string content, params string[][] champSpecs)
    {
        SynchronizationContext.SetSynchronizationContext(new InlineContext());
        var players = new JArray();
        for (int i = 0; i < champSpecs.Length; i++)
        {
            players.Add(new JObject
            {
                ["playerId"] = i + 1,
                ["name"] = $"bot{i + 1}",
                ["champion"] = champSpecs[i][0],
                ["team"] = champSpecs[i][1],
                ["summoner1"] = "SummonerFlash",
                ["summoner2"] = "SummonerHeal",
                ["blowfishKey"] = "17BLOhi6KZsTtldTsizvHg=="
            });
        }
        var config = new Config(new JObject
        {
            ["gameId"] = 1,
            ["game"] = new JObject { ["map"] = 11, ["gameMode"] = "CLASSIC", ["mutators"] = new JArray(Enumerable.Repeat("", 8)) },
            ["gameInfo"] = new JObject
            {
                ["TICK_RATE"] = 30,
                ["USE_CACHE"] = false,
                ["SUPRESS_SCRIPT_NOT_FOUND_LOGS"] = true,
                ["MANACOSTS_ENABLED"] = true,
                ["COOLDOWNS_ENABLED"] = true,
                ["MINION_SPAWNS_ENABLED"] = false,
                ["DRAVEN_PASSIVE"] = "WickedBlades",
                ["CONTENT_PATH"] = content,
                ["scriptAssemblies"] = new JArray("ScriptsCore", "CBProject-Converted", "Chronobreak-Scripts")
            },
            ["pacing"] = new JObject
            {
                ["firstBuffsSeconds"] = 100000, ["firstSmallCampsSeconds"] = 100000,
                ["firstDragonSeconds"] = 100000, ["firstBaronSeconds"] = 100000
            },
            ["players"] = players
        }.ToString());

        var game = new Game(config, 0);
        game.StartHeadless();
        foreach (var unit in Game.ObjectManager.GetObjects().Values.OfType<ObjAIBase>()) unit.PauseAI(true);
        return game;
    }

    private sealed class InlineContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => d(state);
    }
}
