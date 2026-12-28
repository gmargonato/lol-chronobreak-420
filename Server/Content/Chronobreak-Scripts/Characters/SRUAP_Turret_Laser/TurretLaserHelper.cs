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
    /// Shared continuous laser beam visual controller for Map 11 inhibitor and Nexus turrets.
    /// Uses the turret's preloaded sru_inhibitor_{order|chaos}_tower_beam_lvl{1-5}.troy particles.
    /// </summary>
    internal sealed class TurretLaserController
    {
        private const string TurretBone = "joint2";
        private const string TargetBone = "C_Buffbone_Glb_Chest_Loc";
        private const float MaxTierSeconds = 4.0f;
        private const float BeamDropGraceSeconds = 0.6f;

        private readonly ObjAIBase _owner;
        private readonly string _side; // "order" or "chaos"
        private AttackableUnit? _currentTarget;
        private EffectEmitter? _beam;
        private int _currentTier;
        private float _focusStartTime;
        private float _lastHitTime;

        internal TurretLaserController(ObjAIBase owner, bool isOrder)
        {
            _owner = owner;
            _side = isOrder ? "order" : "chaos";
        }

        private static float NowSeconds => Chronobreak.GameServer.Game.Time.GameTime / 1000f;

        internal void OnHitUnit(AttackableUnit target)
        {
            if (target.Stats.IsDead || target.Team == _owner.Team)
            {
                ClearBeam();
                return;
            }

            float now = NowSeconds;
            _lastHitTime = now;

            if (_currentTarget != target)
            {
                _currentTarget = target;
                _focusStartTime = now;
                _currentTier = 0;
            }

            float elapsed = Math.Max(0f, now - _focusStartTime);
            int tier = Math.Clamp(1 + (int)(elapsed / (MaxTierSeconds / 4f)), 1, 5);
            if (_beam is null || tier != _currentTier)
            {
                ReplaceBeam(target, tier);
            }

            SpawnOneShot($"sru_{_side}_laser_turret_cas.troy", _owner, TurretBone);
            SpawnOneShot($"sru_{_side}_laser_turret_tar.troy", target, TargetBone);
        }

        internal void OnUpdateActions()
        {
            if (_currentTarget is null)
            {
                return;
            }

            float maxRange = _owner.GetTotalAttackRange(_currentTarget) + 50f;
            bool outOfRange = Vector2.DistanceSquared(_owner.Position, _currentTarget.Position) > maxRange * maxRange;
            bool stale = NowSeconds - _lastHitTime > BeamDropGraceSeconds && _owner.TargetUnit != _currentTarget;

            if (_owner.Stats.IsDead || _currentTarget.Stats.IsDead || outOfRange || stale)
            {
                ClearBeam();
            }
        }

        internal void OnDeath() => ClearBeam();

        private void ReplaceBeam(AttackableUnit target, int tier)
        {
            _beam?.SetToRemove();
            _currentTier = tier;
            string suffix = target is Champion ? string.Empty : "_minion";
            string particle = $"sru_inhibitor_{_side}_tower_beam_lvl{tier}{suffix}.troy";
            _beam = new EffectEmitter(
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
                lifetime: 30f,
                team: _owner.Team);
            SpecialEffectService.SpawnFx([_beam], _owner.NetId);
        }

        private void SpawnOneShot(string particle, AttackableUnit target, string bone)
        {
            var fx = new EffectEmitter(
                _owner.Model,
                particle,
                target,
                target,
                _owner,
                bone,
                bone,
                target.Position,
                target.Direction,
                target.Position,
                lifetime: 1.0f,
                team: _owner.Team);
            SpecialEffectService.SpawnFx([fx], _owner.NetId);
        }

        private void ClearBeam()
        {
            _beam?.SetToRemove();
            _beam = null;
            _currentTarget = null;
            _currentTier = 0;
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
                _laser?.OnHitUnit(target);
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
