#nullable enable
using System;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;
using GameServerLib.Services;

namespace CharScripts
{
    /// <summary>
    /// Shared continuous laser beam visual, tick damage, and audio controller for Map 11 inhibitor and Nexus turrets.
    /// Uses the turret's preloaded sru_inhibitor_{order|chaos}_tower_beam_lvl{1-5}.troy particles (e-life=0.25s)
    /// and sru_inhibitor_tower_{order|chaos}_beam_*_audio.troy sound emitters.
    /// </summary>
    internal sealed class TurretLaserController
    {
        private const string TurretBone = "joint2";
        private const string TargetBone = "C_Buffbone_Glb_Chest_Loc";
        private const float MaxTierSeconds = 4.0f;
        private const float BeamRefreshSeconds = 0.22f;
        private const float DamageTickSeconds = 0.25f;
        private const float TargetFxIntervalSeconds = 0.5f;

        private readonly ObjAIBase _owner;
        private readonly string _side; // "order" or "chaos"
        private AttackableUnit? _currentTarget;
        private EffectEmitter? _activeBeam;
        private EffectEmitter? _activeBeamCore;
        private EffectEmitter? _audioBeam;
        private int _currentTier;
        private int _currentAudioTier;
        private float _focusStartTime;
        private float _nextBeamPulseTime;
        private float _nextTargetFxTime;
        private float _nextDamageTime;
        private bool _applyingTickDamage;

        internal TurretLaserController(ObjAIBase owner, bool isOrder)
        {
            _owner = owner;
            _side = isOrder ? "order" : "chaos";
        }

        private static float NowSeconds => Chronobreak.GameServer.Game.Time.GameTime / 1000f;

        internal void OnHitUnit(AttackableUnit target, ref float damageAmount)
        {
            if (_applyingTickDamage)
            {
                return;
            }

            if (target.Stats.IsDead || target.Team == _owner.Team)
            {
                damageAmount = 0f;
                ClearBeam();
                return;
            }

            // Suppress the 1.20s BasicAttack chunk; damage is dealt in continuous 0.25s laser ticks instead.
            damageAmount = 0f;

            if (_currentTarget == target)
            {
                return;
            }

            StartBeam(target, NowSeconds);
        }

        internal void OnUpdateActions()
        {
            if (_currentTarget is null)
            {
                return;
            }

            float maxRange = _owner.GetTotalAttackRange(_currentTarget) + 50f;
            bool outOfRange = Vector2.DistanceSquared(_owner.Position, _currentTarget.Position) > maxRange * maxRange;
            bool invalidTarget = _currentTarget.Stats.IsDead
                || _owner.TargetUnit != _currentTarget
                || !_currentTarget.IsVisibleByTeam(_owner.Team)
                || !_currentTarget.Status.HasFlag(StatusFlags.Targetable)
                || !_currentTarget.GetIsTargetableToTeam(_owner.Team);

            if (_owner.Stats.IsDead || invalidTarget || outOfRange)
            {
                ClearBeam();
                return;
            }

            float now = NowSeconds;
            float elapsed = Math.Max(0f, now - _focusStartTime);
            int tier = Math.Clamp(1 + (int)(elapsed / (MaxTierSeconds / 4f)), 1, 5);
            if (tier != _currentTier)
            {
                _currentTier = tier;
                UpdateAudioTier(tier);
                _nextBeamPulseTime = now;
            }

            if (now >= _nextBeamPulseTime)
            {
                SpawnBeamPulse(_currentTarget, _currentTier);
                _nextBeamPulseTime = now + BeamRefreshSeconds;
            }

            if (now >= _nextTargetFxTime)
            {
                SpawnTargetFx($"sru_{_side}_laser_turret_tar.troy", _currentTarget);
                _nextTargetFxTime = now + TargetFxIntervalSeconds;
            }

            if (now >= _nextDamageTime)
            {
                _nextDamageTime = now + DamageTickSeconds;
                var target = _currentTarget;
                ApplyTickDamage(target);
                if (target.Stats.IsDead)
                {
                    ClearBeam();
                }
            }
        }

        internal void OnDeath() => ClearBeam();

        private void StartBeam(AttackableUnit target, float now)
        {
            ClearBeam();
            _currentTarget = target;
            _focusStartTime = now;
            _currentTier = 1;

            string castAudio = target is Champion
                ? $"sru_inhibitor_tower_{_side}_beam_cast_audio.troy"
                : $"sru_inhibitor_tower_{_side}_beam_cast_audio_minion.troy";
            SpawnCasterFx(castAudio);
            UpdateAudioTier(_currentTier);

            SpawnBeamPulse(target, _currentTier);
            SpawnTargetFx($"sru_{_side}_laser_turret_tar.troy", target);

            _nextBeamPulseTime = now + BeamRefreshSeconds;
            _nextTargetFxTime = now + TargetFxIntervalSeconds;
            _nextDamageTime = now + DamageTickSeconds;

            ApplyTickDamage(target);
            if (target.Stats.IsDead)
            {
                ClearBeam();
            }
        }

        private void ApplyTickDamage(AttackableUnit target)
        {
            float attackSpeed = _owner.Stats.AttackSpeedFlat * _owner.Stats.AttackSpeedMultiplier.Total;
            float tickDamage = _owner.Stats.AttackDamage.Total * attackSpeed * DamageTickSeconds;
            if (tickDamage <= 0f)
            {
                return;
            }

            _applyingTickDamage = true;
            try
            {
                target.TakeDamage(
                    _owner,
                    tickDamage,
                    DamageType.DAMAGE_TYPE_PHYSICAL,
                    DamageSource.DAMAGE_SOURCE_ATTACK,
                    DamageResultType.RESULT_NORMAL,
                    sourceScript: null,
                    ignoreDamageIncreaseMods: false,
                    ignoreDamageCrit: true);
            }
            finally
            {
                _applyingTickDamage = false;
            }
        }

        private static int MapAudioTier(int beamTier) => beamTier switch
        {
            <= 2 => 1,
            3 => 3,
            _ => 4
        };

        private void UpdateAudioTier(int beamTier)
        {
            int audioTier = MapAudioTier(beamTier);
            if (_audioBeam is not null && audioTier == _currentAudioTier)
            {
                return;
            }

            _audioBeam?.SetToRemove();
            _currentAudioTier = audioTier;
            // Persistent hum audio particles have e-life=-1 and must be removed explicitly on ClearBeam/tier swap.
            _audioBeam = new EffectEmitter(
                _owner.Model,
                $"sru_inhibitor_tower_{_side}_beam_lvl{audioTier}_audio.troy",
                _owner,
                _owner,
                _owner,
                TurretBone,
                TurretBone,
                _owner.Position,
                _owner.Direction,
                _owner.Position,
                lifetime: 0f,
                team: _owner.Team);
            SpecialEffectService.SpawnFx([_audioBeam], _owner.NetId);
        }

        private void SpawnBeamPulse(AttackableUnit target, int tier)
        {
            string suffix = target is Champion ? string.Empty : "_minion";

            // Lvl3 is an outer mesh sheath only; layer Lvl2's Laser_Core underneath so the beam stays solid.
            if (tier == 3)
            {
                _activeBeamCore = CreateBeamEmitter(target, $"sru_inhibitor_{_side}_tower_beam_lvl2{suffix}.troy");
                _activeBeam = CreateBeamEmitter(target, $"sru_inhibitor_{_side}_tower_beam_lvl3{suffix}.troy");
                SpecialEffectService.SpawnFx([_activeBeamCore, _activeBeam], _owner.NetId);
            }
            else
            {
                _activeBeamCore = null;
                _activeBeam = CreateBeamEmitter(target, $"sru_inhibitor_{_side}_tower_beam_lvl{tier}{suffix}.troy");
                SpecialEffectService.SpawnFx([_activeBeam], _owner.NetId);
            }

            SpawnCasterFx($"sru_{_side}_laser_turret_cas.troy");
        }

        private EffectEmitter CreateBeamEmitter(AttackableUnit target, string particle)
        {
            return new EffectEmitter(
                _owner.Model,
                particle,
                _owner,
                target,
                _owner,
                TargetBone,
                TurretBone,
                _owner.Position,
                _owner.Direction,
                target.Position,
                lifetime: 0f,
                team: _owner.Team);
        }

        private void SpawnCasterFx(string particle)
        {
            var fx = new EffectEmitter(
                _owner.Model,
                particle,
                _owner,
                _owner,
                _owner,
                TurretBone,
                TurretBone,
                _owner.Position,
                _owner.Direction,
                _owner.Position,
                lifetime: 0f,
                team: _owner.Team);
            SpecialEffectService.SpawnFx([fx], _owner.NetId);
        }

        private void SpawnTargetFx(string particle, AttackableUnit target)
        {
            var fx = new EffectEmitter(
                _owner.Model,
                particle,
                _owner,
                target,
                target,
                TargetBone,
                TargetBone,
                target.Position,
                target.Direction,
                target.Position,
                lifetime: 0f,
                team: _owner.Team);
            SpecialEffectService.SpawnFx([fx], _owner.NetId);
        }

        private void ClearBeam()
        {
            _activeBeam?.SetToRemove();
            _activeBeam = null;
            _activeBeamCore?.SetToRemove();
            _activeBeamCore = null;
            _audioBeam?.SetToRemove();
            _audioBeam = null;
            _currentTarget = null;
            _currentTier = 0;
            _currentAudioTier = 0;
        }
    }

    public abstract class CharScriptSruLaserTurret : CharScript
    {
        private TurretLaserController? _laser;
        protected abstract bool IsOrder { get; }

        public override void OnActivate()
        {
            _laser = new TurretLaserController(owner, IsOrder);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource == DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                _laser?.OnHitUnit(target, ref damageAmount);
            }
        }

        public override void OnUpdateActions()
        {
            _laser?.OnUpdateActions();
        }

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie)
        {
            _laser?.OnDeath();
        }
    }

    public class CharScriptSRUAP_Turret_Order3_Test : CharScriptSruLaserTurret
    {
        protected override bool IsOrder => true;
    }

    public class CharScriptSRUAP_Turret_Order4 : CharScriptSruLaserTurret
    {
        protected override bool IsOrder => true;
    }

    public class CharScriptSRUAP_Turret_Chaos3_Test : CharScriptSruLaserTurret
    {
        protected override bool IsOrder => false;
    }

    public class CharScriptSRUAP_Turret_Chaos4 : CharScriptSruLaserTurret
    {
        protected override bool IsOrder => false;
    }
}
