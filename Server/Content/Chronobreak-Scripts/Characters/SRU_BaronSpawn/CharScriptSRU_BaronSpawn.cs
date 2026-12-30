namespace CharScripts;

public class CharScriptSRU_BaronSpawn : CharScript
{
    // Matches Camp 12 SpawnDuration (8.5s) in LEVELS/map11/Scripts/NeutralMinionSpawn.lua.
    private const float SpawnCleanupDelaySeconds = 8.5f;

    public override void OnActivate()
    {
        if (owner == null)
        {
            return;
        }

        SetTargetable(owner, false);
        SetInvulnerable(owner, true);
        SetCanAttack(owner, false);
        SetCanMove(owner, false);
        SetImmovable(owner, true);

        OldAPI.CreateTimer(SpawnCleanupDelaySeconds, () =>
        {
            if (owner == null || owner.Stats.IsDead)
            {
                return;
            }

            SetInvulnerable(owner, false);
            owner.Die(OldAPI.CreateDeathData(
                false, 0, owner, owner,
                DamageType.DAMAGE_TYPE_TRUE,
                DamageSource.DAMAGE_SOURCE_INTERNALRAW, 0));
        });
    }
}
