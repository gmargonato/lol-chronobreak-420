using GameServerLib.Services;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells;

public class SuperRecall : SpellScript
{
    private const float SpeedBuffDurationSeconds = 8f;

    public override SpellScriptMetadata MetaData { get; } = new()
    {
        CastingBreaksStealth = true,
        ChannelDuration = 4f,
        TriggersSpellCasts = false,
        NotSingleTargetSpell = true
    };

    private EffectEmitter? _homeFx;

    public override void ChannelingStart()
    {
        _homeFx = new EffectEmitter("Super_TeleportHome.troy", owner, owner, owner);
        SpecialEffectService.SpawnFx([_homeFx], _homeFx.NetId);

        SpellBuffAdd(owner, owner, "Recall", 1, 1, 3.9f, buffAddType: BuffAddType.REPLACE_EXISTING, buffType: BuffType.AURA);
    }

    public override void ChannelingSuccessStop()
    {
        _homeFx?.SetToRemove();
        _homeFx = null;
        SpellBuffRemove(owner, "Recall", owner);

        TeamId teamID = GetTeamID_CS(owner);
        if (teamID == TeamId.TEAM_ORDER)
        {
            TeleportToKeyLocation(owner, SpawnType.SPAWN_LOCATION, TeamId.TEAM_ORDER);
        }
        else
        {
            TeleportToKeyLocation(owner, SpawnType.SPAWN_LOCATION, TeamId.TEAM_CHAOS);
        }

        if (owner is Champion champion)
        {
            SetCameraPosition(champion, GetUnitPosition(owner));
        }

        var arriveFx = new EffectEmitter("Super_teleportarrive.troy", owner, owner, owner);
        SpecialEffectService.SpawnFx([arriveFx], arriveFx.NetId);

        // Empowered Recall instantly restores 50% Max Health & Mana and grants +50% MS for 8s.
        IncHealth(owner, owner.Stats.HealthPoints.Total * 0.5f, owner);
        if (owner.Stats.PrimaryAbilityResourceType == PrimaryAbilityResourceType.MANA
            && owner.Stats.ManaPoints.Total > 0f)
        {
            IncPAR(owner, owner.Stats.ManaPoints.Total * 0.5f, PrimaryAbilityResourceType.MANA);
        }

        OldAPI.AddBuff(nameof(Buffs.ExaltedSpeed), SpeedBuffDurationSeconds, 1, null, owner, owner);
    }

    public override void ChannelingCancelStop()
    {
        _homeFx?.SetToRemove();
        _homeFx = null;
        SpellBuffRemove(owner, "Recall", owner);
    }
}
