using GameServerCore;
using GameServerLib.Services;

namespace GarenQInternal
{
    // Unique, spell-prefixed helper namespace so other Garen*.cs files in this folder
    // (written concurrently by other agents) can never collide with this one.
    internal static class GarenQFx
    {
        // Garen's skin folders (Base, Skin01..Skin06) carry no particle overrides for Q today,
        // only SteelLegionGaren (declared via SpellFXOverrideSkins in GarenQ.lua / GarenQAttack.lua)
        // swaps the sword glow particle. Keep this resolver so a future skin add-on just works.
        internal static string Skin(AttackableUnit unit) => GetSkinID(unit) switch { _ => "Base" };

        // Skins/Skin06/Skin06.ini is Steel Legion Garen (the skin referenced by
        // SpellFXOverrideSkins = {"SteellegionGaren"} in GarenQ.lua / GarenQAttack.lua).
        internal static bool IsSteelLegion(AttackableUnit unit) => GetSkinID(unit) == 6;
    }
}

namespace Spells
{
    // Decisive Strike (4.20): cleanses active slows, grants a short burst of flat move speed that
    // decays over its duration, and empowers Garen's next basic attack (handled by GarenQAttack).
    public class GarenQ : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            return spell.Data.Effect1Amount[rank] + GetTotalAttackDamage(owner) * spell.Data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            NotSingleTargetSpell = true,
            SpellFXOverrideSkins = new[] { "SteellegionGaren" }
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);

            // Cleanse any active slows (Decisive Strike removes existing slow effects on cast).
            SpellBuffRemoveType(owner, BuffType.SLOW);

            // Effect2 = % movement speed (35 -> 0.35f), Effect5 = move speed duration (GarenQ.ini, 1-indexed).
            float moveSpeedPercent = spell.Data.Effect2Amount[rank] / 100f;
            float duration = spell.Data.Effect5Amount[rank];
            AddBuff(owner, owner, new Buffs.GarenQHaste(moveSpeedPercent, duration), 1, 1, duration,
                BuffAddType.RENEW_EXISTING, BuffType.HASTE, 0, true);

            // Effect6 = empowered-attack window (4.5s at every rank in 4.20 data).
            float window = spell.Data.Effect6Amount[rank];
            AddBuff(owner, owner, new Buffs.GarenQBuff(), 1, 1, window,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true);
        }
    }

    // The empowered basic attack consumed from GarenQBuff. Registered automatically via
    // Garen.ini's ExtraSpell1=GarenQAttack (loads into owner.Spells.Extra[0]).
    public class GarenQAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            NotSingleTargetSpell = true,
            SpellFXOverrideSkins = new[] { "SteellegionGaren" }
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            // The bonus damage, its total-AD ratio and the silence duration are all carried by the
            // parent Decisive Strike spell (GarenQ.ini), not by this empowered-attack spell
            // (GarenQAttack.ini's own Effect1/Coefficient belong to an unused legacy data set).
            // Q's rank too.
            var ai = (ObjAIBase)owner;
            int rank = System.Math.Clamp(ai.Spells.Q.Level, 1, 5);
            var qData = ai.Spells.Q.Data;
            float flatDamage = qData.Effect1Amount[rank];
            float totalAdRatio = qData.Coefficient;
            float silenceDuration = qData.Effect3Amount[rank];

            float damage = flatDamage + GetTotalAttackDamage(owner) * totalAdRatio;
            hitResult = HitResult.HIT_Normal;

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, true, owner);

            // 4.20 Decisive Strike silences the empowered attack's target (GarenQ.ini Effect3Amount).
            Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS.BreakSpellShields(target);
            AddBuff(owner, target, new Buffs.GarenQSilence(), 1, 1, silenceDuration,
                BuffAddType.RENEW_EXISTING, BuffType.SILENCE, 0, true);

            // The empowered attack is a one-shot: clear the buff now so the next attack is a normal one.
            SpellBuffClear(owner, nameof(Buffs.GarenQBuff));
        }
    }
}

namespace Buffs
{
    // Move speed granted by GarenQ.
    public class GarenQHaste : BuffScript
    {
        private readonly float startSpeed;
        private readonly float duration;
        private EffectEmitter fx;

        public GarenQHaste(float startSpeed = 0, float duration = 1.5f)
        {
            this.startSpeed = startSpeed;
            this.duration = duration <= 0 ? 1.5f : duration;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GarenQHaste",
            BuffTextureName = "Garen_Q.dds"
        };

        public override void OnActivate()
        {
            fx = new EffectEmitter("Garen", "Garen_Base_Q_Buf.troy", owner, owner, owner,
                lifetime: duration, flags: FXFlags.BindDirection);
            SpecialEffectService.SpawnFx([fx], owner.NetId);
            OverrideAnimation("Run", "Run_Spell1", owner);
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
            ClearOverrideAnimation("Run", owner);
        }

        public override void OnUpdateStats()
        {
            // 4.20 tooltip: flat 35% move speed for the full duration, no decay.
            IncPercentMovementSpeedMod(owner, startSpeed);
        }
    }

    // Silence applied to the target of Garen's empowered attack (GarenQ.ini Effect3Amount duration).
    public class GarenQSilence : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GarenQSilence",
            BuffTextureName = "Garen_Q.dds"
        };

        public override void OnActivate() => SetSilenced(owner, true);

        public override void OnDeactivate(bool expired) => SetSilenced(owner, false);

        public override void OnUpdateStats() => SetSilenced(owner, true);
    }

    // "Next basic attack is empowered" window granted by GarenQ; consumed by GarenQAttack.
    public class GarenQBuff : BuffScript
    {
        private EffectEmitter sword;
        private EffectEmitter swordGlow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GarenQBuff",
            BuffTextureName = "Garen_Q.dds"
        };

        public override void OnActivate()
        {
            sword = new EffectEmitter("Garen", "Garen_Base_Q_Cas.troy", owner, owner, owner,
                boneName: "C_BUFFBONE_GLB_CHEST_LOC", flags: FXFlags.BindDirection);

            bool steelLegion = GarenQInternal.GarenQFx.IsSteelLegion(owner);
            string glowEffect = steelLegion ? "Garen_Steel_Q_Electric_Sword.troy" : "Garen_Base_Q_Cas_Sword.troy";
            // "R_hand" is Garen's confirmed sword/weapon bone (used by his basic-attack .ini files);
            // there is no "BUFFBONE_CSTM_WEAPON_2" anywhere in Garen's data.
            swordGlow = new EffectEmitter("Garen", glowEffect, owner, owner, owner,
                boneName: "R_hand", flags: FXFlags.BindDirection);

            SpecialEffectService.SpawnFx([sword, swordGlow], owner.NetId);
        }

        public override void OnDeactivate(bool expired)
        {
            sword?.SetToRemove();
            swordGlow?.SetToRemove();
            RemoveOverrideAutoAttack(owner, false);
        }

        public override void OnPreAttack(AttackableUnit target)
        {
            var ai = (ObjAIBase)owner;
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, ai.Spells.Q.Level, false);
        }
    }
}
