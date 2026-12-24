using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using GameServerCore.Enums;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// BOT_CS_LOG=1: why a farming laner did not get an enemy minion that died near it. Every engine tick it notes, per
/// nearby minion, what was holding the bot back, so the answer comes from the seconds before the death. Read-only.
/// </summary>
public partial class GenericBot
{
    /// <summary>What the last <see cref="Farming.LaneFastTick"/> did; null when it was not called.</summary>
    private string? _csGate;
    private float _dodgedAt = float.MinValue;
    private BotCsTrace.Laner? _csLaner;
    private readonly Dictionary<LaneMinion, CsWatch> _csWatches = [];

    private const float CsHistory = 1.5f;

    private sealed class CsWatch
    {
        /// <summary>The swing in progress or in flight: health predicted at its impact, and when that was due.</summary>
        public (float Health, float Damage, float At)? Prediction;
        public readonly Queue<(float Time, string Gate, bool Armed)> Samples = [];
        public float FiredAt = float.MinValue, LandsAt;
        public bool WentForLastHit, Visible, Cancelled;
    }

    private void CsSample(float now)
    {
        if (Owner.BotRole == BotRole.Support || Owner.BotRole == BotRole.Jungle) return;
        _csLaner ??= BotCsTrace.Register(Owner, TraceName);
        float radius = Owner.GetTotalAttackRange() + 500f;
        foreach (var minion in LaneMinion.Manager)
        {
            if (minion.Team == Owner.Team || minion.Stats.IsDead || Vector2.Distance(Owner.Position, minion.Position) > radius) continue;
            if (!_csWatches.TryGetValue(minion, out var watch))
            {
                _csWatches[minion] = watch = new CsWatch();
                ApiEventManager.OnDeath.AddListener(this, minion, CsMinionDied, true);
                ApiEventManager.OnPreTakeDamage.AddListener(this, minion, CsMinionHit);
            }
            watch.Visible = minion.IsVisibleByTeam(Owner.Team);
            var (gate, armed) = CsGate(minion, now);
            watch.Samples.Enqueue((now, gate, armed));
            while (watch.Samples.Peek().Time < now - CsHistory) watch.Samples.Dequeue();

            var attack = Owner.AutoAttackSpell;
            bool swinging = attack is { State: SpellState.CASTING } && Owner.TargetUnit == minion;
            // A swing that stops well before the end of its wind-up never hits.
            if (!swinging && now < watch.FiredAt + Navigation.AttackWindup(Owner) - 0.05f) { watch.Cancelled = true; watch.Prediction = null; }
            if (swinging)
            {
                watch.Cancelled = false;
                if (now - attack!.CurrentCastTime > watch.FiredAt + 0.05f)
                {
                    float due = _navigation.RemainingHitTime(minion, attack.CurrentCastTime);
                    watch.Prediction = (_navigation.PredictHealth(minion, due, true, Owner), _navigation.MyAutoDamage(minion), now + due);
                }
                watch.FiredAt = now - attack.CurrentCastTime;
                float speed = Owner.IsMelee ? 0 : attack!.SpellData.MissileSpeed;
                watch.LandsAt = watch.FiredAt + Navigation.AttackWindup(Owner)
                    + (speed > 0 ? Vector2.Distance(Owner.Position, minion.Position) / speed : 0);
            }
            watch.WentForLastHit |= _farming.IsLastHitTarget(minion);
        }
    }

    /// <summary>The first thing, if any, that keeps the bot from hitting <paramref name="minion"/> right now.</summary>
    private (string Gate, bool Armed) CsGate(LaneMinion minion, float now)
    {
        int eta = Navigation.Ticks(_navigation.MyHitTime(minion));
        // The same test LaneFastTick uses to call a minion killable: our hit, started now, lands in its kill window.
        bool armed = _farming.KillableAt(minion, eta);
        return (Held(), armed);

        string Held()
        {
            if (Owner.ShopEnabled) return "BLOCKED_BY_GATE(shop)";
            if (_trading.Stance is LaneStance.Flee or LaneStance.AllIn) return $"UNSAFE({_trading.Stance})";
            if (_mode == Mode.Retreat) return "UNSAFE(retreat)";
            if (_trading.Danger > 0.75f) return "UNSAFE(danger)";
            if (Support.IsChampionRecalling(Owner)) return "BLOCKED_BY_GATE(recall)";
            if (now - _dodgedAt < 0.25f) return "BLOCKED_BY_GATE(dodge)";
            if (_csGate is null) return $"BLOCKED_BY_GATE(mode={_mode})"; // the fast tick did not run
            if (_csGate is "casting") return "BLOCKED_BY_GATE(casting)";
            float walk = _farming.LastHitReachBeyondRange();
            float distance = Vector2.Distance(Owner.Position, minion.Position);
            float reach = _navigation.MyAttackReach(minion);
            if (distance > reach + walk)
            {
                if (SteppingAside) return "BLOCKED_BY_GATE(sidestep)";
                if (_activity == "zone") return "BLOCKED_BY_GATE(zone)";
                if (_trading.Stance == LaneStance.Passive && distance <= reach + BotSettings.Current.LastHitWalk * 2f)
                    return "BLOCKED_BY_GATE(passive-range)";
                return "OUT_OF_POSITION";
            }
            if (_farming.Wave is not (WaveIntent.UnderTurret or WaveIntent.Siege)
                && InEnemyTurretRange(_farming.AttackSpotFor(minion), 60)) return "UNSAFE(turret)";
            if (_navigation.IsWindingUp || !_navigation.CanAttackNow && _navigation.MyAttackCooldown > 0.35f)
                return "ATTACK_ON_COOLDOWN";
            return _farming.Passed(minion) ?? "open";
        }
    }

    private void CsMinionHit(DamageData data)
    {
        if (data.Attacker != Owner || data.DamageSource != DamageSource.DAMAGE_SOURCE_ATTACK || data.Target is not LaneMinion minion
            || !_csWatches.TryGetValue(minion, out var watch) || watch.Prediction is not { } p) return;
        watch.Prediction = null;
        BotCsTrace.Impact(minion.Stats.CurrentHealth - p.Health, data.Damage - p.Damage, Game.Time.GameTime / 1000f - p.At);
    }

    private void CsMinionDied(DeathData data)
    {
        if (data.Unit is not LaneMinion minion || !_csWatches.Remove(minion, out var watch) || Owner.Stats.IsDead) return;
        float now = GameSeconds;
        if (watch.Prediction is { } pending && data.Killer != Owner) BotCsTrace.Outrun(pending.Health);
        float distance = Vector2.Distance(Owner.Position, minion.Position);
        if (distance > Owner.GetTotalAttackRange() + 250f) return;
        if (data.Killer == Owner)
        {
            _csLaner!.Got++;
            return;
        }
        if (!watch.Visible) return;

        string result, detail;
        var recent = watch.Samples.Where(s => s.Time >= now - CsHistory).ToList();
        var armed = recent.Where(s => s.Armed).ToList();
        if (_farming.MadeMistake(minion))
        {
            result = "INTENTIONAL";
            detail = $"deliberate last-hit mistake, fired {(watch.FiredAt >= now - CsHistory ? 1 : 0)}";
        }
        else if (watch.FiredAt >= now - CsHistory)
        {
            result = "MISTIMED";
            detail = $"{(watch.Cancelled ? "cancelled" : watch.LandsAt <= now ? "early" : "late")} fired {now - watch.FiredAt:0.00}s before death, hit due {watch.LandsAt - now:+0.00;-0.00}s lasthit {(watch.WentForLastHit ? 1 : 0)}";
        }
        else
        {
            // What held the bot back while the minion was killable; if it never was, just before it died.
            var pool = armed.Count > 0 ? armed : recent.Where(s => s.Time >= now - 0.3f).ToList();
            string gate = pool.Count > 0
                ? pool.GroupBy(s => s.Gate).OrderByDescending(g => g.Count()).First().Key
                : "unseen";
            result = gate switch
            {
                "open" => armed.Count == 0 ? "OTHER(no-window)" : "OTHER(open-not-fired)",
                "unseen" => "OTHER(unseen)",
                _ => gate
            };
            detail = $"armed {armed.Count}/{recent.Count} ticks gates [{string.Join(",", recent.GroupBy(s => s.Gate).Select(g => $"{g.Key}:{g.Count()}"))}]";
        }
        _csLaner!.Missed[result] = _csLaner.Missed.GetValueOrDefault(result) + 1;
        TraceEvent($"cs-miss netid {minion.NetId} {minion.Model} {result} {detail} dist {distance:0} killer {data.Killer?.Model ?? "-"}");
    }
}
