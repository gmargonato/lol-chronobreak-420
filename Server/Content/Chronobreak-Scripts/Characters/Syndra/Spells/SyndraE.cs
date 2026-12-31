using System;
using System.Collections.Generic;
using GameServerCore;
using GameServerLib.Services;
using Syndra;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class SyndraE : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            return data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;

        public override Vector2? BotAim(AttackableUnit target)
        {
            if (target is not Champion || IsDead(target)) return null;
            Vector2 toTarget = target.Position - owner.Position;
            float targetDist = toTarget.Length();
            if (targetDist < 1f || targetDist > SpherePushMaxDist) return null;
            Vector2 toTargetDir = toTarget / targetDist;
            float minCos = MathF.Cos(35f * (MathF.PI / 180f));

            var wState = SyndraPackage.GetWState(owner);
            var spheres = SyndraPackage.GetActiveSpheres(owner, wState.Active ? wState.HeldUnit : null);
            Minion? bestSphere = null;
            float bestDot = minCos;
            foreach (var sphere in spheres)
            {
                Vector2 toSphere = sphere.Position - owner.Position;
                float sphereDist = toSphere.Length();
                if (sphereDist < 1f || sphereDist > ConeDistance || sphereDist >= targetDist)
                {
                    continue;
                }
                float dot = Vector2.Dot(toSphere / sphereDist, toTargetDir);
                if (dot >= bestDot)
                {
                    bestDot = dot;
                    bestSphere = sphere;
                }
            }
            return bestSphere?.Position;
        }

        private const float ConeDistance = 700f;
        private const float SpherePushMaxDist = 1150f;
        private const float SphereHitHalfWidth = 90f;
        private const float StunDuration = 1.5f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            // The cone and the pushed spheres break spell shields themselves, before their damage.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            bool maxRank = rank >= 5;

            Vector3 startPos = owner.Position3D;
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - startPos;
            delta.Y = 0;
            Vector3 dir3 = delta.LengthSquared() > 0.001f ? delta.Normalized() : owner.Direction.Normalized();
            Vector2 dir2 = Vector2.Normalize(new Vector2(dir3.X, dir3.Z));

            owner.FaceDirection(startPos + dir3 * ConeDistance, true, 0);

            SpellEffectCreate(out _, out _, "Syndra_Base_E_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            // Launch visual cone wave missile (Extra[5] = SyndraE5Missile at rank 5, Extra[1] = SyndraEMissile otherwise).
            Vector3 missileEnd = startPos + dir3 * ConeDistance;
            int extraIdx = maxRank ? 5 : 1;
            caster.Spells.Extra[extraIdx].TryCast(
                default,
                missileEnd,
                missileEnd,
                0,
                false,
                true,
                false,
                false,
                false,
                true,
                startPos
            );

            // Transcendent E rank 5: +50% cone width (half-angle 30° vs 20°).
            float halfAngleRad = (maxRank ? 30f : 20f) * (MathF.PI / 180f);
            float minCos = MathF.Cos(halfAngleRad);

            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            var damagedByCone = new HashSet<uint>();
            var blocked = new HashSet<uint>();
            foreach (var unit in GetUnitsInArea(owner, startPos, ConeDistance, SyndraPackage.Enemies))
            {
                if (unit is null || IsDead(unit))
                {
                    continue;
                }
                Vector2 toUnit = unit.Position - owner.Position;
                float d = toUnit.Length();
                if (d > 1f)
                {
                    float dot = Vector2.Dot(toUnit / d, dir2);
                    if (dot < minCos)
                    {
                        continue;
                    }
                }

                BreakSpellShields(unit);
                if (SyndraPackage.IsBlocked(owner, unit))
                {
                    // The shield stops all of this cast: the knockback and the spheres' stun too.
                    blocked.Add(unit.NetId);
                    continue;
                }

                damagedByCone.Add(unit.NetId);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);

                SpellEffectCreate(out _, out _, "syndra_base_e_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, unit, false, unit, default, default, unit, default, default,
                    true, false, false, false, false);

                // Knockback away from Syndra (farther if closer).
                float pushDist = Math.Clamp(ConeDistance - d, 125f, 400f);
                MoveAway(unit, startPos, 1100f, 5f, pushDist, 0f,
                    ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 0f,
                    ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
            }

            // Push any active Dark Spheres inside the cone forward, stunning enemies they strike for 1.5s.
            var wState = SyndraPackage.GetWState(owner);
            var spheres = SyndraPackage.GetActiveSpheres(owner, wState.Active ? wState.HeldUnit : null);
            var stunnedTargets = new HashSet<uint>();
            ObjAIBase syndra = owner;

            foreach (var sphere in spheres)
            {
                Vector2 toSphere = sphere.Position - owner.Position;
                float d = toSphere.Length();
                if (d > ConeDistance + 60f)
                {
                    continue;
                }
                Vector2 pushDir = d > 1f ? toSphere / d : dir2;
                if (d > 1f && Vector2.Dot(pushDir, dir2) < minCos)
                {
                    continue;
                }

                Vector2 sphereStart = sphere.Position;
                Vector2 sphereEnd = owner.Position + pushDir * SpherePushMaxDist;
                float travelDist = Vector2.Distance(sphereStart, sphereEnd);
                float travelTime = Math.Clamp(travelDist / 2000f, 0.12f, 0.45f);

                string trailFx = maxRank ? "Syndra_Base_E_Lv5_pushedSphere_trail.troy" : "Syndra_Base_E_pushedSphere_trail.troy";
                SpellEffectCreate(out var trail, out _, trailFx, default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, sphere, false, sphere, default, default, sphere, default, default,
                    false, false, false, false, false);

                // Move sphere to end position after travel time.
                Minion pushedSphere = sphere;
                CreateTimer(travelTime, () =>
                {
                    if (trail is not null)
                    {
                        SpellEffectRemove(trail);
                    }
                    if (!IsDead(pushedSphere))
                    {
                        pushedSphere.TeleportTo(sphereEnd, true);
                    }
                }, false, false);

                // Check all enemies along the pushed sphere's path.
                Vector3 mid = new Vector3((sphereStart.X + sphereEnd.X) * 0.5f, startPos.Y, (sphereStart.Y + sphereEnd.Y) * 0.5f);
                foreach (var unit in GetUnitsInArea(syndra, mid, travelDist * 0.55f + 150f, SyndraPackage.Enemies))
                {
                    if (unit is null || IsDead(unit) || blocked.Contains(unit.NetId) || !stunnedTargets.Add(unit.NetId))
                    {
                        continue;
                    }
                    float hitRadius = SphereHitHalfWidth + unit.CollisionRadius;
                    if (SyndraPackage.PointToSegmentDistanceSq(unit.Position, sphereStart, sphereEnd) <= hitRadius * hitRadius)
                    {
                        float hitDelay = Math.Clamp(Vector2.Distance(sphereStart, unit.Position) / 2000f, 0.05f, travelTime);
                        AttackableUnit victim = unit;
                        bool alreadyDamaged = damagedByCone.Contains(victim.NetId);
                        CreateTimer(hitDelay, () =>
                        {
                            if (IsDead(victim))
                            {
                                return;
                            }
                            BreakSpellShields(victim);
                            if (!alreadyDamaged)
                            {
                                ApplyDamage(syndra, victim, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                                    1, 0, 0, false, false, syndra);
                            }
                            ApplyStun(syndra, victim, StunDuration);
                            SpellEffectCreate(out _, out _, "Syndra_Base_E_pushedSphere_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                                TeamId.TEAM_UNKNOWN, default, victim, false, victim, default, default, victim, default, default,
                                true, false, false, false, false);
                        }, false, false);
                    }
                }
            }
        }
    }

    public class SyndraE5 : SyndraE
    {
    }

    public class SyndraEMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            DoesntBreakShields = true,
        };
    }

    public class SyndraEMissile2 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            DoesntBreakShields = true,
        };
    }

    public class SyndraE5Missile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            DoesntBreakShields = true,
        };
    }
}
