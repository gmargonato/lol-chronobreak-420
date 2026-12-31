using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.Logging;
using log4net;
using Newtonsoft.Json.Linq;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>Engine entry point and decision dispatch. Each champion owns its behavior modules for one match.</summary>
public partial class GenericBot : BehaviourTree
{
    private static readonly ILog _logger = LoggerProvider.GetLogger();

    private enum Mode { Idle, Lane, Fight, Retreat, Recall, Shop, Jungle, Gank, Macro, Ward }

    private Mode _mode = Mode.Idle;
    private List<int>? _buildOrder;
    private float _nextBuyCheck;
    private float _nextDecision;
    private readonly BotProfile _profile;
    private readonly Personality _personality;
    private readonly BotSkill _skill;
    private readonly Random _mechanics;
    /// <summary>Aiming error only, so it does not shift any other draw.</summary>
    private readonly Random _aimRandom;
    /// <summary>Deliberate last-hit mistakes only, for the same reason.</summary>
    private readonly Random _lastHitRandom;
    private readonly Reactions _reactions;
    private readonly Random _random, _jungleRng;

    public GenericBot() : this(0) { }

    private readonly Navigation _navigation;
    private readonly Farming _farming;
    private readonly Trading _trading;
    private readonly Vision _vision;
    private readonly Support _support;
    private readonly Jungle _jungle;
    private readonly TeamPlay _teamPlay;
    private readonly Combat _combat;
    private readonly LaneDance _dance;
    private readonly Recall _recall;
    internal GenericBot(uint id)
    {
        _combat = new(this);
        _teamPlay = new(this);
        _jungle = new(this);
        _support = new(this);
        _vision = new(this);
        _trading = new(this);
        _farming = new(this);
        _navigation = new(this);
        _recall = new(this);
        _random = BotMatch.Stream(BotMatch.Seed, id, 0);
        _jungleRng = BotMatch.Stream(BotMatch.Seed, id, 1);
        var traits = BotMatch.Stream(BotMatch.Seed, id, 2);
        _profile = (BotProfile)traits.Next(Enum.GetValues<BotProfile>().Length);
        _personality = Personality.For(_profile, traits);
        _skill = id == 0 ? BotSkill.Expert : BotSkill.For(BotMatch.Stream(BotMatch.Seed, id, 3).Next(3));
        if (!BotMatch.Chaos)
        {
            _profile = BotProfile.Opportunist;
            _personality = new Personality(0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 1);
            _skill = BotSkill.Expert;
        }
        _mechanics = BotMatch.Stream(BotMatch.Seed, id, 4);
        _aimRandom = BotMatch.Stream(BotMatch.Seed, id, 6);
        _lastHitRandom = BotMatch.Stream(BotMatch.Seed, id, 7);
        _dance = new(this, BotMatch.Stream(BotMatch.Seed, id, 5));
        _reactions = new(this);
        _nextDecision = _random.NextSingle() * DecisionInterval;
    }

    private readonly BotMemory _memory = new();
    private bool _wasDead;
    private float _retreatUntil;
    private int _potionsBought;
    /// <summary>A laner chose to go home (not forced by low health): walk to a safe spot, then recall.</summary>
    private bool _voluntaryRecall;

    private ChampionKit Kit => SafeChampionKit(Owner);
    private bool UltimateReady => Owner.Spells[3] is { Level: > 0, State: SpellState.READY };
    private BotTuning Style => Owner.BotTuning;
    private float RecallHealth => Style.RecallHealth;
    private float BurstRetreat => Style.BurstRetreat;
    private float EngageAdvantage => Style.EngageAdvantage;

    private static float DecisionInterval => BotSettings.Current.DecisionInterval;
    private static float SightRange => BotSettings.Current.SightRange;

    public override void Update()
    {
        base.Update();
        if (Owner is { } paused && paused.IsAIPaused()) return; // the engine only checks this for AI scripts
        if (Owner is null || Owner.Stats.IsDead)
        {
            if (Owner != null)
            {
                float at = Game.Time.GameTime / 1000f;
                if (!_wasDead) NoteDeath(at);
                else ReportDeath(at);
                _wasDead = true;
                _vision.CancelWard();
                _jungle.OnDeath(GameSeconds);
                _trading.OnDeath();
                _support.OnDeath();
                _teamPlay.OnDeath();
                _farming.OnDeath();
                _navigation.OnDeath();
                _dance.OnDeath();
                _combat.ResetCombo();
                _recall.Reset();
                _voluntaryRecall = false;
                _mode = Mode.Idle;
            }
            _view.Lane = null;
            _view.Allies.Clear();
            _view.Turrets.Clear();
            _memory.OnDeath();
            _actions.Reset();
            _reactions.Reset();
            return;
        }

        float now = Game.Time.GameTime / 1000f;
        _wasDead = false;
        ReportDeath(now);
        WatchDecisions(now); // BotDecisions.cs: log only
        TrackHealth(now);
        if (IsLaner)
        {
            _navigation.TrackAttacks(now); // GenericBot.Attack.cs: every engine tick, for exact last-hit timing
            _farming.WatchLastHitOutcome(now); // GenericBot.Lane.cs: trace only
            if (BotCsTrace.Enabled) CsSample(now); // GenericBot.CsTrace.cs: reads the previous tick's gate
            _csGate = null;
            _farming.PlanLastHits(now); // GenericBot.LastHit.cs: before deciding, so nothing spends the attack
        }
        LevelUpAbilities();

        if (!TestGameStarted())
        {
            return;
        }
        _navigation.WatchProgress(now); // GenericBot.Baseline.cs
        if (now >= _nextDecision)
        {
            _nextDecision = now + DecisionInterval;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                Decide(now);
            }
            finally
            {
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                RecordDecisionCost(ms);
                TraceTick(now); // GenericBot.Trace.cs
            }
        }
        // Fast-tick recall monitor: catches incoming skillshots/global ults and lethal DoT while channeling.
        if (!Owner.ShopEnabled && Support.IsChampionRecalling(Owner))
        {
            if (_recall.FastTickMonitor(now))
            {
                return;
            }
        }
        if (HasSmite(Owner)) _jungle.SnatchEpic();
        // Fast-tick skillshot dodge: catches 0.25s cast wind-ups and in-flight missiles between decision ticks.
        if (!Owner.ShopEnabled && !Support.IsChampionRecalling(Owner) && !_combat.TickChannel() && !_navigation.IsWindingUp
            && !(IsLaner && _lane is not null && _trading.Stance == LaneStance.Flee))
        {
            var fastEnemies = EnemyChampions(SightRange).ToList();
            _reactions.Observe(fastEnemies, now);
            if (_reactions.Dodge(fastEnemies, now))
            {
                _dodgedAt = now;
                return;
            }
        }
        // Last hits are not the lane mode's business alone: a safe one is taken on a trip or between trades too.
        if (IsLaner && _lane is not null && !_combat.TickChannel()
            && !Support.IsChampionRecalling(Owner))
        {
            _farming.LaneFastTick(now); // GenericBot.Lane.cs
        }
    }

    /// <summary>Resolve safety gates before collecting and ranking compatible actions.</summary>
    private void Decide(float now)
    {
        _view = new();
        _view.Turrets = Game.ObjectManager.GetUnitsInRange(Owner.Position, 2000, true)
            .OfType<BaseTurret>().Where(t => t.Team != Owner.Team).ToList();
        _view.Allies = Game.ObjectManager.GetUnitsInRange(Owner.Position, 2000, true)
            .OfType<LaneMinion>().Where(m => m.Team == Owner.Team).ToList();

        // Laners: read the lane and the situation first (GenericBot.LaneView.cs, GenericBot.Trade.cs).
        ThreatGrid.EnsureFresh(Owner.Team, now);
        TrackEnemies(now);
        _combat.WatchHeadings(EnemyChampions(SightRange), now);
        ReadOrder(now); // GenericBot.Strategy.cs
        bool laner = IsLaner;
        if (laner)
        {
            BuildLaneView();
            if (_lane is not null)
            {
                _trading.AssessLane(now);
            }
        }

        if (Owner.ShopEnabled)
        {
            ShopAndHeal(now);
            if (_mode == Mode.Shop)
            {
                return;
            }
        }
        if (!Owner.ShopEnabled)
        {
            _voluntaryRecall = _voluntaryRecall && _mode == Mode.Recall;
        }

        _vision.Reconsider(now);
        _combat.DisableTogglesIfIdle(_mode is Mode.Fight or Mode.Gank);
        _combat.KeepUp();
        DrinkPotion(now); // GenericBot.Baseline.cs
        float hp = HealthRatio(Owner);
        var enemiesNear = EnemyChampions(SightRange).ToList();
        _reactions.Observe(enemiesNear, now);
        bool underTower = EnemyTurretTargetingMe() is not null;

        // Whatever else it is doing, a dying bot does not keep its Heal: standing and fighting is when most die.
        var closeBy = enemiesNear.Where(e => Vector2.Distance(e.Position, Owner.Position) < Math.Max(600f, e.GetTotalAttackRange()) + 350f).ToList();
        if (closeBy.Count > 0) _combat.UseDefensiveSummoners(closeBy);

        // 1a. Incoming burst or an enemy casting at us: pop a self shield / spell shield first. GenericBot.Combat.cs
        if (_combat.UseReactiveDefense(now))
        {
            _teamPlay.Withdraw();
            return;
        }

        // 1b. A turret shooting at us: escape turret range first even when low HP, before considering recall.
        bool burst = !(laner && _lane is not null) && enemiesNear.Count > 0 && RecentDamageRatio(now, 2f) >= BurstRetreat;
        bool committedKill = laner && _trading.Stance == LaneStance.AllIn && _trading.LaneTarget is not null && !underTower;
        // A dive that still works takes its shots; anything else gets out.
        bool diving = underTower && _dive is { Target.Stats.IsDead: false } dive && dive.Shots <= Math.Max(1, _expectedShots)
            && DiveWorks(dive.Target, dive.Turret, Estimate(dive.Target), now, out _);
        if (underTower && !diving && !Storming(EnemyTurretTargetingMe()))
        {
            _retreatUntil = now + (laner ? 0.6f : 1.5f);
            _teamPlay.Withdraw();
            _combat.UseDefensiveSummoners(enemiesNear);
            Doing("retreat from turret");
            Retreat();
            return;
        }

        // 1c. Health alone never decides: finish who dies first, and turn when walking away is only dying slower.
        _allOut = LastStand(enemiesNear, now, out var stand, out string standWhy);
        bool leaving = hp <= RecallHealth || laner && _trading.Stance == LaneStance.Flee || _mode is Mode.Recall or Mode.Retreat || now < _retreatUntil;
        if (_allOut && (leaving || !laner || standWhy != "finish the kill" || Estimate(stand!).Winning))
        {
            _voluntaryRecall = false;
            _vision.CancelWard();
            _teamPlay.Withdraw();
            // Healing up while the kill walks away is no reason to stand still; a channel that hits them is.
            _combat.DropHealingChannel();
            if (_navigation.IsWindingUp || _combat.TickChannel()) return;
            Doing($"{standWhy}: {stand!.Model}");
            _combat.Fight(stand);
            return;
        }

        // 2. Out of health: go home through the unified safe-recall planner. Once committed, require a healthier margin
        // before re-engaging, so a small heal tick doesn't bounce the bot straight back into a fight.
        if (hp <= RecallHealth || (_mode == Mode.Recall && !_voluntaryRecall && hp <= RecallHealth + 0.1f))
        {
            _voluntaryRecall = false;
            _vision.CancelWard();
            if (_jungle.GankTarget != null) _jungle.EndGank("recall", now, 20f);
            _teamPlay.Withdraw();
            if (enemiesNear.Count > 0 && _combat.TryFlashOut(enemiesNear, FlashSpotHome())) return;
            _recall.Tick(now, RecallUrgency.Emergency);
            return;
        }

        // 2b. Heavy burst (junglers) or continuing short turret retreat window.
        if (burst && enemiesNear.Any(e => Estimate(e).Winning)) burst = false; // it hurts, but we are winning
        // Nobody to lead a lane from here: a fight we would lose is left before it starts.
        if (!(laner && _lane is not null) && !NearOwnNexus && enemiesNear.Any(e => Vector2.Distance(e.Position, Owner.Position)
                < Math.Max(500f, e.GetTotalAttackRange()) + 350f && Estimate(e).Margin <= -0.25f))
            burst = true;
        if (!committedKill && (burst || now < _retreatUntil))
        {
            if (now >= _retreatUntil)
            {
                _retreatUntil = now + (laner ? 0.6f : 1.5f);
            }
            _teamPlay.Withdraw();
            _combat.UseDefensiveSummoners(enemiesNear);
            Doing("retreat from burst");
            if (_combat.TryFlashOut(enemiesNear, FlashSpotHome())) return;
            Retreat();
            return;
        }

        // Survival is resolved before ranking. Do not interrupt a cast or an attack wind-up
        // for an optional action. A threatened recall must still be able to cancel.
        bool lane = laner && _lane != null;
        bool fleeing = lane && _trading.Stance == LaneStance.Flee;
        if (!fleeing && (_combat.TickChannel() || _navigation.IsWindingUp)) return;
        if (Support.IsChampionRecalling(Owner) || _recall.IsEvading(now) && (_voluntaryRecall || hp <= RecallHealth + 0.1f))
        {
            _teamPlay.Withdraw();
            _recall.Tick(now, _voluntaryRecall ? RecallUrgency.Voluntary : RecallUrgency.Emergency);
            return;
        }

        if (!fleeing && !_voluntaryRecall && _reactions.Dodge(enemiesNear, now))
        {
            _dodgedAt = now;
            _teamPlay.Withdraw();
            return;
        }
        // A safe last hit about to be due beats poking, trading, pushing and leaving on a trip.
        if (lane && !fleeing && _farming.HoldForLastHit()) return;
        _actions.Begin(now);
        if (!fleeing && !_allOut && _teamPlay.TryUseTeleport(now))
        {
            return;
        }
        if (lane)
        {
            bool clear = !enemiesNear.Any(e => Vector2.Distance(e.Position, Owner.Position) < 1100)
                && !TestUnitUnderAttack(Owner);
            // Never decide to go home on the doorstep. A trip already under way is finished on foot.
            if (Owner.ShopEnabled) _voluntaryRecall = false;
            if (!Owner.ShopEnabled && (_voluntaryRecall || !CloseToHome) && (!fleeing || clear))
                _farming.ProposeRecall(now, fleeing && hp < 0.38f);

            _trading.ProposeCombat(fleeing, clear);
            if (!fleeing)
            {
                _teamPlay.ProposeOrder(enemiesNear);
                _support.Propose();
                _teamPlay.Propose(now);
                _vision.Propose(now);
                float farmDesire = _lane!.EnemyMinions.Count >= 4 && _lane.ClashRatio < 0.35f ? 0.65f : 0.35f;
                _actions.Offer(new(BotAction.Farm, farmDesire, "manage wave", Point: PointAt(_lane!, _lane!.Clash), BucketOverride: ActionBucket.Default));
            }
        }
        else
        {
            _teamPlay.ProposeOrder(enemiesNear);
            if (_jungle.GankTarget != null)
                _actions.Offer(new(BotAction.Gank, Math.Clamp(0.7f + Estimate(_jungle.GankTarget).Margin * 0.25f, 0.5f, 0.95f), "active gank", Point: _jungle.LastKnownGank, Rule: Interruption.Commit, BucketOverride: ActionBucket.Committed));
            if (_combat.PickChampionTarget(enemiesNear) is { } victim && _reactions.Ready(victim, now))
            {
                float margin = Estimate(victim).Margin;
                // A fight worth keeping is worth more than the next camp; only a fight yet to start competes with it.
                float least = victim == _combat.Engaged ? 0.62f : 0.4f;
                _actions.Offer(new(BotAction.Combat, Math.Clamp(0.6f + margin * 0.4f, least, 0.98f), "favorable fight", victim,
                    BucketOverride: margin >= 0.4f ? ActionBucket.Committed : ActionBucket.Opportunity));
            }
            if (Owner.BotRole == BotRole.Jungle)
                _actions.Offer(new(BotAction.Jungle, _jungle.Waiting ? 0.45f : 0.58f, "clear or evaluate camps", Point: _jungle.CurrentCamp?.Position, BucketOverride: ActionBucket.Opportunity));
            else
            {
                _teamPlay.ProposeHelp(now);
                _support.Propose();
            }
            _actions.Offer(new(BotAction.Farm, 0.30f, "farm without lane path", BucketOverride: ActionBucket.Default));
            _actions.Offer(new(BotAction.Walk, 0.10f, "walk lane", BucketOverride: ActionBucket.Default));
        }

        while (_actions.Next(out var proposal))
        {
            if (Execute(proposal, now, enemiesNear, lane))
            {
                if (proposal.Action is not (BotAction.Rotate or BotAction.Jungle or BotAction.Order)) _teamPlay.Withdraw();
                _actions.Accept(proposal, _trace.IsDebugEnabled ? TraceProposal : null);
                return;
            }
            if (_trace.IsDebugEnabled) TraceProposal(proposal, "unavailable");
        }
    }

    private bool NearOwnNexus => Vector2.Distance(Owner.Position, Owner.GetSpawnPosition()) < 3200f;

    private Vector2 FlashSpotHome()
    {
        var home = Owner.GetSpawnPosition() - Owner.Position;
        return home.LengthSquared() < 1f ? Owner.Position : _navigation.SafeWalkable(Owner.Position + Vector2.Normalize(home) * 400f);
    }

    private readonly ActionBoard _actions = new();

    private void TraceProposal(Proposal p, string outcome) =>
        _trace.Debug($"{TraceName} {GameSeconds:F2}s {outcome} {p.Action} {p.Score} {p.Reason} target={p.Target?.NetId} point={p.Point}");

    private bool Execute(Proposal p, float now, List<Champion> enemies, bool lane)
    {
        switch (p.Action)
        {
            case BotAction.Combat when lane:
                if (!_trading.LaneCombatTick(now)) return false;
                if (_mode != Mode.Recall) _mode = Mode.Fight;
                return true;
            case BotAction.Combat:
                if (p.Target is not Champion victim || !victim.IsVisibleByTeam(Owner.Team)) return false;
                if (Owner.BotRole == BotRole.Jungle && _jungle.CurrentCamp is { } camp && JungleCamps.IsScuttle(camp))
                {
                    BotTeamCoordinator.CallForHelp(Owner, Owner.Position, now);
                }
                Doing($"fight {victim.Model}");
                _combat.Fight(victim);
                return true;
            case BotAction.Recall:
                if (!_voluntaryRecall) TraceEvent($"recall: {p.Reason}");
                _vision.CancelWard();
                _voluntaryRecall = true;
                _recall.Tick(now, RecallUrgency.Voluntary);
                return true;
            case BotAction.Help:
                if (!_teamPlay.TeamPreFight(now, enemies)) return false;
                _mode = Mode.Macro;
                return true;
            case BotAction.Rotate:
                if (!_teamPlay.MacroTick(now, enemies)) return false;
                _mode = Mode.Macro;
                return true;
            case BotAction.Order:
                if (!_teamPlay.OrderTick(now, enemies)) return false;
                if (_mode != Mode.Recall || !_voluntaryRecall) _mode = Mode.Macro;
                return true;
            case BotAction.Protect:
            case BotAction.Support:
                if (!_support.SupportTick(now, enemies)) return false;
                if (_mode != Mode.Retreat) _mode = _vision.Destination.HasValue ? Mode.Ward : Mode.Lane;
                return true;
            case BotAction.Ward:
                if (!_vision.WardTick(now)) return false;
                _mode = Mode.Ward;
                return true;
            case BotAction.Farm:
                if (!lane) return _farming.LegacyFarmOrSiege();
                _mode = Mode.Lane;
                _farming.LaneTick(now);
                return true;
            case BotAction.Gank: return _jungle.GankTick(now, enemies);
            case BotAction.Jungle: return _jungle.JungleTick(now, enemies);
            case BotAction.Walk:
                _mode = Mode.Lane;
                Doing("walk lane");
                return IssueMoveOrder();
            default: throw new ArgumentOutOfRangeException(nameof(p));
        }
    }

    #region Perception

    /// <summary>Remembers where each enemy champion was last seen (for invade safety).</summary>
    private void TrackEnemies(float now)
    {
        foreach (var enemy in Game.ObjectManager.GetAllChampions())
        {
            _memory.Observe(Owner, enemy, now);
        }
    }

    /// <summary>True for a champion carrying Smite (how a jungler is recognised, bot or human).</summary>
    internal static bool HasSmite(Champion champion)
    {
        for (int i = 0; i < 2; i++)
        {
            if (SummonerSpellValues.IsSmite(champion.Spells[(int)SpellSlotType.SummonerSpellSlots + i]?.SpellName))
            {
                return true;
            }
        }
        return false;
    }

    private static float HealthRatio(AttackableUnit unit) =>
        unit.Stats.HealthPoints.Total > 0 ? unit.Stats.CurrentHealth / unit.Stats.HealthPoints.Total : 0;

    private void TrackHealth(float now) => _memory.RecordHealth(now, Owner.Stats.CurrentHealth);

    private float RecentDamageRatio(float now, float window) =>
        _memory.Damage(now, window, Owner.Stats.CurrentHealth, Owner.Stats.HealthPoints.Total);

    private IEnumerable<Champion> EnemyChampions(float range) =>
        Game.ObjectManager.GetUnitsInRange(Owner.Position, range, true)
            .OfType<Champion>()
            .Where(c => c.Team != Owner.Team && c.IsTargetable && c.IsVisibleByTeam(Owner.Team));

    private IEnumerable<AttackableUnit> Units(Vector2 center, float range, bool enemies) =>
        Game.ObjectManager.GetUnitsInRange(center, range, true)
            .Where(u => u != Owner && u.IsTargetable && (enemies ? u.Team != Owner.Team : u.Team == Owner.Team))
            .Where(u => !enemies || u.IsVisibleByTeam(Owner.Team));

    private BaseTurret? EnemyTurretTargetingMe() =>
        _view.Turrets.FirstOrDefault(t => Vector2.Distance(t.Position, Owner.Position) <= 1000 && t.TargetUnit == Owner);

    private BaseTurret? EnemyTurretCovering(Vector2 pos) =>
        _view.Turrets.FirstOrDefault(t => Vector2.Distance(t.Position, pos) <= t.GetTotalAttackRange() + Owner.CollisionRadius + 50);

    /// <summary>
    /// The last turrets, at the Nexus: a healthy group that outnumbers everybody they have left takes turns with the
    /// shots instead of waiting for a wave. Whoever is under half steps out and the turret goes for the next one.
    /// </summary>
    private bool Storming(BaseTurret? turret)
    {
        if (turret is null || _order is not { Job: TeamJob.Take } || HealthRatio(Owner) < 0.5f
            || Nexus.GetNexus(turret.Team) is not { } nexus || Vector2.Distance(turret.Position, nexus.Position) > 1500f) return false;
        var all = Game.ObjectManager.GetAllChampions();
        int group = all.Count(a => a.Team == Owner.Team && !a.Stats.IsDead && HealthRatio(a) >= 0.5f && Vector2.Distance(a.Position, Owner.Position) < 1400f);
        return group >= 3 && group > all.Count(e => e.Team != Owner.Team && !e.Stats.IsDead);
    }

    /// <summary>True if friendly minions are inside the turret's range to take its shots.</summary>
    private bool TurretIsTanked(BaseTurret turret) =>
        _view.Allies.Count(m => Vector2.Distance(m.Position, turret.Position) <= turret.GetTotalAttackRange()) >= 2;

    #endregion


    #region Retreat, recall, shop

    private void Retreat()
    {
        _mode = Mode.Retreat;
        ClearUnitAIAttackTarget();
        if (_lane is { } lane && OffLane(lane, Owner.Position) < 1200f)
        {
            // A laner backs off down its own lane. The nearest turret can be another lane's, across the jungle.
            IssueMoveToPositionOrder(_navigation.SafeWalkable(PointAt(lane, lane.MyProgress - 700f)));
            return;
        }
        if (!TestUnitAISafePositionValid() || TestUnitAIIsInSafeRange(80))
        {
            ComputeUnitAISafePosition(700, false, true);
        }
        if (GetUnitAISafePosition(out var safe))
        {
            IssueMoveToPositionOrder(safe);
        }
    }

    /// <summary>Routes emergency/jungler recalls through the unified safe-recall planner.</summary>
    private void GoHome(List<Champion> enemiesNear) =>
        _recall.Tick(GameSeconds, RecallUrgency.Emergency);

    /// <summary>
    /// Whether the champion spends mana or energy. The other resources (Blood Well, fury, heat, ferocity...) start empty
    /// and fill by fighting, so a low value must never keep a bot in base, send it home or stop it from casting.
    /// </summary>
    private bool UsesMana => Owner.Stats.ManaPoints.Total > 0 &&
        Owner.Stats.PrimaryAbilityResourceType is PrimaryAbilityResourceType.MANA or PrimaryAbilityResourceType.Energy;

    /// <summary>Share of mana or energy left (0..1); always full for champions without either.</summary>
    private float ManaRatio() => UsesMana ? Owner.Stats.CurrentMana / Owner.Stats.ManaPoints.Total : 1f;

    private void ShopAndHeal(float now)
    {
        _mode = Mode.Shop;
        _voluntaryRecall = false;
        _recall.Reset();
        _lastShopVisit = now;
        Doing("shop/heal in base");
        if (now >= _nextBuyCheck)
        {
            _nextBuyCheck = now + 0.5f;
            // GenericBot.Ward.cs: trinket, wards
            if (_vision.BuyVision() || BuyNext()) _shoppingUntil = now + 0.6f;
        }

        bool healthy = now >= _shoppingUntil && HealthRatio(Owner) >= 0.95f && ManaRatio() >= 0.9f;
        if (healthy)
        {
            _mode = Mode.Lane;
        }
        else if (IsLaner && Vector2.Distance(Owner.Position, Owner.GetSpawnPosition()) > 150f)
        {
            // Stand on the fountain while healing: an order left over from before the recall (or the step out of
            // the shop) would otherwise carry us out of shop range and back to lane half-healed.
            IssueMoveFine(Owner.GetSpawnPosition());
        }
    }

    /// <summary>Stay for the next purchase before walking out.</summary>
    private float _shoppingUntil;

    /// <summary>Buys the next step of the build. False once there is nothing left the gold can buy.</summary>
    private bool BuyNext()
    {
        _buildOrder ??= LoadBuildOrder();
        RefreshAdaptiveBuild(GameSeconds);
        int regularSlots = Owner.ItemInventory.GetItems().Count(i => Owner.ItemInventory.GetItemSlot(i) < 6);
        foreach (int itemId in _buildOrder)
        {
            // Something the shop will never sell us must not hold up the rest of the build.
            if (OwnsOrBuiltInto(itemId) || IsItemRefused(itemId) || IsBlockedByExistingBoots(itemId))
            {
                continue;
            }
            // Stop re-buying Health Potions once past early game or when inventory slots are filling up.
            if (itemId == HealthPotion && (_potionsBought >= 3 || regularSlots >= 4))
            {
                continue;
            }
            bool bought = TryBuyTowards(itemId);
            // If all 6 regular slots are full and an unused Health Potion is blocking the next real item or component,
            // sell the potion only when doing so enables an immediate purchase.
            if (!bought && !IsConsumable(itemId) && regularSlots >= 6)
            {
                var potion = Owner.ItemInventory.GetItems()
                    .FirstOrDefault(i => i.ItemData.Id == HealthPotion && Owner.ItemInventory.GetItemSlot(i) < 6);
                if (potion is not null)
                {
                    float refund = potion.ItemData.TotalPrice * potion.ItemData.SellBackModifier;
                    if (BestPurchase(itemId, Owner.GoldOwner.Gold + refund) > 0 && Owner.ItemInventory.SellItem(potion))
                    {
                        TraceEvent($"sold Health Potion to free slot for {itemId}");
                        bought = TryBuyTowards(itemId);
                    }
                }
            }
            // Can't afford this item or any part of it yet: wait for more gold rather than skipping ahead.
            // A drunk potion is only replaced with spare change and never holds up the build.
            if (bought || !IsConsumable(itemId)) return bought;
        }
        return false;
    }

    /// <summary>Prevents bots from buying a second pair of boots while still allowing upgrades
    /// (Boots of Speed 1001 -&gt; Tier 2 -&gt; Enchantment).</summary>
    internal bool IsBlockedByExistingBoots(int itemId)
    {
        var target = ContentManager.GetItemData(itemId);
        if (target?.IsBoots != true || itemId == BootsOfSpeed)
        {
            return false;
        }
        var targetParts = target.Recipe?.Items;
        foreach (var owned in Owner.ItemInventory.GetItems())
        {
            if (owned.ItemData?.IsBoots != true || owned.ItemData.Id == BootsOfSpeed)
            {
                continue;
            }
            bool isUpgrade = targetParts is not null && targetParts.Any(p => p is not null && p.Id == owned.ItemData.Id);
            if (!isUpgrade)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Checks Riot's recommended-item block summoner filters (e.g. showIfSummonerSpell/hideIfSummonerSpell for Smite).</summary>
    internal static bool MatchesRecommendedBlockSummoners(JToken block, Champion champ)
    {
        bool HasSpell(string spellName) =>
            champ.Spells[(int)SpellSlotType.SummonerSpellSlots]?.SpellName.Equals(spellName, StringComparison.OrdinalIgnoreCase) == true
            || champ.Spells[(int)SpellSlotType.SummonerSpellSlots + 1]?.SpellName.Equals(spellName, StringComparison.OrdinalIgnoreCase) == true;

        string showIf = block.Value<string>("showIfSummonerSpell") ?? "";
        if (!string.IsNullOrEmpty(showIf) && !HasSpell(showIf))
        {
            return false;
        }
        string hideIf = block.Value<string>("hideIfSummonerSpell") ?? "";
        if (!string.IsNullOrEmpty(hideIf) && HasSpell(hideIf))
        {
            return false;
        }
        return true;
    }

    /// <summary>True if the item is owned, or already used up in a bigger item we own (e.g. a Machete that became
    /// a Stalker's Blade), so the build order doesn't buy it again.</summary>
    private bool OwnsOrBuiltInto(int itemId)
    {
        if (Owner.ItemInventory.HasItem(itemId))
        {
            return true;
        }
        static bool InRecipe(Chronobreak.GameServer.Inventory.ItemData? data, int id, int depth)
        {
            if (data?.Recipe?.Items is null || depth > 4)
            {
                return false;
            }
            return data.Recipe.Items.Any(p => p is not null && (p.Id == id || InRecipe(p, id, depth + 1)));
        }
        return Owner.ItemInventory.GetItems().Any(i => InRecipe(i.ItemData, itemId, 0));
    }

    /// <summary>Buys the item, or the most expensive affordable component still missing from its recipe.</summary>
    private bool TryBuyTowards(int itemId)
    {
        if (UnitAIBuyItem((uint)itemId))
        {
            TraceEvent($"bought {itemId} ({ContentManager.GetItemData(itemId)?.Name}), gold left {Owner.GoldOwner.Gold:0}");
            if (itemId == 2003) _potionsBought++;
            return true;
        }
        var data = ContentManager.GetItemData(itemId);
        if (data?.Recipe?.Items is null)
        {
            return false;
        }
        foreach (var part in data.Recipe.Items.Where(p => p is not null).OrderByDescending(p => p.TotalPrice))
        {
            if (!Owner.ItemInventory.HasItem(part.Id) && TryBuyTowards(part.Id))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Reads DATA/Characters/{Champion}/Recommended/{Champion}SR.json (starting, essential, offensive, defensive blocks).
    /// </summary>
    private List<int> LoadBuildOrder()
    {
        // Role builds (jungle items, support gold items) come first; otherwise the champion's recommended build.
        var roleBuild = Owner.BotRole switch
        {
            BotRole.Jungle => _jungle.JungleBuild(),
            BotRole.Support => _support.SupportBuild(),
            _ => null
        };
        if (roleBuild is { Count: > 0 })
        {
            return roleBuild;
        }

        var order = new List<int>();
        string file = Path.Combine(ContentManager.ContentPath, "DATA", "Characters", Owner.Model, "Recommended", $"{Owner.Model}SR.json");
        try
        {
            if (File.Exists(file))
            {
                var json = JObject.Parse(File.ReadAllText(file));
                foreach (var block in json["blocks"] ?? new JArray())
                {
                    string type = block.Value<string>("type") ?? "";
                    if (type is "consumables" || !MatchesRecommendedBlockSummoners(block, Owner))
                    {
                        continue;
                    }
                    foreach (var item in block["items"] ?? new JArray())
                    {
                        if (int.TryParse(item.Value<string>("id"), out int id) && !order.Contains(id))
                        {
                            order.Add(id);
                        }
                    }
                }
            }
        }
        catch (Exception e)
        {
            _logger.Warn($"Bot {Owner.Name}: could not read {file}: {e.Message}");
        }

        if (order.Count == 0)
        {
            order.AddRange(FallbackBuildOrder());
            _logger.Warn($"Bot {Owner.Name}: no recommended build for {Owner.Model}, using a role-appropriate generic build.");
        }
        return order;
    }

    /// <summary>Role-aware fallback build when a champion lacks a recommended item JSON (fixes B9).</summary>
    internal List<int> FallbackBuildOrder()
    {
        if (Owner.BotRole == BotRole.Support)
            return _support.SupportBuild();

        var (roles, tags) = Jungle.ReadChampionRoles(Owner.Model);
        bool isMage = roles.Contains("MAGE") || tags.Contains("mage");
        bool isTank = roles.Contains("TANK") || tags.Contains("tank");
        bool isSupport = roles.Contains("SUPPORT") || tags.Contains("support");
        bool isMarksman = roles.Contains("MARKSMAN") || tags.Contains("marksman");

        if (isMage && !isMarksman)
            return [1056, 2003, 1001, 3020, 3165, 3089, 3157]; // Doran's Ring -> Sorc Shoes -> Morello -> Rabadon -> Zhonya
        if (isTank)
            return [1054, 2003, 1001, 3047, 3068, 3065, 3143]; // Doran's Shield -> Tabi -> Sunfire -> Spirit Visage -> Randuin
        if (isSupport)
            return _support.SupportBuild();
        return [1055, 2003, 1001, 3047, 3071, 3065, 3143];     // Doran's Blade -> AD bruiser/marksman fallback
    }

    #endregion

    #region Leveling

    private void LevelUpAbilities()
    {
        if (Owner.Experience.SpellTrainingPoints.TrainingPoints == 0)
        {
            return;
        }
        // Train R whenever possible. Unlock all basic slots before specializing.
        if (LevelUpUnitSpell(Owner, SpellbookType.SPELLBOOK_CHAMPION, 3))
        {
            return;
        }
        foreach (int slot in Kit.Training)
        {
            if (Owner.Spells[slot]?.Level == 0 && LevelUpUnitSpell(Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
            {
                return;
            }
        }
        foreach (int slot in Kit.Training)
        {
            if (LevelUpUnitSpell(Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
            {
                return;
            }
        }
    }

    #endregion
}
