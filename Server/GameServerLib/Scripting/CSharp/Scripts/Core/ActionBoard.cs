using System;
using System.Collections.Generic;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits;

namespace Chronobreak.GameServer.Scripting.CSharp;

internal enum BotAction { Protect, Help, Combat, Recall, Rotate, Support, Ward, Farm, Gank, Jungle, Walk }
internal enum Interruption { Flexible, Commit, Urgent }

internal readonly record struct Proposal(BotAction Action, float Score, string Reason,
    AttackableUnit? Target = null, Vector2? Point = null, Interruption Rule = Interruption.Flexible);

/// <summary>Rank only legal actions. Keep a small bounded preference for the same target.
/// A failed execution (no legal cast, no ward cells, etc.) declines the offer for this tick.</summary>
internal sealed class ActionBoard
{
    private readonly List<Proposal> _options = new(10);
    private Proposal? _last;
    private float _until, _now;

    internal void Reset()
    {
        _last = null;
        _options.Clear();
    }

    internal void Begin(float now)
    {
        _options.Clear();
        _now = now;
    }

    internal void Offer(Proposal proposal) => _options.Add(proposal);

    private float Score(Proposal p) => p.Score +
        (p.Rule == Interruption.Commit && _now < _until && _last is { } old
         && p.Action == old.Action && p.Target == old.Target && p.Point == old.Point
            ? BotSettings.Current.SwitchMargin : 0);

    internal bool Next(out Proposal best)
    {
        best = default;
        if (_options.Count == 0) return false;
        int index = 0;
        for (int i = 1; i < _options.Count; i++)
        {
            var candidate = _options[i];
            var current = _options[index];
            bool urgent = candidate.Rule == Interruption.Urgent;
            if (urgent != (current.Rule == Interruption.Urgent) ? urgent : Score(candidate) > Score(current))
                index = i;
        }
        best = _options[index];
        _options.RemoveAt(index);
        return true;
    }

    internal void Accept(Proposal action, Action<Proposal, string>? trace)
    {
        if (_last is not { } last || action.Action != last.Action || action.Target != last.Target || action.Point != last.Point)
            _until = _now + BotSettings.Current.CommitmentSeconds;
        _last = action;
        if (trace != null)
        {
            trace(action, "selected");
            foreach (var other in _options) trace(other, "lower priority");
        }
        _options.Clear();
    }
}
