namespace Buffs
{
    public class Teleport_Turret : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Teleport Target",
            BuffTextureName = "Summoner_teleport.dds",
        };

        EffectEmitter allyEffect;
        EffectEmitter enemyEffect;

        public override void OnActivate()
        {
            SpellEffectCreate(out allyEffect, out enemyEffect, "global_ss_teleport_turret_blue.troy", "global_ss_teleport_turret_red.troy", GetTeamID_CS(owner), 10, bindObject: owner, targetObject: owner);
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(allyEffect);
            SpellEffectRemove(enemyEffect);
        }
    }
}
