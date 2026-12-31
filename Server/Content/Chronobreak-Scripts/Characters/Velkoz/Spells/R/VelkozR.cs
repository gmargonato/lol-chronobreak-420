using System;
using GameServerCore;
using GameServerLib.Services;
using VelKoz;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class VelkozR : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            return (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (300f + 200f * rank))
                + GetFlatMagicDamageMod(owner) * 0.6f;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override float BotRange => 1350f;

        private const float BeamLength = 1550f;
        private const float BeamHalfWidth = 90f;
        private const float TickInterval = 0.25f;
        private const int TotalTicks = 10;

        private float nextTick;
        private int tickIndex;
        private Vector3 beamDir;
        private EffectEmitter? beamFx;
        private EffectEmitter? eyeFx;
        private EffectEmitter? lensFx;
        private EffectEmitter? endFx;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            ChannelDuration = 2.5f,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void ChannelingStart()
        {
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - owner.Position3D;
            delta.Y = 0;
            beamDir = delta.LengthSquared() > 0.001f ? delta.Normalized() : owner.Direction.Normalized();
            owner.FaceDirection(owner.Position3D + beamDir * BeamLength, true, 0);

            tickIndex = 0;
            nextTick = GetGameTime();

            SpawnBeamFx();
            DoBeamTick();
        }

        public override void ChannelingUpdateActions()
        {
            if (IsDead(owner))
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Die);
                return;
            }

            // Track updated cursor / facing direction smoothly.
            Vector3 desiredDir = owner.Direction;
            if (spell.CurrentCastInfo is not null)
            {
                Vector3 castDelta = spell.CurrentCastInfo.TargetPosition - owner.Position3D;
                castDelta.Y = 0;
                if (castDelta.LengthSquared() > 1f)
                {
                    desiredDir = castDelta.Normalized();
                }
            }
            if (owner.IsBot)
            {
                desiredDir = BotSweep();
            }
            if (desiredDir.LengthSquared() > 0.001f)
            {
                beamDir = desiredDir.Normalized();
                owner.FaceDirection(owner.Position3D + beamDir * BeamLength, true, 0);
            }

            if (GetGameTime() < nextTick || tickIndex >= TotalTicks)
            {
                return;
            }

            DoBeamTick();
        }

        // A bot has no cursor: turn the beam (about 60 degrees a second) towards the enemy closest to it.
        private Vector3 BotSweep()
        {
            float current = MathF.Atan2(beamDir.Z, beamDir.X);
            float best = float.MaxValue;
            foreach (var enemy in GetUnitsInArea(owner, owner.Position3D, BeamLength,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (IsDead(enemy) || !enemy.IsVisibleByTeam(owner.Team)) continue;
                Vector2 to = enemy.Position - owner.Position;
                float turn = MathF.IEEERemainder(MathF.Atan2(to.Y, to.X) - current, MathF.Tau);
                if (MathF.Abs(turn) < MathF.Abs(best)) best = turn;
            }
            if (best == float.MaxValue) return beamDir;
            float angle = current + Math.Clamp(best, -0.26f, 0.26f); // called every 0.25 s
            return new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
        }

        public override void ChannelingSuccessStop() => Cleanup();

        public override void ChannelingCancelStop() => Cleanup();

        private void DoBeamTick()
        {
            nextTick = GetGameTime() + TickInterval;
            tickIndex++;

            int rank = Math.Clamp(GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            var data = owner.Spells.R.Data;
            float totalDamage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (300f + 200f * rank))
                + GetFlatMagicDamageMod(owner) * 0.6f; // 500/700/900 + 60% AP total
            float tickDamage = totalDamage / TotalTicks;
            bool applyPassive = (tickIndex % 2) == 1; // Every 0.5s (ticks 1, 3, 5, 7, 9 -> up to 5 stacks)

            Vector2 segA = owner.Position;
            Vector2 dir2 = new Vector2(beamDir.X, beamDir.Z);
            if (dir2.LengthSquared() > 0.0001f)
            {
                dir2 = Vector2.Normalize(dir2);
            }
            Vector2 segB = segA + dir2 * BeamLength;
            Vector3 center = new Vector3((segA.X + segB.X) * 0.5f, owner.Position3D.Y, (segA.Y + segB.Y) * 0.5f);

            foreach (var unit in GetUnitsInArea(owner, center, BeamLength * 0.55f + 150f, VelkozPackage.Enemies))
            {
                if (unit is null || IsDead(unit))
                {
                    continue;
                }
                float hitRadius = BeamHalfWidth + unit.CollisionRadius;
                if (VelkozPackage.PointToSegmentDistanceSq(unit.Position, segA, segB) <= hitRadius * hitRadius)
                {
                    ApplyDamage(owner, unit, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, owner);
                    AddBuff(owner, unit, new Buffs.VelkozRSlow(0.20f), 1, 1, 1.0f,
                        BuffAddType.RENEW_EXISTING, BuffType.SLOW, 0, true, false, false);

                    if (applyPassive)
                    {
                        VelkozPackage.ApplyResearchStack(owner, unit);
                    }

                    SpellEffectCreate(out _, out _, "velkoz_base_r_hit.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                        TeamId.TEAM_UNKNOWN, default, unit, false, unit, default, default, unit, default, default,
                        true, false, false, false, false);
                }
            }
        }

        private void SpawnBeamFx()
        {
            Vector3 endPos = owner.Position3D + beamDir * BeamLength;
            eyeFx = new EffectEmitter("Velkoz", "velkoz_base_r_beam_eye.troy", owner, owner, owner,
                "eye", "eye", owner.Position, beamDir, owner.Position, lifetime: 2.6f);
            lensFx = new EffectEmitter("Velkoz", "Velkoz_Base_R_Lens.troy", owner, owner, owner,
                "", "", owner.Position, beamDir, owner.Position, lifetime: 2.6f);
            beamFx = new EffectEmitter("Velkoz", "velkoz_base_r_beam.troy", owner, owner, default,
                "eye", "", owner.Position, beamDir, endPos.ToVector2(), lifetime: 2.6f);
            endFx = new EffectEmitter("Velkoz", "velkoz_base_r_beam_end.troy", owner, default, default,
                "", "", endPos.ToVector2(), beamDir, endPos.ToVector2(), lifetime: 2.6f);
            SpecialEffectService.SpawnFx([[eyeFx], [lensFx], [beamFx], [endFx]], owner.NetId);
        }

        private void Cleanup()
        {
            eyeFx?.SetToRemove();
            lensFx?.SetToRemove();
            beamFx?.SetToRemove();
            endFx?.SetToRemove();
            eyeFx = null;
            lensFx = null;
            beamFx = null;
            endFx = null;
        }
    }
}
