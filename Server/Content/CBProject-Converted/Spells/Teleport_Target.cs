namespace Buffs
{
    public class Teleport_Target : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            PersistsThroughDeath = true,
            BuffName = "Teleport Target",
            BuffTextureName = "Summoner_teleport.dds",
        };
        EffectEmitter allyEffect;
        EffectEmitter enemyEffect;
        public override void OnActivate()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
            SetInvulnerable(owner, true);
            SpellEffectCreate(out allyEffect, out enemyEffect, "global_ss_teleport_target_blue.troy", "global_ss_teleport_target_red.troy", GetTeamID_CS(owner), 10, bindObject: owner, targetObject: owner);
        }
        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            SetCanMove(owner, true);
            SetInvulnerable(owner, false);
            SpellEffectRemove(allyEffect);
            SpellEffectRemove(enemyEffect);
        }
        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
            SetInvulnerable(owner, true);
        }
    }
}