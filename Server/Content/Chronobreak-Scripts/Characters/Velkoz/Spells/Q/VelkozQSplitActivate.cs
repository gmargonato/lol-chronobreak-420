using System;
using GameServerCore;
using VelKoz;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class VelkozQSplitActivate : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CastingBreaksStealth = false,
        };

        public override void SelfExecute()
        {
            var state = VelkozPackage.GetQState(owner);
            if (state is null || state.SplitDone)
            {
                VelkozPackage.RestoreQSlot(owner, state);
                return;
            }

            Vector3 splitPos;
            Vector3 dir;
            if (state.ActiveMissile is not null)
            {
                splitPos = state.ActiveMissile.GetPosition3D();
                dir = state.ActiveMissile.Direction;
            }
            else
            {
                float elapsed = Math.Clamp(GetGameTime() - state.CastTime, 0f, 1050f / 1300f);
                dir = state.Direction;
                splitPos = state.StartPos + dir * (1300f * elapsed);
            }

            VelkozPackage.TriggerQSplit(owner, state.ActiveMissile, splitPos, dir, false);
        }
    }
}
