using System;
using System.Collections.Generic;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using GameServerLib.Services;

namespace Buffs;

public class ExaltedWithBaronNashorMinion : BuffScript
{
    private const float AuraRange = 1000f;
    private const float MaxMoveSpeedCap = 500f;
    private const float MoveSpeedChampionShare = 0.9f;
    private const float AoEDamageMultiplier = 0.25f;      // 75% damage reduction vs AoE/DoT/persistent
    private const float MeleeCombatDamageMultiplier = 0.25f; // 75% damage reduction vs champions/minions
    private const float CannonSplashRadius = 200f;
    private const float SuperThreatRadius = 800f;

    public override BuffScriptMetaData BuffMetaData { get; } = new()
    {
        BuffType = BuffType.COMBAT_ENCHANCER,
        BuffAddType = BuffAddType.RENEW_EXISTING,
        MaxStacks = 1
    };

    public override BuffScriptMetadataUnmutable MetaData { get; } = new()
    {
        BuffName = "ExaltedWithBaronNashorMinion",
        BuffTextureName = "Averdrian_AstralBeam.dds",
        NonDispellable = true
    };

    private readonly List<EffectEmitter> _fx = [];
    private bool _inCannonSplash;

    public override void OnActivate()
    {
        if (owner is not LaneMinion minion)
        {
            return;
        }

        switch (minion.Kind)
        {
            case MinionSpawnType.MINION_TYPE_CANNON:
                AttachFx("Exalted_buf_Siege.troy");
                ApiEventManager.OnPreDealDamage.AddListener(this, minion, OnCannonPreDealDamage);
                ApiEventManager.OnHitUnit.AddListener(this, minion, OnCannonHitUnit);
                break;
            case MinionSpawnType.MINION_TYPE_MELEE:
                AttachFx("Exalted_buf.troy");
                AttachFx("SRU_JungleBuff_Baron_MeleeMin_Shield.troy");
                break;
            default:
                AttachFx("Exalted_buf.troy");
                break;
        }

        ApiEventManager.OnPreTakeDamage.AddListener(this, minion, OnMinionPreTakeDamage);
    }

    public override void OnUpdateStats()
    {
        if (owner is not LaneMinion minion || minion.Stats.IsDead)
        {
            return;
        }

        // Match 90% of nearby Baron-buffed allied champions' average movement speed, capped at 500 MS.
        float totalChampMs = 0f;
        int champCount = 0;
        float rangeSq = AuraRange * AuraRange;
        foreach (var champ in GetAllChampions())
        {
            if (champ.Team == minion.Team && !champ.Stats.IsDead
                && OldAPI.HasBuff(champ, nameof(ExaltedWithBaronNashor))
                && Vector2.DistanceSquared(champ.Position, minion.Position) <= rangeSq)
            {
                totalChampMs += champ.Stats.MoveSpeed.Total;
                champCount++;
            }
        }

        if (champCount > 0)
        {
            float targetMs = MathF.Min(MaxMoveSpeedCap, (totalChampMs / champCount) * MoveSpeedChampionShare);
            float bonusMs = targetMs - minion.CharData.BaseMoveSpeed;
            if (bonusMs > 0f)
            {
                IncFlatMovementSpeedMod(minion, bonusMs);
            }
        }

        switch (minion.Kind)
        {
            case MinionSpawnType.MINION_TYPE_MELEE:
                IncFlatAttackRangeMod(minion, 75f);
                IncScaleSkinCoef(0.25f, minion);
                break;

            case MinionSpawnType.MINION_TYPE_CASTER:
                IncFlatPhysicalDamageMod(minion, 20f);
                IncFlatAttackRangeMod(minion, 100f);
                break;

            case MinionSpawnType.MINION_TYPE_CANNON:
                IncFlatAttackRangeMod(minion, 600f);
                IncPercentAttackSpeedMod(minion, -0.5f);
                break;

            case MinionSpawnType.MINION_TYPE_SUPER:
                IncPercentAttackSpeedMod(minion, 0.25f);
                if (HasNearbyEnemyChampionOrTurret(minion, SuperThreatRadius))
                {
                    IncPercentMovementSpeedMod(minion, 0.75f);
                }
                break;
        }
    }

    public override void OnDeactivate(bool expired)
    {
        foreach (var fx in _fx)
        {
            fx.SetToRemove();
        }
        _fx.Clear();
    }

    private void AttachFx(string particleName)
    {
        if (owner == null)
        {
            return;
        }

        var fx = new EffectEmitter(particleName, owner, owner, owner);
        SpecialEffectService.SpawnFx([fx], owner.NetId);
        _fx.Add(fx);
    }

    private void OnMinionPreTakeDamage(DamageData data)
    {
        if (owner is not LaneMinion minion)
        {
            return;
        }

        if (data.DamageSource is DamageSource.DAMAGE_SOURCE_SPELLAOE
            or DamageSource.DAMAGE_SOURCE_PERIODIC
            or DamageSource.DAMAGE_SOURCE_SPELLPERSIST)
        {
            data.Damage *= AoEDamageMultiplier;
            return;
        }

        if (minion.Kind == MinionSpawnType.MINION_TYPE_MELEE
            && data.Attacker is Champion or Minion)
        {
            data.Damage *= MeleeCombatDamageMultiplier;
        }
    }

    private static void OnCannonPreDealDamage(DamageData data)
    {
        if (data.DamageSource == DamageSource.DAMAGE_SOURCE_ATTACK
            && data.Target is BaseTurret or ObjBuilding)
        {
            data.Damage *= 2f;
        }
    }

    private void OnCannonHitUnit(DamageData data)
    {
        if (_inCannonSplash || owner is not LaneMinion cannon || data.Target == null)
        {
            return;
        }

        var tarFx = new EffectEmitter("SRU_JungleBuff_Baron_SiegeMin_Tar.troy", cannon, position: data.Target.Position);
        SpecialEffectService.SpawnFx([tarFx], data.Target.NetId);

        _inCannonSplash = true;
        try
        {
            float splashDamage = cannon.Stats.AttackDamage.Total;
            foreach (var unit in OldAPI.GetUnitsInRange(data.Target, CannonSplashRadius, true))
            {
                if (unit == data.Target || unit.Team == cannon.Team || unit.Stats.IsDead)
                {
                    continue;
                }

                if (unit is Champion or Minion or BaseTurret or ObjBuilding)
                {
                    unit.TakeDamage(cannon, splashDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, false);
                }
            }
        }
        finally
        {
            _inCannonSplash = false;
        }
    }

    private static bool HasNearbyEnemyChampionOrTurret(LaneMinion minion, float radius)
    {
        foreach (var unit in OldAPI.GetUnitsInRange(minion, radius, true))
        {
            if (unit.Team != minion.Team && !unit.Stats.IsDead && unit is Champion or BaseTurret)
            {
                return true;
            }
        }
        return false;
    }
}
