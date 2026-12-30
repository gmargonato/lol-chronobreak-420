using GameServerCore;
using GameServerLib.Services;

namespace Spells
{
    public class DravenFury : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        private static readonly float[] AttackSpeed = { 0.20f, 0.25f, 0.30f, 0.35f, 0.40f };
        private static readonly float[] MoveSpeed = { 0.40f, 0.45f, 0.50f, 0.55f, 0.60f };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5) - 1;
            AddBuff(owner, owner, new Buffs.DravenFuryBuff(AttackSpeed[rank]), 1, 1, 3f,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true);
            AddBuff(owner, owner, new Buffs.DravenFury(MoveSpeed[rank]), 1, 1, 1.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true);
        }
    }
}

namespace Buffs
{
    public class DravenFuryBuff : BuffScript
    {
        private readonly float attackSpeed;
        private EffectEmitter leftHand;
        private EffectEmitter rightHand;
        public DravenFuryBuff(float attackSpeed = 0) { this.attackSpeed = attackSpeed; }
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DravenFuryBuff",
            BuffTextureName = "Draven_Bloodrage.dds"
        };
        public override void OnActivate()
        {
            int skinId = GetSkinID(owner);
            string skin = skinId switch { 1 => "Skin01", 2 => "Skin02", 3 => "Skin03", _ => "Base" };
            string effect = $"Draven_{skin}_W_attack_buf.troy";
            leftHand = new EffectEmitter("Draven", effect, owner, owner, owner, boneName: "l_hand", flags: (FXFlags)48);
            rightHand = new EffectEmitter("Draven", effect, owner, owner, owner, boneName: "r_hand", flags: (FXFlags)48);
            SpecialEffectService.SpawnFx([leftHand, rightHand], owner.NetId);
        }
        public override void OnDeactivate(bool expired)
        {
            leftHand?.SetToRemove();
            rightHand?.SetToRemove();
        }
        public override void OnUpdateStats() => IncPercentAttackSpeedMod(owner, attackSpeed);
    }

    public class DravenFury : BuffScript
    {
        private readonly float moveSpeed;
        public DravenFury(float moveSpeed = 0) { this.moveSpeed = moveSpeed; }
        private EffectEmitter movement;
        public override void OnActivate()
        {
            Buff.SetStatusEffect(StatusFlags.Ghosted, true);
            movement = new EffectEmitter("Draven", $"Draven_{Draven.Effects.Skin(owner)}_W_move_buf.troy",
                owner, owner, owner, lifetime: 1.5f, flags: FXFlags.BindDirection);
            SpecialEffectService.SpawnFx([movement], owner.NetId);
        }
        public override void OnDeactivate(bool expired) => movement?.SetToRemove();
        public override void OnUpdateStats()
        {
            float remaining = System.Math.Clamp(1f - lifeTime / 1.5f, 0f, 1f);
            IncPercentMovementSpeedMod(owner, moveSpeed * remaining);
        }
    }
}