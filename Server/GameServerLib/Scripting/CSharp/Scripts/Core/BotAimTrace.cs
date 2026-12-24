using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using log4net;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// BOT_AIM_LOG=1: follows every aimed bot cast to its outcome. Line missiles are compared with the target's path at
/// release; anything else is compared, through its shot profile, with where the target was when the damage was due.
/// INTENDED is exactly the casts the bot made wide on purpose; BUG is a miss nothing explains.
/// Read-only: event listeners and positions, so a traced match stays the same as an untraced one.
/// </summary>
internal static class BotAimTrace
{
    private static readonly ILog _trace = LogManager.GetLogger("Chronobreak.GameServer.BotTrace");
    /// <summary>Owner of every listener added here.</summary>
    private static readonly object _owner = new();
    private const float DamageGrace = 350f, ReleaseTimeout = 3000f, FollowTimeout = 6000f;

    internal static bool Enabled { get; private set; }

    /// <summary>One missile of a cast.</summary>
    internal sealed class Shot
    {
        public required SpellMissile Missile;
        public Vector2 Start, End;
        public float Launch, Width, Travelled, LastTime;
        public Vector2 LastPosition, LastRelative;
        public float Closest = float.MaxValue;
        public float RemovedAt = -1, OtherHitAt = -1;
        public bool Ended;
        public AttackableUnit? Other;
    }

    internal sealed class Cast
    {
        public required Champion Caster;
        public required Spell Spell;
        public required AttackableUnit Target;
        public required string Key;
        public required int Id;
        public Vector2 Predicted, Aim, Origin;
        public required ShotProfile Profile;
        public bool Deliberate;
        /// <summary>When the damage of a shot with no missile of its own is due.</summary>
        public float Due;
        public float Time, Released = -1;
        public bool Line, Flying, Hit, Damaged, TargetDied, CasterDied, PathChanged, SpeedChanged, WindupChanged;
        internal readonly List<Shot> Shots = [];
        public readonly List<(float Time, Vector2 Position)> Track = [];
        // The target's path when the cast was ordered and again at release.
        public Vector2 CastDestination;
        public List<Vector2> CastPath = [];
        public List<Vector2> Path = [];
        public float Speed;

        /// <summary>The cast line, written once the order is accepted.</summary>
        public string Description = "";

        /// <summary>Call with the result of the cast order.</summary>
        internal void Ordered(bool cast)
        {
            if (!cast)
            {
                _open.Remove(this);
                return;
            }
            Log(Description);
        }
    }

    private static readonly List<Cast> _open = [];
    private static readonly HashSet<Spell> _spells = [];
    private static readonly HashSet<AttackableUnit> _targets = [];
    private static readonly List<(float Time, SpellMissile Missile)> _loose = [];
    private static readonly SortedDictionary<string, SortedDictionary<string, int>> _summary = [];
    private static readonly SortedDictionary<string, int> _unfollowed = [];
    private static int _casts;

    internal static void Begin()
    {
        Enabled = Environment.GetEnvironmentVariable("BOT_AIM_LOG") == "1";
        ApiEventManager.RemoveAllListenersForOwner(_owner);
        _open.Clear();
        _spells.Clear();
        _targets.Clear();
        _loose.Clear();
        _summary.Clear();
        _unfollowed.Clear();
        _casts = 0;
    }

    /// <summary>Call before the cast order: an instant cast launches its missiles inside it.</summary>
    internal static Cast Aim(Champion caster, int slot, Spell spell, AttackableUnit target, Vector2 predicted, Vector2 aim,
        ShotProfile profile, bool deliberate)
    {
        foreach (var s in caster.Spells)
        {
            if (s is null || !_spells.Add(s)) continue;
            ApiEventManager.OnLaunchMissile.AddListener(_owner, s, OnLaunch);
            ApiEventManager.OnSpellPostCast.AddListener(_owner, s, OnPostCast);
        }
        if (_targets.Add(target))
        {
            ApiEventManager.OnBeingSpellHit.AddListener(_owner, target, OnSpellHit);
            ApiEventManager.OnTakeDamage.AddListener(_owner, target, OnDamage);
        }
        var cast = new Cast
        {
            Id = ++_casts,
            Caster = caster,
            Spell = spell,
            Target = target,
            Key = $"{caster.Model} {"QWER"[slot]} {spell.SpellName}",
            Predicted = predicted,
            Aim = aim,
            Profile = profile,
            Deliberate = deliberate,
            Time = Game.Time.GameTime,
            CastDestination = Destination(target),
            CastPath = PathOf(target),
        };
        Vector2 at = caster.Position;
        bool moving = !target.IsPathEnded();
        cast.Description = $"AIM #{cast.Id} {Name(caster)} {cast.Key} target {Name(target)} dist {Vector2.Distance(at, target.Position):0} "
            + $"speed {target.Stats.MoveSpeed.Total:0} moving {(moving ? 1 : 0)} cc {(IsControlled(target) ? 1 : 0)} "
            + $"dashing {(target.MovementParameters != null ? 1 : 0)} from ({at.X:0},{at.Y:0}) targetpos ({target.Position.X:0},{target.Position.Y:0}) "
            + $"predicted ({predicted.X:0},{predicted.Y:0}) final ({aim.X:0},{aim.Y:0}) off {Vector2.Distance(predicted, aim):0} deliberate {(deliberate ? 1 : 0)} "
            + $"assumed {profile.Shape} speed={profile.Speed:0} windup={profile.Windup:0.00} delay={profile.Delay:0.00} width={profile.HalfWidth:0} range={profile.Range:0}";
        _open.Add(cast);
        return cast;
    }

    /// <summary>Position casts from the ally-buff and wave/monster paths are only counted, to show where a spell goes.</summary>
    internal static void Other(Champion caster, int slot, Spell spell, string path, AttackableUnit target)
    {
        string key = $"{caster.Model} {"QWER"[slot]} {spell.SpellName} {path}";
        _unfollowed[key] = _unfollowed.GetValueOrDefault(key) + 1;
        Log($"AIMOTHER {Name(caster)} {key} at {Name(target)}");
    }

    private static bool IsControlled(AttackableUnit u) =>
        (u.Status & (StatusFlags.Stunned | StatusFlags.Rooted | StatusFlags.Netted | StatusFlags.Sleep | StatusFlags.Taunted
            | StatusFlags.Feared | StatusFlags.Charmed | StatusFlags.Suppressed)) != 0;

    private static Vector2 Destination(AttackableUnit u) => u.IsPathEnded() ? u.Position : u.Waypoints[^1];

    /// <summary>Where the unit is and the points it is still going to walk through.</summary>
    private static List<Vector2> PathOf(AttackableUnit u) =>
        u.IsPathEnded() ? [u.Position] : [u.Position, .. u.Waypoints.Skip(u.CurrentWaypointKey)];

    private static void Release(Cast cast)
    {
        if (cast.Released >= 0) return;
        var target = cast.Target;
        cast.Released = Game.Time.GameTime;
        cast.Speed = target.Stats.MoveSpeed.Total;
        cast.WindupChanged = Vector2.Distance(Destination(target), cast.CastDestination) > 50;
        cast.Path = PathOf(target);
        cast.Track.Add((cast.Released, target.Position));
        cast.Origin = cast.Caster.Position;
        float flight = cast.Profile.TimeTo(Vector2.Distance(cast.Origin, cast.Aim)) - cast.Profile.Windup;
        cast.Due = cast.Released + flight * 1000f;
    }

    private static void Attach(Cast cast, SpellMissile missile, float launched)
    {
        Release(cast);
        var shot = new Shot
        {
            Missile = missile,
            Start = missile.StartPoint.ToVector2(),
            End = missile.EndPoint.ToVector2(),
            Launch = launched,
            LastTime = launched,
            Width = missile.SpellOrigin.Data.LineWidth + cast.Target.CollisionRadius,
            LastPosition = missile.Position,
            LastRelative = missile.Position - cast.Target.Position,
        };
        cast.Shots.Add(shot);
        cast.Line |= missile is SpellLineMissile && cast.Profile.Shape == ShotShape.Line;
        ApiEventManager.OnSpellMissileHit.AddListener(_owner, missile, (_, unit) =>
        {
            if (unit == cast.Target) cast.Hit = true;
            else
            {
                shot.Other = unit;
                shot.OtherHitAt = Game.Time.GameTime;
            }
        });
        ApiEventManager.OnSpellMissileEnd.AddListener(_owner, missile, _ => shot.Ended = true);
        ApiEventManager.OnSpellMissileRemoved.AddListener(_owner, missile, _ =>
        {
            Sample(cast, shot);
            shot.RemovedAt = Game.Time.GameTime;
        });
    }

    /// <summary>The hidden slots scripts cast their child spells from.</summary>
    private static bool IsExtraSlot(Spell spell) =>
        spell.Slot >= (int)SpellSlotType.ExtraSlots && spell.Slot < (int)SpellSlotType.RespawnSpellSlot;

    private static void OnLaunch(Spell spell, SpellMissile missile)
    {
        if (spell.IsAutoAttack || missile.CastInfo.IsBasicAttack) return;
        var caster = missile.CastInfo.Caster;
        var own = _open.LastOrDefault(c => c.Caster == caster && c.Spell == spell && c.Released < 0);
        if (own is not null)
        {
            Attach(own, missile, Game.Time.GameTime);
        }
        else if (IsExtraSlot(spell))
        {
            // A child missile (Twisted Fate's cards): its parent claims it when the parent finishes this tick.
            _loose.Add((Game.Time.GameTime, missile));
        }
    }

    private static void OnPostCast(Spell spell)
    {
        var cast = _open.LastOrDefault(c => c.Spell == spell && (c.Released < 0 || c.Released == Game.Time.GameTime));
        if (cast is null) return;
        Release(cast);
        foreach (var (time, missile) in _loose.Where(l => l.Time == Game.Time.GameTime && l.Missile.CastInfo.Caster == cast.Caster).ToList())
        {
            Attach(cast, missile, time);
        }
        _loose.Clear();
    }

    private static void OnSpellHit(AttackableUnit unit, Spell spell, SpellMissile missile)
    {
        if (spell is null || spell.IsAutoAttack) return;
        foreach (var cast in _open)
        {
            // The spell itself or one of its hidden child spells; another of the caster's abilities does not count.
            if (cast.Target == unit && cast.Caster == spell.Caster && (spell == cast.Spell || IsExtraSlot(spell)
                    && (!cast.Line || missile is not null && cast.Shots.Any(s => s.Missile == missile))))
            {
                cast.Hit = true;
            }
        }
    }

    private static void OnDamage(DamageData data)
    {
        if (data.DamageSource is not (DamageSource.DAMAGE_SOURCE_SPELL or DamageSource.DAMAGE_SOURCE_SPELLAOE
            or DamageSource.DAMAGE_SOURCE_SPELLPERSIST)) return;
        foreach (var cast in _open)
        {
            if (cast.Target == data.Target && cast.Caster == data.Attacker) cast.Damaged = true;
        }
    }

    /// <summary>Distance from the origin to the segment a-b: the closest approach of two units from their offsets.</summary>
    private static float Approach(Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = ab.LengthSquared() > 0 ? Math.Clamp(-Vector2.Dot(a, ab) / ab.LengthSquared(), 0, 1) : 0;
        return (a + ab * t).Length();
    }

    private static void Sample(Cast cast, Shot shot)
    {
        if (shot.RemovedAt >= 0) return;
        Vector2 relative = shot.Missile.Position - cast.Target.Position;
        shot.Closest = Math.Min(shot.Closest, Approach(shot.LastRelative, relative));
        shot.Travelled += Vector2.Distance(shot.LastPosition, shot.Missile.Position);
        shot.LastPosition = shot.Missile.Position;
        shot.LastRelative = relative;
        shot.LastTime = Game.Time.GameTime;
    }

    internal static void Tick()
    {
        float now = Game.Time.GameTime;
        for (int i = _open.Count - 1; i >= 0; i--)
        {
            var cast = _open[i];
            var target = cast.Target;
            cast.TargetDied |= target.Stats.IsDead;
            cast.CasterDied |= cast.Caster.Stats.IsDead;
            var shots = cast.Shots;
            if (cast.Released >= 0 && now > cast.Released)
            {
                var (lastTime, lastPosition) = cast.Track[^1];
                if (!cast.TargetDied)
                {
                    cast.Flying = shots.Any(s => s.RemovedAt < 0) || !cast.Line && now <= cast.Due;
                    if (cast.Flying)
                    {
                        // A new destination, a stop, a dash or a jump since release.
                        Vector2 original = cast.Path[^1];
                        bool arrived = target.IsPathEnded() && Vector2.Distance(target.Position, original) <= 75;
                        cast.PathChanged |= target.MovementParameters != null
                            || !arrived && Vector2.Distance(Destination(target), original) > 50
                            || Vector2.Distance(target.Position, lastPosition) > cast.Speed * (now - lastTime) / 1000f + 100;
                        cast.SpeedChanged |= Math.Abs(target.Stats.MoveSpeed.Total - cast.Speed) > cast.Speed * 0.05f;
                    }
                    cast.Track.Add((now, target.Position));
                }
            }
            foreach (var shot in shots) Sample(cast, shot);

            string? outcome = null;
            if (cast.Released < 0)
            {
                if (now - cast.Time > ReleaseTimeout) outcome = cast.TargetDied || cast.CasterDied ? "VOID" : "CANCELLED";
            }
            else if (!cast.Line)
            {
                if ((cast.Hit || cast.Damaged) && now >= cast.Released + 1) outcome = "HIT";
                else if (now >= cast.Due + DamageGrace)
                {
                    ResolvePlaced(cast);
                    _open.RemoveAt(i);
                    continue;
                }
            }
            else if (shots.All(s => s.RemovedAt >= 0) && (cast.Hit || cast.TargetDied || now >= shots.Max(FlightEnd))
                     || now - cast.Time > FollowTimeout)
            {
                Resolve(cast, shots);
                _open.RemoveAt(i);
                continue;
            }
            if (outcome is not null)
            {
                Finish(cast, outcome, $"missiles {shots.Count} released {(cast.Released >= 0 ? 1 : 0)} damaged {(cast.Damaged ? 1 : 0)}");
                _open.RemoveAt(i);
            }
        }
        // A child with a cast time of its own launches after its parent finished: the profile's delay says to wait.
        foreach (var (time, missile) in _loose.Where(l => l.Time < now))
        {
            var late = _open.LastOrDefault(c => c.Caster == missile.CastInfo.Caster && c.Released >= 0 && c.Shots.Count == 0
                && c.Profile.Delay > 0 && time - c.Released <= (c.Profile.Delay + 0.2f) * 1000f);
            if (late is not null) Attach(late, missile, time);
        }
        _loose.RemoveAll(l => l.Time < now);
    }

    private static float Length(Shot s) => Vector2.Distance(s.Start, s.End);

    private static float Speed(Shot s) =>
        s.LastTime > s.Launch && s.Travelled > 1 ? s.Travelled / ((s.LastTime - s.Launch) / 1000f) : Math.Max(1, s.Missile.Speed);

    /// <summary>When a missile that nothing stopped would reach the end of its line.</summary>
    private static float FlightEnd(Shot s) => s.Launch + Length(s) / Speed(s) * 1000f;

    private static void Resolve(Cast cast, List<Shot> shots)
    {
        var best = shots.MinBy(s => s.Closest - s.Width)!;
        bool original = shots.Any(s => WouldHitPath(cast, s, cast.Path, cast.Released));
        // Turned during the wind-up: the missile would have hit the path the target had when the cast was ordered.
        bool windup = cast.WindupChanged && shots.Any(s => WouldHitPath(cast, s, cast.CastPath, cast.Time));
        bool blocked = shots.All(s => s.Other is not null && s.OtherHitAt == s.RemovedAt && s.Travelled < Length(s) - 60
                                      || !s.Ended && s.Travelled < Length(s) - 60);
        Vector2 atEnd = PositionAt(cast.Track, FlightEnd(best));
        // Past what the ability can reach at all, not merely past where this missile was aimed to stop.
        bool outOfRange = Vector2.Distance(best.Start, atEnd) > Math.Max(Length(best), cast.Profile.Range) + best.Width;

        string outcome = cast.Hit ? "HIT"
            : cast.TargetDied || cast.CasterDied ? "VOID"
            : cast.Deliberate ? "INTENDED"
            : blocked ? "BLOCKED"
            : cast.PathChanged && original ? "DODGED"
            : windup ? "DODGED_WINDUP"
            : outOfRange ? "OUT_OF_RANGE"
            : "BUG";
        Finish(cast, outcome, $"closest {best.Closest:0} width {best.Width:0} missiles {shots.Count} "
            + $"length {Length(best):0} speed {Speed(best):0} pathchanged {(cast.PathChanged ? 1 : 0)} speedchanged {(cast.SpeedChanged ? 1 : 0)} "
            + $"windupchanged {(cast.WindupChanged ? 1 : 0)} originalwouldhit {(original ? 1 : 0)} targetatend {Vector2.Distance(best.Start, atEnd):0} "
            + $"start ({best.Start.X:0},{best.Start.Y:0}) end ({best.End.X:0},{best.End.Y:0}) damaged {(cast.Damaged ? 1 : 0)} other {(best.Other is null ? "-" : Name(best.Other))}");
    }

    /// <summary>A cast with no line missile of its own: would its profile have caught where the target really went?</summary>
    private static void ResolvePlaced(Cast cast)
    {
        var shot = cast.Profile with { Windup = 0 };
        float width = cast.Profile.HalfWidth + cast.Target.CollisionRadius;
        float Miss(Func<float, Vector2> target, Vector2 aim) => ShotMath.Closest(shot, cast.Origin, aim, target);

        float actual = Miss(t => PositionAt(cast.Track, cast.Released + t * 1000f), cast.Aim);
        var released = new TargetMotion(cast.Path, cast.Speed);
        var ordered = new TargetMotion(cast.CastPath, cast.Speed);
        bool original = Miss(released.At, cast.Aim) <= width;
        bool windup = cast.WindupChanged && Miss(t => ordered.At(t + (cast.Released - cast.Time) / 1000f), cast.Aim) <= width;
        bool outOfRange = Vector2.Distance(cast.Origin, PositionAt(cast.Track, cast.Due)) > shot.Range + width;

        string outcome = cast.Hit || cast.Damaged ? "HIT"
            : cast.TargetDied || cast.CasterDied ? "VOID"
            : cast.Deliberate ? "INTENDED"
            : actual > width && cast.PathChanged && original ? "DODGED"
            : actual > width && windup ? "DODGED_WINDUP"
            : outOfRange ? "OUT_OF_RANGE"
            : "BUG";
        Finish(cast, outcome, $"closest {actual:0} width {width:0} shape {shot.Shape} speed {shot.Speed:0} "
            + $"pathchanged {(cast.PathChanged ? 1 : 0)} speedchanged {(cast.SpeedChanged ? 1 : 0)} "
            + $"windupchanged {(cast.WindupChanged ? 1 : 0)} originalwouldhit {(original ? 1 : 0)}");
    }

    private static Vector2 PositionAt(List<(float Time, Vector2 Position)> track, float time)
    {
        for (int i = 1; i < track.Count; i++)
        {
            if (track[i].Time >= time)
            {
                float span = track[i].Time - track[i - 1].Time;
                return Vector2.Lerp(track[i - 1].Position, track[i].Position, span > 0 ? Math.Clamp((time - track[i - 1].Time) / span, 0, 1) : 1);
            }
        }
        return track[^1].Position;
    }

    /// <summary>The real missile against the target keeping the path it had at release.</summary>
    private static bool WouldHitPath(Cast cast, Shot s, List<Vector2> path, float since)
    {
        if (Length(s) < 1) return false;
        return Flies(s, Vector2.Normalize(s.End - s.Start), Length(s), t =>
        {
            float walk = cast.Speed * Math.Max(0, t - since) / 1000f;
            Vector2 at = path[0];
            foreach (var point in path.Skip(1))
            {
                float step = Vector2.Distance(at, point);
                if (walk <= step) return step > 0 ? Vector2.Lerp(at, point, walk / step) : at;
                walk -= step;
                at = point;
            }
            return at;
        });
    }

    private static bool Flies(Shot s, Vector2 direction, float length, Func<float, Vector2> target)
    {
        const float step = 1000f / 120f;
        float speed = Speed(s), end = s.Launch + length / speed * 1000f;
        Vector2 previous = s.Start - target(s.Launch);
        for (float t = s.Launch + step; ; t += step)
        {
            float at = Math.Min(t, end);
            Vector2 relative = s.Start + direction * (speed * (at - s.Launch) / 1000f) - target(at);
            if (Approach(previous, relative) <= s.Width) return true;
            if (at >= end) return false;
            previous = relative;
        }
    }

    private static void Finish(Cast cast, string outcome, string detail)
    {
        if (!_summary.TryGetValue(cast.Key, out var counts)) _summary[cast.Key] = counts = [];
        counts[outcome] = counts.GetValueOrDefault(outcome) + 1;
        Log($"AIMRESULT #{cast.Id} {Name(cast.Caster)} {cast.Key} {outcome} target {Name(cast.Target)} {detail}");
        foreach (var shot in cast.Shots)
        {
            ApiEventManager.OnSpellMissileHit.RemoveListener(_owner, shot.Missile);
            ApiEventManager.OnSpellMissileEnd.RemoveListener(_owner, shot.Missile);
            ApiEventManager.OnSpellMissileRemoved.RemoveListener(_owner, shot.Missile);
        }
    }

    private static string Name(AttackableUnit u) =>
        $"{u.Model}{(u.Team == TeamId.TEAM_ORDER ? "B" : u.Team == TeamId.TEAM_CHAOS ? "R" : "N")}/{u.NetId}";

    private static void Log(string message) => _trace.Info($"[{Game.Time.GameTime / 1000f,7:0.0}s] {message}");

    internal static void PrintSummary()
    {
        foreach (var (key, count) in _unfollowed) Log($"SUMMARY AIMOTHER {key} casts {count}");
        foreach (var (key, counts) in _summary)
        {
            Log($"SUMMARY AIM {key} casts {counts.Values.Sum()} {string.Join(" ", counts.Select(c => $"{c.Key}={c.Value}"))}");
        }
    }
}
