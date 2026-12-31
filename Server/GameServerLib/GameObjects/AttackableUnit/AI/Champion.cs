using System;
using System.Collections.Generic;
using System.Numerics;
using GameServerCore.Enums;
using GameServerCore.NetInfo;
using Chronobreak.GameServer.Scripting.CSharp;
using Chronobreak.GameServer.Scripting.CSharp.Converted;
using LeaguePackets.Game.Events;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Inventory;
using Chronobreak.GameServer.Logging;
using log4net;
using GameServerLib.GameObjects;
using MoonSharp.Interpreter;
using Chronobreak.GameServer.Scripting.Lua;
using GameServerLib.Managers;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using static GameServerCore.Content.HashFunctions;
using System.Linq;

namespace Chronobreak.GameServer.GameObjects.AttackableUnits.AI;

public class Champion : ObjAIBase, IExperienceOwner
{

    private static ILog _logger = LoggerProvider.GetLogger();
    /// <summary>
    /// Player number ordered by the config file.
    /// </summary>
    internal ClientInfo ClientInfo { get; private set; }
    internal int ClientId => ClientInfo.ClientId;
    public RuneInventory RuneList { get; }
    public TalentInventory TalentInventory { get; set; }
    public ChampionStats ChampionStats { get; protected set; }
    public ChampionStatistics ChampionStatistics { get; private set; }
    public Experience Experience { get; init; }
    public override bool SpawnShouldBeHidden => false;
    public override bool HasSkins => true;

    public List<EventHistoryEntry> EventHistory { get; } = [];

    public Table BBAvatarVars = LuaScriptEngine.NewTable();

    BehaviourTree BehaviourTree = null;

    /// <summary>
    /// Lane this champion plays when it is a bot (from the "lane" key in GameInfo.json; mid by default).
    /// </summary>
    public Lane BotLane { get; internal set; } = Lane.LANE_C;

    /// <summary>Role this champion plays when it is a bot (from "lane" in GameInfo.json).</summary>
    public BotRole BotRole { get; internal set; } = BotRole.Mid;

    /// <summary>Jungler opener from GameInfo.json "jungleStart" (null: random).</summary>
    public string? BotJungleStart { get; internal set; }

    /// <summary>Fixed tuning the bot AI reads for its <see cref="BotRole"/>.</summary>
    public BotTuning BotTuning { get; internal set; } = new();

    /// <summary>Optional champion-specific behaviour tree name ("ai" in GameInfo.json). Empty: <see cref="GenericBot"/>.</summary>
    public string BotTree { get; internal set; } = "";

    private DeathData _lastDeathData;

    public bool InPool { get; internal set; } // Controlled by a SpawnPoint.
    public bool ShopForceEnabled;
    // InPool only tracks living champions; the shop is also usable from anywhere while dead.
    public bool ShopEnabled => InPool || Stats.IsDead || ShopForceEnabled;

    public Champion(string model,
                    ClientInfo clientInfo,
                    uint netId = 0,
                    TeamId team = TeamId.TEAM_ORDER,
                    Stats? stats = null,
                    ChampionStats? championStats = null)
        : base(model, clientInfo.Name, new Vector2(), 1200, clientInfo.SkinNo, netId, team, stats)
    {
        //TODO: Champion.ClientInfo?
        ClientInfo = clientInfo;

        RuneList = clientInfo.Runes;
        TalentInventory = clientInfo.Talents;
        ChampionStats = championStats is not null ? championStats : new();

        ChampionStatistics = new()
        {
            TeamId = (int)Team
        };

        Experience = new(this);
        float amount = GlobalData.ChampionVariables.AmbientGoldAmount;
        float interval = GlobalData.ChampionVariables.AmbientGoldInterval;
        Stats.GoldPerSecond.BaseValue = amount / interval;
        //TODO: automaticaly rise spell levels with CharData.SpellLevelsUp

        Spells[(int)SpellSlotType.SummonerSpellSlots] = new Spell(this, clientInfo.SummonerSkills[0], (int)SpellSlotType.SummonerSpellSlots);
        Spells[(int)SpellSlotType.SummonerSpellSlots].LevelUp();
        Spells[(int)SpellSlotType.SummonerSpellSlots + 1] = new Spell(this, clientInfo.SummonerSkills[1], (int)SpellSlotType.SummonerSpellSlots + 1);
        Spells[(int)SpellSlotType.SummonerSpellSlots + 1].LevelUp();

        Replication = new ReplicationHero(this);

        if (clientInfo.PlayerId == -1)
        {
            // The behaviour tree is loaded by PlayerManager once BotTree/BotLane/BotRole are set.
            IsBot = true;
        }
    }

    /// <summary>
    /// Picks this bot's AI: the tree named by <see cref="BotTree"/> (e.g. "Garen" -> BehaviourTrees.Map1.Garen) when set
    /// and found, otherwise the champion-agnostic <see cref="GenericBot"/>.
    /// </summary>
    internal void LoadBehaviourTree()
    {
        BehaviourTree? tree = null;
        if (!string.IsNullOrEmpty(BotTree))
        {
            tree = Game.ScriptEngine.CreateObject<BehaviourTree>($"BehaviourTrees.Map{Game.Map.Id}", BotTree);
            if (tree is null)
            {
                _logger.Warn($"Bot {Name}: behaviour tree \"{BotTree}\" not found, using GenericBot.");
            }
        }
        BehaviourTree = tree ?? new GenericBot(NetId);
        BehaviourTree.Owner = this;
        _logger.Info($"Bot {Name} ({Model}) uses AI {BehaviourTree.GetType().Name}, role {BotRole}, lane {BotLane}.");
    }

    internal override void OnAdded()
    {
        Game.ObjectManager.AddChampion(this);
        base.OnAdded();
        TalentInventory.Activate(this);

        ItemData? bluePill = ContentManager.GetItemData(Game.Map.GameMode.MapScriptMetadata.RecallSpellItemId);
        if (bluePill is not null)
        {
            if (!string.IsNullOrEmpty(bluePill.SpellName))
            {
                Spells[(int)SpellSlotType.BluePillSlot] = new Spell(this, bluePill.SpellName, (int)SpellSlotType.BluePillSlot);
                Stats.SetSpellEnabled((byte)SpellSlotType.BluePillSlot, true);
            }
            ItemInventory.SetExtraItem(7, bluePill);
        }

        // Runes
        byte runeItemSlot = 14;
        foreach (var rune in RuneList.Runes)
        {
            var runeItem = ContentManager.GetItemData((int)rune.Value);
            var newRune = ItemInventory.SetExtraItem(runeItemSlot, runeItem);
            AddStatModifier(runeItem);
            runeItemSlot++;
        }
        Stats.SetSummonerSpellEnabled(0, true);
        Stats.SetSummonerSpellEnabled(1, true);

        if (Game.Map.GameMode.MapScriptMetadata.InitialLevel > 1)
        {
            Experience.LevelUp((byte)(Game.Map.GameMode.MapScriptMetadata.InitialLevel - 1));
        }
    }

    /// <summary>Gives a clone of this champion the same rune stats.</summary>
    internal void ApplyRunesTo(Pet clone)
    {
        foreach (var rune in RuneList.Runes)
        {
            if (ContentManager.GetItemData((int)rune.Value) is { } runeItem)
            {
                clone.AddStatModifier(runeItem);
            }
        }
    }

    protected override void OnSpawn(int userId, TeamId team, bool doVision)
    {
        var peerInfo = Game.PlayerManager.GetClientInfoByChampion(this);
        Game.PacketNotifier.NotifyS2C_CreateHero(peerInfo, userId, team, doVision);
        Game.PacketNotifier.NotifyAvatarInfo(peerInfo, userId);

        bool ownChamp = peerInfo.ClientId == userId;
        if (ownChamp)
        {
            // Buy blue pill
            int relativeBluePillSlot = SpellSlotType.BluePillSlot - SpellSlotType.InventorySlots;
            var itemInstance = ItemInventory.GetItem((byte)relativeBluePillSlot);
            Game.PacketNotifier.NotifyBuyItem(this, itemInstance);

            // Set spell levels
            foreach (var spell in Spells)
            {
                if (spell == null)
                {
                    continue;
                }

                if (spell.Level > 0)
                {
                    // NotifyNPC_UpgradeSpellAns has no effect here
                    Game.PacketNotifier.NotifyS2C_SetSpellLevel(userId, NetId, spell.Slot, spell.Level);

                    float currentCD = spell.CurrentCooldown;
                    float totalCD = spell.Cooldown;
                    if (currentCD > 0)
                    {
                        Game.PacketNotifier.NotifyCHAR_SetCooldown(this, spell.Slot, currentCD, totalCD, userId);
                    }
                }
            }
        }
    }

    internal override void OnRemoved()
    {
        base.OnRemoved();
        Game.ObjectManager.RemoveChampion(this);
    }

    public Vector2 GetSpawnPosition()
    {
        return Game.Map.SpawnPoints.TryGetValue(Team, out SpawnPoint? spawnPoint) ? spawnPoint.Position : Game.Map.NavigationGrid.MiddleOfMap;
    }

    internal override Spell LevelUpSpell(byte slot)
    {
        if (Experience.SpellTrainingPoints.TrainingPoints == 0)
        {
            return null;
        }

        var spell = base.LevelUpSpell(slot);
        if (spell != null)
        {
            Experience.SpellTrainingPoints.SpendTrainingPoint();

            Game.PacketNotifier.NotifyNPC_UpgradeSpellAns(ClientId, NetId, slot, spell.Level, (byte)Experience.SpellTrainingPoints.TrainingPoints);

            if (spell.Level == 1)
            {
                Spells[slot].Sealed = false;
            }
        }

        return spell;
    }

    private float _EXPTimer;
    private float _goldTimer;
    private bool _botBuffIconShown;
    private ForcedMovement? _forcedMovement;

    internal override void Update()
    {
        // Before the attack logic, so that a taunted champion does not start another attack on its old target.
        (_forcedMovement ??= new(this)).Update();

        base.Update();

        BehaviourTree?.Update();

        // Bot handicap icon ("aiBuffs" in GameInfo.json), added once the match runs so every client receives it.
        if (IsBot && !_botBuffIconShown && Game.StateHandler.State == GameState.GAMELOOP)
        {
            _botBuffIconShown = true;
            Game.Config.BotBuffs.ShowIcon(this);
        }

        if (ChampionStats.IsGeneratingGold)
        {
            _goldTimer -= Game.Time.DeltaTime;
            if (_goldTimer <= 0)
            {
                float interval = GlobalData.ChampionVariables.AmbientGoldInterval;
                GoldOwner.AddGold(Stats.GoldPerSecond.Total * interval, false);
                _goldTimer = interval;
            }
        }
        else if (Game.Time.GameTime >= GlobalData.ObjAIBaseVariables.AmbientGoldDelay)
        {
            ChampionStats.IsGeneratingGold = true;
        }

        if (GlobalData.ChampionVariables.AmbientXPAmount > 0)
        {
            _EXPTimer -= Game.Time.DeltaTime;
            if (_EXPTimer <= 0)
            {
                Experience.AddEXP(GlobalData.ChampionVariables.AmbientXPAmount, false);
                _EXPTimer = GlobalData.ChampionVariables.AmbientXPInterval;
            }
        }

        if (Stats.IsDead && Stats.RespawnTimer >= 0)
        {
            Stats.RespawnTimer -= Game.Time.DeltaTime;
            if (Stats.RespawnTimer <= 0)
            {
                Respawn();
            }
        }

        // TODO: Find out the best way to bulk send these for all champions (tool tip handler?).
        // League sends a single packet detailing every champion's tool tip changes.
        //TODO: What about buffs on non-champions that can also have tooltips?
        List<ToolTipData> _tipsChanged = [];
        foreach (var spell in Spells)
        {
            if (spell?.ToolTipData.Changed == true)
            {
                _tipsChanged.Add(spell.ToolTipData);
                spell.ToolTipData.MarkAsUnchanged();
            }
        }
        //TODO: Either spawn scripts instead of buffs on stack, or have ToolTipData in the slot
        foreach (var buff in Buffs.All())
        {
            if (buff.ToolTipData.Changed)
            {
                _tipsChanged.Add(buff.ToolTipData);
                buff.ToolTipData.MarkAsUnchanged();
            }
        }
        if (_tipsChanged.Count > 0)
        {
            Game.PacketNotifier.NotifyS2C_ToolTipVars(_tipsChanged);
        }
    }

    public void Respawn()
    {
        var spawnPos = GetSpawnPosition();
        SetPosition(spawnPos);

        float parToRestore = 0;
        // TODO: Find a better way to do this, perhaps through scripts. Otherwise, make sure all types are accounted for.
        if (StartsWithFullResource)
        {
            parToRestore = Stats.ManaPoints.Total;
        }
        Stats.CurrentMana = parToRestore;
        Stats.CurrentHealth = Stats.HealthPoints.Total;
        Stats.IsDead = false;
        Stats.IsZombie = false;
        PopAllCharacterData();
        SetStatus(
            StatusFlags.CanAttack | StatusFlags.CanCast |
            StatusFlags.CanMove | StatusFlags.CanMoveEver |
            StatusFlags.Targetable, true
        );
        Stats.RespawnTimer = -1;

        SetDashingState(false, MoveStopReason.HeroReincarnate);
        ResetWaypoints();

        // Refresh vision at the new spawn position before broadcasting respawn so enemies whose
        // vision covered the death spot lose visibility first.
        GameServerLib.Services.VisionService.UpdateTeamsVision(this);
        var humanPlayers = Game.PlayerManager.GetPlayers(includeBots: false);
        foreach (var player in humanPlayers)
        {
            Game.ObjectManager.SyncObject(this, player);
        }

        // HeroReincarnateAlive must reach every client so they clear the dead state; otherwise
        // enemies who respawn in FoW return to lane permanently stuck as dead on the client.
        Game.PacketNotifier.NotifyHeroReincarnateAlive(this, parToRestore);

        // If HeroReincarnateAlive itself re-shows the unit at spawn on the client, immediately
        // hide it again for any player who does not currently have vision of the spawn point.
        foreach (var player in humanPlayers)
        {
            if (IsSpawnedForPlayer(player.ClientId) && !IsVisibleForPlayer(player.ClientId))
            {
                Game.PacketNotifier.NotifyLeaveVisibilityClient(this, player.Team, player.ClientId);
            }
        }
        for (int i = 0; i < (int)SpellSlotType.SummonerSpellSlots; i++)
        {
            Spells[i]?.SendAmmoUpdate();
        }
        ApiEventManager.OnResurrect.Publish(this);
    }

    internal bool OnDisconnect()
    {
        ItemInventory.ClearUndoHistory();
        ApiEventManager.OnDisconnect.Publish(this);
        StopMovement();
        SetWaypoints(Game.Map.PathingHandler.GetPath(Position, GetSpawnPosition(), PathfindingRadius));
        UpdateMoveOrder(OrderType.MoveTo, true);
        return true;
    }

    internal void OnKill(DeathData deathData)
    {
        ApiEventManager.OnKill.Publish(deathData.Killer, deathData);

        // Player wards: no CS and no XP; pay the ward bounty (set on the ward's GoldGivenOnDeath by its script).
        if (deathData.Unit is Minion { IsPlacedWard: true } ward)
        {
            ChampionStatistics.WardsKilled++;
            var wardGold = ward.Stats.GoldGivenOnDeath.Total;
            if (wardGold > 0)
            {
                GoldOwner.AddGold(wardGold, true, ward);
            }
            return;
        }

        if (deathData.Unit is Pet { IsClone: true })
        {
            return; // no CS
        }

        if (deathData.Unit is Minion)
        {
            ChampionStatistics.MinionsKilled++;
            if (deathData.Unit.Team == TeamId.TEAM_NEUTRAL)
            {
                ChampionStatistics.NeutralMinionsKilled++;
            }

            var gold = deathData.Unit.Stats.GoldGivenOnDeath.Total;
            if (gold <= 0)
            {
                return;
            }

            GoldOwner.AddGold(gold, true, deathData.Unit);

            if (ChampionStats.DeathSpree > 0)
            {
                ChampionStats.GoldFromMinions += gold;
            }

            if (ChampionStats.GoldFromMinions >= 1000)
            {
                ChampionStats.GoldFromMinions -= 1000;
                ChampionStats.DeathSpree--;
            }
        }
    }

    internal float GetRespawnTime()
    {
        return Game.Map.MapData.DeathTimes.ElementAtOrDefault(Experience.Level)
               * Game.Config.BotBuffs.RespawnMultiplier(this); // bot handicap ("aiBuffs")
    }

    public void ForceDead()
    {
        Stats.IsZombie = false;
        _lastDeathData.BecomeZombie = false;
        DieInternal();
        Game.PacketNotifier.NotifyNPC_ForceDead(_lastDeathData);
    }

    public override void Die(DeathData data)
    {
        if (Stats.IsZombie)
        {
            ForceDead();
            return;
        }

        ApiEventManager.OnDeath.Publish(data.Unit, data);
        PublishNearbyDeath(data);
        Stats.RespawnTimer = (data.DeathDuration = GetRespawnTime()) * 1000.0f;
        ChampionStatistics.Deaths++;
        Stats.IsZombie = data.BecomeZombie;

        if (data.BecomeZombie)
        {
            ApiEventManager.OnZombie.Publish(this, data);
        }

        //TODO: Check this
        if (data.Killer is not Champion)
        {
            Champion? cKiller = EnemyAssistMarkers.Find(x => x.Source is Champion)?.Source as Champion;
            if (cKiller is not null)
            {
                data.Killer = cKiller;
            }
        }

        if (data.Killer is Champion c)
        {
            ChampionDeathManager.ProcessKill(data);
            c.OnKill(data);
            //Publish OnChampionKill (?)
        }

        Game.PacketNotifier.NotifyNPC_Hero_Die(data);
        DieInternal();
        _lastDeathData = data;
    }

    private void DieInternal()
    {
        Stats.IsDead = true;
        Game.ObjectManager.StopTargeting(this);
        SetDashingState(false, MoveStopReason.Death);
        Buffs.RemoveNotLastingThroughDeath();
        EventHistory.Clear();
    }

    private T CreateEventForHistory<T>(AttackableUnit source, IEventSource sourceScript) where T : ArgsForClient, new()
    {
        if (source is null || sourceScript is null)
        {
            return null;
        }

        T e = new()
        {
            ParentCasterNetID = source.NetId,
            OtherNetID = NetId,
            ScriptNameHash = 1,
            ParentScriptNameHash = sourceScript.ScriptNameHash,
            EventSource = 0, // ?
            Unknown = 0, // ?
            SourceObjectNetID = 0,
            Bitfield = 0 // ?
        };

        if (sourceScript.ParentScript != null)
        {
            e.ScriptNameHash = sourceScript.ScriptNameHash;
            e.ParentScriptNameHash = sourceScript.ParentScript.ScriptNameHash;
        }
        else if (sourceScript is Buff b && b.OriginSpell != null)
        {
            e.ScriptNameHash = sourceScript.ScriptNameHash;
            e.ParentScriptNameHash = HashString(b.OriginSpell.Name);
        }

        EventHistoryEntry entry = new()
        {
            Timestamp = Game.Time.GameTime / 1000f, // ?
            Count = 1, //TODO: stack?
            Source = source.NetId,
            Event = (IEvent)e
        };

        EventHistory.Add(entry);
        return e;
    }

    /*
    //TODO:
    public override Buff AddBuff(
        string buffName, float duration, int stacks,
        Spell originspell,
        AttackableUnit onto, ObjAIBase from,
        IEventSource parent = null, IBuffScript script = null
    )
    {
        var buff = base.AddBuff(buffName, duration, stacks, originspell, onto, from, parent, script);
        if (buff != null)
        {
            CreateEventForHistory<OnBuff>(buff.SourceUnit, buff);
            return buff;
        }
        return buff;
    }
    */

    public void TintScreen(bool enable, float speed, GameServerCore.Content.Color color)
    {
        Game.PacketNotifier.NotifyTintPlayer(this, enable, speed, color);
    }

    internal override void TakeHeal(HealData healData)
    {
        base.TakeHeal(healData);

        var e = CreateEventForHistory<OnCastHeal>(healData.SourceUnit, healData.SourceScript);
        if (e != null)
        {
            e.HealAmmount = healData.HealAmount;
        }

        if (healData.SourceUnit is Champion ch)
        {
            ch.ChampionStatistics.TotalHeal += (int)healData.HealAmount;
        }
    }

    public override void TakeDamage(DamageData damageData, IEventSource? sourceScript = null)
    {
        base.TakeDamage(damageData, sourceScript);

        if (damageData.Damage <= 0)
        {
            return;
        }

        Champion cAttacker = damageData.Attacker as Champion;
        var e = CreateEventForHistory<OnDamageGiven>(damageData.Attacker, sourceScript);

        switch (damageData.DamageType)
        {
            case DamageType.DAMAGE_TYPE_PHYSICAL:
                ChampionStatistics.PhysicalDamageTaken += damageData.Damage;
                break;
            case DamageType.DAMAGE_TYPE_MAGICAL:
                ChampionStatistics.MagicDamageTaken += damageData.Damage;
                break;
            case DamageType.DAMAGE_TYPE_TRUE:
                ChampionStatistics.TrueDamageTaken += damageData.Damage;
                break;
                //TODO: handle mixed damage?
        }

        if (cAttacker is not null)
        {
            switch (damageData.DamageType)
            {
                case DamageType.DAMAGE_TYPE_PHYSICAL:
                    ChampionStatistics.PhysicalDamageTaken += damageData.Damage;
                    cAttacker.ChampionStatistics.PhysicalDamageDealtToChampions += damageData.Damage;
                    break;
                case DamageType.DAMAGE_TYPE_MAGICAL:
                    ChampionStatistics.MagicDamageTaken += damageData.Damage;
                    cAttacker.ChampionStatistics.MagicDamageDealtToChampions += damageData.Damage;
                    break;
                case DamageType.DAMAGE_TYPE_TRUE:
                    ChampionStatistics.TrueDamageTaken += damageData.Damage;
                    cAttacker.ChampionStatistics.TrueDamageDealtToChampions += damageData.Damage;
                    break;
                    //TODO: handle mixed damage?
            }

            cAttacker.ChampionStatistics.TotalDamageDealtToChampions += damageData.Damage;
        }

        if (e is not null)
        {
            switch (damageData.DamageType)
            {
                case DamageType.DAMAGE_TYPE_PHYSICAL:
                    e.PhysicalDamage = damageData.Damage;
                    break;
                case DamageType.DAMAGE_TYPE_MAGICAL:
                    e.MagicalDamage = damageData.Damage;
                    break;
                case DamageType.DAMAGE_TYPE_TRUE:
                    e.TrueDamage = damageData.Damage;
                    break;
                    //TODO: handle mixed damage?
            }
        }
    }

    public void UpdateSkin(int skinNo)
    {
        SkinID = skinNo;
    }

    public void IncrementScore(float points, ScoreCategory scoreCategory, ScoreEvent scoreEvent, bool doCallOut, bool notifyText = true)
    {
        ChampionStats.Score += points;
        var scoreData = new ScoreData(this, points, scoreCategory, scoreEvent, doCallOut);
        Game.PacketNotifier.NotifyS2C_IncrementPlayerScore(scoreData);

        if (notifyText)
        {
            //TODO: Figure out what "Params" is exactly
            Game.PacketNotifier.NotifyDisplayFloatingText(new FloatingTextData(this, $"+{(int)points} Points", FloatTextType.Score, 1073741833), Team);
        }

        ApiEventManager.OnIncrementChampionScore.Publish(scoreData.Owner, scoreData);
    }

    internal override float GetAttackRatioWhenAttackingTurret()
    {
        return GlobalData.DamageRatios.HeroToBuilding;
    }
    internal override float GetAttackRatioWhenAttackingMinion()
    {
        return GlobalData.DamageRatios.HeroToUnit;
    }
    internal override float GetAttackRatioWhenAttackingChampion()
    {
        return GlobalData.DamageRatios.HeroToHero;
    }
    internal override float GetAttackRatioWhenAttackingBuilding()
    {
        return GlobalData.DamageRatios.HeroToBuilding;
    }
    internal override float GetAttackRatio(AttackableUnit attackingUnit)
    {
        return attackingUnit.GetAttackRatioWhenAttackingChampion();
    }

    public static int GetAverageChampionLevel()
    {
        float average = 0;
        var players = Game.PlayerManager.GetPlayers(true);
        foreach (var player in players)
        {
            average += player.Champion.Experience.Level / players.Count;
        }
        return (int)Math.Floor(average);
    }

    protected override void OnUpdateStats()
    {
        base.OnUpdateStats();
        foreach (var talent in TalentInventory.Talents)
        {
            talent.Value.Script.OnUpdateStats();
        }
    }

    /// <summary>
    /// Swaps this champion in-place to <paramref name="championModel"/> (with optional <paramref name="skinId"/>),
    /// preserving level, XP, gold, items, position (or reviving at spawn if dead), KDA, and summoner spells while
    /// refunding all skill points and restoring full HP/resource.
    /// </summary>
    public bool SwapChampion(string championModel, int skinId = 0, bool alreadyPreloaded = false)
    {
        var newCharData = ContentManager.GetCharData(championModel);
        if (newCharData is null)
        {
            return false;
        }

        if (!alreadyPreloaded)
        {
            ContentManager.LoadChampionAssets(championModel, skinId);
        }

        if (Stats.IsDead || Stats.IsZombie)
        {
            Respawn();
        }

        // 1. Teardown old champion state, scripts, timers, buffs, missiles, regions, FX, and summons.
        CancelActiveActionsAndSpells();
        ResetTransientAIState();
        Game.ObjectManager.StopTargeting(this);
        _forcedMovement = null;
        BBAvatarVars = LuaScriptEngine.NewTable();
        EventHistory.Clear();
        Game.CancelTimersForOwner(NetId);

        void DespawnSummon(Minion summon)
        {
            summon.Buffs.RemoveAll(suppressReAdd: true);
            summon.Stats.CurrentHealth = 0;
            summon.Stats.IsDead = true;
            Game.PacketNotifier?.NotifyNPC_Die_Broadcast(new DeathData
            {
                Unit = summon,
                Killer = summon,
                DamageType = DamageType.DAMAGE_TYPE_TRUE,
                DamageSource = DamageSource.DAMAGE_SOURCE_INTERNALRAW
            });
            summon.SetToRemove();
            Game.ObjectManager.RemoveObject(summon);
        }

        void PurgeOwnedObjects()
        {
            if (_lastPetSpawned is not null)
            {
                var pet = _lastPetSpawned;
                SetPet(null);
                DespawnSummon(pet);
            }

            foreach (var obj in Game.ObjectManager.GetObjects().Values.ToArray())
            {
                if (obj is Pet pet && pet.Owner == this)
                {
                    DespawnSummon(pet);
                }
                else if (obj is Minion minion && minion.Owner == this && !minion.IsPlacedWard)
                {
                    DespawnSummon(minion);
                }
                else if (obj is EffectEmitter fx && (fx.BindObject == this || fx.Caster == this))
                {
                    fx.SetToRemove();
                    Game.ObjectManager.RemoveObject(fx);
                }
                else if (obj is Chronobreak.GameServer.GameObjects.SpellNS.Missile.SpellMissile missile && missile.CastInfo.Caster == this)
                {
                    missile.SetToRemoveBlocked();
                    Game.ObjectManager.RemoveObject(missile);
                }
                else if (obj is Region region && (region.CollisionUnit == this || region.VisionTarget == this))
                {
                    region.SetToRemove();
                    Game.ObjectManager.RemoveObject(region);
                }
            }
        }

        void PurgeSourcedBuffsOnOthers()
        {
            foreach (var obj in Game.ObjectManager.GetObjects().Values.ToArray())
            {
                if (obj is AttackableUnit unit && unit != this)
                {
                    unit.Buffs.RemoveBySource(this);
                }
            }
        }

        PurgeOwnedObjects();
        PurgeSourcedBuffsOnOthers();

        ItemInventory.DeactivateItemScripts();
        TalentInventory.Deactivate();
        DeactivateCharacterScriptsAndSpells();
        Buffs.RemoveAll(suppressReAdd: true);

        // Second pass catches any stray FX, minions, missiles, regions, or buffs applied during OnDeactivate hooks.
        PurgeSourcedBuffsOnOthers();
        PurgeOwnedObjects();

        // Purge champion-specific items (Viktor Hex Core family).
        ItemInventory.RemoveBaseItemsByIds(3200, 3196, 3197, 3198);

        ResetComponents();
        ResetShieldsAndStatus();
        ResetVisualsForSwap();
        if (Game.PacketNotifier is not null && ClientInfo is not null && ClientId >= 0)
        {
            TintScreen(false, 0f, new GameServerCore.Content.Color());
        }
        EvolutionState = new();
        ApiEventManager.PublishChampionSwap(this);

        // 2. Rebuild core champion identity and base stats (no script side-effects yet).
        Model = championModel;
        SkinID = skinId;
        ClientInfo?.SetSkin(skinId);
        CharData = newCharData;

        CollisionRadius = CharData.GameplayCollisionRadius;
        PathfindingRadius = CharData.PathfindingCollisionRadius > 0 ? CharData.PathfindingCollisionRadius : 40;
        IsMelee = CharData.IsMelee;

        Stats = new Stats(CharData);
        Stats.PerceptionRange.BaseValue = 1200;
        float ambientGold = GlobalData.ChampionVariables.AmbientGoldAmount;
        float ambientInterval = GlobalData.ChampionVariables.AmbientGoldInterval;
        Stats.GoldPerSecond.BaseValue = ambientGold / ambientInterval;
        Stats.SetSpellEnabled((byte)SpellSlotType.BluePillSlot, true);
        Stats.SetSummonerSpellEnabled(0, true);
        Stats.SetSummonerSpellEnabled(1, true);

        for (int slot = (int)SpellSlotType.SummonerSpellSlots; slot < (int)SpellSlotType.SummonerSpellSlots + 2; slot++)
        {
            if (Spells[slot] is { } summoner)
            {
                summoner.Sealed = false;
                Stats.SetSummonerSpellEnabled((byte)(slot - (int)SpellSlotType.SummonerSpellSlots), true);
            }
        }
        for (int slot = (int)SpellSlotType.InventorySlots; slot <= (int)SpellSlotType.BluePillSlot; slot++)
        {
            if (Spells[slot] is { } itemSpell)
            {
                itemSpell.Sealed = false;
                bool hasItem = slot == (int)SpellSlotType.BluePillSlot
                    || ItemInventory.GetItem((byte)(slot - (int)SpellSlotType.InventorySlots)) is not null;
                if (hasItem)
                {
                    Stats.SetSpellEnabled((byte)slot, true);
                }
            }
        }

        // Re-apply default status flags onto the newly constructed Stats.ActionState.
        SetStatus(
            StatusFlags.CanAttack | StatusFlags.CanCast |
            StatusFlags.CanMove | StatusFlags.CanMoveEver |
            StatusFlags.Targetable, true
        );

        if (Experience.Level > 1)
        {
            Stats.LevelUp(1, Experience.Level - 1);
        }

        if (RuneList is not null)
        {
            foreach (var rune in RuneList.Runes)
            {
                if (ContentManager.GetItemData((int)rune.Value) is { } runeItem)
                {
                    AddStatModifier(runeItem);
                }
            }
        }

        ItemInventory.ReapplyBaseItemStats();

        // 3. Swap model/package on connected LoL 4.20 clients BEFORE activating new scripts/buffs/FX.
        if (Game.PacketNotifier is not null)
        {
            if (!alreadyPreloaded)
            {
                Game.PacketNotifier.NotifyS2C_PreloadCharacterData(Model, SkinID);
                foreach (string form in ContentManager.GetChampionFormModels(Model))
                {
                    Game.PacketNotifier.NotifyS2C_PreloadCharacterData(form, SkinID);
                }
            }
            Game.PacketNotifier.NotifyS2C_PopAllCharacterData(this);
            Game.PacketNotifier.NotifyS2C_ChangeCharacterData(
                this,
                Model,
                modelOnly: false,
                overrideSpells: true,
                replaceCharacterPackage: true
            );
            Game.PacketNotifier.NotifyS2C_ChangeCharacterVoice(this, Model);
            Game.PacketNotifier.NotifyS2C_UnitSetPARType(this, (byte)Stats.PrimaryAbilityResourceType);
        }

        // 4. Rebuild spells and activate new scripts now that the client has the new model & package.
        RebuildCharacterSpells();
        Experience.SpellTrainingPoints.ResetTo((byte)Experience.Level);

        ItemInventory.ActivateBaseItemScripts();
        TalentInventory?.Activate(this);

        LoadCharScript(Spells.Passive);
        try
        {
            CharScript.OnActivate();
        }
        catch (Exception e)
        {
            _logger.Error(null, e);
        }
        if (CharScript is CCharScript cCharScript)
        {
            try
            {
                cCharScript.SetVarsByLevel();
            }
            catch (Exception e)
            {
                _logger.Error(null, e);
            }
        }

        // Apply any immediate stat modifiers from newly activated CharScript / buff passives before restoring HP/PAR.
        Stats.SaveStatState();
        Stats.ResetToPermanent();
        OnUpdateStats();
        Stats.RestoreStatState();

        Stats.CurrentHealth = Stats.HealthPoints.Total;
        Stats.CurrentMana = Stats.PrimaryAbilityResourceType
            is PrimaryAbilityResourceType.MANA
            or PrimaryAbilityResourceType.Energy
            or PrimaryAbilityResourceType.Wind
            ? Stats.ManaPoints.Total
            : 0;

        Replication = new ReplicationHero(this);

        // 5. Final HUD spell-slot and reliable full-replication sync.
        if (Game.PacketNotifier is not null)
        {
            if (ClientInfo is not null && ClientId >= 0)
            {
                for (int slot = 0; slot < 4; slot++)
                {
                    var spell = Spells[slot];
                    if (spell is null)
                    {
                        continue;
                    }

                    Game.PacketNotifier.NotifyChangeSlotSpellData(
                        ClientId,
                        this,
                        slot,
                        ChangeSlotSpellDataType.SpellName,
                        isSummonerSpell: false,
                        newName: spell.SpellName
                    );
                    Game.PacketNotifier.NotifyChangeSlotSpellData(
                        ClientId,
                        this,
                        slot,
                        ChangeSlotSpellDataType.IconIndex,
                        isSummonerSpell: false,
                        newIconIndex: spell.IconIndex
                    );
                    Game.PacketNotifier.NotifyS2C_SetSpellData(ClientId, NetId, spell.SpellName, slot);
                    Game.PacketNotifier.NotifyS2C_SetSpellLevel(ClientId, NetId, slot, spell.Level);
                    Game.PacketNotifier.NotifyCHAR_SetCooldown(this, slot, 0, 0, ClientId);
                }

                Game.PacketNotifier.NotifyNPC_UpgradeSpellAns(
                    ClientId,
                    NetId,
                    0,
                    Spells[0]?.Level ?? 0,
                    Experience.SpellTrainingPoints.TrainingPoints
                );
            }

            Replication.Update();
            Game.PacketNotifier.NotifyOnReplication(this, partial: false, reliable: true);
            Replication.MarkAsUnchanged();
        }

        return true;
    }
}
