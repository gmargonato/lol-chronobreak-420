using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore.Enums;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;

namespace Chronobreak.GameServer.Scripting.CSharp;

internal enum ShotShape { Line, Ground, Cone, Drag, Dash }

/// <summary>
/// How one aimed ability really arrives. Times are seconds, distances game units. A speed of 0 means the damage
/// lands the moment the wind-up and delay are over.
/// </summary>
internal sealed record ShotProfile(ShotShape Shape, float Windup, float Speed, float HalfWidth, float Range)
{
    public float Delay { get; init; }
    public float Accel { get; init; }
    public float MinSpeed { get; init; }
    public float MaxSpeed { get; init; }
    public float FixedTravel { get; init; }
    public BotStops Stops { get; init; }
    public int Pierces { get; init; }
    public float Launch { get; init; }
    /// <summary>Degrees to each side of the other shots of a fan.</summary>
    public float Fan { get; init; }
    public float ConeHalfAngle { get; init; }
    /// <summary>The missile ends on the point clicked, so it has to be clicked past the target.</summary>
    public bool EndsAtPoint { get; init; }

    /// <summary>How far the shot has gone this long after it left.</summary>
    internal float Distance(float seconds)
    {
        if (seconds <= 0) return 0;
        if (Accel == 0) return Speed * seconds;
        float limit = Accel > 0 ? MathF.Max(MaxSpeed, Speed) : MathF.Min(MinSpeed, Speed);
        float change = (limit - Speed) / Accel;
        float ramp = MathF.Min(seconds, change);
        return Speed * ramp + 0.5f * Accel * ramp * ramp + limit * MathF.Max(0, seconds - change);
    }

    /// <summary>Seconds from the order until a shot clicked at this distance is there.</summary>
    internal float TimeTo(float distance)
    {
        float start = Windup + Delay;
        if (FixedTravel > 0) return start + FixedTravel;
        if (Speed <= 0) return start;
        float travel = MathF.Max(0, distance - Launch);
        if (Accel == 0) return start + travel / Speed;
        float low = 0, high = 1;
        while (high < 16 && Distance(high) < travel) high *= 2;
        for (int i = 0; i < 24; i++)
        {
            float middle = (low + high) / 2;
            if (Distance(middle) < travel) low = middle;
            else high = middle;
        }
        return start + high;
    }
}

/// <summary>Where a unit is going to be if nobody gives it a new order.</summary>
/// <param name="Path">Its position now and the points it still has to walk through.</param>
/// <param name="Hold">Seconds it cannot move for.</param>
/// <param name="DashFor">Seconds left of a dash, during which its path is the dash.</param>
internal sealed record TargetMotion(IReadOnlyList<Vector2> Path, float Speed, float Hold = 0, float DashFor = 0)
{
    internal Vector2 At(float time)
    {
        float walk = Speed * MathF.Max(0, time - Hold);
        Vector2 at = Path[0];
        for (int i = 1; i < Path.Count; i++)
        {
            float step = Vector2.Distance(at, Path[i]);
            if (walk <= step) return step > 0 ? Vector2.Lerp(at, Path[i], walk / step) : at;
            walk -= step;
            at = Path[i];
        }
        return at;
    }

    /// <summary>The path as stretches of constant velocity; the last one never ends.</summary>
    internal IEnumerable<(float From, float To, Vector2 Position, Vector2 Velocity)> Stretches()
    {
        float time = 0;
        if (Hold > 0)
        {
            yield return (0, Hold, Path[0], Vector2.Zero);
            time = Hold;
        }
        Vector2 at = Path[0];
        for (int i = 1; i < Path.Count && Speed > 0; i++)
        {
            float step = Vector2.Distance(at, Path[i]);
            if (step <= 0) continue;
            float end = time + step / Speed;
            yield return (time, end, at, (Path[i] - at) / step * Speed);
            time = end;
            at = Path[i];
        }
        yield return (time, float.PositiveInfinity, at, Vector2.Zero);
    }

    private const StatusFlags Pinned = StatusFlags.Stunned | StatusFlags.Rooted | StatusFlags.Netted
        | StatusFlags.Sleep | StatusFlags.Suppressed;

    internal static bool IsPinned(AttackableUnit unit) => (unit.Status & Pinned) != 0;

    internal static TargetMotion Of(AttackableUnit unit)
    {
        Vector2 at = unit.Position;
        if (unit.MovementParameters is { PathSpeedOverride: > 0 } dash)
        {
            Vector2 end = dash.FollowUnit?.Position ?? dash.FollowPosition;
            return new([at, end], dash.PathSpeedOverride, DashFor: Vector2.Distance(at, end) / dash.PathSpeedOverride);
        }
        float hold = 0;
        if (IsPinned(unit))
        {
            hold = unit.Buffs?.All()
                .Where(b => b.BuffType is BuffType.STUN or BuffType.SNARE or BuffType.SLEEP or BuffType.SUPPRESSION
                    or BuffType.KNOCKUP)
                .Select(b => b.RemainingDuration).DefaultIfEmpty(10f).Max() ?? 10f;
        }
        bool walking = unit.Waypoints is not null && !unit.IsPathEnded();
        return new(walking ? [at, .. unit.Waypoints!.Skip(unit.CurrentWaypointKey)] : [at],
            unit.Stats.MoveSpeed.Total, hold);
    }
}

/// <summary>Geometry of a shot against a moving target. No engine state, so it can be tested on its own.</summary>
internal static class ShotMath
{
    private const float Step = 1f / 120f;

    /// <summary>The first moment the shot can be where the target is, and that place.</summary>
    internal static bool TryIntercept(Vector2 origin, ShotProfile shot, TargetMotion target, out Vector2 point,
        out float arrival)
    {
        float start = shot.Windup + shot.Delay;
        arrival = start;
        if (shot.FixedTravel > 0 || shot.Speed <= 0)
        {
            arrival = shot.TimeTo(0);
            point = target.At(arrival);
            return true;
        }
        if (shot.Accel != 0)
        {
            for (float t = 0; t <= 6f; t += Step / 2)
            {
                if (Vector2.Distance(origin, target.At(start + t)) <= shot.Launch + shot.Distance(t))
                {
                    arrival = start + t;
                    point = target.At(arrival);
                    return true;
                }
            }
            point = target.At(start);
            return false;
        }
        foreach (var (from, to, position, velocity) in target.Stretches())
        {
            if (to <= start) continue;
            float first = MathF.Max(from, start);
            Vector2 offset = position + velocity * (first - from) - origin;
            float gone = shot.Launch + shot.Speed * (first - start);
            // |offset + velocity s| = gone + speed s
            float a = velocity.LengthSquared() - shot.Speed * shot.Speed;
            float b = 2 * (Vector2.Dot(offset, velocity) - gone * shot.Speed);
            float c = offset.LengthSquared() - gone * gone;
            float? s = null;
            if (c <= 0)
            {
                s = 0;
            }
            else if (MathF.Abs(a) < 1e-3f)
            {
                if (b < 0) s = -c / b;
            }
            else
            {
                float root = b * b - 4 * a * c;
                if (root >= 0)
                {
                    float x = (-b - MathF.Sqrt(root)) / (2 * a), y = (-b + MathF.Sqrt(root)) / (2 * a);
                    float low = MathF.Min(x, y), high = MathF.Max(x, y);
                    s = low >= 0 ? low : high >= 0 ? high : null;
                }
            }
            if (s is { } found && first + found <= to)
            {
                arrival = first + found;
                point = target.At(arrival);
                return true;
            }
        }
        point = target.At(start);
        return false;
    }

    /// <summary>Distance from the origin to the segment a-b: the closest approach of two units from their offsets.</summary>
    private static float Approach(Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = ab.LengthSquared() > 0 ? Math.Clamp(-Vector2.Dot(a, ab) / ab.LengthSquared(), 0, 1) : 0;
        return (a + ab * t).Length();
    }

    private static Vector2 Turn(Vector2 v, float degrees) =>
        Vector2.Transform(v, Matrix3x2.CreateRotation(degrees * MathF.PI / 180f));

    /// <summary>
    /// How near the centre of a shot clicked at <paramref name="aim"/> gets to the target. It hits when this is
    /// within <see cref="ShotProfile.HalfWidth"/> plus the target's radius.
    /// </summary>
    internal static float Closest(ShotProfile shot, Vector2 origin, Vector2 aim, Func<float, Vector2> target)
    {
        Vector2 ray = aim - origin;
        float length = ray.Length();
        float start = shot.Windup + shot.Delay;
        if (shot.Shape is ShotShape.Ground or ShotShape.Drag)
        {
            return Vector2.Distance(aim, target(shot.TimeTo(length)));
        }
        Vector2 direction = length > 0 ? ray / length : Vector2.UnitX;
        if (shot.Shape == ShotShape.Cone)
        {
            Vector2 to = target(start) - origin;
            float distance = to.Length();
            float angle = distance > 0 ? MathF.Acos(Math.Clamp(Vector2.Dot(to / distance, direction), -1, 1)) : 0;
            float outside = MathF.Max(0, angle - shot.ConeHalfAngle * MathF.PI / 180f);
            return MathF.Max(distance - shot.Range, MathF.Sin(MathF.Min(outside, MathF.PI / 2)) * distance);
        }
        float reach = shot.EndsAtPoint ? MathF.Min(length, shot.Range) : shot.Range;
        float best = float.MaxValue;
        foreach (float degrees in shot.Fan > 0 ? new[] { 0f, -shot.Fan, shot.Fan } : [0f])
        {
            Vector2 way = Turn(direction, degrees);
            if (shot.Speed <= 0)
            {
                Vector2 at = origin - target(start);
                best = MathF.Min(best, Approach(at, at + way * reach));
                continue;
            }
            Vector2 previous = origin + way * shot.Launch - target(start);
            for (float t = Step; ; t += Step)
            {
                float gone = MathF.Min(reach, shot.Launch + shot.Distance(t));
                Vector2 relative = origin + way * gone - target(start + t);
                best = MathF.Min(best, Approach(previous, relative));
                if (gone >= reach || t > 8f) break;
                previous = relative;
            }
        }
        return best;
    }

    /// <summary>
    /// The one place a bot's aim is made imperfect. With the given chance the shot is moved far enough off the
    /// target's expected path to miss (<paramref name="deliberate"/>); otherwise it only wobbles well inside the
    /// hit width. The same number of values is drawn either way, so the stream stays in step.
    /// </summary>
    internal static Vector2 ApplyError(Random random, float chance, float margin, ShotProfile shot, Vector2 origin,
        Vector2 aim, float hitWidth, Func<float, Vector2> target, out bool deliberate)
    {
        bool mistake = random.NextSingle() < chance;
        float side = random.NextSingle() < 0.5f ? -1f : 1f;
        float size = random.NextSingle();
        deliberate = false;
        Vector2 ray = aim - origin;
        if (ray.LengthSquared() < 1) return aim;
        Vector2 across = Vector2.Normalize(new Vector2(-ray.Y, ray.X));
        if (!mistake)
        {
            return aim + across * ((size * 2 - 1) * 0.2f * hitWidth);
        }
        float offset = hitWidth + margin * (0.5f + size);
        for (int attempt = 0; attempt < 4; attempt++, offset *= 1.5f)
        {
            foreach (float way in new[] { side, -side })
            {
                Vector2 wide = aim + across * (way * offset);
                // A lob or a placed area cannot be clicked beyond its reach.
                Vector2 toWide = wide - origin;
                if (toWide.Length() > shot.Range) wide = origin + Vector2.Normalize(toWide) * shot.Range;
                if (Closest(shot, origin, wide, target) > hitWidth + 10)
                {
                    deliberate = true;
                    return wide;
                }
            }
        }
        return aim; // point blank: nothing believable misses
    }
}

public partial class GenericBot
{
    private const float LongestReach = 2500f;
    private static readonly Dictionary<string, SpellData?> _missiles = new(StringComparer.OrdinalIgnoreCase);

    #region What a spell is for

    private static bool UnitTargeted(TargetingType type) =>
        type is TargetingType.Target or TargetingType.TargetOrLocation or TargetingType.LineTargetToCaster;

    private static bool Aimed(TargetingType type) =>
        type is TargetingType.Direction or TargetingType.Area or TargetingType.Location or TargetingType.Cone
            or TargetingType.DragDirection or (TargetingType)10;

    /// <summary>
    /// Whether casting on an ally helps them. Only positive evidence counts: many attacks list allies in their data
    /// because their damage flags sit on the missile they launch.
    /// </summary>
    internal static bool HelpsAllies(SpellData data, bool? hint) => hint ?? (UnitTargeted(data.TargetingType)
        && data.Flags.HasFlag(SpellDataFlags.AffectFriends) && data.Flags.HasFlag(SpellDataFlags.AffectHeroes)
        && !data.Flags.HasFlag(SpellDataFlags.AffectEnemies));

    /// <summary>The data flags of a spell plus those of what it launches.</summary>
    internal static SpellDataFlags PurposeFlags(SpellData data, BotShot? shot, bool? helpsHint, SpellData? missile)
    {
        const SpellDataFlags targets = SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral;
        if (shot is { Shape: not BotShape.Dash })
        {
            return data.Flags | SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes
                | ((missile?.Flags ?? 0) & targets);
        }
        if (shot is null && helpsHint != true && Aimed(data.TargetingType) && missile is not null
            && missile.Flags.HasFlag(SpellDataFlags.AffectEnemies))
        {
            return data.Flags | (missile.Flags
                & (SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | targets));
        }
        return data.Flags;
    }

    internal static SpellDataFlags EffectiveFlags(Spell spell)
    {
        var hints = Hints(spell);
        var shot = hints?.BotShot;
        return PurposeFlags(spell.SpellData, shot, hints?.BotHelpsAllies, MissileOf(spell, shot));
    }

    #endregion

    #region Shot profiles

    /// <summary>The child spell that flies when this one is cast: the script's word, else one named after it.</summary>
    private static SpellData? MissileOf(Spell spell, BotShot? shot)
    {
        var data = spell.SpellData;
        string name = shot?.Missile ?? spell.SpellName;
        if (string.IsNullOrEmpty(name)) return null;
        if (_missiles.TryGetValue(name, out var known)) return known;

        SpellData? missile = null;
        if (shot?.Missile is not null)
        {
            missile = ContentManager.GetSpellData(name);
        }
        else if (data.CastType == CastType.CAST_ArcMissile)
        {
            missile = data;
        }
        else if (data.TargetingType is TargetingType.Direction or TargetingType.Location)
        {
            string stem = name;
            foreach (string suffix in new[] { "Cast", "Wrapper", "Start" })
            {
                if (stem.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) stem = stem[..^suffix.Length];
            }
            foreach (string child in new[] { name + "Missile", name + "Mis", stem, stem + "Missile" })
            {
                if (child.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
                if (ContentManager.GetSpellData(child) is { CastType: CastType.CAST_ArcMissile, LineWidth: > 0 } found)
                {
                    missile = found;
                    break;
                }
            }
        }
        return _missiles[name] = missile;
    }

    private static float Level(float[] values, int level) =>
        level < values.Length && values[level] > 0 ? values[level] : values.Length > 0 ? values[0] : 0;

    /// <summary>The reach the wrapper's own data gives.</summary>
    private static float DataReach(Spell spell)
    {
        float range = spell.CastRange;
        float shown = spell.SpellData.CastRangeDisplayOverride;
        return range <= LongestReach ? range : shown > 0 ? shown : LongestReach;
    }

    /// <summary>Null for anything that is not aimed at a place.</summary>
    internal static ShotProfile? ProfileOf(Spell spell)
    {
        var data = spell.SpellData;
        if (!Aimed(data.TargetingType)) return null;
        var hints = Hints(spell);
        var flags = spell.Script?.MetaData.OverrideFlags is { } overridden && overridden > 0 ? overridden : data.Flags;
        float tick = Game.Time.TickRate > 0 ? Game.Time.TickRate / 1000f : 1f / 30f;
        float windup = flags.HasFlag(SpellDataFlags.InstantCast) ? tick : MathF.Max(0, spell.GetCastTime(false)) + tick;
        var shot = hints?.BotShot;
        return BuildProfile(data, shot, MissileOf(spell, shot), spell.Level, windup, DataReach(spell),
            hints?.BotRange ?? 0);
    }

    internal static ShotProfile BuildProfile(SpellData data, BotShot? shot, SpellData? missile, int level,
        float windup, float dataReach, float scriptRange = 0)
    {
        var type = data.TargetingType;
        var shape = shot?.Shape switch
        {
            BotShape.Dash => ShotShape.Dash,
            _ when type == TargetingType.DragDirection => ShotShape.Drag,
            _ when type == TargetingType.Cone && missile is null => ShotShape.Cone,
            BotShape.Line => ShotShape.Line,
            BotShape.Ground => ShotShape.Ground,
            _ when missile is not null && type != TargetingType.Area => ShotShape.Line,
            _ when type == TargetingType.Direction || type == TargetingType.Location && data.LineWidth > 0 => ShotShape.Line,
            _ => ShotShape.Ground,
        };

        var flight = missile ?? (shape == ShotShape.Line && data.LineWidth > 0 ? data : null);
        bool flies = shape is ShotShape.Line or ShotShape.Drag or ShotShape.Dash;
        // Placeholder speeds such as 20 mean the script does not fly anything.
        float speed = shot is { Speed: not 0 } ? MathF.Max(0, shot.Speed)
            : flies && flight is { MissileSpeed: > 50 } ? flight.MissileSpeed : 0;
        float halfWidth = shot is { Radius: > 0 } ? shot.Radius
            : shape == ShotShape.Line ? flight is { LineWidth: > 0 } ? flight.LineWidth : 60
            : shape == ShotShape.Cone ? 0
            : Level(data.CastRadius, level) is > 0 and var radius ? radius : 200;

        float range = dataReach;
        float flownRange = missile is null ? 0 : Level(missile.CastRange, level);
        if (scriptRange > 0) range = scriptRange;
        else if (shot is { Range: > 0 }) range = shot.Range;
        else if (flownRange > 0 && flownRange <= 3000 && (!missile!.LineMissileEndsAtTargetPoint || flownRange < range))
            range = flownRange;

        bool accelerates = shot is not { Speed: not 0 } && flight is not null && flight.MissileAccel != 0;
        return new ShotProfile(shape, windup, speed, halfWidth, MathF.Min(range, LongestReach))
        {
            Delay = shot?.Delay ?? 0,
            Accel = accelerates ? flight!.MissileAccel : 0,
            MinSpeed = accelerates ? flight!.MissileMinSpeed : 0,
            MaxSpeed = accelerates ? flight!.MissileMaxSpeed : 0,
            FixedTravel = shot is null && shape == ShotShape.Line ? flight?.MissileFixedTravelTime ?? 0 : 0,
            Stops = shot?.Stops ?? BotStops.Nothing,
            Pierces = shot?.Pierces ?? 0,
            Launch = shot?.Launch ?? 0,
            Fan = shot?.Fan ?? 0,
            ConeHalfAngle = shape == ShotShape.Cone ? data.CastConeAngle / 2 : 0,
            EndsAtPoint = shape == ShotShape.Line && flight is { LineMissileEndsAtTargetPoint: true },
        };
    }

    #endregion

    #region Planning a shot

    /// <summary>Where to click for this target, ignoring deliberate error. False when the shot is not worth taking.</summary>
    internal static bool TryPlanShot(ShotProfile shot, Vector2 origin, TargetMotion target, float targetRadius,
        out Vector2 aim)
    {
        float hitWidth = shot.HalfWidth + targetRadius;
        bool reached = ShotMath.TryIntercept(origin, shot, target, out Vector2 point, out float arrival);
        aim = point;
        // A dash can change everything about where the target ends up, unless the shot lands after it.
        if (!reached || target.DashFor > arrival) return false;

        bool area = shot.Shape is ShotShape.Ground or ShotShape.Drag;
        float distance = Vector2.Distance(origin, point);
        if (distance > shot.Range + (area ? shot.HalfWidth * 0.7f : hitWidth - 10)) return false;

        // Lean back towards where it is now by less than the hit width: a target that keeps walking is still hit,
        // and so is one that stops or turns early.
        if (shot.Shape is ShotShape.Ground or ShotShape.Line && target.DashFor <= 0)
        {
            Vector2 back = target.Path[0] - point;
            float length = back.Length();
            if (length > 1) aim = point + back / length * MathF.Min(length * 0.5f, hitWidth * 0.35f);
        }
        if (shot.EndsAtPoint && Vector2.Distance(origin, aim) is > 1 and var clicked)
        {
            aim = origin + (aim - origin) / clicked * MathF.Min(shot.Range, clicked + 120);
        }
        Vector2 ray = aim - origin;
        if (ray.Length() > shot.Range) aim = origin + Vector2.Normalize(ray) * shot.Range;
        return true;
    }

    /// <summary>Whether more units than the shot passes through stand between us and the point of impact.</summary>
    internal static bool Blocked(ShotProfile shot, Vector2 origin, Vector2 point,
        IEnumerable<(TargetMotion Motion, float Radius)> units)
    {
        Vector2 ray = point - origin;
        float length = ray.Length();
        if (length < 1) return false;
        Vector2 direction = ray / length;
        int inWay = 0;
        foreach (var (motion, radius) in units)
        {
            float along = Vector2.Dot(motion.Path[0] - origin, direction);
            Vector2 then = motion.At(shot.TimeTo(Math.Clamp(along, 0, length)));
            along = Vector2.Dot(then - origin, direction);
            float aside = Vector2.Distance(then, origin + direction * along);
            if (along > 0 && along < length - radius && aside < shot.HalfWidth + radius - 5) inWay++;
        }
        return inWay > shot.Pierces;
    }

    internal sealed partial class Combat
    {
        private const float TurnHold = 0.25f;
        private readonly Dictionary<uint, (Vector2 Heading, float Turned, float Held)> _headings = [];

        /// <summary>Notes when visible enemies last changed direction. Call every decision.</summary>
        internal void WatchHeadings(IEnumerable<Champion> enemies, float now)
        {
            foreach (var enemy in enemies)
            {
                Vector2 heading = Vector2.Zero;
                if (!enemy.IsPathEnded() && enemy.Waypoints is not null)
                {
                    Vector2 to = enemy.CurrentWaypoint - enemy.Position;
                    if (to.LengthSquared() > 1) heading = Vector2.Normalize(to);
                }
                if (!_headings.TryGetValue(enemy.NetId, out var last))
                {
                    _headings[enemy.NetId] = (heading, float.MinValue, float.MinValue);
                    continue;
                }
                bool turned = (heading == Vector2.Zero) != (last.Heading == Vector2.Zero)
                    || heading != Vector2.Zero && Vector2.Dot(heading, last.Heading) < 0.77f; // about 40 degrees
                _headings[enemy.NetId] = (heading, turned ? now : last.Turned, last.Held);
            }
        }

        /// <summary>A short wait right after a turn, never more than <see cref="TurnHold"/> in a row.</summary>
        private bool WaitingOutTurn(AttackableUnit target, float now)
        {
            if (!_headings.TryGetValue(target.NetId, out var seen) || now - seen.Turned >= TurnHold) return false;
            if (now - seen.Held > TurnHold * 2)
            {
                _headings[target.NetId] = seen with { Held = now };
                return true;
            }
            return now - seen.Held < TurnHold;
        }

        /// <summary>
        /// The click for an aimed cast: intercept, range, blockers and, for attacks on champions, the deliberate
        /// human error.
        /// </summary>
        private bool TryAim(ShotProfile shot, AttackableUnit target, out Vector2 predicted, out Vector2 aim,
            out bool deliberate)
        {
            Vector2 origin = bot.Owner.Position;
            var motion = TargetMotion.Of(target);
            deliberate = false;
            bool champion = target is Champion && target.Team != bot.Owner.Team;
            if (champion && motion.Hold <= 0 && HealthRatio(target) >= bot.Style.KillThreshold
                && WaitingOutTurn(target, GameSeconds))
            {
                predicted = aim = target.Position;
                return false;
            }
            bool worth = TryPlanShot(shot, origin, motion, target.CollisionRadius, out aim);
            predicted = aim;
            if (!worth) return false;
            if (!champion) return true;

            if (shot.Stops != BotStops.Nothing && shot.Shape == ShotShape.Line)
            {
                var inWay = bot.Units(origin, shot.Range, enemies: true)
                    .Where(u => u != target && !u.Stats.IsDead
                        && (u is Champion || shot.Stops == BotStops.Units && u is Minion { IsWard: false }))
                    .Select(u => (TargetMotion.Of(u), u.CollisionRadius));
                if (Blocked(shot, origin, aim, inWay)) return false;
            }
            aim = WithError(shot, target, aim, motion, out deliberate);
            return true;
        }

        /// <summary>
        /// How easily this shot goes wrong, 0 to 1: nobody misses somebody who cannot move or stands still in front of
        /// them, and most mistakes happen against a target that runs far away.
        /// </summary>
        private float Difficulty(AttackableUnit target, TargetMotion motion)
        {
            if (motion.Hold > 0) return 0f;
            float distance = Vector2.Distance(bot.Owner.Position, target.Position);
            return motion.Path.Count < 2 ? Math.Clamp((distance - 400f) / 800f, 0f, 0.6f) : Math.Clamp(distance / 550f, 0.25f, 1f);
        }

        private Vector2 WithError(ShotProfile shot, AttackableUnit target, Vector2 aim, TargetMotion motion,
            out bool deliberate) =>
            ShotMath.ApplyError(bot._aimRandom, bot._skill.MistakeChance * Difficulty(target, motion), BotSettings.Current.AimMistakeMargin, shot,
                bot.Owner.Position, aim, shot.HalfWidth + target.CollisionRadius, motion.At, out deliberate);
    }

    #endregion
}
