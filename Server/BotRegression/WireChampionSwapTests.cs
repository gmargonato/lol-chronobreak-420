using System.Numerics;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.Commands;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using LeaguePackets.Game;
using static Check;

/// <summary>Verifies the !champion command, name/skin resolution, in-place SwapChampion lifecycle, and 4.20 sync packets.</summary>
internal static class WireChampionSwapTests
{
    private static readonly Vector2 MidSpot = new(7000, 7000);

    public static void Run()
    {
        var sim = new WireSim(("Garen", "BLUE"));
        var player = WireSim.Champions.Last(c => c.Model == "Garen" && c.Team == TeamId.TEAM_ORDER);

        // Capture both broadcast (user <= 0) and player-targeted packets even if earlier WireSim tests added players.
        int viewerId = player.ClientId;
        Game.PacketServer.PacketHandlerManager.PacketSink = (user, packet, _) =>
        {
            if (user <= 0 || user == viewerId)
            {
                sim.Log.Add(new WireSim.Sent(sim.Tick, packet));
            }
        };

        CommandRegistration();
        NameAndSkinResolution();
        SwapPreservesStateAndRecomputesStats(sim, player);
        TeardownRemovesBuffsSummonsAndListeners(sim, player);
        DeadChampionRevivesOnSwap(sim, player);
        BackToBackResourceAndSpecialSwaps(sim, player);
        CommandParsingMultiWordAndSkin(sim, player);
    }

    private static void CommandRegistration()
    {
        var manager = new CommandManager(cheatsEnabled: true);
        That(manager.GetCommand("champion") is not null, "!champion command is registered.");
        That(manager.GetCommand("ch") is null, "Deprecated !ch command is removed.");
    }

    private static void NameAndSkinResolution()
    {
        void Expect(string input, string expected)
        {
            bool ok = ApiHandlers.TryResolveChampion(input, out string id, out _);
            That(ok && id == expected, $"'{input}' resolves to '{expected}' (got ok={ok}, id='{id}').");
        }

        Expect("ahri", "Ahri");
        Expect("fiddlesticks", "FiddleSticks");
        Expect("lee sin", "LeeSin");
        Expect("leesin", "LeeSin");
        Expect("cho'gath", "Chogath");
        Expect("dr. mundo", "DrMundo");
        Expect("wukong", "MonkeyKing");
        Expect("j4", "JarvanIV");
        Expect("tf", "TwistedFate");
        Expect("mf", "MissFortune");
        Expect("yi", "MasterYi");

        // Non-playable forms and monsters must be rejected.
        That(!ApiHandlers.TryResolveChampion("AniviaEgg", out _, out _), "AniviaEgg is not a playable champion.");
        That(!ApiHandlers.TryResolveChampion("OriannaNoBall", out _, out _), "OriannaNoBall is not a playable champion.");
        That(!ApiHandlers.TryResolveChampion("SRU_Blue", out _, out _), "SRU_Blue is not a playable champion.");

        // Typo/partial input gives suggestions.
        That(!ApiHandlers.TryResolveChampion("ka", out _, out var suggestions) && suggestions.Count > 0,
            "Ambiguous prefix 'ka' returns suggestions.");

        var ahriSkins = ApiHandlers.GetValidChampionSkins("Ahri");
        That(ahriSkins.Contains(0) && ahriSkins.Count > 1, "Ahri has skin 0 and alternate skins.");
        That(!ahriSkins.Contains(99) && !ahriSkins.Contains(-1), "Out-of-range skins are rejected.");
    }

    private static void SwapPreservesStateAndRecomputesStats(WireSim sim, Champion player)
    {
        WireSim.Place(player, MidSpot);
        player.Experience.LevelUp(5); // Level 1 -> 6
        player.LevelUpSpell(0);
        player.LevelUpSpell(1);
        player.LevelUpSpell(2);
        player.LevelUpSpell(3);
        player.GoldOwner.AddGold(2500, false);
        player.ChampionStatistics.Kills = 2;
        player.ChampionStatistics.Deaths = 1;
        player.ChampionStatistics.Assists = 3;
        player.ChampionStatistics.MinionsKilled = 42;

        // Buy B.F. Sword (1038: +50 AD) and Ruby Crystal (1028: +150 HP).
        var bfSword = ContentManager.GetItemData(1038)!;
        var ruby = ContentManager.GetItemData(1028)!;
        That(player.ItemInventory.AddItem(bfSword), "Bought B.F. Sword.");
        That(player.ItemInventory.AddItem(ruby), "Bought Ruby Crystal.");

        // Damage player before swap so we verify full HP restoration.
        player.Stats.CurrentHealth = 100f;

        uint originalNetId = player.NetId;
        float savedGold = player.GoldOwner.Gold;
        float savedExp = player.Experience.Exp;
        Vector2 savedPos = player.Position;
        string summoner0 = player.Spells.D.SpellName;
        string summoner1 = player.Spells.F.SpellName;

        int logStart = sim.Log.Count;
        That(player.SwapChampion("Ahri", 1), "Swap Garen -> Ahri (Skin 1) succeeded.");

        // Same C# reference and NetId in PlayerManager and ObjectManager.
        That(player.NetId == originalNetId, "NetId is preserved across swap.");
        That(ReferenceEquals(Game.PlayerManager.GetPeerInfo(player.ClientId)!.Champion, player), "PeerInfo points to same Champion instance.");
        That(ReferenceEquals(Game.ObjectManager.GetObjectById(originalNetId), player), "ObjectManager points to same Champion instance.");

        // Identity & physical properties updated.
        That(player.Model == "Ahri", $"Model updated to Ahri (got {player.Model}).");
        That(player.SkinID == 1 && player.ClientInfo.SkinNo == 1, "SkinID and ClientInfo.SkinNo updated to 1.");
        That(!player.IsMelee, "Ahri is ranged.");
        That(player.Stats.PrimaryAbilityResourceType == PrimaryAbilityResourceType.MANA, "Ahri uses Mana.");

        // Preserved match state.
        That(player.Experience.Level == 6, $"Level preserved (got {player.Experience.Level}).");
        That(MathF.Abs(player.Experience.Exp - savedExp) < 0.01f, "XP preserved.");
        That(MathF.Abs(player.GoldOwner.Gold - savedGold) < 0.01f, "Gold preserved.");
        That(Vector2.Distance(player.Position, savedPos) < 1f, "Position preserved when alive.");
        That(player.ChampionStatistics.Kills == 2 && player.ChampionStatistics.Deaths == 1 &&
             player.ChampionStatistics.Assists == 3 && player.ChampionStatistics.MinionsKilled == 42, "KDA and CS preserved.");
        That(player.Spells.D.SpellName == summoner0 && player.Spells.F.SpellName == summoner1, "Summoner spells preserved.");
        That(player.ItemInventory.HasItem(1038) && player.ItemInventory.HasItem(1028), "Items preserved.");

        // Item stats applied exactly once on top of Ahri's level-6 base stats.
        var ahriData = ContentManager.GetCharData("Ahri")!;
        var refStats = new Chronobreak.GameServer.GameObjects.StatsNS.Stats(ahriData);
        refStats.LevelUp(1, 5);
        float expectedAd = refStats.AttackDamage.Total + bfSword.AttackDamage.FlatBonus;
        float expectedHp = refStats.HealthPoints.Total + ruby.HealthPoints.FlatBonus;
        That(MathF.Abs(player.Stats.AttackDamage.Total - expectedAd) < 1f,
            $"Ahri Lv6 + BF Sword AD matches expected ({player.Stats.AttackDamage.Total:0.0} vs {expectedAd:0.0}).");
        That(MathF.Abs(player.Stats.HealthPoints.Total - expectedHp) < 1f,
            $"Ahri Lv6 + Ruby Crystal HP matches expected ({player.Stats.HealthPoints.Total:0.0} vs {expectedHp:0.0}).");

        // Full HP/Mana restored and skill points refunded.
        That(MathF.Abs(player.Stats.CurrentHealth - player.Stats.HealthPoints.Total) < 0.1f, "HP restored to full.");
        That(MathF.Abs(player.Stats.CurrentMana - player.Stats.ManaPoints.Total) < 0.1f, "Mana restored to full.");
        That(player.Experience.SpellTrainingPoints.TrainingPoints == 6,
            $"All 6 skill points refunded (got {player.Experience.SpellTrainingPoints.TrainingPoints}).");
        for (int slot = 0; slot < 4; slot++)
        {
            That(player.Spells[slot].SpellName == ahriData.SpellNames[slot],
                $"Slot {slot} spell is {ahriData.SpellNames[slot]} (got {player.Spells[slot].SpellName}).");
            That(player.Spells[slot].Level == 0 && player.Spells[slot].Sealed,
                $"Slot {slot} reset to level 0 and sealed.");
        }

        // Verify 4.20 wire packet sequence.
        var packets = sim.Log.Skip(logStart).Select(s => s.Packet).ToList();
        int idxPreload = packets.FindIndex(p => p is S2C_PreloadCharacterData pr && pr.SkinName == "Ahri" && pr.SkinID == 1);
        int idxPop = packets.FindIndex(p => p is S2C_PopAllCharacterData pop && pop.SenderNetID == player.NetId);
        int idxChange = packets.FindIndex(p => p is S2C_ChangeCharacterData cd
            && cd.SenderNetID == player.NetId
            && cd.Data.SkinName == "Ahri"
            && cd.Data.SkinID == 1
            && !cd.Data.ModelOnly
            && cd.Data.OverrideSpells
            && cd.Data.ReplaceCharacterPackage);
        int idxVoice = packets.FindIndex(p => p is S2C_ChangeCharacterVoice v && v.SenderNetID == player.NetId && v.VoiceOverride == "Ahri");
        int idxPar = packets.FindIndex(p => p is S2C_UnitSetPARType par && par.SenderNetID == player.NetId && par.PARType == (byte)PrimaryAbilityResourceType.MANA);
        int idxSkillPts = packets.FindIndex(p => p is NPC_UpgradeSpellAns u && u.SenderNetID == player.NetId && u.SkillPoints == 6);
        int idxRepl = packets.FindIndex(p => p is OnReplication r && r.ReplicationData.Any(d => d.UnitNetID == player.NetId));

        That(idxPreload >= 0 && idxPop > idxPreload && idxChange > idxPop,
            $"Packet order Preload({idxPreload}) -> PopAll({idxPop}) -> ChangeCharacterData({idxChange}).");
        That(idxVoice > idxChange && idxPar > idxChange, "Voice and PAR type packets sent after ChangeCharacterData.");
        That(packets.OfType<ChangeSlotSpellData>().Count(p => p.SenderNetID == player.NetId) >= 4, "ChangeSlotSpellData sent for Q/W/E/R.");
        That(packets.OfType<S2C_SetSpellData>().Count(p => p.ObjectNetID == player.NetId) >= 4, "S2C_SetSpellData sent for Q/W/E/R.");
        That(packets.OfType<S2C_SetSpellLevel>().Count(p => p.SenderNetID == player.NetId) >= 4, "S2C_SetSpellLevel sent for Q/W/E/R.");
        That(idxSkillPts > idxChange && idxRepl > idxChange, "Skill points and full replication sent after swap.");

        // Ensure level-up and casting work on the new champion.
        That(player.LevelUpSpell(0) is not null && player.Spells.Q.Level == 1 && !player.Spells.Q.Sealed,
            "Player can spend refunded skill points on Ahri's Q.");
        sim.Run(0.2f);
    }

    private sealed class TestPersistentBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TestPersistentSwapBuff",
            PersistsThroughDeath = true,
        };
    }

    private static void TeardownRemovesBuffsSummonsAndListeners(WireSim sim, Champion player)
    {
        // Add a death-persistent buff, a shield, a non-ward summon, and a placed ward.
        player.Buffs.Add(player, new TestPersistentBuff(), 1, 1, 60f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER);
        player.IncShield(true, true, 250f);

        var summon = new Minion(player, player.Position + new Vector2(100, 0), "HeimerTBlue", "Turret", player.Team);
        Game.ObjectManager.AddObject(summon);

        var trap = new Minion(player, player.Position + new Vector2(0, 100), "TeemoMushroom", "Noxious Trap", player.Team, isWard: true);
        Game.ObjectManager.AddObject(trap);

        var ward = new Minion(player, player.Position + new Vector2(-100, 0), "SightWard", "SightWard", player.Team, isWard: true)
        {
            IsPlacedWard = true
        };
        Game.ObjectManager.AddObject(ward);

        // Attach a test listener owned by the old CharScript to confirm cleanup.
        int oldListenerHits = 0;
        var oldCharScript = player.CharScript;
        ApiEventManager.OnResurrect.AddListener(oldCharScript, player, _ => oldListenerHits++);

        sim.Run(0.1f);
        That(player.HasBuff(nameof(TestPersistentBuff)), "Persistent buff active before swap.");
        That(player.TotalShield >= 250f, "Shield active before swap.");

        That(player.SwapChampion("Ezreal", 0), "Swap Ahri -> Ezreal succeeded.");
        sim.Run(0.1f);

        That(!player.HasBuff(nameof(TestPersistentBuff)), "Death-persistent old buff removed on swap.");
        That(player.TotalShield == 0f, "Shields cleared on swap.");
        That(Game.ObjectManager.GetObjectById(summon.NetId) is null, "Champion-owned non-ward summon removed on swap.");
        That(Game.ObjectManager.GetObjectById(trap.NetId) is null, "Champion-owned trap (IsWard but not IsPlacedWard) removed on swap.");
        That(Game.ObjectManager.GetObjectById(ward.NetId) is not null, "Placed ward preserved on swap.");

        ApiEventManager.OnResurrect.Publish(player);
        That(oldListenerHits == 0, "Old CharScript ApiEventManager listeners removed on swap.");
    }

    private static void DeadChampionRevivesOnSwap(WireSim sim, Champion player)
    {
        player.Die(new DeathData
        {
            Unit = player,
            Killer = player,
            DamageType = DamageType.DAMAGE_TYPE_TRUE,
            DamageSource = DamageSource.DAMAGE_SOURCE_INTERNALRAW,
            DeathDuration = 30f
        });
        That(player.Stats.IsDead, "Player is dead before swap.");

        That(player.SwapChampion("Lux", 0), "Swap while dead succeeded.");
        That(!player.Stats.IsDead && !player.Stats.IsZombie, "Player revived on swap.");
        That(player.Model == "Lux", "Swapped to Lux after revive.");
        That(Vector2.Distance(player.Position, player.GetSpawnPosition()) < 200f, "Dead player revived at spawn.");
        That(MathF.Abs(player.Stats.CurrentHealth - player.Stats.HealthPoints.Total) < 0.1f, "Revived with full HP.");
    }

    private static void BackToBackResourceAndSpecialSwaps(WireSim sim, Champion player)
    {
        // Nidalee: CharScriptNidalee auto-levels R to 1.
        That(player.SwapChampion("Nidalee", 0), "Swap to Nidalee succeeded.");
        That(player.Spells.R.Level == 1 && !player.Spells.R.Sealed, "Nidalee R auto-leveled to 1 by CharScriptNidalee.");
        That(player.Experience.SpellTrainingPoints.TrainingPoints == player.Experience.Level,
            "Nidalee keeps full refunded training points.");

        // LeeSin: Energy resource starts full.
        That(player.SwapChampion("LeeSin", 0), "Swap to LeeSin succeeded.");
        That(player.Stats.PrimaryAbilityResourceType == PrimaryAbilityResourceType.Energy, "LeeSin uses Energy.");
        That(MathF.Abs(player.Stats.CurrentMana - player.Stats.ManaPoints.Total) < 0.1f && player.Stats.CurrentMana > 0,
            "LeeSin starts with full Energy.");
        That(player.Spells.R.Level == 0, "LeeSin R reset to 0 after leaving Nidalee.");

        // Renekton: Fury (Rage) resource starts at 0.
        That(player.SwapChampion("Renekton", 0), "Swap to Renekton succeeded.");
        That(player.Stats.PrimaryAbilityResourceType == PrimaryAbilityResourceType.Rage, "Renekton uses Rage/Fury.");
        That(player.Stats.CurrentMana == 0f, "Renekton Fury starts at 0.");

        // Garen: Manaless starts at 0.
        That(player.SwapChampion("Garen", 0), "Swap to Garen succeeded.");
        That(player.Stats.PrimaryAbilityResourceType == PrimaryAbilityResourceType.None, "Garen uses None.");
        That(player.Stats.CurrentMana == 0f, "Garen resource starts at 0.");
        sim.Run(0.2f);
    }

    private static void CommandParsingMultiWordAndSkin(WireSim sim, Champion player)
    {
        var manager = new CommandManager(cheatsEnabled: true);
        var cmd = manager.GetCommand("champion")!;

        // Multi-word name with valid skin ID.
        cmd.Execute(player, player.ClientId, true, "champion lee sin 4");
        That(player.Model == "LeeSin" && player.SkinID == 4,
            $"!champion lee sin 4 swapped to LeeSin skin 4 (got {player.Model} skin {player.SkinID}).");

        // Alias with default skin.
        cmd.Execute(player, player.ClientId, true, "champion wukong");
        That(player.Model == "MonkeyKing" && player.SkinID == 0,
            $"!champion wukong swapped to MonkeyKing skin 0 (got {player.Model} skin {player.SkinID}).");

        // Invalid skin does not change champion.
        cmd.Execute(player, player.ClientId, true, "champion ahri 99");
        That(player.Model == "MonkeyKing", "Invalid skin keeps current champion unchanged.");

        // Invalid champion does not change champion.
        cmd.Execute(player, player.ClientId, true, "champion notachamp");
        That(player.Model == "MonkeyKing", "Invalid champion name keeps current champion unchanged.");

        sim.Run(0.2f);
    }
}
