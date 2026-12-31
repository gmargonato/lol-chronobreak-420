using System;
using GameServerCore;
using GameServerLib.Services;
using VelKoz;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class VelkozE : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target) =>
            (40f + 30f * Math.Clamp(level, 1, 5)) + GetFlatMagicDamageMod(owner) * 0.5f;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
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
            Vector3 startPos = owner.Position3D;
            Vector3 rawTarget = GetCastSpellTargetPos(spell);
            Vector3 delta = rawTarget - startPos;
            delta.Y = 0;
            float dist = delta.Length();
            Vector3 targetPos = dist > 850f
                ? startPos + delta / dist * 850f
                : rawTarget;
            targetPos.Y = startPos.Y;

            owner.FaceDirection(targetPos, true, 0);

            EffectEmitter.CreateTeamEffects(
                out var allyEffect,
                out var enemyEffect,
                "Velkoz",
                "velkoz_base_e_aoe_green.troy",
                "Velkoz_Base_E_AOE_red.troy",
                caster.Team,
                caster.Team.GetEnemyTeam(),
                owner,
                default,
                default,
                "",
                "",
                targetPos.ToVector2(),
                owner.Direction,
                targetPos.ToVector2());
            SpecialEffectService.SpawnTeamFx(caster.Team, caster.Team.GetEnemyTeam(), [[allyEffect]], [[enemyEffect]]);

            // Launch visual terraform missile (ExtraSpell3 = Extra[2]).
            caster.Spells.Extra[2].TryCast(
                default,
                targetPos,
                targetPos,
                0,
                false,
                true,
                false,
                false,
                false,
                true,
                startPos
            );

            ObjAIBase velkoz = owner;
            float damage = (40f + 30f * rank) + GetFlatMagicDamageMod(velkoz) * 0.5f; // 70/100/130/160/190 + 50% AP
            float stunDuration = 0.75f;
            float aoeRadius = 225f;

            CreateTimer(0.5f, () =>
            {
                allyEffect?.SetToRemove();
                enemyEffect?.SetToRemove();

                var explo = new EffectEmitter(
                    "Velkoz",
                    "velkoz_base_e_explo.troy",
                    velkoz,
                    default,
                    default,
                    "",
                    "",
                    targetPos.ToVector2(),
                    velkoz.Direction,
                    targetPos.ToVector2(),
                    flags: (FXFlags)48);
                SpecialEffectService.SpawnFx([explo], velkoz.NetId);

                foreach (var unit in GetUnitsInArea(velkoz, targetPos, aoeRadius, VelkozPackage.Enemies))
                {
                    if (unit is null || IsDead(unit))
                    {
                        continue;
                    }
                    ApplyDamage(velkoz, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, velkoz);
                    VelkozPackage.ApplyResearchStack(velkoz, unit);

                    Vector3 away = unit.Position3D - velkoz.Position3D;
                    away.Y = 0;
                    float distFromVelkoz = away.Length();
                    bool pushAway = distFromVelkoz < 500f && distFromVelkoz > 1f;
                    Vector3 pushPos = pushAway
                        ? unit.Position3D + (away / distFromVelkoz) * 175f
                        : unit.Position3D;

                    AddBuff(velkoz, unit, new Buffs.VelkozEStun(pushPos, pushAway), 1, 1, stunDuration,
                        BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
                }
            }, false, false);
        }
    }

    public class VelkozEMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };
    }
}
