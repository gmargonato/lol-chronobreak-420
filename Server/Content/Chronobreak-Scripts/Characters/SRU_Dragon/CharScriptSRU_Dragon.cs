using System;
using GameServerLib.Services;

namespace CharScripts;

public class CharScriptSRU_Dragon : CharScript
{
    private const float TakeoffRadius = 365f;
    private const float TakeoffWindupDuration = 0.6f;
    private const float TakeoffKnockbackDuration = 0.5f;
    private const float AspectOfTheDragonDuration = 180f;
    private const int MaxDragonSlayerStacks = 5;

    private static readonly object PendingSyncOwner = new();
    private bool _airborne;

    public override void OnActivate()
    {
        if (owner == null)
        {
            return;
        }

        if (owner.Spells[3] != null && owner.Spells[3].Level < 1)
        {
            owner.Spells[3].SetLevel(1);
        }

        OldAPI.AddBuff(nameof(Buffs.SRU_DragonResistantSkin), 25000f, 1, null, owner, owner);
        OldAPI.AddBuff(nameof(Buffs.S5_DragonVengeance), 25000f, 1, null, owner, owner);

        ApiEventManager.OnTakeDamage.AddListener(this, owner, OnDragonTakeDamage);
        ApiEventManager.OnDeath.AddListener(this, owner, OnDragonDeath);
    }

    public override void OnUpdate()
    {
        if (owner is not NeutralMinion dragon || dragon.Stats.IsDead)
        {
            return;
        }

        if (!_airborne && dragon.RoamState == MinionRoamState.Hostile)
        {
            EnterFlight();
        }
        else if (_airborne && dragon.RoamState == MinionRoamState.Inactive && dragon.GetAIState() != AIState.AI_RETREAT)
        {
            LandOnPerch();
        }
    }

    private void OnDragonTakeDamage(DamageData data)
    {
        if (owner == null || owner.Stats.IsDead || _airborne)
        {
            return;
        }

        if (owner is NeutralMinion { RoamState: MinionRoamState.Hostile })
        {
            EnterFlight();
        }
    }

    private void EnterFlight()
    {
        if (owner == null || _airborne)
        {
            return;
        }

        _airborne = true;

        // Keep Dragon hovering between attacks instead of snapping back to perched ground Idle1.
        OverrideAnimation("Idle1", "FlyingIdle", owner);

        // Spell2 maps to SRU_Dragon_takeoff.anm (with SRU_Dragon_Spawn_Praxis.troy).
        owner.CancelAutoAttack(true, true);
        owner.PlayAnimation("Spell2", 1f);
        OldAPI.AddBuff(nameof(Buffs.DragonTakeoffWindup), TakeoffWindupDuration, 1, null, owner, owner);

        foreach (var unit in OldAPI.GetUnitsInRange(owner, TakeoffRadius, true))
        {
            if (unit == owner || unit.Team == owner.Team || unit.Stats.IsDead)
            {
                continue;
            }

            bool isChampionOrPet = unit is Champion || (unit is Minion m && m.Owner is Champion && !m.IsWard);
            if (!isChampionOrPet)
            {
                continue;
            }

            AddBuff(
                owner,
                unit,
                new Buffs.DragonTakeoffKnockback(owner.Position3D),
                1,
                1,
                TakeoffKnockbackDuration,
                BuffAddType.REPLACE_EXISTING,
                BuffType.KNOCKBACK,
                0f,
                false,
                false,
                false);
        }
    }

    private void LandOnPerch()
    {
        if (owner == null || !_airborne)
        {
            return;
        }

        _airborne = false;
        ClearOverrideAnimation("Idle1", owner);
        owner.PlayAnimation("landing", 1f);
    }

    private void OnDragonDeath(DeathData data)
    {
        if (owner == null)
        {
            return;
        }

        var deathFx = new EffectEmitter("SRU_Dragon_Death.troy", owner, position: owner.Position);
        SpecialEffectService.SpawnFx([deathFx], owner.NetId);

        var team = data.Killer?.Team ?? TeamId.TEAM_UNKNOWN;
        if (team is not (TeamId.TEAM_ORDER or TeamId.TEAM_CHAOS))
        {
            return;
        }

        AnnounceKillDragon(data);

        int teamDragons = RecordTeamDragonKill(team, data.Killer);
        int targetStacks = Math.Min(teamDragons, MaxDragonSlayerStacks);
        bool grantAspect = teamDragons >= MaxDragonSlayerStacks;

        foreach (var champion in GetAllChampions())
        {
            if (champion.Team != team)
            {
                continue;
            }

            if (champion.Stats.IsDead)
            {
                // BuffManager ignores buffs added while dead; sync permanent stacks on respawn.
                ApiEventManager.OnResurrect.RemoveListener(PendingSyncOwner, champion);
                ApiEventManager.OnResurrect.AddListener(PendingSyncOwner, champion, SyncOnResurrect, true);
                continue;
            }

            SyncDragonSlayerStacks(champion, targetStacks);

            var activationFx = new EffectEmitter(
                "SRU_JungleBuff_Dragon_Activation_Buf.troy",
                champion,
                bindObj: champion,
                position: champion.Position);
            SpecialEffectService.SpawnFx([activationFx], champion.NetId);

            if (grantAspect)
            {
                OldAPI.AddBuff(
                    nameof(Buffs.S5_AspectOfTheDragon),
                    AspectOfTheDragonDuration,
                    1,
                    null,
                    champion,
                    champion);
            }
        }
    }

    private static void SyncOnResurrect(ObjAIBase unit)
    {
        if (unit is not Champion champion || champion.Stats.IsDead)
        {
            return;
        }

        int targetStacks = Math.Min(GetTeamDragonKills(champion.Team), MaxDragonSlayerStacks);
        if (targetStacks > 0)
        {
            SyncDragonSlayerStacks(champion, targetStacks);
        }
    }

    private static void SyncDragonSlayerStacks(Champion champion, int targetStacks)
    {
        int current = SpellBuffCount(champion, nameof(Buffs.S5Test_DragonSlayerBuff), null);
        int delta = Math.Max(0, targetStacks - current);
        if (delta > 0)
        {
            OldAPI.AddBuff(nameof(Buffs.S5Test_DragonSlayerBuff), 25000f, (byte)delta, null, champion, champion);
        }
        else if (current > 0)
        {
            OldAPI.AddBuff(nameof(Buffs.S5Test_DragonSlayerBuff), 25000f, 1, null, champion, champion);
        }
    }
}
