using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using GameServerCore;
using GameServerCore.Enums;

namespace Chronobreak.GameServer.Scripting.CSharp;

public partial class GenericBot
{
    // Sample once per visible cast or in-flight skillshot missile. Holding the sidestep for a short interval avoids
    // immediately overwriting the move with a farm order on the next decision.
    internal sealed class Reactions(GenericBot bot)
    {
        private readonly Dictionary<Champion, float> _noticed = [];
        private readonly HashSet<uint> _handledMissiles = [];
        /// <summary>When each spell coming at us was first seen: a reaction starts there, not when its caster showed up.</summary>
        private readonly Dictionary<object, float> _threats = [];
        private CastInfo? _handled;
        private float _movingUntil;

        internal bool IsDodging(float now) => now < _movingUntil;

        internal void Reset()
        {
            _noticed.Clear();
            _handledMissiles.Clear();
            _threats.Clear();
            _handled = null;
            _movingUntil = 0;
        }

        internal void Observe(List<Champion> visible, float now)
        {
            foreach (var enemy in _noticed.Keys)
                if (!visible.Contains(enemy)) _noticed.Remove(enemy);
            foreach (var enemy in visible) _noticed.TryAdd(enemy, now);
        }

        internal bool Ready(Champion enemy, float now) => bot._skill.ReactionSeconds <= 0 ||
            (_noticed.TryGetValue(enemy, out float seen) && now >= seen + bot._skill.ReactionSeconds);

        private bool Noticed(object threat, float now)
        {
            if (_threats.Count > 64) _threats.Clear();
            _threats.TryAdd(threat, now);
            return now >= _threats[threat] + bot._skill.ReactionSeconds;
        }

        internal static Vector2? Sidestep(Vector2 start, Vector2 end, Vector2 position, float width, bool line)
        {
            var axis = end - start;
            if (axis.LengthSquared() < 1) return null;
            var nearest = line ? start + axis * Math.Clamp(Vector2.Dot(position - start, axis) / axis.LengthSquared(), 0f, 1f) : end;
            var away = position - nearest;
            if (away.LengthSquared() > width * width) return null;
            if (away.LengthSquared() < 1f) away = new(-axis.Y, axis.X);
            return nearest + Vector2.Normalize(away) * (width + 70f);
        }

        internal bool Dodge(List<Champion> visible, float now)
        {
            if (now < _movingUntil) return true;

            // 1. In-flight enemy line missiles (catches skillshots even if we didn't see the 0.25s cast windup).
            if (_handledMissiles.Count > 64) _handledMissiles.Clear();
            foreach (var obj in Game.ObjectManager.GetObjects().Values)
            {
                if (obj is not SpellLineMissile missile || missile.IsToRemove() || _handledMissiles.Contains(missile.NetId))
                    continue;
                var origin = missile.SpellOrigin;
                if (origin?.Caster is not Champion caster || caster.Team == bot.Owner.Team) continue;
                if (!origin.SpellData.Flags.HasFlag(SpellDataFlags.AffectEnemies)) continue;
                if (Vector2.Distance(missile.Position, bot.Owner.Position) > 1500f) continue;

                float width = Math.Clamp(origin.Data.LineWidth, 55f, 220f) + bot.Owner.CollisionRadius;
                if (Sidestep(missile.Position, missile.Destination, bot.Owner.Position, width, line: true) is not { } spot
                    || missile.CastInfo == _handled || !Noticed(missile.CastInfo, now))
                    continue;
                _handledMissiles.Add(missile.NetId);
                _handled = missile.CastInfo; // one chance per spell, not one for the cast and one for the missile
                if (TryExecuteDodge(spot, visible, now))
                {
                    bot.TraceEvent($"dodged {origin.SpellName} missile from {caster.Model}");
                    return true;
                }
            }

            // 2. Visible enemy spell wind-ups (catches area/location/direction spells before release).
            foreach (var enemy in visible)
            for (int slot = 0; slot < 4; slot++)
            {
                if (enemy.Spells[slot] is not { State: SpellState.CASTING, CurrentCastInfo: { } cast } spell
                    || cast == _handled || !Ready(enemy, now)) continue;
                var data = spell.SpellData;
                if (data.TargetingType is not (TargetingType.Direction or TargetingType.Area or TargetingType.Location)
                    || !data.Flags.HasFlag(SpellDataFlags.AffectEnemies)) continue;
                var start = enemy.Position;
                var end = cast.TargetPosition.ToVector2();
                bool line = data.TargetingType == TargetingType.Direction;
                if (line && Vector2.DistanceSquared(start, end) > 1)
                    end = start + Vector2.Normalize(end - start) * spell.CastRange;
                float width = Math.Clamp(data.CastRadius.ElementAtOrDefault(Math.Max(0, spell.Level - 1)), 55, 200)
                    + bot.Owner.CollisionRadius;
                if (Sidestep(start, end, bot.Owner.Position, width, line) is not { } spot || !Noticed(cast, now)) continue;
                _handled = cast;
                if (TryExecuteDodge(spot, visible, now))
                {
                    bot.TraceEvent($"dodged {spell.SpellName} cast from {enemy.Model}");
                    return true;
                }
                // It would be the last thing that hits us: Flash out of the way.
                if (AbilityDamage(enemy, spell, spell.Slot, bot.Owner) * 0.9f >= bot.Owner.Stats.CurrentHealth && spot != bot.Owner.Position
                    && bot._combat.FlashTo(bot._navigation.SafeWalkable(bot.Owner.Position + Vector2.Normalize(spot - bot.Owner.Position) * 400f), "lethal spell"))
                    return true;
            }
            return false;
        }

        private bool TryExecuteDodge(Vector2 spot, List<Champion> visible, float now)
        {
            // Deliberate playmaking gap: even expert bots occasionally miss a dodge, and bots focused on a
            // last-hit or mid-misstep are slightly more prone to eating a skillshot.
            float dodgeChance = bot._skill.Dodge;
            if (bot._farming.LastHitCommitted || bot._dance.IsMisstepping) dodgeChance -= 0.12f;
            if (bot._mechanics.NextSingle() >= Math.Clamp(dodgeChance, 0.25f, 0.88f)
                || !Game.Map.NavigationGrid.IsWalkable(spot, bot.Owner.PathfindingRadius)
                || bot.InEnemyTurretRange(spot, 100)
                || visible.Any(e => Vector2.Distance(spot, e.Position) < Math.Min(e.GetTotalAttackRange(),
                    Vector2.Distance(bot.Owner.Position, e.Position)))) return false;
            if (!bot.IssueMoveFine(spot)) return false;
            _movingUntil = now + .28f;
            bot.Doing("dodge visible spell");
            return true;
        }
    }
}
