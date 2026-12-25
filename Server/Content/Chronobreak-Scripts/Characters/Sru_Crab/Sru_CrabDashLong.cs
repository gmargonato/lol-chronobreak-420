using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells;

public class Sru_CrabDashLong : SpellScript
{
    private const float DashDistance = 600f;
    private const float DashSpeed = 600f;

    public override void SelfExecute()
    {
        if (owner == null || owner.Stats.IsDead)
        {
            return;
        }

        Vector2 start = owner.Position;
        Vector3 rawTarget = GetCastSpellTargetPos(spell);
        Vector2 target = new(rawTarget.X, rawTarget.Z);
        Vector2 delta = target - start;
        if (delta.LengthSquared() < 1f)
        {
            return;
        }

        float dist = System.MathF.Min(DashDistance, delta.Length());
        Vector2 endPos = start + Vector2.Normalize(delta) * dist;
        owner.DashToLocation(endPos, DashSpeed, 0f, false, false);
    }
}
