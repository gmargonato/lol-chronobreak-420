using Chronobreak.GameServer;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.Scripting.CSharp.Converted;

namespace AIScripts;

public class Minions: CAIScript
{
    protected float MAX_ENGAGE_DISTANCE;
    protected float FEAR_WANDER_DISTANCE;
    protected float DELAY_FIND_ENEMIES;
    public override bool OnInit()
    {
        SetState(AIState.AI_IDLE);
        InitTimer(TimerFindEnemies, DELAY_FIND_ENEMIES, true);
        InitTimer(TimerMoveForward, 0, true);
        InitTimer(TimerAntiKite, 4, false);
        InitTimer(TimerFeared, 1, true);
        InitTimer(TimerFlee, 0.5f, true);
        StopTimer(TimerAntiKite);
        StopTimer(TimerFeared);
        StopTimer(TimerFlee);
        return false;
    }
    protected virtual void TimerFindEnemies(){}
    protected virtual void TimerMoveForward(){}
    protected virtual void TimerDistanceScan(){}
    protected virtual void TimerCheckAttack(){}
    protected virtual void FindTargetOrMove(){}
    public override void OnTargetLost(LostTargetEvent eventType, AttackableUnit target)
    {
        var state = GetState();
        switch (state)
        {
            case AIState.AI_HALTED:
                return;
            case AIState.AI_ATTACKMOVE_ATTACKING or AIState.AI_TAUNTED:
                FindTargetOrMove();
                break;
        }
    }
    public override void OnPathToTargetBlocked()
    {
        var state = GetState();
        switch (state)
        {
            case AIState.AI_HALTED:
                return;
            case AIState.AI_ATTACKMOVE_ATTACKING:
                AddToIgnore(0.1f);
                FindTargetOrMove();
                break;
        }
    }
    // How long a minion stays on a champion after that champion's last hit on an ally (ms).
    private const float CHAMPION_AGGRO_TIME = 3000;
    private float _championAggroEnd;
    private float _nextCollisionScan;

    // The second argument is the minion itself (ObjAIBase.CallForHelp): the one to attack is the attacker.
    public override void OnCallForHelp(ObjAIBase attacker, ObjAIBase victim)
    {
        if (Me is not LaneMinion minion || !CanHelpAgainst(attacker)) return;
        // Two champions trading must not pull the minion back and forth.
        var current = minion.ChampionAggro;
        if (current != null && current != attacker && Me.TargetUnit == current && Game.Time.GameTime < _championAggroEnd) return;

        var previous = minion.ChampionAggro;
        minion.ChampionAggro = attacker;
        if (!minion.CanChaseChampion(attacker))
        {
            minion.ChampionAggro = previous;
            return;
        }
        _championAggroEnd = Game.Time.GameTime + CHAMPION_AGGRO_TIME;
        AttackAggressor(minion);
    }

    private bool CanHelpAgainst(AttackableUnit attacker)
    {
        return GetState() is AIState.AI_ATTACKMOVESTATE or AIState.AI_ATTACKMOVE_ATTACKING
               && !attacker.Stats.IsDead && !IsTargetIgnored(attacker) && Me.IsValidTarget(attacker);
    }

    private void AttackAggressor(LaneMinion minion)
    {
        // A swing already started is finished first; UpdateChampionAggro switches afterwards.
        if (Me.TargetUnit == minion.ChampionAggro || !LastAutoAttackFinished()) return;
        SetStateAndCloseToTarget(AIState.AI_ATTACKMOVE_ATTACKING, minion.ChampionAggro);
        ResetAndStartTimer(TimerAntiKite);
    }

    /// <summary>Takes up a pending call for help, or goes back to the wave once it is over.</summary>
    protected void UpdateChampionAggro()
    {
        if (Me is not LaneMinion { ChampionAggro: { } champion } minion) return;
        bool over = Game.Time.GameTime >= _championAggroEnd;
        if (!over && CanHelpAgainst(champion) && minion.CanChaseChampion(champion))
        {
            AttackAggressor(minion);
            return;
        }
        if (Me.TargetUnit != champion)
        {
            minion.ChampionAggro = null;
        }
        else if (LastAutoAttackFinished())
        {
            minion.ChampionAggro = null;
            // Picks by the normal priorities again, so minions come before a champion who stopped.
            if (GetState() == AIState.AI_ATTACKMOVE_ATTACKING) FindTargetOrMove();
        }
    }
    public override void OnFearBegin()
    {
        if (GetState() == AIState.AI_HALTED) return;
        var wanderPoint = MakeWanderPoint(GetFearLeashPoint(), FEAR_WANDER_DISTANCE);
        SetStateAndMove(AIState.AI_FEARED, wanderPoint);
        TurnOffAutoAttack(StopReason.IMMEDIATELY);
        ResetAndStartTimer(TimerFeared);
    }
    public override void OnFearEnd()
    {
        if (GetState() == AIState.AI_HALTED) 
            return;
        StopTimer(TimerFeared);
        FindTargetOrMove();
    }
    protected virtual void TimerFeared()
    {
        if (GetState() == AIState.AI_HALTED) 
            return;
        var wanderPoint = MakeWanderPoint(GetFearLeashPoint(), FEAR_WANDER_DISTANCE);
        SetStateAndMove(AIState.AI_FEARED, wanderPoint);
    }
    public override void OnFleeBegin()
    {
        if (GetState() == AIState.AI_HALTED) 
            return;
        var fleePoint = MakeFleePoint();
        SetStateAndMove(AIState.AI_FLEEING, fleePoint);
        TurnOffAutoAttack(StopReason.IMMEDIATELY);
        ResetAndStartTimer(TimerFlee);
    }
    public override void OnFleeEnd()
    {
        if (GetState() == AIState.AI_HALTED) 
            return;
        StopTimer(TimerFlee);
        FindTargetOrMove();
    }
    protected virtual void TimerFlee()
    {
        if (GetState() == AIState.AI_HALTED) 
            return;
        var fleePoint = MakeFleePoint();
        SetStateAndMove(AIState.AI_FLEEING, fleePoint);
    }
    public override void OnCanMove()
    {
        if (GetState() == AIState.AI_HALTED) 
            return;
        NetSetState(AIState.AI_IDLE);
        FindTargetOrMove();
    }
    public override void OnCanAttack()
    {
        if (GetState() == AIState.AI_HALTED) 
            return;
        NetSetState(AIState.AI_IDLE);
        FindTargetOrMove();
    }
    protected virtual void TimerAntiKite()
    {
        if (GetState() == AIState.AI_HALTED) 
            return;
        if (GetState() != AIState.AI_ATTACKMOVE_ATTACKING || !IsMoving())
            return;
        AddToIgnore(0.1f);
        FindTargetOrMove();
    }
    public override bool OnCollisionEnemy(AttackableUnit y)
    {
        var state = GetState();
        if (state == AIState.AI_HALTED)
            return false;
        if (state is AIState.AI_TAUNTED or AIState.AI_FEARED or AIState.AI_FLEEING)
            return true;
        if (!Me.IsValidTarget(y) || IsTargetIgnored(y))
            return false;
        if (y is Champion && Me is LaneMinion minion && !minion.CanChaseChampion(y))
            return false;
        if (Me.TargetUnit == y || !LastAutoAttackFinished())
            return false;

        SetStateAndCloseToTarget(AIState.AI_ATTACKMOVE_ATTACKING, y);
        return false;
    }
    public override bool OnCollisionOther(AttackableUnit y)
    {
        var state = GetState();
        if (state == AIState.AI_HALTED) 
            return false;
        if (state is AIState.AI_TAUNTED or AIState.AI_FEARED or AIState.AI_FLEEING) 
            return true;
        if (state != AIState.AI_ATTACKMOVESTATE || !LastAutoAttackFinished())
            return false;
        float now = Game.Time.GameTime;
        if (now < _nextCollisionScan)
            return false;
        var target = FindTargetInAcR();
        if (target != null)
            SetStateAndCloseToTarget(AIState.AI_ATTACKMOVE_ATTACKING, target);
        else
            _nextCollisionScan = now + 250f;
        return false;
    }
    public override void OnReachedDestinationForGoingToLastLocation()
    {
        if (GetState() == AIState.AI_HALTED) return;
        NetSetState(AIState.AI_IDLE);
        TimerDistanceScan();
        TimerCheckAttack();
    }
    public override void HaltAI()
    {
        StopTimer(TimerFindEnemies);
        StopTimer(TimerMoveForward);
        StopTimer(TimerAntiKite);
        StopTimer(TimerFeared);
        TurnOffAutoAttack(StopReason.IMMEDIATELY);
        NetSetState(AIState.AI_HALTED);
    }
}