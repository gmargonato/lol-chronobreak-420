#nullable enable

using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using GameServerLib.Utilities;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using Chronobreak.GameServer.GameObjects.StatsNS;
using Chronobreak.GameServer.Logging;
using Chronobreak.GameServer.Scripting.CSharp;
using Chronobreak.GameServer.Scripting.Lua;
using log4net;
using AFM = Chronobreak.GameServer.API.ApiFunctionManager;
using CSC = GameServerCore.Enums.ChannelingStopCondition;
using CSS = GameServerCore.Enums.ChannelingStopSource;
using static GameServerCore.Content.HashFunctions;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.Scripting.CSharp.Converted;

namespace Chronobreak.GameServer.GameObjects.SpellNS;

// An instant attack animation can release a distinct targeted projectile at windup completion.
public interface IBasicAttackProjectile
{
    /// <returns>The projectile, or null to hit at once.</returns>
    Spell? SelectProjectile(AttackableUnit target, HitResult result);
}

public partial class Spell : IEventSource
{
    private static readonly ILog _logger = LoggerProvider.GetLogger();

    public string Name { get; private set; }
    public string SpellName => Name;
    public uint ScriptNameHash => HashString(Name);
    public IEventSource? ParentScript => null;
    public SpellData Data { get; private set; }
    public SpellData SpellData => Data;
    /// <summary>Character package where clients look up this spell's effects, when it is not the caster's own.</summary>
    public uint? PackageHashOverride;
    public ObjAIBase Caster { get; private set; }

    private bool _ammoConfigured;
    private int[]? _maxAmmoOverride;
    private float[]? _ammoRechargeOverride;
    private int[]? _ammoUsedOverride;
    private float? _betweenCastCooldownOverride;
    private int? _initialAmmoOverride;
    private bool _resyncClientCooldown;
    private float _clientCooldownResyncTimer;
    private bool _hasAmmoBeenInitialized;

    public int CurrentAmmo { get; private set; }
    public float CurrentAmmoCooldown { get; private set; }
    public float CurrentAmmoCooldownTotal { get; private set; }
    public bool UsesAmmo => _ammoConfigured || Data.MaxAmmo > 1 || Data.AmmoRechargeTime.Any(t => t > 0);
    public int MaxAmmo => _maxAmmoOverride != null ? GetByLevel(_maxAmmoOverride, Level) : Data.MaxAmmo;
    public float CurrentCastTime => (State == SpellState.CASTING) ? (Game.Time.GameTime - StateStartTime) * 0.001f : 0;
    public float CurrentChannelDuration => (State == SpellState.CHANNELING) ? (Game.Time.GameTime - StateStartTime) * 0.001f : 0;
    public float CurrentCooldown;
    private float StateStartTime;
    private SpellState _state;
    public void SetCooldown(float to)
    {
        if (CanCancelCurrentState(true))
        {
            CancelCurrentState(true);
            PutOnCooldown(to);
        }
    }

    public bool Toggle { get; set; }

    public ISpellScript Script = null!;

    public ToolTipData ToolTipData { get; private set; }
    public void SetToolTipVar(int index, float value)
    {
        ToolTipData.Update(index, value);
    }

    public int Slot { get; private set; }
    internal void SetSlot(int slot)
    {
        Slot = slot;
        ToolTipData?.MoveTo(this);
    }

    private static float GetByLevel(float[] arr, int level) => arr[Math.Clamp(level, 0, arr.Length - 1)];
    private static int GetByLevel(int[] arr, int level) => arr[Math.Clamp(level, 0, arr.Length - 1)];

    public int Level { get; private set; }
    public int LevelMinusOne => Math.Max(0, Level - 1);
    public void LevelUp(int by = 1) => SetLevel(Level + by);
    public void SetLevel(int to)
    {
        int oldLevel = Level;
        Level = to;
        if (UsesAmmo && (oldLevel != to || !_hasAmmoBeenInitialized))
        {
            OnAmmoLevelChanged(oldLevel, to);
        }
    }

    public bool IsVisibleSpell => Slot <= (int)SpellSlotType.BluePillSlot; // Spells that are displayed in the HUD
    public bool IsAutoAttack => Slot >= (int)SpellSlotType.BasicAttackNormalSlots;
    public bool IsAutoAttackOverride { get; set; }
    public bool IsItem => Slot >= (int)SpellSlotType.InventorySlots && Slot < (int)SpellSlotType.BluePillSlot;
    /// <summary>Game rule: no champion ability, at any rank, has a cooldown above this many seconds.</summary>
    public const float MaxAbilityCooldown = 60f;
    /// <summary>Q, W, E, R, their second forms and the passive. Not items or summoner spells.</summary>
    public bool IsChampionAbility => Caster is Champion && (Slot is >= 0 and < (int)SpellSlotType.SummonerSpellSlots
        or >= (int)SpellSlotType.ExtraSlots and < (int)SpellSlotType.RespawnSpellSlot or (int)SpellSlotType.PassiveSpellSlot);
    public bool IsSummonerSpell => Slot >= (int)SpellSlotType.SummonerSpellSlots && Slot < (int)SpellSlotType.SummonerSpellSlots + 2;

    public int AmmoCost => UsesAmmo ? Math.Max(0, GetByLevel(_ammoUsedOverride ?? Data.AmmoUsed, Level)) : 0;
    public void ConfigureAmmo(
        int[]? maxAmmoByRank = null,
        float[]? rechargeTimeByRank = null,
        int[]? ammoUsedByRank = null,
        float? betweenCastCooldown = null,
        int? initialAmmo = null,
        bool resyncClientCooldown = false)
    {
        _ammoConfigured = true;
        _maxAmmoOverride = maxAmmoByRank;
        _ammoRechargeOverride = rechargeTimeByRank != null
            ? (IsChampionAbility ? rechargeTimeByRank.Select(t => MathF.Min(t, MaxAbilityCooldown)).ToArray() : rechargeTimeByRank)
            : null;
        _ammoUsedOverride = ammoUsedByRank;
        _betweenCastCooldownOverride = betweenCastCooldown;
        _initialAmmoOverride = initialAmmo;
        _resyncClientCooldown = resyncClientCooldown;

        if (Level > 0)
        {
            _hasAmmoBeenInitialized = false;
            OnAmmoLevelChanged(0, Level);
        }
    }

    private void OnAmmoLevelChanged(int oldLevel, int newLevel)
    {
        if (newLevel <= 0)
        {
            CurrentAmmo = 0;
            CurrentAmmoCooldown = 0f;
            CurrentAmmoCooldownTotal = 0f;
            _hasAmmoBeenInitialized = false;
            return;
        }

        int max = MaxAmmo;
        if (oldLevel <= 0 || !_hasAmmoBeenInitialized)
        {
            _hasAmmoBeenInitialized = true;
            CurrentAmmo = Math.Clamp(_initialAmmoOverride ?? max, 0, max);
            if (CurrentAmmo < max)
            {
                StartAmmoRecharge(newLevel);
            }
            else
            {
                CurrentAmmoCooldown = 0f;
                CurrentAmmoCooldownTotal = 0f;
            }
        }
        else
        {
            CurrentAmmo = Math.Clamp(CurrentAmmo, 0, max);
            if (CurrentAmmo < max)
            {
                float newTotal = GetAmmoCooldown(newLevel);
                if (CurrentAmmoCooldown <= 0f)
                {
                    StartAmmoRecharge(newLevel);
                }
                else if (newTotal > 0f && CurrentAmmoCooldown > newTotal)
                {
                    CurrentAmmoCooldown = newTotal;
                    CurrentAmmoCooldownTotal = newTotal;
                }
            }
            else
            {
                CurrentAmmoCooldown = 0f;
                CurrentAmmoCooldownTotal = 0f;
            }
        }
        SendAmmoUpdate();
    }

    private void StartAmmoRecharge(int level)
    {
        float recharge = GetAmmoCooldown(level);
        if (recharge <= 0f || !Game.Config.GameFeatures.HasFlag(FeatureFlags.EnableCooldowns))
        {
            CurrentAmmo = MaxAmmo;
            CurrentAmmoCooldown = 0f;
            CurrentAmmoCooldownTotal = 0f;
            return;
        }
        CurrentAmmoCooldownTotal = recharge;
        CurrentAmmoCooldown = recharge;
    }

    public int SpendAmmo(int amount)
    {
        if (!UsesAmmo || amount <= 0)
        {
            return 0;
        }
        int spent = Math.Min(CurrentAmmo, amount);
        if (spent <= 0)
        {
            return 0;
        }
        CurrentAmmo -= spent;
        if (CurrentAmmo < MaxAmmo && CurrentAmmoCooldown <= 0f)
        {
            StartAmmoRecharge(Level);
        }
        SendAmmoUpdate();
        return spent;
    }

    public void AddAmmo(int amount)
    {
        if (!UsesAmmo || amount <= 0 || Level <= 0)
        {
            return;
        }
        int max = MaxAmmo;
        int before = CurrentAmmo;
        CurrentAmmo = Math.Min(max, CurrentAmmo + amount);
        if (CurrentAmmo >= max)
        {
            CurrentAmmoCooldown = 0f;
            CurrentAmmoCooldownTotal = 0f;
        }
        if (before < AmmoCost && CurrentAmmo >= AmmoCost && CurrentCooldown > GetBetweenCastCooldown(Level))
        {
            CurrentCooldown = 0f;
            State = SpellState.READY;
            if (IsVisibleSpell && ClientId != -1)
            {
                Game.PacketNotifier.NotifyCHAR_SetCooldown(Caster, Slot, 0f, 0f, ClientId);
            }
        }
        if (CurrentAmmo != before)
        {
            SendAmmoUpdate();
        }
    }

    public void SendAmmoUpdate()
    {
        if (UsesAmmo && Level > 0 && IsVisibleSpell && ClientId != -1 && !Data.AmmoCountHiddenInUI)
        {
            Game.PacketNotifier.NotifyS2C_AmmoUpdate(this);
        }
    }

    private float GetBetweenCastCooldown(int level)
    {
        if (!Game.Config.GameFeatures.HasFlag(FeatureFlags.EnableCooldowns))
        {
            return 0.01f;
        }
        if (_betweenCastCooldownOverride.HasValue)
        {
            return _betweenCastCooldownOverride.Value;
        }
        return GetCooldownBase(level);
    }

    private float GetCooldownBase(int level)
    {
        var cd = GetByLevel(Data.Cooldown, level);
        if (Script.MetaData.CooldownIsAffectedByCDR)
            cd *= 1 - Caster.Stats.CooldownReduction.Total;
        if (IsChampionAbility)
            cd = MathF.Min(cd, MaxAbilityCooldown);
        return cd;
    }
    public float ManaCost => GetManaCost(Level);
    public float ManaCostBase => GetByLevel(Data.ManaCost, Level);
    public float ManaCostIncrease { get; set; }
    public float ManaCostIncreaseMultiplicative { get; set; }
    public float GetManaCost(int level)
    {
        return Game.Config.GameFeatures.HasFlag(FeatureFlags.EnableManaCosts) ?
            MathF.Max(0, (GetByLevel(Data.ManaCost, level) + ManaCostIncrease) * (1 + ManaCostIncreaseMultiplicative))
            : 0;
    }
    public void IncreaseManaCost(float by)
    {
        ManaCostIncrease += by;
        Game.PacketNotifier.NotifyS2C_UnitSetSpellPARCost(Caster, this, 2, ClientId);
    }

    public void SetIncreaseManaCost(float by)
    {
        ManaCostIncrease = by;
        Game.PacketNotifier.NotifyS2C_UnitSetSpellPARCost(Caster, this, 2, ClientId);
    }
    public void IncreaseMultiplicativeManaCost(float by)
    {
        ManaCostIncreaseMultiplicative += by;
        Game.PacketNotifier.NotifyS2C_UnitSetSpellPARCost(Caster, this, 2, ClientId);
    }

    public float ChannelDuration => GetChannelDuration(Level);
    public float GetChannelDuration(int level)
    {
        return
            (Script.MetaData.ChannelDuration > 0) ? Script.MetaData.ChannelDuration :
            GetByLevel(Data.ChannelDuration, level);
    }

    public float Cooldown => GetCooldown(Level);
    public float GetCooldown(int level)
    {
        if (Game.Config.GameFeatures.HasFlag(FeatureFlags.EnableCooldowns))
        {
            if (UsesAmmo && MaxAmmo == 1)
            {
                return GetAmmoCooldown(level);
            }
            return GetCooldownBase(level);
        }
        return 0.01f; //HACK: Due to Riot sending double spell cast packets for some items
    }

    public float AmmoCooldown => GetAmmoCooldown(Level);
    public float GetAmmoCooldown(int level)
    {
        float[] table = _ammoRechargeOverride ?? Data.AmmoRechargeTime;
        float cd = GetByLevel(table, level);
        if (cd <= 0f)
        {
            return 0f;
        }
        if (Script.MetaData.CooldownIsAffectedByCDR)
        {
            cd *= 1f - Caster.Stats.CooldownReduction.Total;
        }
        if (IsChampionAbility)
        {
            cd = MathF.Min(cd, MaxAbilityCooldown);
        }
        return cd;
    }

    public SpellState State
    {
        get => _state;
        set
        {
            //if(_state == value) return;
            _state = value;
            StateStartTime = Game.Time.GameTime;
        }
    }

    private readonly ReusableAwaiter<(CSC condition, CSS source, bool withoutCooldown)> NextUpdateOrCancelled = new();

    public Vector3 SpellChargePosition;

    private CastType _castType;

    public Spell(ObjAIBase caster, string name, int slot)
    {
        Caster = caster;
        Name = name;
        Slot = slot;
        ToolTipData = new(this);
        Data = ContentManager.GetSpellData(name) ?? new();
        if (IsChampionAbility)
        {
            Data = Data.WithCooldownCap(MaxAbilityCooldown);
        }

        _castType = Data.CastType;
        _targetingType = Data.TargetingType;

        //Check
        /*
        Debug.Assert(
            IsAutoAttack || // The targeting type will be overriden on cast.
            _castType switch {
                CastType.CAST_Instant => true, // No missile
                CastType.CAST_ArcMissile or CastType.CAST_CircleMissile => true, // May have a target unit or position
                CastType.CAST_TargetMissile or CastType.CAST_ChainMissile => Data.TargetingType.ShouldOnlyHaveTargetUnit(), // Must have strictly a target
                _ => false
            },
            $"The targeting type {Data.TargetingType} is not compatible with the missile type {_castType}"
        );*/

        LoadScript();

        if (
            _castType is CastType.CAST_ChainMissile &&
            Script.MetaData.ChainMissileParameters == null
        )
        {
            _castType = CastType.CAST_TargetMissile;
            _logger.Warn(
                $"The cast type for the spell \"{Name}\" has been changed " +
                $"from {CastType.CAST_ChainMissile} to {CastType.CAST_TargetMissile}"
            );
        }
    }

    public float GetCastTime(bool isAutoAttackOrOverride)
    {
        if (isAutoAttackOrOverride)
        {
            //HACK: Spells should be overlaid on top of the auto-attack spell, and not instead of it.
            int i = IsAutoAttack ? (Slot - (int)SpellSlotType.BasicAttackNormalSlots) : 0;
            var aInfo = Caster.CharData.BasicAttacks[i];
            var gConst = GlobalData.GlobalCharacterDataConstants;
            float autoAttackTotalTime = gConst.AttackDelay * (1.0f + aInfo.AttackDelayOffsetPercent);
            float designerCastTime = autoAttackTotalTime * (gConst.AttackDelayCastPercent + aInfo.AttackDelayCastOffsetPercent);
            return designerCastTime / Caster.Stats.AttackSpeedMultiplier.Total;
        }
        else
        {
            return
                (Script.MetaData.CastTime > 0) ? Script.MetaData.CastTime :
                (Data.OverrideCastTime > 0) ? Data.OverrideCastTime :
                Data.GetCastTime();
        }
    }

    public bool CanCancelCurrentState(bool canCancelCooldown)
    {
        return State == SpellState.READY ||
            (State == SpellState.CASTING && !Data.CantCancelWhileWindingUp) ||
            (State == SpellState.CHANNELING && !Data.CantCancelWhileChanneling) ||
            (State == SpellState.COOLDOWN && canCancelCooldown);
    }
    public void CancelCurrentState(bool withoutCooldown)
    {
        if (State == SpellState.COOLDOWN)
        {
            CurrentCooldown = 0;
            State = SpellState.READY;
            return;
        }
        NextUpdateOrCancelled.SetResult((CSC.Cancel, CSS.Unknown, withoutCooldown));
    }

    public CastInfo? CurrentCastInfo { get; private set; } //HACK:


    /// <summary>
    /// Spells/items flagged CanCastWhileDisabled (Quicksilver, Cleanse, Alistar R, GP W, Olaf R) work under CC,
    /// except in stasis (Zhonya's Hourglass, Guardian Angel), which makes the champion untargetable.
    /// </summary>
    private bool IsCleanse => !IsAutoAttack && !IsAutoAttackOverride && Data.CanCastWhileDisabled && Caster.Status.HasFlag(StatusFlags.Targetable);

    public bool TryCast(CastArguments args)
    {
        return TryCast(args.Target, args.Pos, args.EndPos, args.OverrideForceLevel, args.OverrideCoolDownCheck,
            args.FireWithoutCasting, args.UseAutoAttackSpell, args.ForceCastingOrChannelling,
            args.UpdateAutoAttackTimer, args.OverrideCastPosition, args.OverrideCastPos);
    }

    #region TryCast
    //TODO: THIS FUNCTION IS AN ABOMINATION
    public bool TryCast
    (
        AttackableUnit? target,
        Vector3? pos,
        Vector3? endPos,
        int overrideForceLevel = 0,
        bool overrideCoolDownCheck = false,
        bool fireWithoutCasting = false,
        bool useAutoAttackSpell = false,
        bool forceCastingOrChannelling = false,
        bool updateAutoAttackTimer = false,
        bool overrideCastPosition = false,
        Vector3 overrideCastPos = default
    )
    {
        bool isAutoAttackOrOverride = IsAutoAttack || useAutoAttackSpell;

        //HACK: TargetingType is not always correct in the .ini
        var targetingType = isAutoAttackOrOverride ? TargetingType.Target : _targetingType;

        if (targetingType.IsSelf())
        {
            target = Caster;
            pos = null;
        }
        else if (targetingType.ShouldOnlyHaveTargetUnit())
        {
            pos = null;
        }
        else if (targetingType.ShouldOnlyHaveTargetPosition() && _castType != CastType.CAST_TargetMissile)
        {
            target = null;
        }
        else
        {
            if (target != null) pos = null;
            if (pos != null && _castType != CastType.CAST_TargetMissile) target = null;
        }

        if (pos == null && target == null)
        {
            _logger.Error($"Neither the target unit nor the position was provided for \"{Name}\". StackTrace:\n{Environment.StackTrace}");
            return false;
        }

        if (targetingType == TargetingType.DragDirection)
        {
            if (endPos == null)
            {
                _logger.Error($"The end position was not provided for \"{Name}\". StackTrace:\n{Environment.StackTrace}");
                return false;
            }
        }
        else
        {
            endPos = null;
        }

        var targetPosition = target?.Position3D ?? pos ?? default;
        var targetPositionEnd = endPos ?? targetPosition;

        Vector3 casterPosition = Caster.Position3D;
        Vector3 castPos = overrideCastPosition ? overrideCastPos : casterPosition;
        int level = (overrideForceLevel > 0) ? overrideForceLevel : Level;
        float manaCost = GetManaCost(level);
        float channelDuration = GetChannelDuration(level);
        float cooldown = GetCooldown(level);
        float castTime = GetCastTime(isAutoAttackOrOverride);

        float castRange;
        if (isAutoAttackOrOverride)
        {
            if (State == SpellState.CASTING)
            {
                castRange = Caster.GetTotalCancelAttackRange(target);
            }
            else
            {
                castRange = Caster.GetTotalAttackRange(target);
            }
        }
        else
        {
            castRange = GetCastRange(level);
        }

        if
        (
            targetPosition != castPos &&
            (
                (targetingType is TargetingType.Cone) ||
                (targetingType is TargetingType.Direction && !Data.LineMissileEndsAtTargetPoint) ||
                (targetingType is TargetingType.Location && Data.LineWidth > 0 && !Data.LineMissileEndsAtTargetPoint) ||
                (targetingType is TargetingType.TargetOrLocation && Data.LineWidth > 0 && !Data.LineMissileEndsAtTargetPoint)
            )
            && (_castType != CastType.CAST_ArcMissile || !Data.LineMissileEndsAtTargetPoint)
        )
        {
            targetPosition = castPos + (targetPosition - castPos).Normalized() * castRange;
        }

        TryCatch(() => Script.AdjustCastInfo());
        ///Console.WriteLine($"{Slot} AdjustCastInfo");
        TryCatch(() => Script.OnSpellPreCast(target, targetPosition.ToVector2(), targetPositionEnd.ToVector2()));
        ApiEventManager.OnSpellPreCast.Publish(this, (target, targetPosition.ToVector2(), targetPositionEnd.ToVector2()));

        SpellDataFlags flags;
        if (isAutoAttackOrOverride)
        {
            flags = SpellDataFlags.AffectAllUnitTypes | SpellDataFlags.AffectAllSides;
        }
        else if (Script.MetaData.OverrideFlags > 0)
        {
            flags = Script.MetaData.OverrideFlags;
        }
        else
        {
            flags = Data.Flags;
        }

        // Nothing later checks the target of an instant cast: Smite on a champion would hit and use its cooldown.
        if ((IsItem || IsSummonerSpell) && targetingType == TargetingType.Target && !IsValidTarget(Caster, target!, flags))
        {
            return false;
        }

        bool instantCast = fireWithoutCasting || flags.HasFlag(SpellDataFlags.InstantCast);
        bool noCast = instantCast || castTime <= 0;
        bool noChannel = instantCast || channelDuration <= 0;
        instantCast |= noCast && noChannel; //TODO: Verify

        bool consumesAmmo = !isAutoAttackOrOverride && UsesAmmo && AmmoCost > 0 && TryCatch(() => Script.ShouldConsumeAmmo(), true);
        Spell? castedOrChanneled = Caster.CastSpell ?? Caster.ChannelSpell;
        if
        (
            (
                (isAutoAttackOrOverride && Caster.CanAttack()) ||
                (!isAutoAttackOrOverride && CanCast() && Caster.CanCast(IsCleanse)) ||
                !IsVisibleSpell
            ) &&
            Enabled &&
            TryCatch(() => Script.CanCast(), true) &&
            (isAutoAttackOrOverride || (Caster.Stats.CurrentMana >= manaCost && (!consumesAmmo || CurrentAmmo >= AmmoCost))) &&
            CanCancelCurrentState(overrideCoolDownCheck) &&
            (instantCast || (castedOrChanneled?.CanCancelCurrentState(true) ?? true))
        )
        {
            CancelCurrentState(true);
            if (!instantCast)
            {
                castedOrChanneled?.CancelCurrentState(false);
            }
            bool infiniteRange = !IsVisibleSpell;
            if (infiniteRange || Extensions.CheckCircleCollision(Caster.Position, castRange, targetPosition.ToVector2(), target?.CollisionRadius ?? 0))
            {
                Cast();
                if (Caster.SpellToCast == this)
                {
                    Caster.SetSpellToCast(null);
                }
                return true;
            }
        }

        // An input during cooldown must not fire later when the timer expires.
        if (State == SpellState.COOLDOWN && !overrideCoolDownCheck) return false;
        if
        (
            Script.MetaData.DropRefusedCast &&
            (State == SpellState.CASTING || !Enabled || !TryCatch(() => Script.CanCast(), true)
                || Caster.Stats.CurrentMana < manaCost)
        )
        {
            return false;
        }
        //TODO: Should it be here?
        if
        (
            (isAutoAttackOrOverride && Caster.CanAttack()) ||
            (!isAutoAttackOrOverride && Caster.CanCast(IsCleanse) && CanCast()) ||
            !IsVisibleSpell
        )
        {
            Caster.SetSpellToCast
            (
                this,
                new CastArguments
                (
                    target,
                    pos,
                    endPos,
                    overrideForceLevel,
                    overrideCoolDownCheck,
                    fireWithoutCasting,
                    useAutoAttackSpell,
                    forceCastingOrChannelling,
                    updateAutoAttackTimer,
                    overrideCastPosition,
                    overrideCastPos
                )
            );
        }


        return false;

        bool TargetIsTargetable()
        {
            if (target == null || target == Caster || targetingType != TargetingType.Target
                || fireWithoutCasting || (!IsVisibleSpell && !isAutoAttackOrOverride)
                || flags.HasFlag(SpellDataFlags.AffectUntargetable)
                || (flags.HasFlag(SpellDataFlags.AffectTurrets) && target is BaseTurret && target.Team == Caster.Team))
            {
                return true;
            }
            return target.Status.HasFlag(StatusFlags.Targetable) && target.GetIsTargetableToTeam(Caster.Team);
        }

        bool CanCast(bool ignoreRooted = false, bool checkTargetable = true)
        {
            var Status = Caster.Status;
            // Silence stops champion spells and items (but not cleanses), and of the summoner spells only Teleport.
            bool ignoresSilence = IsCleanse || (IsSummonerSpell && Name != "SummonerTeleport");
            StatusFlags disablingFlags =
                StatusFlags.Charmed
                | StatusFlags.Feared
                | StatusFlags.Pacified
                | StatusFlags.Silenced
                | StatusFlags.Sleep
                | StatusFlags.Stunned
                | StatusFlags.Suppressed
                | StatusFlags.Taunted;
            if (isAutoAttackOrOverride)
            {
                // Auto-attacks remain valid while silenced or taunted (matching ObjAIBase.CanAttack).
                disablingFlags &= ~(StatusFlags.Silenced | StatusFlags.Taunted);
            }
            else if (ignoresSilence)
            {
                disablingFlags &= ~StatusFlags.Silenced;
            }
            bool disabled = (Status & disablingFlags) != 0;
            bool rooted = Status.HasFlag(StatusFlags.Rooted)
                || Status.HasFlag(StatusFlags.Netted)
                || (!Status.HasFlag(StatusFlags.CanMove) && Caster.MovementParameters == null);
            bool suppressed = Status.HasFlag(StatusFlags.Suppressed);
            bool disarmed = Status.HasFlag(StatusFlags.Disarmed);
            bool canAttack = Status.HasFlag(StatusFlags.CanAttack);
            bool silenced = Status.HasFlag(StatusFlags.Silenced) && !ignoresSilence;
            bool canCast = IsCleanse || Status.HasFlag(StatusFlags.CanCast);

            return
            (
                // A dead caster can still be its own target (Revive); IsDisabledWhileDead is checked below.
                (target == null || !target.Stats.IsDead || target == Caster) &&
                (!checkTargetable || TargetIsTargetable()) &&
                HasRequiredTags() &&
                (ignoreRooted || !rooted || !Data.CantCastWhileRooted) &&
                (!suppressed || Data.CannotBeSuppressed) &&

                (!disabled || Data.CanCastWhileDisabled || Data.CanOnlyCastWhileDisabled) &&
                (!Data.CanOnlyCastWhileDisabled || disabled) &&
                (!Caster.Stats.IsDead || !Data.IsDisabledWhileDead || Data.CanOnlyCastWhileDead) &&
                (!Data.CanOnlyCastWhileDead || Caster.Stats.IsDead) &&

                (isAutoAttackOrOverride ? (!disarmed && canAttack) : (!silenced && canCast))
            );
        }

        // Smite cannot be used on small monsters. Monsters without any tag in their data are accepted.
        bool HasRequiredTags()
        {
            if (!IsSummonerSpell || target is not NeutralMinion || Data.RequiredTags == 0)
            {
                return true;
            }
            UnitTag tags = target.CharData.UnitTags;
            return tags == 0 || (tags & Data.RequiredTags) != 0;
        }

        HitResult GetHitResultForTarget(AttackableUnit target, bool isCrit)
        {
            float missChance = Caster.Stats.MissChance.Total;
            float dodgeChance = target.Stats.DodgeChance.Total;

            var hitResult = isCrit ? HitResult.HIT_Critical : HitResult.HIT_Normal;

            bool isMissed = false;
            bool isDodged = false;

            if (Caster.Buffs.Has(BuffType.BLIND))
            {
                isMissed = true;
            }
            else if (missChance > 0)
            {
                isMissed = Random.Shared.Next(0, 100) < missChance * 100;
            }

            if (!isMissed && dodgeChance > 0 && !Caster.DodgePiercing)
            {
                isDodged = Random.Shared.Next(0, 100) < dodgeChance * 100;
            }

            if (isMissed)
            {
                hitResult = HitResult.HIT_Miss;
            }
            else if (isDodged)
            {
                hitResult = HitResult.HIT_Dodge;
            }

            return hitResult;
        }

        async void Cast()
        {
            bool isCrit = isAutoAttackOrOverride && Caster.IsNextAutoCrit; //TODO:

            Caster.Stats.CurrentMana -= ManaCost;
            int spentAmmo = consumesAmmo ? SpendAmmo(AmmoCost) : 0;
            if (UsesAmmo && !isAutoAttackOrOverride)
            {
                if (consumesAmmo && CurrentAmmo < AmmoCost)
                {
                    float waitForAmmo = MathF.Max(0f, CurrentAmmoCooldown);
                    cooldown = MaxAmmo > 1 ? MathF.Max(GetBetweenCastCooldown(level), waitForAmmo) : waitForAmmo;
                }
                else
                {
                    cooldown = GetBetweenCastCooldown(level);
                }
            }

            bool noMissile = _castType == CastType.CAST_Instant ||
                // Protection from Riots
                (_castType is CastType.CAST_TargetMissile or CastType.CAST_ChainMissile) && target == Caster;
            bool CDsEnabled = Game.Config.GameFeatures.HasFlag(FeatureFlags.EnableCooldowns);
            bool noCooldown = !CDsEnabled || !IsVisibleSpell; //|| cooldown <= 0; // Cooldown can be adjusted later


            List<CastTarget> FindTargets() => FindTargetUnits().Select(unit => new CastTarget(unit, GetHitResultForTarget(unit, isCrit))).ToList();

            bool targetsFound = false;
            //bool movementStopped = false;
            List<CastTarget> targets = (target == null) ? new() : new() { new(target, GetHitResultForTarget(target, isCrit)) };
            if (instantCast)
            {
                // Attempt to find targets before creating CastInfo
                targets = FindTargets();
                targetsFound = true;
            }
            else if (!Data.CanMoveWhileChanneling)
            {
                Caster.StopMovement();
                Caster.UpdateMoveOrder(OrderType.CastSpell, true);
                //movementStopped = true;
            }

            SpellMissile? missile = null;
            CastInfo castInfo = CreateCastInfo(isAutoAttackOrOverride, missile: null, targets, spentAmmo: spentAmmo);
            if (!noMissile)
            {
                missile = CreateSpellMissile(castInfo);
            }
            castInfo.Missile = missile;

            CurrentCastInfo = castInfo;

            // The stop (or the last path) has to reach the clients before the attack or cast does.
            Caster.SendPendingMovement();
            // And so has a target made this frame.
            Game.ObjectManager.SpawnIfNew(target);

            // Spells whose casts are initiated by the summoner
            if (isAutoAttackOrOverride || IsVisibleSpell)
            {
                var lookAtType = (target != null) ? LookAtType.Unit : LookAtType.Location;
                Caster.FaceDirection(targetPosition - casterPosition, isInstant: false);
                //Game.PacketNotifier.NotifyS2C_UnitSetLookAt(Caster, lookAtType, target, targetPosition);
            }

            //This is nasty
            // If it is in the auto attack slot
            if (IsAutoAttack)
            {
                if (_prevCasterPosition == Caster.Position)
                {
                    Game.PacketNotifier.NotifyBasic_Attack(castInfo);
                }
                else
                {
                    Game.PacketNotifier.NotifyBasic_Attack_Pos(castInfo);
                }
            }
            // The pressed spell was already answered. A second answer for its own missile spell makes the client
            // show the cast and the projectile twice; the missile's replication is enough.
            else if (Caster.AnsweringPress && !IsVisibleSpell && !isAutoAttackOrOverride && !noCast && !noMissile)
            {
            }
            // Send only as a response to CastSpellReq and with overwritten auto attacks.
            // 7.7.2023 ACC - We probably don't have all correct cases when we should send NotifyNPC_CastSpellAns, verify
            else if (IsVisibleSpell || isAutoAttackOrOverride || _castType == CastType.CAST_Instant || !noMissile && !fireWithoutCasting)
            {
                Game.PacketNotifier.NotifyNPC_CastSpellAns(castInfo);
            }

            //if(missile != null) //TODO: Find out when to send this packet
            //    Game.PacketNotifier.NotifyS2C_ForceCreateMissile(missile);

            //TODO: Check what to do in case of conflicts
            if (Script.MetaData.TriggersSpellCasts || !Script.MetaData.DoesntTriggerSpellCasts)
            {
                TryCatch(() => Script.OnSpellCast());
                ApiEventManager.OnSpellCast.Publish(this);
                ApiEventManager.OnUnitSpellCast.Publish(Caster, this);
            }

            if (!noCast)
            {
                State = SpellState.CASTING;

                Caster.SetCastSpell(this);

                while (true)
                {
                    (CSC condition, CSS source, bool withoutCooldown) = await NextUpdateOrCancelled;
                    if (condition != CSC.NotCancelled || !CanCast())
                    {
                        Finally();
                        EndCast(true);
                        return;
                    }
                    if (CurrentCastTime >= castTime)
                    {
                        Finally();
                        break;
                    }
                    void Finally()
                    {
                        Caster.SetCastSpell(null);
                    }
                }
            }

            CSS CanChannel()
            {
                // bool doingNothing = Caster.MoveOrder
                //    is OrderType.OrderNone
                //    or OrderType.Hold
                //    or OrderType.Stop
                //    or OrderType.PetHardStop;
                // bool casting = Caster.MoveOrder
                //     is OrderType.CastSpell
                //     or OrderType.TempCastSpell;
                bool moving = Caster.MoveOrder //TODO: Caster.IsMoving
                    is OrderType.MoveTo
                    or OrderType.AttackMove //TODO: Verify
                    or OrderType.PetHardMove
                    or OrderType.PetHardReturn;
                bool attacking = Caster.IsAttacking;
                // bool attacking = Caster.MoveOrder
                //     is OrderType.AttackTo
                //     or OrderType.AttackMove //TODO: Verify
                //     or OrderType.PetHardAttack
                //     or OrderType.AttackTerrainOnce
                //     or OrderType.AttackTerrainSustained;

                //TODO: Perhaps the following checks should not be performed here
                if (!CanCast(ignoreRooted: true, checkTargetable: false))
                    return CSS.Unknown;
                else if ((moving && !Data.CanMoveWhileChanneling) || Caster.MovementParameters != null)
                    return CSS.Move;
                else if (attacking)
                    return CSS.Attack;
                else
                    return CSS.NotCancelled;
            }

            //TODO: What if casting is completed, but chanel is not possible
            if (!noChannel) //&& CanChannel()
            {
                State = SpellState.CHANNELING;

                if (Data.CanMoveWhileChanneling)
                {
                    Caster.IssueDelayedOrder();
                    //movementStopped = false;
                }
                else if (CanCancelCurrentState(false))
                {
                    //TODO: To be able to interrupt the channel
                    //Caster.UpdateMoveOrder(OrderType.Hold, false);
                }

                Caster.SetChannelSpell(this);
                TryCatch(() => Script.OnSpellChannel());
                TryCatch(() => Script.ChannelingStart());
                ///Console.WriteLine($"{Slot} ChannelingStart");
                ApiEventManager.OnSpellChannel.Publish(this);

                while (true)
                {
                    (CSC condition, CSS source, bool withoutCooldown) = await NextUpdateOrCancelled;
                    if (condition != CSC.NotCancelled || ((source = CanChannel()) != CSS.NotCancelled))
                    {
                        TryCatch(() => Script.OnSpellChannelCancel(source));
                        TryCatch(() => Script.ChannelingCancelStop());
                        ///Console.WriteLine($"{Slot} ChannelingCancelStop");
                        Finally();
                        EndCast(noCooldown || withoutCooldown);
                        return;
                    }
                    if (CurrentChannelDuration >= channelDuration)
                    {
                        TryCatch(() => Script.OnSpellChannelCancel(CSS.TimeCompleted));
                        TryCatch(() => Script.ChannelingSuccessStop());
                        ///Console.WriteLine($"{Slot} ChannelingSuccessStop");
                        Finally();
                        break;
                    }
                    void Finally()
                    {
                        TryCatch(() => Script.OnSpellPostChannel());
                        TryCatch(() => Script.ChannelingStop());
                        ///Console.WriteLine($"{Slot} ChannelingStop");
                        Caster.SetChannelSpell(null);
                    }
                }
            }

            EndCast(noCooldown, execute: true);
            return;

            void EndCast(bool noCooldown, bool execute = false)
            {
                // Complete the cast before executing the user code
                State = SpellState.READY;

                bool movementStopped = Caster.MoveOrder is OrderType.CastSpell;
                if (movementStopped && Caster.MovementParameters == null)
                    Caster.IssueDelayedOrder();

                if (!noCooldown)
                {
                    float adjustedCooldown = TryCatch(() => Script.AdjustCooldown(), float.NaN);
                    if (!float.IsNaN(adjustedCooldown))
                    {
                        cooldown = adjustedCooldown;
                    }
                    else if (UsesAmmo && !isAutoAttackOrOverride)
                    {
                        if (consumesAmmo && CurrentAmmo < AmmoCost)
                        {
                            float waitForAmmo = MathF.Max(0f, CurrentAmmoCooldown);
                            cooldown = MaxAmmo > 1 ? MathF.Max(GetBetweenCastCooldown(level), waitForAmmo) : waitForAmmo;
                        }
                        else
                        {
                            cooldown = GetBetweenCastCooldown(level);
                        }
                    }
                    ///Console.WriteLine($"{Slot} AdjustCooldown");

                    PutOnCooldown(cooldown);
                }
                else if (!execute && spentAmmo > 0)
                {
                    AddAmmo(spentAmmo);
                }
                // Cast completed

                var prevCastInfo = CurrentCastInfo;

                if (execute)
                {
                    if (isAutoAttackOrOverride)
                    {
                        Caster.HasAutoAttacked = true;
                        Caster.HasMadeInitialAttack = true;
                    }
                    // Preserve the attack roll already sent to the client at windup start.
                    targets = targetsFound || Script is IBasicAttackProjectile ? targets : FindTargets();
                    targetsFound = true;
                    Execute(missile, targets);
                }
                else // Canceled
                {
                    // For some reason this packet is also used for manually cancelling channels.
                    Game.PacketNotifier.NotifyNPC_InstantStop_Attack(Caster, IsSummonerSpell, false, false, false, false, 0);
                    if (isAutoAttackOrOverride)
                    {
                        //TODO: Figure out what it was supposed to do
                        Caster.CancelAutoAttack(true, true);
                    }
                }
                //TODO: What is this? Is it really needed?
                //if (CurrentCastInfo == prevCastInfo)
                //    CurrentCastInfo = null;
            }
        }

        void Execute(SpellMissile? missile, List<CastTarget> targets)
        {
            // An instant press that casts its missile spell (with the wind-up) from SelfExecute.
            bool outerPress = Caster.AnsweringPress;
            Caster.AnsweringPress = instantCast && IsVisibleSpell && !IsAutoAttack;
            SelfExecute();
            Caster.AnsweringPress = outerPress;

            targetsHit = 0;

            if (IsAutoAttack && missile == null && Script is IBasicAttackProjectile selector &&
                targets.Count == 1 && selector.SelectProjectile(targets[0].Unit, targets[0].HitResult) is { } shot)
            {
                // Keep a single attack order, attack roll and hit. The projectile owns impact.
                // It is not the auto-attack missile: a second swing (Draven's other axe) or an
                // attack-stop would otherwise make the client delete the one still in flight.
                var info = CreateCastInfo(false, null, targets, shot);
                var projectile = new SpellTargetMissile(shot, info, flags);
                info.Missile = projectile;
                shot.CurrentCastInfo = info;
                shot.SelfExecute();
                Game.ObjectManager.AddObject(projectile);
                ApiEventManager.OnLaunchMissile.Publish(shot, projectile);
            }
            else if (missile != null)
            {
                Game.ObjectManager.AddObject(missile);
                ApiEventManager.OnLaunchMissile.Publish(this, missile);
            }
            else
            {
                foreach (var target in targets)
                {
                    TargetExecute(target.Unit, null, target.HitResult, isAutoAttackOrOverride);
                }
            }

            TryCatch(() => Script.OnSpellPostCast());
            ApiEventManager.OnSpellPostCast.Publish(this);
        }

        CastInfo CreateCastInfo
        (
            bool isAutoAttackOrOverride,
            SpellMissile? missile,
            List<CastTarget> targets,
            Spell? projectile = null,
            int spentAmmo = 0
        )
        {
            return new CastInfo()
            {
                NetId = NetworkId.GetNetId(),
                Spell = projectile ?? this,
                SpellLevel = projectile?.Level ?? level,
                AttackSpeedModifier = Caster.Stats.AttackSpeedMultiplier.Total,
                Caster = Caster,
                SpellChainOwner = (Caster is Minion m && m.Owner != null) ? m.Owner : Caster,
                Missile = missile,
                TargetPosition = targetPosition,
                TargetPositionEnd = targetPositionEnd,

                Targets = targets,

                DesignerCastTime = castTime,
                ExtraCastTime = 0, //TODO:
                DesignerTotalTime = castTime + channelDuration,
                Cooldown = cooldown,
                StartCastTime = 0, //TODO:

                IsBasicAttack = isAutoAttackOrOverride,
                IsSecondAutoAttack = false, //TODO:
                IsForceCastingOrChannel = forceCastingOrChannelling,
                IsOverrideCastPosition = overrideCastPosition,
                IsClickCasted = false, //TODO:

                ManaCost = manaCost,
                SpellCastLaunchPosition = castPos,
                AmmoUsed = IsItem ? (Caster.ItemInventory.GetItem((byte)(Slot - (int)SpellSlotType.InventorySlots))?.ItemData.Consumed ?? true ? 1 : 0) : spentAmmo,
                AmmoRechargeTime = UsesAmmo && CurrentAmmo < MaxAmmo ? CurrentAmmoCooldown : 0f,
            };
        }

        SpellMissile? CreateSpellMissile(CastInfo castInfo)
        {
            SpellMissile m;
            switch (_castType)
            {
                // A homing missile needs a unit. A position cast of one (Syndra's throw, Xerath's pulse) is all script.
                case CastType.CAST_TargetMissile or CastType.CAST_ChainMissile
                    when castInfo.Target?.Unit == null && !SpellTargetMissile.IsAxeReturn(this):
                    return null;
                case CastType.CAST_TargetMissile:
                    m = new SpellTargetMissile(this, castInfo, flags);
                    break;
                case CastType.CAST_ChainMissile:
                    m = new SpellChainMissile(this, castInfo, flags);
                    break;
                case CastType.CAST_CircleMissile:
                    m = new SpellCircleMissile(this, castInfo, flags);
                    break;
                case CastType.CAST_ArcMissile:
                    m = new SpellLineMissile(this, castInfo, flags);
                    break;
                default:
                    throw new Exception();
            }
            return m;
        }

        List<AttackableUnit> FindTargetUnits()
        {
            if (targetingType == TargetingType.Self)
            {
                // It looks like validity shouldn't be checked.
                return [Caster];
            }
            else if (targetingType == TargetingType.SelfAOE)
            {
                return AFM.FilterUnitsInRange(
                    Caster, Caster.Position,
                    GetByLevel(Data.CastRadius, level),
                    flags
                );
            }
            else if (targetingType == TargetingType.TargetOrLocation)
            {
                // Special case for LineMissiles (No target, only location)
                if (Data.LineWidth > 0)
                {
                    return [];
                }
                // SummonerHeal case
                else
                {
                    float range = Data.CastRangeDisplayOverride > 0 ? Data.CastRangeDisplayOverride : GetCastRange(level);

                    // The clicked ally comes first, then the most wounded one in range.
                    if (target is Champion && target != Caster && IsValidTarget(Caster, target, flags) &&
                        Vector2.Distance(Caster.Position, target.Position) <= range + target.CollisionRadius)
                    {
                        return [target];
                    }

                    AttackableUnit? closer = null;
                    float lowestHealthPercent = float.MaxValue;
                    foreach (var unit in AFM.FilterUnitsInRange
                        (
                            Caster,
                            Caster.Position,
                            range,
                            flags
                        )
                    )
                    {
                        if (unit is not Champion c || unit == Caster)
                        {
                            continue;
                        }

                        float healthPercent = c.Stats.CurrentHealth / c.Stats.HealthPoints.Total;
                        if (healthPercent < lowestHealthPercent)
                        {
                            closer = unit;
                            lowestHealthPercent = healthPercent;
                        }
                    }
                    closer ??= Caster;
                    return [closer];
                }
            }
            else if (targetingType == TargetingType.Target)
            {
                return TargetIsTargetable() ? [target!] : [];
            }
            else if (targetingType == TargetingType.Area)
            {
                //TODO: CastTargetAdditionalUnitsRadius
                return AFM.FilterUnitsInRange(
                    Caster, targetPosition.ToVector2(),
                    GetByLevel(Data.CastRadius, level),
                    flags
                );
            }
            else if (targetingType == TargetingType.Cone)
            {
                var targets = new List<AttackableUnit>();
                var units = AFM.FilterUnitsInRange(
                    Caster, Caster.Position,
                    Data.CastConeDistance,
                    flags
                );
                var targetDir = targetPosition.ToVector2() - Caster.Position;
                foreach (var unit in units)
                {
                    var unitDir = unit.Position - Caster.Position;
                    var angle = unitDir.AngleTo(targetDir);
                    var offset = MathF.Atan(unit.CollisionRadius / unitDir.Length()) * Extensions.RAD2DEG;
                    if (Math.Abs(angle) <= Data.CastConeAngle + offset)
                    {
                        targets.Add(unit);
                    }
                }
                return targets;
            }
            //case TargetingType.Location:
            //case TargetingType.Direction:
            //case TargetingType.DragDirection:
            //case TargetingType.LineTargetToCaster: // Unused in 131/4.20
            else if (target != null && _castType == CastType.CAST_TargetMissile)
            {
                return [target];
            }
            else
            {
                return [];
            }
        }
    }
    #endregion

    // Update() owns the countdown. Do not leave a second continuation waiting
    // on the same awaiter as the next cast after a reset or natural expiry.
    void PutOnCooldown(float cooldown)
    {
        CurrentCooldown = Math.Clamp(cooldown, 0, IsChampionAbility ? MaxAbilityCooldown : float.MaxValue);
        State = CurrentCooldown > 0 ? SpellState.COOLDOWN : SpellState.READY;
        if (IsVisibleSpell && ClientId != -1)
        {
            float baseCd = UsesAmmo ? GetBetweenCastCooldown(Level) : Cooldown;
            float total = CurrentCooldown > 0 ? MathF.Max(CurrentCooldown, baseCd) : 0;
            Game.PacketNotifier.NotifyCHAR_SetCooldown(Caster, Slot, CurrentCooldown, total, ClientId);
            if (_resyncClientCooldown)
            {
                _clientCooldownResyncTimer = 0.15f;
            }
        }
    }

    public void ApplyEffects(AttackableUnit target, SpellMissile missile, SpellDataFlags flags)
    {
        if (IsValidTarget(Caster, target, flags))
        {
            // The roll made for this target at the cast. Anyone else the missile meets is hit normally.
            var hitResult = missile.CastInfo.Targets.Find(t => t.Unit == target)?.HitResult ?? HitResult.HIT_Normal;
            TargetExecute(target, missile, hitResult, missile.CastInfo.IsBasicAttack);
        }
    }

    /// <summary>Also called when the spell is put in a slot, so that a script can cast it in the same tick.</summary>
    internal void RefreshEnabled() => Enabled = !Sealed && TryCatch(() => Script.CanCast(), true);

    /// <summary>
    /// The spell hitting someone right now; null for attacks. Tells the attack damage of a spell (Parrrley) from a
    /// real attack, which a spell shield lets through.
    /// </summary>
    public static Spell? Landing { get; private set; }

    private bool inTargetExecute;
    private void TargetExecute(AttackableUnit target, SpellMissile? missile, HitResult hitResult, bool isAutoAttackOrOverride)
    {
        inTargetExecute = true;
        var outerLanding = Landing;
        Landing = isAutoAttackOrOverride || IsAutoAttack || IsAutoAttackOverride ? null : this;

        if (Data.HaveHitEffect && !string.IsNullOrEmpty(Data.HitEffectName) && !isAutoAttackOrOverride)
        {
            //TODO:
            //AFM.AddParticleBind
            //(
            //    Caster, SpellData.HitEffectName, target,
            //    bindBone: (Data.HaveHitBone && !string.IsNullOrEmpty(Data.HitBoneName)) ? SpellData.HitBoneName : ""
            //);
        }

        // Before the spell does anything: a spell shield has to break first to block it. Summoner spells ignore shields.
        if (!IsSummonerSpell)
        {
            ApiEventManager.OnBeingSpellHit.Publish(target, (this, missile));
        }
        TryCatch(() => Script.OnSpellHit(target, missile));
        // Only for the length of this hit: damage dealt later must not inherit its miss, dodge or crit.
        var outerHit = Caster.TargetHitResults.GetValueOrDefault(target);
        Caster.TargetHitResults[target] = new Wrapper<HitResult> { Value = hitResult };
        TryCatch(() => Script.TargetExecute(target, missile, ref Caster.TargetHitResults[target].Value));
        ApiEventManager.OnSpellHit.Publish(this, (target, missile));
        ApiEventManager.OnUnitSpellHit.Publish(this.Caster, (this, target, missile));
        if (missile != null)
            ApiEventManager.OnSpellMissileHit.Publish(missile, target);
        if (outerHit != null)
            Caster.TargetHitResults[target] = outerHit;
        else
            Caster.TargetHitResults.Remove(target);

        Landing = outerLanding;
        inTargetExecute = false;
        targetsHit++;
    }

    private int targetsHit = 0;
    public int GetTargetsHit()
    {
        if (!inTargetExecute)
            throw new Exception();
        return targetsHit;
    }

    private bool inSelfExecute;
    private void SelfExecute()
    {
        inSelfExecute = true;
        TryCatch(() => Script.SelfExecute());
        ///Console.WriteLine($"{Slot} SelfExecute");
        inSelfExecute = false;
    }

    public AttackableUnit GetTarget() //TODO: Pass target as the argument?
    {
        return inSelfExecute ? Caster :
            CurrentCastInfo?.Target?.Unit ?? Caster;
    }

    public void Activate()
    {
        Sealed = Slot < (int)SpellSlotType.SummonerSpellSlots;
        TryCatch(() => Script.OnActivate());
        //Console.WriteLine($"{Slot} OnActivate");
    }
    public void UpdateStats()
    {
        TryCatch(() => Script.OnUpdateStats());
        //Console.WriteLine($"{Slot} OnUpdateStats");
    }
    Vector2 _currCasterPosition;
    Vector2 _prevCasterPosition;
    public void Update()
    {
        float dt = Game.Time.DeltaTimeSeconds;
        CurrentCooldown = MathF.Max(CurrentCooldown - dt, 0);
        if (CurrentCooldown is 0 && State is SpellState.COOLDOWN)
        {
            State = SpellState.READY;
        }
        if (UsesAmmo && Level > 0)
        {
            if (!Game.Config.GameFeatures.HasFlag(FeatureFlags.EnableCooldowns))
            {
                if (CurrentAmmo < MaxAmmo)
                {
                    CurrentAmmo = MaxAmmo;
                    CurrentAmmoCooldown = 0f;
                    CurrentAmmoCooldownTotal = 0f;
                    SendAmmoUpdate();
                }
            }
            else if (CurrentAmmo < MaxAmmo && State is not (SpellState.CASTING or SpellState.CHANNELING))
            {
                if (CurrentAmmoCooldown <= 0f)
                {
                    StartAmmoRecharge(Level);
                    SendAmmoUpdate();
                }
                else
                {
                    CurrentAmmoCooldown = MathF.Max(0f, CurrentAmmoCooldown - dt);
                    if (CurrentAmmoCooldown <= 0f)
                    {
                        CurrentAmmo = Math.Min(MaxAmmo, CurrentAmmo + 1);
                        if (CurrentAmmo < MaxAmmo)
                        {
                            StartAmmoRecharge(Level);
                        }
                        else
                        {
                            CurrentAmmoCooldownTotal = 0f;
                        }
                        if (CurrentAmmo >= AmmoCost && CurrentCooldown > GetBetweenCastCooldown(Level))
                        {
                            CurrentCooldown = 0f;
                            State = SpellState.READY;
                            if (IsVisibleSpell && ClientId != -1)
                            {
                                Game.PacketNotifier.NotifyCHAR_SetCooldown(Caster, Slot, 0f, 0f, ClientId);
                            }
                        }
                        SendAmmoUpdate();
                    }
                }
            }
        }
        if (_clientCooldownResyncTimer > 0f)
        {
            _clientCooldownResyncTimer -= dt;
            if (_clientCooldownResyncTimer <= 0f && IsVisibleSpell && ClientId != -1)
            {
                float baseCd = UsesAmmo ? GetBetweenCastCooldown(Level) : Cooldown;
                float total = CurrentCooldown > 0 ? MathF.Max(CurrentCooldown, baseCd) : 0f;
                Game.PacketNotifier.NotifyCHAR_SetCooldown(Caster, Slot, CurrentCooldown, total, ClientId);
                SendAmmoUpdate();
            }
        }
        _prevCasterPosition = _currCasterPosition;
        _currCasterPosition = Caster.Position;

        NextUpdateOrCancelled.SetResult((CSC.NotCancelled, CSS.NotCancelled, withoutCooldown: false));

        RefreshEnabled();
        TryCatch(() => Script.OnUpdate());
        //Console.WriteLine($"{Slot} OnUpdate");
        //Console.WriteLine($"{Slot} CanCast");
    }
    public void Deactivate()
    {
        TryCatch(() => Script.OnDeactivate());
        (Script as CInstance)?.Cleanup();
        //Console.WriteLine($"{Slot} OnDeactivate");
        ApiEventManager.RemoveAllListenersForOwner(Script);
    }

    internal void LoadScript()
    {
        if (Script != null)
        {
            Deactivate();
        }

        ISpellScript script = Game.ScriptEngine.CreateObject<ISpellScript>("Spells", SpellName, Game.Config.SupressScriptNotFound);
        if (script == null)
        {
            if (IsAutoAttack)
            {
                script = Game.ScriptEngine.CreateObject<ISpellScript>("Spells", "BasicAttack", Game.Config.SupressScriptNotFound);
            }
            else if (LuaScriptEngine.HasBBScript(SpellName))
            {
                script = new BBSpellScript
                (
                    new BBScriptCtrReqArgs
                    (
                        SpellName,
                        Caster,
                        Caster as Champion
                    )
                );
            }
            else
            {
                script = new SpellScript();
            }
        }

        Script = script;
        Script.Init(this, Caster);

        Activate();
    }

    //TODO: Get rid of this
    internal void SetSpellState(SpellState to)
    {
        if (to == SpellState.READY)
            CancelCurrentState(true);
    }
    //TODO: Get rid of this
    internal void ResetSpellCast()
    {
        CancelCurrentState(true);
    }
    //TODO: Get rid of this
    internal void RemoveTarget(AttackableUnit target)
    {
        // A wind-up without its target is refunded. A channel has already begun, so it keeps its cooldown.
        if (State != SpellState.COOLDOWN && CurrentCastInfo?.Target?.Unit == target)
            CancelCurrentState(withoutCooldown: State != SpellState.CHANNELING || IsSummonerSpell);
    }

    public void StopChanneling(CSC condition, CSS reason)
    {
        if (State == SpellState.CHANNELING)
            NextUpdateOrCancelled.SetResult((condition, reason, withoutCooldown: false));
    }

    /// <summary>
    /// Valid if the target is an enabled target on the flags
    /// </summary>
    /// <param name="target">The target unit</param>
    /// <param name="sourceTeam">Source team to validate the target</param>
    /// <param name="useFlags">Spell Flags to filter</param>
    public static bool IsValidTarget(AttackableUnit self, AttackableUnit target, SpellDataFlags useFlags = 0)
    {
        return
            (!useFlags.HasFlag(SpellDataFlags.AlwaysSelf) || target == self) && //TODO: Verify
            (
                (useFlags.HasFlag(SpellDataFlags.AffectFriends) && self.Team == target.Team) ||
                (useFlags.HasFlag(SpellDataFlags.AffectEnemies) && self.Team != target.Team) ||
                (useFlags.HasFlag(SpellDataFlags.AffectNeutral) && target.Team == TeamId.TEAM_NEUTRAL) ||
                (useFlags.HasFlag(SpellDataFlags.AffectAllSides))
            ) &&
            (
                (useFlags.HasFlag(SpellDataFlags.AffectMinions) && target is Minion) || //TODO: Verify
                (useFlags.HasFlag(SpellDataFlags.AffectHeroes) && (target is Champion || (target is Pet p1 && p1.IsClone))) ||
                (useFlags.HasFlag(SpellDataFlags.AffectWards) && target is Minion m && m.IsWard) ||
                (useFlags.HasFlag(SpellDataFlags.AffectTurrets) && target is BaseTurret) ||
                (useFlags.HasFlag(SpellDataFlags.AffectBuildings) && target is ObjBuilding) ||
                (useFlags.HasFlag(SpellDataFlags.AffectBarrackOnly) && target is Inhibitor) || //TODO: Verify
                (useFlags.HasFlag(SpellDataFlags.AffectNeutral) && target is NeutralMinion) || //TODO: Verify
                (useFlags.HasFlag(SpellDataFlags.AffectUseable) && target.CharData.IsUseable) ||
                (useFlags.HasFlag(SpellDataFlags.AffectAllUnitTypes))
            ) &&
            (
                (!useFlags.HasFlag(SpellDataFlags.NotAffectSelf) || target != self) &&
                (!useFlags.HasFlag(SpellDataFlags.AffectNotPet) || target is Pet) && //TODO: Verify
                (!useFlags.HasFlag(SpellDataFlags.IgnoreLaneMinion) || target is LaneMinion) &&
                (!useFlags.HasFlag(SpellDataFlags.IgnoreAllyMinion) || target.Team == self.Team && target is Minion) &&
                (!useFlags.HasFlag(SpellDataFlags.IgnoreEnemyMinion) || target.Team != self.Team && target is Minion) &&
                (!useFlags.HasFlag(SpellDataFlags.IgnoreClones) || target is Pet p2 && p2.IsClone) &&
                (!useFlags.HasFlag(SpellDataFlags.NotAffectZombie) || target.Stats.IsZombie)
            ) &&
            (useFlags.HasFlag(SpellDataFlags.AffectDead) || !target.Stats.IsDead) &&
            (useFlags.HasFlag(SpellDataFlags.AffectUntargetable)
                || target.Status.HasFlag(StatusFlags.Targetable)
                || (useFlags.HasFlag(SpellDataFlags.AffectTurrets) && target is BaseTurret && self.Team == target.Team));
    }

    internal void OnMissileUpdate(SpellMissile missile)
    {
        TryCatch(() => Script.OnMissileUpdate(missile));
        //Console.WriteLine($"{Slot} OnMissileUpdate");
    }

    internal void OnMissileEnd(SpellMissile missile)
    {
        TryCatch(() => Script.OnMissileEnd(missile));
        missile.CastInfo.Caster.Buffs.ForEach(x => TryCatch(() => (x.Script as CScript)?.OnMissileEnd(missile.SpellOrigin.Name, missile.Position3D)));
    }

    internal void OnSpellMissileHitTerrain(SpellMissile missile)
    {
        TryCatch(() => Script.OnSpellMissileHitTerrain(missile));
    }

    private static T TryCatch<T>(Func<T> c, T defaultValue)
    {
        try
        {
            return c();
        }
        catch (Exception e)
        {
            _logger.Error(null, e);
            return defaultValue;
        }
    }

    private static void TryCatch(Action c)
    {
        try
        {
            c();
        }
        catch (Exception e)
        {
            _logger.Error(null, e);
        }
    }

    public record CastArguments(AttackableUnit? Target,
        Vector3? Pos,
        Vector3? EndPos,
        int OverrideForceLevel = 0,
        bool OverrideCoolDownCheck = false,
        bool FireWithoutCasting = false,
        bool UseAutoAttackSpell = false,
        bool ForceCastingOrChannelling = false,
        bool UpdateAutoAttackTimer = false,
        bool OverrideCastPosition = false,
        Vector3 OverrideCastPos = default);
}
