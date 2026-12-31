using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Enums;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// Shared tactical judgment model for Phase 3 & Phase 4:
/// - Multiplicative utility target selection with zero-veto &amp; stickiness [S3, S10, S18].
/// - Team-shared low-cost Threat Grid (~1 s update) [S5].
/// - Damage-type-aware spell damage fallback + CC-chaining guard [S18].
/// </summary>
internal sealed class BotThreatGrid
{
    public const float MapSize = 14800f;
    public const int Cells = 24;
    public const float CellSize = MapSize / Cells;
    private const float UpdateInterval = 1.0f;

    private readonly float[] _enemyThreat = new float[Cells * Cells];
    private readonly float[] _allySupport = new float[Cells * Cells];
    private readonly Dictionary<uint, (Vector2 Pos, float SeenAt)> _lastKnown = [];
    private float _nextUpdate;

    internal void Reset()
    {
        Array.Clear(_enemyThreat);
        Array.Clear(_allySupport);
        _lastKnown.Clear();
        _nextUpdate = 0f;
    }

    internal void EnsureFresh(TeamId team, float now)
    {
        if (now < _nextUpdate) return;
        _nextUpdate = now + UpdateInterval;
        Rebuild(team, now);
    }

    internal void Rebuild(TeamId team, float now)
    {
        Array.Clear(_enemyThreat);
        Array.Clear(_allySupport);

        foreach (var c in Game.ObjectManager.GetAllChampions())
        {
            if (c.Stats.IsDead)
            {
                _lastKnown.Remove(c.NetId);
                continue;
            }
            float hpWeight = Math.Clamp(c.Stats.CurrentHealth / Math.Max(1f, c.Stats.HealthPoints.Total), 0.25f, 1f);
            float levelWeight = 0.65f + 0.06f * c.Experience.Level;
            float power = hpWeight * levelWeight;

            if (c.Team == team)
            {
                Stamp(_allySupport, c.Position, c.GetTotalAttackRange() + 450f, power);
            }
            else if (c.IsVisibleByTeam(team))
            {
                _lastKnown[c.NetId] = (c.Position, now);
                Stamp(_enemyThreat, c.Position, c.GetTotalAttackRange() + 550f, power);
            }
            else if (_lastKnown.TryGetValue(c.NetId, out var seen))
            {
                // Fading threat from missing enemies: expands uncertainty radius, slowly decays over 25 s [S5].
                float age = Math.Max(0f, now - seen.SeenAt);
                if (age < 25f)
                {
                    float fade = 1f - age / 25f;
                    float spread = 600f + age * 140f;
                    Stamp(_enemyThreat, seen.Pos, spread, power * fade * 0.55f);
                }
            }
        }

        // Standing enemy turrets always project strong localized threat.
        foreach (var obj in Game.ObjectManager.GetObjects().Values)
        {
            if (obj is BaseTurret t && !t.Stats.IsDead)
            {
                float[] grid = t.Team == team ? _allySupport : _enemyThreat;
                Stamp(grid, t.Position, t.GetTotalAttackRange() + 200f, t.Team == team ? 1.5f : 2.2f);
            }
        }
    }

    internal float EnemyThreatAt(Vector2 pos) => Sample(_enemyThreat, pos);
    internal float AllySupportAt(Vector2 pos) => Sample(_allySupport, pos);
    internal float NetDangerAt(Vector2 pos) => Math.Clamp(EnemyThreatAt(pos) - AllySupportAt(pos) * 0.65f, 0f, 3f);

    /// <summary>Record a sighting directly (useful for tests or fog-of-war updates).</summary>
    internal void RecordSighting(uint netId, Vector2 pos, float now) => _lastKnown[netId] = (pos, now);

    /// <summary>Compact 12x12 ASCII debug dump of the team Threat Grid (top=North/Top lane, bottom=South/Bot lane).</summary>
    internal string FormatDebugGrid(Vector2? focus = null)
    {
        var sb = new System.Text.StringBuilder(200);
        int focusCx = focus is { } f ? Math.Clamp((int)(f.X / CellSize) / 2, 0, 11) : -1;
        int focusCy = focus is { } f2 ? Math.Clamp((int)(f2.Y / CellSize) / 2, 0, 11) : -1;
        for (int gy = 11; gy >= 0; gy--)
        {
            for (int gx = 0; gx < 12; gx++)
            {
                if (gx == focusCx && gy == focusCy)
                {
                    sb.Append('@');
                    continue;
                }
                float eMax = 0f, aMax = 0f;
                for (int dy = 0; dy < 2; dy++)
                {
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int idx = Index(gx * 2 + dx, gy * 2 + dy);
                        eMax = MathF.Max(eMax, _enemyThreat[idx]);
                        aMax = MathF.Max(aMax, _allySupport[idx]);
                    }
                }
                if (eMax >= 0.25f)
                    sb.Append((char)('0' + Math.Clamp((int)MathF.Ceiling(eMax * 3f), 1, 9)));
                else if (aMax >= 0.25f)
                    sb.Append('+');
                else
                    sb.Append('.');
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static int Index(int cx, int cy) => cy * Cells + cx;

    private static float Sample(float[] grid, Vector2 pos)
    {
        int cx = Math.Clamp((int)(pos.X / CellSize), 0, Cells - 1);
        int cy = Math.Clamp((int)(pos.Y / CellSize), 0, Cells - 1);
        return grid[Index(cx, cy)];
    }

    private static void Stamp(float[] grid, Vector2 center, float radius, float strength)
    {
        int minX = Math.Clamp((int)((center.X - radius) / CellSize), 0, Cells - 1);
        int maxX = Math.Clamp((int)((center.X + radius) / CellSize), 0, Cells - 1);
        int minY = Math.Clamp((int)((center.Y - radius) / CellSize), 0, Cells - 1);
        int maxY = Math.Clamp((int)((center.Y + radius) / CellSize), 0, Cells - 1);
        float r2 = Math.Max(1f, radius * radius);
        for (int cy = minY; cy <= maxY; cy++)
        {
            float py = (cy + 0.5f) * CellSize;
            for (int cx = minX; cx <= maxX; cx++)
            {
                float px = (cx + 0.5f) * CellSize;
                float dx = px - center.X;
                float dy = py - center.Y;
                float d2 = dx * dx + dy * dy;
                if (d2 <= r2)
                {
                    float falloff = 1f - MathF.Sqrt(d2 / r2);
                    grid[Index(cx, cy)] += strength * falloff;
                }
            }
        }
    }
}

public partial class GenericBot
{
    private static readonly BotThreatGrid _orderThreat = new();
    private static readonly BotThreatGrid _chaosThreat = new();

    internal BotThreatGrid ThreatGrid => Owner.Team == TeamId.TEAM_ORDER ? _orderThreat : _chaosThreat;

    /// <summary>Reset shared team threat grids at match start.</summary>
    internal static void ResetThreatGrids()
    {
        _orderThreat.Reset();
        _chaosThreat.Reset();
    }

    /// <summary>
    /// Multiplicative utility score for picking a target [S10, S18].
    /// Any hard veto (dead, unreachable, untargetable) returns 0 immediately.
    /// Carries penalize diving past frontline into high enemy threat.
    /// </summary>
    internal float ScoreTargetUnified(Champion target, Champion? stickyTarget, float maxChaseRange, bool underEnemyTurret)
    {
        if (target.Stats.IsDead || !target.IsTargetable || !target.IsVisibleByTeam(Owner.Team))
            return 0f;

        float dist = Math.Max(0f, Vector2.Distance(Owner.Position, target.Position) - Owner.CollisionRadius - target.CollisionRadius);
        if (dist > maxChaseRange)
            return 0f; // hard veto: out of reach

        float targetHp = Math.Clamp(HealthRatio(target), 0.01f, 1f);
        float canKill = Math.Clamp(1.15f - targetHp, 0.15f, 1.0f);
        float distanceScore = Math.Clamp(1f - dist / Math.Max(1f, maxChaseRange + 350f), 0.1f, 1.0f);

        // Threat: high-damage / fed targets are higher priority when safely reachable.
        float threat = Math.Clamp(0.45f + (target.Stats.AttackDamage.Total + target.Stats.AbilityPower.Total * 0.7f) / 300f, 0.45f, 1.0f);

        // Carries (ADC/Mid) strongly prefer the safest target rather than walking into enemy threat [S18].
        bool isBacklineCarry = Owner.BotRole is BotRole.Adc or BotRole.Mid;
        float posThreat = ThreatGrid.NetDangerAt(target.Position);
        float positionSafety = isBacklineCarry
            ? Math.Clamp(1f - posThreat * 0.30f, 0.15f, 1.0f)
            : Math.Clamp(1f - posThreat * 0.12f, 0.35f, 1.0f);

        if (underEnemyTurret && targetHp > 0.28f)
            positionSafety *= 0.25f;

        int alliesTargeting = Units(target.Position, 900f, enemies: false).OfType<Champion>()
            .Count(a => a.TargetUnit == target);
        float focusBonus = Math.Clamp(0.85f + alliesTargeting * 0.15f, 0.85f, 1.15f);

        float score = canKill * distanceScore * threat * positionSafety * focusBonus;
        // Somebody in a shooter's face comes before the front line behind him.
        if (target.TargetUnit == Owner && isBacklineCarry && dist < 350f)
            score *= 1.6f;
        if (stickyTarget == target)
            score *= 1.18f; // stickiness to avoid flickering targets [S3, S10]

        return score;
    }

    /// <summary>
    /// Avoids stacking HardCC onto an enemy that is already hard-CC'd with substantial time remaining [S18].
    /// </summary>
    internal static bool ShouldHoldHardCC(Spell spell, AttackableUnit target)
    {
        if (!SafeIntent(spell).HasFlag(BotIntent.HardCC))
            return false;
        if (target.Buffs is null)
            return false;
        foreach (var b in target.Buffs.All())
        {
            if (b.RemainingDuration > 0.35f && b.BuffType is BuffType.STUN or BuffType.KNOCKUP or BuffType.SUPPRESSION or BuffType.TAUNT or BuffType.CHARM or BuffType.FEAR or BuffType.SNARE)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Best-guess damage type for an unhinted spell based on attacker's AD vs AP scaling/stats.
    /// </summary>
    internal static DamageType InferDamageType(Champion attacker) =>
        attacker.Stats.AbilityPower.Total >= attacker.Stats.AttackDamage.Total * 0.65f
            ? DamageType.DAMAGE_TYPE_MAGICAL
            : DamageType.DAMAGE_TYPE_PHYSICAL;

    /// <summary>
    /// Returns true if the bot is within 1 level-up wave of hitting Level 2 or Level 6 (actual XP, not minion count).
    /// </summary>
    internal bool NearPowerSpikeLevel(int targetLevel)
    {
        var curve = Game.Map.MapData.ExpCurve;
        int idx = targetLevel - 1;
        return Owner.Experience.Level == idx && idx >= 0 && idx < curve.Count
            && curve[idx] - Owner.Experience.Exp <= 120f;
    }
}
