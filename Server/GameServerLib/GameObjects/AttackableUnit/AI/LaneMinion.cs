using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.StatsNS;

namespace Chronobreak.GameServer.GameObjects.AttackableUnits.AI;

public class LaneMinion : Minion
{
    internal static List<LaneMinion> Manager = [];
    /// <summary>
    /// Const waypoints that define the minion's route
    /// </summary>
    public List<Vector2> PathingWaypoints { get; }
    /// <summary>
    /// Name of the Barracks that spawned this lane minion.
    /// </summary>
    public Barrack BarrackSpawn { get; }
    /// <summary>The raw type sent to the client. Its numbering depends on the map: compare <see cref="Kind"/> instead.</summary>
    internal int MinionSpawnType { get; }
    /// <summary>The minion's type as one of the MINION_TYPE_* values, on every map.</summary>
    internal MinionSpawnType Kind { get; init; }
    public bool SpawnTypeOverride { get; set; }

    public override bool SpawnShouldBeHidden => false;

    /// <param name="waveType">The type's name in the level script's wave table.</param>
    internal static MinionSpawnType KindOf(string waveType) => waveType.ToUpperInvariant() switch
    {
        "SUPER" => GameServerCore.Enums.MinionSpawnType.MINION_TYPE_SUPER,
        "CANNON" => GameServerCore.Enums.MinionSpawnType.MINION_TYPE_CANNON,
        "CASTER" => GameServerCore.Enums.MinionSpawnType.MINION_TYPE_CASTER,
        _ => GameServerCore.Enums.MinionSpawnType.MINION_TYPE_MELEE
    };

    public LaneMinion(
        string name,
        string model,
        Vector2 position,
        Barrack barrackSpawn,
        MinionData minionData,
        int minionSpawnType,
        int level,
        string AIScript = "Minion.lua"
    ) : base(null, position, model, name, barrackSpawn.Team, AIScript: AIScript)
    {
        _aiPaused = false;
        IsLaneMinion = true;
        BarrackSpawn = barrackSpawn;
        MinionSpawnType = minionSpawnType;
        PathingWaypoints = GetLaneMinionWaypoints();

        LevelUp(level, false);

        HealthBonus = minionData.BonusHealth;
        DamageBonus = minionData.BonusAttack;

        //Check
        Stats.HealthPoints.FlatBonus = minionData.BonusHealth;
        Stats.AttackDamage.FlatBonus = minionData.BonusAttack;
        Stats.Armor.BaseValue = minionData.Armor;
        Stats.MagicResist.BaseValue = minionData.MagicResistance;
        Stats.GoldGivenOnDeath.BaseValue = minionData.GoldGiven;
        Stats.ExpGivenOnDeath.BaseValue = minionData.ExpGiven;
        Stats.HealthSetToMax();

        MinionFlags = MinionFlags.IsMinion;

        StopMovement();

        MoveOrder = OrderType.Hold;
        Replication = new ReplicationLaneMinion(this);
        Manager.Add(this);
    }

    public override void Die(DeathData data)
    {
        base.Die(data);
        Manager.Remove(this);
    }

    // Targeting radius of the structures that are far bigger than their 40 unit collision radius
    // (ObjectCFG.cfg). Without it a melee minion can never get within reach of them.
    private const float NexusRadius = 319f;
    private const float InhibitorRadius = 185f;

    /// <summary>
    /// Only structures count the target's size: champions, turrets and attacks between units keep their range.
    /// </summary>
    public override float GetTotalAttackRange(AttackableUnit? target)
    {
        return GetTotalAttackRange() + target switch
        {
            Nexus => NexusRadius,
            Inhibitor => InhibitorRadius,
            BaseTurret turret => turret.CollisionRadius,
            _ => 0
        };
    }

    /// <summary>The champion this minion is answering a call for help against.</summary>
    public AttackableUnit? ChampionAggro { get; set; }

    /// <summary>
    /// Used both to pick and to drop a champion, so a minion never acquires one it would abandon at once.
    /// Aggro from a call for help chases as far as the minion can see targets.
    /// </summary>
    public bool CanChaseChampion(AttackableUnit champion)
    {
        float leash = GetTotalAttackRange() + GlobalData.AIAttackTargetSelectionVariables.MinionTargetingHeroBoost;
        if (champion == ChampionAggro)
        {
            leash = Math.Max(leash, Stats.AcquisitionRange.Total + CollisionRadius);
        }
        return Vector2.DistanceSquared(Position, champion.Position) <= leash * leash;
    }

    public override void CallForHelp(ObjAIBase attacker, ObjAIBase target)
    {
        if (attacker is Champion && target is Champion)
        {
            base.CallForHelp(attacker, target);
        }
    }

    public override int GetTargetPriority(AttackableUnit target, AttackableUnit victim = null)
    {
        return target switch
        {
            Champion when victim is Champion => 1,
            LaneMinion when victim is Champion => 2,
            LaneMinion when victim is LaneMinion => 3,
            BaseTurret when victim is LaneMinion => 4,
            Champion when victim is LaneMinion => 5,
            LaneMinion => 6,
            Champion => 7,
            _ => 8
        };

        /*
        Other possible classifiers:
        return target switch
        {
            Champion when victim is Champion => 1,
            LaneMinion when victim is Champion => 2,
            LaneMinion => 5,
            Champion => 6,
            _ => 7
        };
        
        return target switch
        {
            Champion when victim is Champion => 1,
            LaneMinion m when victim is Champion => (MinionSpawnType)m.MinionSpawnType switch
            {
                GameServerCore.Enums.MinionSpawnType.MINION_TYPE_SUPER
                    or GameServerCore.Enums.MinionSpawnType.MINION_TYPE_CANNON => 2,
                GameServerCore.Enums.MinionSpawnType.MINION_TYPE_MELEE => 3,
                GameServerCore.Enums.MinionSpawnType.MINION_TYPE_CASTER => 4,
            },
            LaneMinion m when victim is LaneMinion => (MinionSpawnType)m.MinionSpawnType switch
            {
                GameServerCore.Enums.MinionSpawnType.MINION_TYPE_SUPER
                    or GameServerCore.Enums.MinionSpawnType.MINION_TYPE_CANNON => 5,
                GameServerCore.Enums.MinionSpawnType.MINION_TYPE_MELEE => 6,
                GameServerCore.Enums.MinionSpawnType.MINION_TYPE_CASTER => 7,
            },
            BaseTurret when victim is LaneMinion => 8,
            Champion when victim is LaneMinion => 9,
            LaneMinion => 10,
            Champion => 11,
            _ => 12
        };
        */
    }

    public override bool IsValidTarget(AttackableUnit target)
    {
        return this.Team.GetEnemyTeam() == target.Team && base.IsValidTarget(target);
    }

    protected override void OnSpawn(int userId, TeamId team, bool doVision)
    {
        if (SpawnTypeOverride)
        {
            Game.PacketNotifier.NotifyMinionSpawned(this, userId, team, doVision);
        }
        else
        {
            Game.PacketNotifier.NotifyLaneMinionSpawned(this, userId, doVision);
        }
    }

    internal List<Vector2> GetLaneMinionWaypoints()
    {
        List<Vector2> toReturn = new(Game.Map.NavigationPoints[BarrackSpawn.Lane].Select(x => x.Position));

        if (Vector2.Distance(Position, toReturn.Last()) < Vector2.Distance(Position, toReturn.First()))
        {
            toReturn.Reverse();
        }

        //Hack?
        toReturn.Add(Barrack.GetBarrack(BarrackSpawn.Team is TeamId.TEAM_ORDER ? TeamId.TEAM_CHAOS : TeamId.TEAM_ORDER, BarrackSpawn.Lane).Position);

        return toReturn;
    }
}