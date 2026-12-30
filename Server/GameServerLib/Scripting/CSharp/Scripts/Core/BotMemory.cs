using System;
using GameServerCore.Enums;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>Owned by one bot for one match. Death ends the damage window, not observed history.</summary>
internal sealed class BotMemory
{
    private readonly Queue<(float Time, float Health)> _health = new();
    internal readonly Dictionary<Champion, (Vector2 Pos, float Time)> Sightings = [];

    private readonly record struct Evidence(Vector2 Position, float At, float Strength)
    {
        internal float Confidence(float now, float lifetime) =>
            Strength * Math.Clamp(1f - (now - At) / lifetime, 0, 1);
    }

    private sealed class Opponent
    {
        internal bool Continuous, Attacking, Ganking;
        internal SpellState[] States = new SpellState[6];
        internal Evidence Pressure, Approach;
        internal float VisibleSince;
    }

    private readonly Dictionary<Champion, Opponent> _opponents = [];
    private readonly Dictionary<(Champion, int), (float At, float Duration)> _casts = [];

    internal void Observe(Champion owner, Champion enemy, float now)
    {
        if (enemy.Team == owner.Team) return;
        if (!enemy.IsVisibleByTeam(owner.Team) || enemy.Stats.IsDead)
        {
            if (_opponents.TryGetValue(enemy, out var lost)) lost.Continuous = false;
            return;
        }

        if (!_opponents.TryGetValue(enemy, out var history)) _opponents.Add(enemy, history = new());
        bool continuous = history.Continuous && Sightings.TryGetValue(enemy, out var previous)
            && now - previous.Time <= 1.1f;
        if (!continuous) history.VisibleSince = now;
        Sightings[enemy] = (enemy.Position, now);
        bool attacking = enemy.TargetUnit == owner;
        bool gank = (enemy.BotRole == BotRole.Jungle || GenericBot.HasSmite(enemy))
            && Vector2.Distance(owner.Position, enemy.Position) < 1400f
            && (attacking || enemy.TargetUnit is Champion ally && ally.Team == owner.Team);
        // Count distinct engagements, never frames or a brief brush flicker.
        if (attacking && (!continuous || !history.Attacking) && (history.Pressure.Strength == 0 || now - history.Pressure.At >= 5))
            history.Pressure = new(enemy.Position, now, Math.Min(1, history.Pressure.Confidence(now, 90) + .35f));
        if (gank && (!continuous || !history.Ganking) && (history.Approach.Strength == 0 || now - history.Approach.At >= 20))
        {
            float prior = Vector2.Distance(history.Approach.Position, enemy.Position) < 1800
                ? history.Approach.Confidence(now, 180) : 0;
            history.Approach = new(enemy.Position, now, Math.Min(1, prior + .45f));
        }
        history.Attacking = attacking;
        history.Ganking = gank;
        history.Continuous = true;

        for (int i = 0; i < 6; i++)
        {
            int slot = i < 4 ? i : (int)SpellSlotType.SummonerSpellSlots + i - 4;
            if (enemy.Spells[slot] is not { } spell) continue;
            // A cooldown first seen on reappearance is not evidence that a cast just happened.
            if (continuous && history.States[i] == SpellState.READY && spell.State != SpellState.READY)
                _casts[(enemy, slot)] = (now, spell.CurrentCooldown > 0 ? spell.CurrentCooldown : i < 4 ? 10f : 180f);
            if (spell.State == SpellState.READY) _casts.Remove((enemy, slot));
            history.States[i] = spell.State;
        }
    }

    /// <summary>Seconds this enemy has been in sight without a break (0: not in sight).</summary>
    internal float VisibleFor(Champion enemy, float now) =>
        _opponents.TryGetValue(enemy, out var history) && history.Continuous ? now - history.VisibleSince : 0f;

    internal float ApproachRisk(Vector2 spot, float now)
    {
        float risk = 0;
        foreach (var history in _opponents.Values)
            if (Vector2.Distance(spot, history.Approach.Position) <= 1800)
                risk = Math.Max(risk, history.Approach.Confidence(now, 180));
        return risk;
    }

    internal float Pressure(Champion enemy, float now) => _opponents.TryGetValue(enemy, out var history)
        ? history.Pressure.Confidence(now, 90) : 0;

    internal float CastConfidence(Champion enemy, int slot, float now) =>
        _casts.TryGetValue((enemy, slot), out var cast)
            ? Math.Clamp(1f - (now - cast.At) / cast.Duration, 0, 1) : 0;

    internal bool RecentCast(Champion enemy, int slot, float now, float window) =>
        _casts.TryGetValue((enemy, slot), out var cast) && now - cast.At <= window;

    internal void OnDeath()
    {
        _health.Clear();
        foreach (var history in _opponents.Values) history.Continuous = false;
    }

    internal void RecordHealth(float now, float health)
    {
        _health.Enqueue((now, health));
        while (_health.TryPeek(out var entry) && now - entry.Time > 3f) _health.Dequeue();
    }

    internal float Damage(float now, float window, float current, float maximum)
    {
        float peak = _health.Where(h => now - h.Time <= window).Select(h => h.Health).DefaultIfEmpty(current).Max();
        return Math.Max(0, peak - current) / Math.Max(1, maximum);
    }
}
