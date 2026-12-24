using System;
using System.Collections.Generic;
using GameServerCore;
using Syndra;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class SyndraR : SpellScript
    {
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

            int rank = Math.Clamp(level, 1, 3);
            var data = owner.Spells.R.Data;
            float basePerSphere = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (45f + 45f * rank); // 90/135/180
            float damagePerSphere = basePerSphere + GetFlatMagicDamageMod(owner) * 0.20f;

            // Collect all active ground Dark Spheres (up to 4) + 3 orbiting spheres = up to 7 total.
            var wState = SyndraPackage.GetWState(owner);
            var groundSpheres = SyndraPackage.GetActiveSpheres(owner, wState.Active ? wState.HeldUnit : null);

            var consumedSpheres = new List<Vector3>();
            int maxGround = SyndraPackage.MaxUltSpheres - 3;
            for (int i = 0; i < groundSpheres.Count && i < maxGround; i++)
            {
                var sphere = groundSpheres[i];
                consumedSpheres.Add(sphere.Position3D);
                SyndraPackage.RemoveSphere(owner, sphere);
            }

            int totalSpheres = Math.Min(SyndraPackage.MaxUltSpheres, 3 + consumedSpheres.Count);
            ObjAIBase syndra = owner;
            AttackableUnit victim = target;

            for (int i = 0; i < totalSpheres; i++)
            {
                int idx = i;
                Vector3 origin = idx < 3 ? syndra.Position3D : consumedSpheres[idx - 3];
                float launchDelay = idx * 0.10f;
                float impactDelay = launchDelay + 0.25f;

                CreateTimer(launchDelay, () =>
                {
                    if (IsDead(syndra))
                    {
                        return;
                    }
                    SpellEffectCreate(out _, out _, "Syndra_Base_R_sphereActivate.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                        TeamId.TEAM_UNKNOWN, default, syndra, false, default, default, origin, syndra, default, default,
                        true, false, false, false, false);
                }, false, false);

                CreateTimer(impactDelay, () =>
                {
                    if (!IsDead(victim))
                    {
                        ApplyDamage(syndra, victim, damagePerSphere, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                            1, 0, 0, false, false, syndra);

                        SpellEffectCreate(out _, out _, "syndra_base_r_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                            TeamId.TEAM_UNKNOWN, default, victim, false, victim, default, default, victim, default, default,
                            true, false, false, false, false);
                    }

                    // Leave fired spheres on the ground around the target afterward.
                    float angle = (idx / (float)totalSpheres) * MathF.PI * 2f;
                    Vector2 landOffset = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 120f;
                    Vector2 landPos = victim.Position + landOffset;
                    SyndraPackage.SpawnSphere(syndra, landPos, SyndraPackage.SphereDuration);
                }, false, false);
            }
        }
    }

    public class SyndraRSpell : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    public class SyndraRBounce : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    public class SyndraRTrigger : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}
