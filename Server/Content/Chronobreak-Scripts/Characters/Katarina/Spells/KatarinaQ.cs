using System;
using GameServerCore;
using Katarina;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class KatarinaQ : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDmg = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (35f + 25f * rank);
            float hitDmg = baseDmg + GetFlatMagicDamageMod(owner) * 0.45f;
            return hitDmg + KatarinaPackage.GetQMarkDamage(owner, rank);
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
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

            int rank = Math.Clamp(level, 1, 5);
            var chain = KatarinaPackage.StartQChain(owner, rank);
            chain.HitTargets.Add(target.NetId);

            var data = owner.Spells.Q.Data;
            float baseDmg = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (35f + 25f * rank); // 60/85/110/135/160
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * 0.45f;

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);
            KatarinaPackage.ApplyQMark(owner, target, rank);

            SpellEffectCreate(out _, out _, "katarina_bouncingBlades_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default,
                true, false, false, false, false);

            KatarinaPackage.TryBounceQ(owner, target, chain);
        }
    }

    public class KatarinaQMis : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (target is null || IsDead(target))
            {
                return;
            }

            var chain = KatarinaPackage.GetQChain(caster);
            int rank = chain?.Rank ?? Math.Clamp(GetSlotSpellLevel(caster, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            int bounceIdx = chain?.BounceIndex ?? 1;
            chain?.HitTargets.Add(target.NetId);

            var data = caster.Spells.Q.Data;
            float baseDmg = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (35f + 25f * rank);
            float scale = Math.Max(0.6f, 1.0f - 0.10f * bounceIdx); // -10% per bounce
            float damage = (baseDmg + GetFlatMagicDamageMod(caster) * 0.45f) * scale;

            ApplyDamage(caster, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, caster);
            KatarinaPackage.ApplyQMark(caster, target, rank);

            SpellEffectCreate(out _, out _, "katarina_bouncingBlades_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default,
                true, false, false, false, false);

            if (chain is not null)
            {
                KatarinaPackage.TryBounceQ(caster, target, chain);
            }
        }
    }
}

namespace Buffs
{
    public class KatarinaQMark : BuffScript
    {
        private readonly float markDamage;
        private EffectEmitter? markFx;
        private bool consumed;

        public KatarinaQMark(float markDamage = 0f)
        {
            this.markDamage = markDamage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KatarinaQMark",
            BuffTextureName = "Katarina_Q.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out markFx, out _, "katarina_daggered.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (markFx is not null)
            {
                SpellEffectRemove(markFx);
                markFx = null;
            }
        }

        public override void OnBeingHit(ObjAIBase hitter, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, HitResult hitResult)
        {
            if (consumed || hitter != GetBuffCasterUnit() || damageSource != DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                return;
            }
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            consumed = true;
            ApplyDamage(hitter, owner, markDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                1, 0, 0, false, false, hitter);
            SpellEffectCreate(out _, out _, "katarina_bouncingBlades_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
            SpellBuffRemove(owner, nameof(KatarinaQMark), hitter, 0);
        }
    }
}
