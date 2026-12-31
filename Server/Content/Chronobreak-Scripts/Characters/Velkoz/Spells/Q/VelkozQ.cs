using System;
using GameServerCore;
using GameServerLib.Services;
using VelKoz;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class VelkozQ : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target) =>
            (40f + 40f * Math.Clamp(level, 1, 5)) + GetFlatMagicDamageMod(owner) * 0.6f;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "VelkozQMissile", Range: 1050, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void SelfExecute()
        {
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 startPos = owner.Position3D;
            Vector3 delta = targetPos - startPos;
            delta.Y = 0;
            Vector3 dir = delta.LengthSquared() > 0.001f ? delta.Normalized() : owner.Direction.Normalized();
            Vector3 endPos = startPos + dir * 1050f;

            owner.FaceDirection(endPos, true, 0);

            int rank = Math.Clamp(level, 1, 5);
            var state = VelkozPackage.BeginQ(owner, rank, startPos, dir);
            int castId = state.CastId;

            caster.Spells.Extra[0].TryCast(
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

            var indicator = new EffectEmitter(
                "Velkoz",
                "velkoz_base_q_endindicator.troy",
                owner,
                default,
                default,
                "",
                "",
                endPos.ToVector2(),
                dir,
                endPos.ToVector2(),
                flags: (FXFlags)48);
            SpecialEffectService.SpawnFx([indicator], owner.NetId);

            // Safety fallback: ensure Q slot always restores even if missile never triggers OnMissileEnd.
            CreateTimer(1.05f, () =>
            {
                var cur = VelkozPackage.GetQState(owner);
                if (cur is not null && cur.CastId == castId && !cur.SplitDone)
                {
                    VelkozPackage.TriggerQSplit(owner, cur.ActiveMissile, endPos, dir, false);
                }
            }, false, false);
        }
    }
}
