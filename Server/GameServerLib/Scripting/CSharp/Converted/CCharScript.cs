
using System.Numerics;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.Scripting.Lua;

namespace Chronobreak.GameServer.Scripting.CSharp.Converted;

public class CCharScript : CScript, ICharScript, IBotChampionGuide
{
    // BOTS ONLY: see IBotChampionGuide
    public virtual string? BotCombatStyle => null;
    public virtual int[]? BotOffenseOrder => null;
    public virtual int[]? BotSkillOrder => null;
    public virtual float BotManaReserve => -1f;
    public virtual int BotSpikeLevel => 0;
    public virtual float BotEscapeHealth => -1f;
    public virtual Vector2? BotDesiredStep(AttackableUnit? target) => null;
    protected int level
    {
        //TODO: Make a normal way to get the level
        get
        {
            return Functions.GetLevel(owner);
        }
    }

    protected new ObjAIBase owner => _owner;

    private ObjAIBase _owner = null!;
    public void Init(ObjAIBase owner, Spell spell)
    {
        base.Init(owner, owner, null);
        base.Activate(); //TODO: Move to Activate
        _owner = owner;
        //_spell = spell;
        ApiEventManager.OnLevelUp.AddListener(this, owner, unit => SetVarsByLevel()); //TODO: Move to Activate
    }

    public virtual void SetVarsByLevel() { }

    public virtual void OnActivate()
    {
    }

    public virtual void OnDeactivate()
    {
    }
}