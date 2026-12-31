using System;
using GameServerCore;
using Katarina;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class KatarinaW : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (5f + 35f * rank);
            float bonusAd = Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            float ap = GetFlatMagicDamageMod(owner);
            float damage = baseDmg + ap * 0.25f + bonusAd * 0.60f;
            if (target != null && owner.Spells.Q.Level > 0 && GetBuffCountFromCaster(target, owner, nameof(Buffs.KatarinaQMark)) > 0)
            {
                damage += KatarinaPackage.GetQMarkDamage(owner, owner.Spells.Q.Level);
            }
            return damage;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            // The instant cast shows no animation of its own. Death Lotus keeps its pose if it is still channelling.
            if (owner.ChannelSpell?.SpellName != nameof(KatarinaR))
            {
                // At speed 1: sent without a speed it froze her in whatever pose she had.
                owner.PlayAnimation("Spell2", 0, speedScale: 1);
            }
            // Its parts are placed around her centre, 90 units above the ground, as her own clips attach it.
            SpellEffectCreate(out _, out _, "katarina_W_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, "C_BuffBone_Glb_Center_Loc", default, owner, default, default,
                true, false, false, false, false);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (target is null || IsDead(target))
            {
                return;
            }

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (5f + 35f * rank); // 40/75/110/145/180
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float ap = GetFlatMagicDamageMod(owner);
            float damage = baseDmg + ap * 0.25f + bonusAd * 0.60f;

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, owner);
            KatarinaPackage.ConsumeQMark(owner, target);

            SpellEffectCreate(out _, out _, "katarina_w_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default,
                true, false, false, false, false);

            if (target is Champion)
            {
                float msBonus = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (10f + 5f * rank)) / 100f; // 15/20/25/30/35%
                AddBuff(owner, owner, new Buffs.KatarinaWHaste(msBonus), 1, 1, 1.0f,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
        }
    }
}

namespace Buffs
{
    public class KatarinaWHaste : BuffScript
    {
        private readonly float msBonus;

        public KatarinaWHaste(float msBonus = 0.15f)
        {
            this.msBonus = msBonus;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KatarinaWHaste",
            BuffTextureName = "Katarina_W.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, msBonus);
        }
    }
}
