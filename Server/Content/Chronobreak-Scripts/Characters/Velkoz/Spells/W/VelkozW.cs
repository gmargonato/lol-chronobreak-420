using System;
using System.Collections.Generic;
using GameServerCore;
using GameServerLib.Services;
using VelKoz;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class VelkozW : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => VelkozPackage.WCharges(owner) >= 1 && GetCanCast(owner);

        public override void SelfExecute()
        {
            if (VelkozPackage.WCharges(owner) < 1)
            {
                return;
            }

            SpellBuffRemove(owner, nameof(Buffs.VelkozW), owner, 0);
            if (VelkozPackage.WCharges(owner) < VelkozPackage.WMaxAmmo
                && GetBuffCountFromAll(owner, nameof(Buffs.VelkozWRecharge)) == 0)
            {
                AddBuff(owner, owner, new Buffs.VelkozWRecharge(), 1, 1, VelkozPackage.WRechargeSeconds(owner),
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
            }

            int rank = Math.Clamp(level, 1, 5);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 startPos = owner.Position3D;
            Vector3 delta = targetPos - startPos;
            delta.Y = 0;
            Vector3 dir = delta.LengthSquared() > 0.001f ? delta.Normalized() : owner.Direction.Normalized();
            Vector3 endPos = startPos + dir * 1050f;

            // Fire the initial rift missile (ExtraSpell2 = Extra[1]).
            caster.Spells.Extra[1].TryCast(
                default,
                endPos,
                endPos,
                0,
                false,
                true,
                false,
                false,
                false,
                true,
                startPos
            );

            // Spawn rift telegraph along the line.
            Vector3 midPos = startPos + dir * 525f;
            EffectEmitter.CreateTeamEffects(
                out var allyFx,
                out var enemyFx,
                "Velkoz",
                "velkoz_base_w_telegraph_green.troy",
                "velkoz_base_w_telegraph_red.troy",
                owner.Team,
                owner.Team.GetEnemyTeam(),
                owner,
                default,
                default,
                "",
                "",
                midPos.ToVector2(),
                dir,
                midPos.ToVector2());
            SpecialEffectService.SpawnTeamFx(owner.Team, owner.Team.GetEnemyTeam(), [[allyFx]], [[enemyFx]]);

            // Schedule second detonation after 0.75s along the rift line.
            ObjAIBase velkoz = owner;
            Vector2 segA = startPos.ToVector2();
            Vector2 segB = endPos.ToVector2();
            float detonateDamage = (15f + 30f * rank) + GetFlatMagicDamageMod(velkoz) * 0.375f; // 45/75/105/135/165 + 37.5% AP
            const float halfWidth = 87.5f;

            CreateTimer(0.75f, () =>
            {
                allyFx?.SetToRemove();
                enemyFx?.SetToRemove();

                for (int i = 1; i <= 5; i++)
                {
                    Vector2 fxPos = Vector2.Lerp(segA, segB, i / 5.5f);
                    var explodeFx = new EffectEmitter(
                        "Velkoz",
                        "Velkoz_Base_W_Explode.troy",
                        velkoz,
                        default,
                        default,
                        "",
                        "",
                        fxPos,
                        dir,
                        fxPos,
                        flags: (FXFlags)48);
                    SpecialEffectService.SpawnFx([explodeFx], velkoz.NetId);
                }

                Vector3 center = new Vector3((segA.X + segB.X) * 0.5f, startPos.Y, (segA.Y + segB.Y) * 0.5f);
                var hitSet = new HashSet<uint>();
                foreach (var unit in GetUnitsInArea(velkoz, center, 620f, VelkozPackage.Enemies))
                {
                    if (unit is null || IsDead(unit) || !hitSet.Add(unit.NetId))
                    {
                        continue;
                    }
                    float radius = halfWidth + unit.CollisionRadius;
                    if (VelkozPackage.PointToSegmentDistanceSq(unit.Position, segA, segB) <= radius * radius)
                    {
                        ApplyDamage(velkoz, unit, detonateDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                            1, 0, 0, false, false, velkoz);
                        VelkozPackage.ApplyResearchStack(velkoz, unit);
                    }
                }
            }, false, false);
        }
    }

    public class VelkozWMissile : SpellScript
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
            int rank = Math.Clamp(GetSlotSpellLevel(caster, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            float initialDamage = (10f + 20f * rank) + GetFlatMagicDamageMod(caster) * 0.25f; // 30/50/70/90/110 + 25% AP

            ApplyDamage(caster, target, initialDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, caster);
            VelkozPackage.ApplyResearchStack(caster, target);

            SpellEffectCreate(out _, out _, "Velkoz_Base_W_Turret_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default,
                true, false, false, false, false);
        }
    }
}

namespace Buffs
{
    public class VelkozW : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VelkozW",
            BuffTextureName = "Velkoz_W.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class VelkozWRecharge : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VelkozWRecharge",
            BuffTextureName = "Velkoz_W.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnDeactivate(bool expired)
        {
            if (!expired || owner is not ObjAIBase velkoz)
            {
                return;
            }
            if (VelkozPackage.WCharges(velkoz) < VelkozPackage.WMaxAmmo)
            {
                AddBuff(velkoz, velkoz, new VelkozW(), VelkozPackage.WMaxAmmo, 1, 25000,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            if (VelkozPackage.WCharges(velkoz) < VelkozPackage.WMaxAmmo)
            {
                AddBuff(velkoz, velkoz, new VelkozWRecharge(), 1, 1, VelkozPackage.WRechargeSeconds(velkoz),
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
            }
        }
    }
}
