using System;
using GameServerCore;
using Katarina;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class KatarinaE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (target is null || IsDead(target))
            {
                return;
            }

            Vector2 startPos = owner.Position;
            SpellEffectCreate(out _, out _, "katarina_shadowstep_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, owner.Position3D, owner, default, default,
                true, false, false, false, false);

            // Blink behind the target.
            Vector2 delta = target.Position - startPos;
            Vector2 dir = delta.LengthSquared() > 0.01f
                ? Vector2.Normalize(delta)
                : new Vector2(owner.Direction.X, owner.Direction.Z);
            if (dir.LengthSquared() < 0.01f)
            {
                dir = Vector2.UnitX;
            }
            Vector2 behind = target.Position + dir * 75f;
            owner.TeleportTo(behind, true);
            FaceDirection(owner, target.Position3D);

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float reduction = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 15f) / 100f;
            float duration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 1.5f;

            AddBuff(owner, owner, new Buffs.KatarinaEReduction(reduction), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            if (target.Team != owner.Team)
            {
                float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (35f + 25f * rank); // 60/85/110/135/160
                float damage = baseDmg + GetFlatMagicDamageMod(owner) * 0.40f;

                ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                    1, 0, 0, false, false, owner);
                KatarinaPackage.ConsumeQMark(owner, target);

                SpellEffectCreate(out _, out _, "katarina_shadowstep_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default,
                    true, false, false, false, false);
            }
        }
    }
}

namespace Buffs
{
    public class KatarinaEReduction : BuffScript
    {
        private readonly float reduction;
        private EffectEmitter? shieldFx;

        public KatarinaEReduction(float reduction = 0.15f)
        {
            this.reduction = reduction;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KatarinaEReduction",
            BuffTextureName = "Katarina_E.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out shieldFx, out _, "katarina_e_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (shieldFx is not null)
            {
                SpellEffectRemove(shieldFx);
                shieldFx = null;
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType != DamageType.DAMAGE_TYPE_TRUE && damageAmount > 0f)
            {
                damageAmount *= (1f - reduction);
            }
        }
    }
}
