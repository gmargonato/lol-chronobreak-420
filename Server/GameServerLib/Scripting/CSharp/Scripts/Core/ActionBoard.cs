using System;
using System.Collections.Generic;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits;

namespace Chronobreak.GameServer.Scripting.CSharp;

internal enum BotAction { Protect, Help, Combat, Recall, Rotate, Support, Ward, Farm, Gank, Jungle, Walk, Order }
internal enum Interruption { Flexible, Commit, Urgent }

/// <summary>Priority bucket for Utility/Desire arbitration [S3]. Higher buckets always outrank lower buckets.</summary>
internal enum ActionBucket
{
    Default = 0,
    Opportunity = 1,
    Committed = 2,
    Urgent = 3,
}

internal readonly record struct Proposal(BotAction Action, float Score, string Reason,
    AttackableUnit? Target = null, Vector2? Point = null, Interruption Rule = Interruption.Flexible,
    ActionBucket? BucketOverride = null)
{
    internal ActionBucket Bucket => BucketOverride ?? (Rule == Interruption.Urgent ? ActionBucket.Urgent
        : Rule == Interruption.Commit ? ActionBucket.Committed
        : Action is BotAction.Farm or BotAction.Walk or BotAction.Ward ? ActionBucket.Default
        : ActionBucket.Opportunity);

    /// <summary>Normalized 0..1 desire score inside this bucket (clamped from legacy 0..100 constants when needed).</summary>
    internal float Desire => Score > 1f ? Math.Clamp(Score / 100f, 0f, 1f) : Math.Clamp(Score, 0f, 1f);
}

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

    private float Score(Proposal p) => p.Desire +
        (p.Rule == Interruption.Commit && _now < _until && _last is { } old
         && p.Action == old.Action && p.Target == old.Target && p.Point == old.Point
            ? Math.Clamp(BotSettings.Current.SwitchMargin / 100f, 0.04f, 0.15f) : 0f);

    internal bool Next(out Proposal best)
    {
        best = default;
        if (_options.Count == 0) return false;
        int index = 0;
        for (int i = 1; i < _options.Count; i++)
        {
            var candidate = _options[i];
            var current = _options[index];
            if (candidate.Bucket != current.Bucket
                ? candidate.Bucket > current.Bucket
                : Score(candidate) > Score(current))
            {
                index = i;
            }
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
