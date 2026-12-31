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
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            var wState = SyndraPackage.GetWState(owner);
            int groundCount = SyndraPackage.GetActiveSpheres(owner, wState.Active ? wState.HeldUnit : null).Count;
            int totalSpheres = Math.Min(SyndraPackage.MaxUltSpheres, 3 + groundCount);
            float perSphere = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            return perSphere * totalSpheres;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            // The first sphere breaks spell shields when it lands, not the cast.
            DoesntBreakShields = true,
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
            (syndra.Spells.Extra[3].Script as SyndraRSpell)?.StartVolley();

            for (int i = 0; i < totalSpheres; i++)
            {
                int idx = i;
                Vector3 origin = idx < 3 ? syndra.Position3D : consumedSpheres[idx - 3];
                float launchDelay = idx * 0.10f;

                CreateTimer(launchDelay, () =>
                {
                    if (IsDead(syndra))
                    {
                        return;
                    }
                    SpellEffectCreate(out _, out _, "Syndra_Base_R_sphereActivate.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                        TeamId.TEAM_UNKNOWN, default, syndra, false, default, default, origin, syndra, default, default,
                        true, false, false, false, false);

                    Vector3 from = idx < 3 ? syndra.Position3D : origin;
                    float flight = Vector2.Distance(from.ToVector2(), victim.Position) / MissileSpeed(syndra);
                    if (!IsDead(victim))
                    {
                        // ExtraSpell4 (slot 3) = SyndraRSpell
                        SpellCast(syndra, victim, victim.Position3D, victim.Position3D, 3, SpellSlotType.ExtraSlots,
                            rank, true, true, false, false, false, true, from);
                    }

                    // Leave fired spheres on the ground around the target afterward.
                    CreateTimer(flight, () =>
                    {
                        float angle = (idx / (float)totalSpheres) * MathF.PI * 2f;
                        Vector2 landOffset = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 120f;
                        SyndraPackage.SpawnSphere(syndra, victim.Position + landOffset, SyndraPackage.SphereDuration);
                    }, false, false);
                }, false, false);
            }
        }

        private static float MissileSpeed(ObjAIBase syndra) => syndra.Spells.Extra[3].SpellData.MissileSpeed;
    }

    // ExtraSpell4 — one sphere of Unleashed Power.
    public class SyndraRSpell : SpellScript
    {
        // A shield that stops the first sphere stops them all.
        private bool landed;
        private bool blocked;

        public void StartVolley() => landed = blocked = false;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (IsDead(target))
            {
                return;
            }
            if (!landed)
            {
                landed = true;
                blocked = SyndraPackage.IsBlocked(owner, target);
            }
            if (blocked)
            {
                return;
            }
            int rank = Math.Clamp(owner.Spells.R.Level, 1, 3);
            var data = owner.Spells.R.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);
            SpellEffectCreate(out _, out _, "syndra_base_r_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default,
                true, false, false, false, false);
        }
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
