using System;
using System.Linq;
using GameServerLib.Services;

namespace CharScripts;

public class CharScriptSRU_Baron : CharScript
{
    // Patch 4.20 Hand of Baron duration (3 minutes).
    private const float HandOfBaronDurationSeconds = 180f;

    public override void OnActivate()
    {
        if (owner == null)
        {
            return;
        }

        SetImmovable(owner, true);
        OldAPI.AddBuff("SRU_BaronResistantSkin", 25000f, 1, null, owner, owner);
        ApiEventManager.OnDeath.AddListener(this, owner, OnBaronDeath);
    }

    private void OnBaronDeath(DeathData data)
    {
        if (owner == null)
        {
            return;
        }

        var fx = new EffectEmitter("SRU_Baron_Death.troy", owner, position: owner.Position);
        SpecialEffectService.SpawnFx([fx], owner.NetId);

        // If the SRU_BaronSpawn dummy is still alive (e.g., Baron killed within 8.5s of spawning),
        // clear it so Camp 12 empties and starts its respawn timer.
        if (owner is NeutralMinion { Camp: { } camp })
        {
            var killerUnit = data.Killer as ObjAIBase ?? owner;
            foreach (var minion in camp.Minions.ToList())
            {
                if (minion != owner && !minion.Stats.IsDead
                    && minion.Model.Equals("SRU_BaronSpawn", StringComparison.OrdinalIgnoreCase))
                {
                    SetInvulnerable(minion, false);
                    minion.Die(OldAPI.CreateDeathData(
                        false, 0, minion, killerUnit,
                        DamageType.DAMAGE_TYPE_TRUE,
                        DamageSource.DAMAGE_SOURCE_INTERNALRAW, 0));
                }
            }
        }

        var team = data.Killer?.Team ?? TeamId.TEAM_UNKNOWN;
        if (team is not (TeamId.TEAM_ORDER or TeamId.TEAM_CHAOS))
        {
            return;
        }

        AnnounceKillWorm(data);

        float globalGold = owner.CharData.GlobalGoldGivenOnDeath;
        float globalExp = owner.CharData.GlobalExpGivenOnDeath;

        foreach (var champion in GetAllChampions())
        {
            if (champion.Team != team)
            {
                continue;
            }

            if (globalGold > 0)
            {
                champion.GoldOwner.AddGold(globalGold, true, owner);
            }

            if (globalExp > 0)
            {
                champion.Experience.AddEXP(globalExp);
            }

            if (!champion.Stats.IsDead)
            {
                OldAPI.AddBuff("ExaltedWithBaronNashor", HandOfBaronDurationSeconds, 1, null, champion, champion);
            }
        }
    }
}
