using System;
using GameServerCore;
using GameServerLib.Services;
using Syndra;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class SyndraQ : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (30f + 40f * rank);
            float rawDamage = baseDmg + GetFlatMagicDamageMod(owner) * 0.60f;
            return (rank >= 5 && target is Champion) ? rawDamage * 1.15f : rawDamage;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 0.6f, Radius: 200);

        private const float MaxCastRange = 825f;
        private const float ExplosionRadius = 200f;
        private const float ExplosionDelay = 0.6f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            bool maxRank = rank >= 5;

            Vector3 startPos = owner.Position3D;
            Vector3 rawTarget = GetCastSpellTargetPos(spell);
            Vector3 delta = rawTarget - startPos;
            delta.Y = 0;
            float dist = delta.Length();
            Vector3 targetPos = dist > MaxCastRange
                ? startPos + (delta / dist) * MaxCastRange
                : rawTarget;
            targetPos.Y = startPos.Y;

            string gatherAlly = maxRank ? "syndra_base_q_lv5_aoe_gather.troy" : "Syndra_Base_Q_aoe_gather.troy";
            string gatherEnemy = maxRank ? "syndra_base_q_lv5_aoe_gather_enemy.troy" : "Syndra_Base_Q_aoe_gather_enemy.troy";

            EffectEmitter.CreateTeamEffects(
                out var allyFx,
                out var enemyFx,
                "Syndra",
                gatherAlly,
                gatherEnemy,
                owner.Team,
                owner.Team.GetEnemyTeam(),
                owner,
                default,
                default,
                "",
                "",
                targetPos.ToVector2(),
                owner.Direction,
                targetPos.ToVector2());
            SpecialEffectService.SpawnTeamFx(owner.Team, owner.Team.GetEnemyTeam(), [[allyFx]], [[enemyFx]]);

            ObjAIBase syndra = owner;
            var data = owner.Spells.Q.Data;
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (30f + 40f * rank); // 70/110/150/190/230
            float rawDamage = baseDmg + GetFlatMagicDamageMod(syndra) * 0.60f;
            float sphereDuration = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : SyndraPackage.SphereDuration;

            CreateTimer(ExplosionDelay, () =>
            {
                allyFx?.SetToRemove();
                enemyFx?.SetToRemove();

                string explodeFxName = maxRank ? "syndra_base_q_lv5_aoe_explode.troy" : "syndra_base_q_aoe_explode.troy";
                var explodeFx = new EffectEmitter(
                    "Syndra",
                    explodeFxName,
                    syndra,
                    default,
                    default,
                    "",
                    "",
                    targetPos.ToVector2(),
                    syndra.Direction,
                    targetPos.ToVector2(),
                    flags: (FXFlags)48);
                SpecialEffectService.SpawnFx([explodeFx], syndra.NetId);

                foreach (var unit in GetUnitsInArea(syndra, targetPos, ExplosionRadius, SyndraPackage.Enemies))
                {
                    if (unit is null || IsDead(unit))
                    {
                        continue;
                    }
                    // Transcendent Q rank 5: +15% damage against champions.
                    float dmg = (maxRank && unit is Champion) ? rawDamage * 1.15f : rawDamage;
                    BreakSpellShields(unit);
                    ApplyDamage(syndra, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, syndra);

                    SpellEffectCreate(out _, out _, "syndra_base_q_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                        TeamId.TEAM_UNKNOWN, default, unit, false, unit, default, default, unit, default, default,
                        true, false, false, false, false);
                }

                SyndraPackage.SpawnSphere(syndra, targetPos.ToVector2(), sphereDuration);
            }, false, false);
        }
    }

    public class SyndraQSpell : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    public class SyndraSphere : BuffScript
    {
        private readonly bool maxRank;
        private EffectEmitter? idleFx;

        public SyndraSphere(bool maxRank = false)
        {
            this.maxRank = maxRank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SyndraSphere",
            BuffTextureName = "SyndraQ.dds",
        };

        public override void OnActivate()
        {
            SetGhosted(owner, true);
            SetNoRender(owner, false);
            SetForceRenderParticles(owner, true);
            SetInvulnerable(owner, true);
            SetTargetable(owner, false);

            string fxName = maxRank ? "Syndra_Base_Q_Lv5_idle.troy" : "syndra_base_q_idle.troy";
            SpellEffectCreate(out idleFx, out _, fxName, default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (idleFx is not null)
            {
                SpellEffectRemove(idleFx);
                idleFx = null;
            }
            if (attacker is ObjAIBase syndra)
            {
                SyndraPackage.UnregisterSphere(syndra, owner);
            }
            if (expired && !IsDead(owner))
            {
                SpellEffectCreate(out _, out _, "Syndra_Base_Q_sphereDeath.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, default, default, owner.Position3D, owner, default, default,
                    true, false, false, false, false);
                ApplyDamage(attacker, owner, 10000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_RAW,
                    1, 0, 0, false, false, attacker);
            }
        }
    }
}
