using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// Working implementations of the AI helpers used by champion behaviour trees (bots).
/// They act on <see cref="BehaviourTree.Owner"/>, the bot champion running the tree.
/// </summary>
public partial class BehaviourTree
{
    // Inventory slot N's active spell lives in spell slot N + 6.
    private const int ITEM_ACTIVE_OFFSET = (int)SpellSlotType.InventorySlots;
    private AttackableUnit? _aiAttackTarget;
    private AttackableUnit? _aiAssistTarget;
    private Vector3 _aiSafePosition;
    private bool _aiSafePositionValid;
    private Vector3 _aiSpellPosition;
    private bool _aiSpellPositionValid;

    private static float Now => Game.Time.GameTime / 1000f;

    private static bool IsAlive(AttackableUnit? unit) => unit is not null && !unit.Stats.IsDead;

    #region Unit data

    protected static bool GetUnitMaxHealth(out float Output, AttackableUnit Unit)
    {
        Output = Unit?.Stats.HealthPoints.Total ?? 0;
        return Unit is not null;
    }

    protected static bool GetUnitTeam(out TeamId Output, AttackableUnit Unit)
    {
        Output = Unit?.Team ?? TeamId.TEAM_UNKNOWN;
        return Unit is not null;
    }

    protected static bool GetUnitType(out UnitType Output, AttackableUnit Unit)
    {
        Output = Unit switch
        {
            Champion => UnitType.HERO_UNIT,
            BaseTurret => UnitType.TURRET_UNIT,
            Minion => UnitType.MINION_UNIT,
            Inhibitor => UnitType.INHIBITOR_UNIT,
            Nexus => UnitType.HQ_UNIT,
            _ => UnitType.UNKNOWN_UNIT
        };
        return Unit is not null;
    }

    protected static bool GetUnitGold(out float Output, AttackableUnit Unit)
    {
        Output = Unit?.GoldOwner?.Gold ?? 0;
        return Unit is not null;
    }

    protected static bool GetUnitAttackRange(out float Output, AttackableUnit Unit)
    {
        Output = Unit is ObjAIBase ai ? ai.GetTotalAttackRange() : 0;
        return Unit is ObjAIBase;
    }

    protected static bool GetUnitSkillPoints(out int Output, AttackableUnit Unit)
    {
        Output = Unit is Champion c ? c.Experience.SpellTrainingPoints.TrainingPoints : 0;
        return Unit is Champion;
    }

    private static Spell? GetSpell(AttackableUnit unit, SpellbookType spellbook, int slotIndex)
    {
        if (unit is not ObjAIBase ai)
        {
            return null;
        }
        int slot = spellbook == SpellbookType.SPELLBOOK_SUMMONER
            ? (int)SpellSlotType.SummonerSpellSlots + slotIndex
            : slotIndex;
        return slot >= 0 && slot < 82 ? ai.Spells[slot] : null;
    }

    protected static bool GetSpellSlotCooldown(out float Output, AttackableUnit Unit, SpellbookType Spellbook, int SlotIndex)
    {
        Spell? spell = GetSpell(Unit, Spellbook, SlotIndex);
        Output = spell?.CurrentCooldown ?? 0;
        return spell is not null;
    }

    protected static bool GetUnitSpellCastRange(out float Output, AttackableUnit Unit, SpellbookType Spellbook, int SlotIndex)
    {
        Spell? spell = GetSpell(Unit, Spellbook, SlotIndex);
        Output = spell?.CastRange ?? 0;
        return spell is not null;
    }

    protected static bool GetUnitSpellLevel(out int Output, AttackableUnit Unit, SpellbookType Spellbook, int SlotIndex)
    {
        Spell? spell = GetSpell(Unit, Spellbook, SlotIndex);
        Output = spell?.Level ?? 0;
        return spell is not null;
    }

    #endregion

    #region Geometry

    protected static bool DistanceBetweenObjectAndPoint(out float Output, AttackableUnit Unit, Vector3 Point)
    {
        Output = Unit is null ? float.MaxValue : Vector2.Distance(Unit.Position, Point.ToVector2());
        return Unit is not null;
    }

    protected static bool GetDistanceBetweenUnits(out float Output, AttackableUnit SourceUnit, AttackableUnit DestinationUnit)
    {
        if (SourceUnit is null || DestinationUnit is null)
        {
            Output = float.MaxValue;
            return false;
        }
        Output = MathF.Max(0, Vector2.Distance(SourceUnit.Position, DestinationUnit.Position)
                              - SourceUnit.CollisionRadius - DestinationUnit.CollisionRadius);
        return true;
    }

    protected static bool TestUnitAtLocation(AttackableUnit Unit, Vector3 Location, float Error)
    {
        return Unit is not null && Vector2.Distance(Unit.Position, Location.ToVector2()) <= Error;
    }

    #endregion

    #region Queries and tests

    private static bool MatchesFlags(AttackableUnit unit, AttackableUnit source, SpellDataFlags flags)
    {
        if (unit == source)
        {
            return flags.HasFlag(SpellDataFlags.AlwaysSelf);
        }
        if (unit is Barrack || !unit.IsTargetable)
        {
            return false;
        }

        bool teamOk =
            (flags.HasFlag(SpellDataFlags.AffectEnemies) && unit.Team != source.Team && unit.Team != TeamId.TEAM_NEUTRAL) ||
            (flags.HasFlag(SpellDataFlags.AffectFriends) && unit.Team == source.Team) ||
            (flags.HasFlag(SpellDataFlags.AffectNeutral) && unit.Team == TeamId.TEAM_NEUTRAL);
        if (!teamOk)
        {
            return false;
        }

        return unit switch
        {
            Champion => flags.HasFlag(SpellDataFlags.AffectHeroes),
            BaseTurret => flags.HasFlag(SpellDataFlags.AffectTurrets),
            Minion => flags.HasFlag(SpellDataFlags.AffectMinions),
            ObjBuilding => flags.HasFlag(SpellDataFlags.AffectBuildings),
            _ => false
        };
    }

    protected static bool GetUnitsInTargetArea(out IEnumerable<AttackableUnit> Output, AttackableUnit Attacker, Vector3 Center, float Range, SpellDataFlags Flags)
    {
        if (Attacker is null)
        {
            Output = [];
            return false;
        }
        var units = Game.ObjectManager.GetUnitsInRange(Center.ToVector2(), Range, true)
            .Where(u => MatchesFlags(u, Attacker, Flags))
            .ToList();
        if (Flags.HasFlag(SpellDataFlags.AlwaysSelf) && !units.Contains(Attacker))
        {
            units.Add(Attacker);
        }
        Output = units;
        return true;
    }

    protected static bool TestUnitIsVisible(AttackableUnit Unit, AttackableUnit TargetUnit)
    {
        return Unit is not null && IsAlive(TargetUnit)
            && (TargetUnit.Team == Unit.Team || TargetUnit.IsVisibleByTeam(Unit.Team));
    }

    protected static bool TestUnitHasBuff(AttackableUnit TargetUnit, AttackableUnit CasterUnit, string BuffName)
    {
        if (TargetUnit is null)
        {
            return false;
        }
        if (CasterUnit is null)
        {
            return TargetUnit.HasBuff(BuffName);
        }
        return TargetUnit.GetBuffsWithName(BuffName).Any(b => b.SourceUnit == CasterUnit);
    }

    protected static bool TestChampionHasItem(AttackableUnit Champion, int ItemID)
    {
        return Champion is ObjAIBase ai && ai.ItemInventory is not null && ai.ItemInventory.HasItem(ItemID);
    }

    protected static bool TestGameStarted()
    {
        return Game.StateHandler.State == GameState.GAMELOOP;
    }

    protected static bool GetUnitAIAttackers(out IEnumerable<AttackableUnit> Output, AttackableUnit Unit)
    {
        if (Unit is null)
        {
            Output = [];
            return true;
        }
        Output = Game.ObjectManager.GetUnitsInRange(Unit.Position, 1500, true)
            .Where(u => u is ObjAIBase ai && ai.TargetUnit == Unit && u.Team != Unit.Team)
            .ToList();
        return true;
    }

    protected static bool TestUnitUnderAttack(AttackableUnit Unit)
    {
        GetUnitAIAttackers(out var attackers, Unit);
        return attackers.Any();
    }

    #endregion

    #region Spells

    protected static bool TestCanCastSpell(AttackableUnit Unit, SpellbookType Spellbook, int SlotIndex)
    {
        if (Unit is not ObjAIBase ai || ai.Stats.IsDead || !ai.CanCast())
        {
            return false;
        }
        Spell? spell = GetSpell(Unit, Spellbook, SlotIndex);
        return spell is not null
            && spell.Level > 0
            && !spell.Sealed
            && spell.State == SpellState.READY
            && spell.CurrentCooldown <= 0
            && ai.Stats.CurrentMana >= spell.ManaCost;
    }

    protected bool CastUnitSpell(AttackableUnit Unit, SpellbookType Spellbook, int SlotIndex)
    {
        Spell? spell = GetSpell(Unit, Spellbook, SlotIndex);
        if (spell is null || !TestCanCastSpell(Unit, Spellbook, SlotIndex))
        {
            return false;
        }
        // Self-targeted spells ignore the target in Spell.TryCast; others aim at the AI's attack target.
        AttackableUnit target = IsAlive(_aiAttackTarget) && _aiAttackTarget != Unit ? _aiAttackTarget! : Unit;
        Vector3 pos = target.Position3D;
        bool cast = spell.TryCast(target, pos, pos);
        if (cast)
        {
            ResetOrderThrottle();
        }
        return cast;
    }

    /// <summary>
    /// Casts a spell at a fixed world position/end position rather than at a unit. Used for Location, Direction,
    /// Area, Cone and DragDirection spells, where the server needs an aim point instead of (or in addition to) a target.
    /// </summary>
    protected bool CastPositionSpell(AttackableUnit Unit, SpellbookType Spellbook, int SlotIndex, Vector3 Pos, Vector3? EndPos = null)
    {
        Spell? spell = GetSpell(Unit, Spellbook, SlotIndex);
        if (spell is null || !TestCanCastSpell(Unit, Spellbook, SlotIndex))
        {
            return false;
        }
        bool cast = spell.TryCast(null, Pos, EndPos ?? Pos);
        if (cast)
        {
            ResetOrderThrottle();
        }
        return cast;
    }

    protected static bool TestUnitCanLevelUpSpell(AttackableUnit Unit, int SlotIndex)
    {
        return Unit is Champion c
            && c.Experience.SpellTrainingPoints.TrainingPoints > 0
            && SlotIndex >= 0 && SlotIndex < 4
            && c.Spells[SlotIndex] is not null
            && c.Spells[SlotIndex].Level < c.CharData.SpellsUpLevels[SlotIndex].Length
            && ObjAIBase.CanLevelUpSpell(c, SlotIndex);
    }

    protected static bool LevelUpUnitSpell(AttackableUnit Unit, SpellbookType Spellbook, int SlotIndex)
    {
        return TestUnitCanLevelUpSpell(Unit, SlotIndex)
            && ((Champion)Unit).LevelUpSpell((byte)SlotIndex) is not null;
    }

    #endregion

    #region AI targets

    protected bool SetUnitAIAssistTarget(AttackableUnit TargetUnit)
    {
        _aiAssistTarget = TargetUnit;
        return TargetUnit is not null;
    }

    protected bool SetUnitAIAttackTarget(AttackableUnit TargetUnit)
    {
        _aiAttackTarget = TargetUnit;
        return TargetUnit is not null;
    }

    protected bool GetUnitAIAssistTarget(out AttackableUnit Output)
    {
        Output = _aiAssistTarget!;
        return _aiAssistTarget is not null;
    }

    protected bool GetUnitAIAttackTarget(out AttackableUnit Output)
    {
        Output = _aiAttackTarget!;
        return _aiAttackTarget is not null;
    }

    protected bool ClearUnitAIAttackTarget()
    {
        _aiAttackTarget = null;
        return true;
    }

    protected bool ClearUnitAIAssistTarget()
    {
        _aiAssistTarget = null;
        return true;
    }

    protected bool TestUnitAIAttackTargetValid()
    {
        return IsAlive(_aiAttackTarget)
            && _aiAttackTarget!.IsTargetable
            && TestUnitIsVisible(Owner, _aiAttackTarget);
    }

    protected bool TestUnitAIAttackTargetInRange(float Error)
    {
        return TestUnitAIAttackTargetValid()
            && GetDistanceBetweenUnits(out float distance, Owner, _aiAttackTarget!)
            && distance <= Owner.GetTotalAttackRange() + Error;
    }

    #endregion

    #region Orders

    private readonly MovementOrders _orders = new();
    protected void ResetOrderThrottle() => _orders.Reset();
    protected bool SteppingAside => _orders.Sidestepping(Now);
    protected void StepAside(Vector2 position, float duration) => _orders.Sidestep(Owner, position, Now, duration);

    private bool IssueOrder(OrderType orderType, AttackableUnit? target, Vector2 position) =>
        _orders.Send(Owner, orderType, target, position, Now);

    protected bool IssueMoveToPositionOrder(Vector3 Location)
    {
        return IssueOrder(OrderType.MoveTo, null, Location.ToVector2());
    }

    /// <summary>Move order to a 2D map position (X, Y on the ground). Use this rather than wrapping a Vector2 in
    /// <c>new Vector3(pos, 0)</c>: 3D positions keep the ground's second axis in Z, so that would walk to (X, 0).</summary>
    protected bool IssueMoveToPositionOrder(Vector2 location)
    {
        return IssueOrder(OrderType.MoveTo, null, location);
    }

    /// <summary>
    /// Precise move order for micro (orbwalking, kiting, last-hit stepping, dodging): re-sent when the spot moved
    /// more than 25 units or 0.1 s passed, instead of the coarse lane-walking throttle of <see cref="IssueOrder"/>.
    /// </summary>
    protected bool IssueMoveFine(Vector2 location) =>
        _orders.Send(Owner, OrderType.MoveTo, null, location, Now, fine: true);

    /// <summary>Stops moving and attacking (stands still). Throttled like other repeat orders.</summary>
    protected bool IssueStopOrder()
    {
        return IssueOrder(OrderType.Stop, null, Owner?.Position ?? Vector2.Zero);
    }

    protected bool IssueMoveToUnitOrder(AttackableUnit TargetUnit)
    {
        return TargetUnit is not null && IssueOrder(OrderType.MoveTo, null, TargetUnit.Position);
    }

    protected bool IssueAttackOrder()
    {
        return TestUnitAIAttackTargetValid()
            && IssueOrder(OrderType.AttackTo, _aiAttackTarget, _aiAttackTarget!.Position);
    }

    protected bool IssueChaseOrder()
    {
        return IssueAttackOrder();
    }

    /// <summary>
    /// Moves the bot along its lane (<see cref="Champion.BotLane"/>):
    /// just behind its own lead minion, or beside its furthest standing turret when it has no wave.
    /// </summary>
    protected bool IssueMoveOrder()
    {
        if (Owner is null || !Game.Map.NavigationPoints.TryGetValue(Owner.BotLane, out var navPoints) || navPoints.Count == 0)
        {
            return false;
        }

        Vector2 ownBase = Owner.GetSpawnPosition();
        List<Vector2> path = navPoints.Select(p => p.Position).ToList();
        if (Vector2.Distance(path[^1], ownBase) < Vector2.Distance(path[0], ownBase))
        {
            path.Reverse();
        }

        // Lane progress: 0 at our base end, grows toward the enemy base.
        float Progress(Vector2 pos)
        {
            int best = 0;
            float bestDist = float.MaxValue;
            for (int i = 0; i < path.Count; i++)
            {
                float d = Vector2.DistanceSquared(path[i], pos);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = i;
                }
            }
            return best;
        }

        Vector2 destination;
        var leadMinion = Game.ObjectManager.GetUnitsInRange(path[path.Count / 2], 20000, true)
            .OfType<LaneMinion>()
            .Where(m => m.Team == Owner.Team && m.BarrackSpawn?.Lane == Owner.BotLane)
            .OrderByDescending(m => Progress(m.Position))
            .ThenBy(m => Vector2.Distance(m.Position, path[^1]))
            .FirstOrDefault();

        if (leadMinion is not null)
        {
            Vector2 back = ownBase - leadMinion.Position;
            destination = leadMinion.Position + (back.LengthSquared() > 0 ? Vector2.Normalize(back) * 250 : Vector2.Zero);
        }
        else
        {
            var turret = Game.ObjectManager.GetUnitsInRange(path[path.Count / 2], 20000, true)
                .OfType<LaneTurret>()
                .Where(t => t.Team == Owner.Team && t.Lane == Owner.BotLane)
                .OrderByDescending(t => Progress(t.Position))
                .FirstOrDefault();
            if (turret is null)
            {
                destination = path[0];
            }
            else
            {
                Vector2 back = ownBase - turret.Position;
                destination = turret.Position + (back.LengthSquared() > 0 ? Vector2.Normalize(back) * 350 : Vector2.Zero);
            }
        }

        if (!Game.Map.NavigationGrid.IsWalkable(destination, Owner.PathfindingRadius))
        {
            destination = Game.Map.NavigationGrid.GetClosestTerrainExit(destination, Owner.PathfindingRadius + 1);
        }

        if (Vector2.Distance(Owner.Position, destination) < 100)
        {
            return true;
        }
        return IssueOrder(OrderType.MoveTo, null, destination);
    }

    /// <summary>
    /// Recalls by casting the recall (blue pill) spell.
    /// </summary>
    protected bool IssueTeleportToBaseOrder()
    {
        if (Owner is null)
        {
            return false;
        }
        Spell? recall = Owner.Spells[(int)SpellSlotType.BluePillSlot];
        if (recall is null)
        {
            return false;
        }
        if (recall.State is SpellState.CASTING or SpellState.CHANNELING)
        {
            return true;
        }
        if (Owner.Status.HasFlag(StatusFlags.CanCast) == false || recall.State != SpellState.READY)
        {
            return false;
        }
        Owner.IssueOrDelayOrder(OrderType.Stop, null, Vector2.Zero);
        ResetOrderThrottle();
        return recall.TryCast(Owner, Owner.Position3D, Owner.Position3D);
    }

    #endregion

    #region Positions

    protected static bool GetUnitAIBasePosition(out Vector3 Output, AttackableUnit Unit)
    {
        if (Unit is Champion c)
        {
            Output = c.GetSpawnPosition().ToVector3(0);
            return true;
        }
        Output = default;
        return false;
    }

    protected bool ComputeUnitAISpellPosition(AttackableUnit TargetUnit, AttackableUnit ReferenceUnit, float Range, bool UnitSide)
    {
        if (TargetUnit is null || ReferenceUnit is null)
        {
            return false;
        }
        Vector2 dir = ReferenceUnit.Position - TargetUnit.Position;
        dir = dir.LengthSquared() > 0 ? Vector2.Normalize(dir) : Vector2.UnitX;
        if (UnitSide)
        {
            dir = -dir;
        }
        Vector2 pos = TargetUnit.Position + dir * Range;
        if (!Game.Map.NavigationGrid.IsWalkable(pos, Owner.PathfindingRadius))
        {
            pos = Game.Map.NavigationGrid.GetClosestTerrainExit(pos, Owner.PathfindingRadius + 1);
        }
        _aiSpellPosition = pos.ToVector3(0);
        _aiSpellPositionValid = true;
        return true;
    }

    protected bool GetUnitAISpellPosition(out Vector3 Output)
    {
        Output = _aiSpellPosition;
        return _aiSpellPositionValid;
    }

    protected bool ClearUnitAISpellPosition()
    {
        _aiSpellPositionValid = false;
        return true;
    }

    protected bool TestUnitAISpellPositionValid()
    {
        return _aiSpellPositionValid;
    }

    /// <summary>
    /// Picks a spot <paramref name="Range"/> units back toward the closest friendly turret behind the bot, or its base.
    /// </summary>
    protected bool ComputeUnitAISafePosition(float Range, bool UseDefender, bool UseEnemy)
    {
        if (Owner is null)
        {
            return false;
        }
        Vector2 ownBase = Owner.GetSpawnPosition();
        float myDistToBase = Vector2.Distance(Owner.Position, ownBase);

        Vector2 anchor = Game.ObjectManager.GetUnitsInRange(Owner.Position, 5000, true)
            .OfType<BaseTurret>()
            .Where(t => t.Team == Owner.Team && Vector2.Distance(t.Position, ownBase) < myDistToBase - 100)
            .OrderBy(t => Vector2.Distance(t.Position, Owner.Position))
            .Select(t => (Vector2?)t.Position)
            .FirstOrDefault() ?? ownBase;

        Vector2 dir = anchor - Owner.Position;
        if (dir.LengthSquared() < 1)
        {
            dir = ownBase - Owner.Position;
        }
        dir = dir.LengthSquared() > 0 ? Vector2.Normalize(dir) : Vector2.Zero;
        Vector2 pos = Owner.Position + dir * MathF.Min(Range, Vector2.Distance(Owner.Position, anchor) + 1);
        if (!Game.Map.NavigationGrid.IsWalkable(pos, Owner.PathfindingRadius))
        {
            pos = Game.Map.NavigationGrid.GetClosestTerrainExit(pos, Owner.PathfindingRadius + 1);
        }
        _aiSafePosition = pos.ToVector3(0);
        _aiSafePositionValid = true;
        return true;
    }

    protected bool GetUnitAISafePosition(out Vector3 Output)
    {
        Output = _aiSafePosition;
        return _aiSafePositionValid;
    }

    protected bool ClearUnitAISafePosition()
    {
        _aiSafePositionValid = false;
        return true;
    }

    protected bool TestUnitAISafePositionValid()
    {
        return _aiSafePositionValid;
    }

    protected bool TestUnitAIIsInSafeRange(float Range)
    {
        return _aiSafePositionValid && Vector2.Distance(Owner.Position, _aiSafePosition.ToVector2()) <= Range;
    }

    #endregion

    #region Items

    protected bool TestUnitAICanBuyItem(uint ItemID)
    {
        if (Owner is null || !Owner.ShopEnabled || Game.Map.MapData.UnpurchasableItemList.Contains((int)ItemID))
        {
            return false;
        }
        var itemData = ContentManager.GetItemData((int)ItemID);
        if (itemData is null || Owner.Experience.Level < itemData.RequiredLevel)
        {
            return false;
        }
        float price = itemData.TotalPrice
            - Owner.ItemInventory.GetAvailableItems(itemData.Recipe.Items).Sum(i => i.ItemData.TotalPrice);
        return Owner.GoldOwner.Gold >= price;
    }

    /// <summary>True if this map, champion and inventory can never get the item, however much gold there is.</summary>
    protected bool IsItemRefused(int itemId)
    {
        var data = ContentManager.GetItemData(itemId);
        return data is null || Game.Map.MapData.UnpurchasableItemList.Contains(itemId) || !Owner.ItemInventory.IsAllowed(data);
    }

    protected bool UnitAIBuyItem(uint ItemID)
    {
        return TestUnitAICanBuyItem(ItemID) && Owner.ItemInventory.BuyItem(ItemID);
    }

    protected Spell? GetItemSpell(int itemId, out Inventory.Item? item)
    {
        item = Owner?.ItemInventory.GetItems().FirstOrDefault(i => i.ItemData.Id == itemId);
        if (item is null)
        {
            return null;
        }
        int slot = Owner!.ItemInventory.GetItemSlot(item) + ITEM_ACTIVE_OFFSET;
        return Owner.Spells[slot];
    }

    protected bool TestUnitAICanUseItem(int ItemID)
    {
        Spell? spell = GetItemSpell(ItemID, out _);
        return spell is not null
            && Owner.CanCast()
            && spell.State == SpellState.READY
            && spell.CurrentCooldown <= 0;
    }

    protected bool IssueUseItemOrder(int ItemID)
    {
        Spell? spell = GetItemSpell(ItemID, out var item);
        if (spell is null || item is null || !spell.TryCast(Owner, Owner.Position3D, Owner.Position3D))
        {
            return false;
        }
        if (item.ItemData.Consumed)
        {
            Owner.ItemInventory.RemoveItem(Owner.ItemInventory.GetItemSlot(item));
        }
        return true;
    }

    /// <summary>True if the bot owns <paramref name="itemId"/> and its active can be cast at a position now.</summary>
    protected bool TestUnitAICanUseItemAt(int itemId)
    {
        Spell? spell = GetItemSpell(itemId, out _);
        return spell is not null
            && Owner.CanCast()
            && spell.State == SpellState.READY
            && spell.CurrentCooldown <= 0;
    }

    /// <summary>
    /// Casts an item active at a ground position (wards, trinkets). The bot must already be within the item's cast
    /// range (<see cref="Spell.CastRange"/>): the cast is refused otherwise. Consumed items (e.g. a Vision Ward) are
    /// removed from the inventory, as the client's cast handler does for players.
    /// </summary>
    protected bool IssueUseItemAtPosition(int itemId, Vector2 position)
    {
        Spell? spell = GetItemSpell(itemId, out var item);
        if (spell is null || item is null || !TestUnitAICanUseItemAt(itemId))
        {
            return false;
        }
        if (Vector2.Distance(Owner.Position, position) > Math.Max(spell.CastRange, 100) + 10)
        {
            return false;
        }
        Vector3 pos = position.ToVector3(0);
        if (!spell.TryCast(null, pos, pos))
        {
            return false;
        }
        ResetOrderThrottle();
        if (item.ItemData.Consumed)
        {
            Owner.ItemInventory.RemoveItem(Owner.ItemInventory.GetItemSlot(item));
        }
        return true;
    }

    #endregion
}
