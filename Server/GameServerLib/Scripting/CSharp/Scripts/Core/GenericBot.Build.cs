using System;
using System.Collections.Generic;
using System.Linq;
using GameServerCore.Enums;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// Adaptive defensive itemization (Slices 1 + 2):
/// swaps Ninja Tabi (3047) &lt;-&gt; Mercury's Treads (3111), reorders MR vs. Armor slots,
/// and performs extreme-skew swaps (3065 -&gt; 3075 vs. 4-5 AD; 3143 -&gt; 3102 vs. 4-5 AP)
/// using only public loading-screen roster data and currently visible enemy stats.
/// Never touches items already owned or already started with recipe components.
/// </summary>
public partial class GenericBot
{
    private const int NinjaTabi = 3047;
    private const int MercTreads = 3111;
    private const int SpiritVisage = 3065;
    private const int Thornmail = 3075;
    private const int RanduinsOmen = 3143;
    private const int BansheesVeil = 3102;
    private const int BootsOfSpeed = 1001;

    private static readonly HashSet<int> _armorItems = [3110, 3143, 3068, 3075];
    private static readonly HashSet<int> _mrItems = [3190, 3065, 3102];

    private float _nextAdaptCheck;
    private string _lastAdaptSummary = "";

    private void RefreshAdaptiveBuild(float now)
    {
        if (_buildOrder is null || now < _nextAdaptCheck)
        {
            return;
        }
        _nextAdaptCheck = now + 20f;

        var enemies = Game.ObjectManager.GetAllChampions()
            .Where(c => c.Team != Owner.Team)
            .ToList();
        if (enemies.Count == 0)
        {
            return;
        }

        var (apShare, hardCc) = EvaluateEnemyThreat(enemies, Owner.Team);
        var (adapted, changes) = AdaptBuildOrder(_buildOrder, apShare, hardCc, IsItemLockedForAdapt);
        _buildOrder = adapted;

        if (changes.Count > 0)
        {
            string summary = $"ap={apShare:0.00} cc={hardCc} -> {string.Join(", ", changes)}";
            if (summary != _lastAdaptSummary)
            {
                _lastAdaptSummary = summary;
                TraceEvent($"build adapted: {summary}");
            }
        }
    }

    private bool IsItemLockedForAdapt(int itemId)
    {
        if (OwnsOrBuiltInto(itemId))
        {
            return true;
        }
        // Tier-2 defensive boots both build from Boots of Speed (1001), so only lock boots once completed.
        if (itemId is NinjaTabi or MercTreads)
        {
            return OwnsOrBuiltInto(NinjaTabi) || OwnsOrBuiltInto(MercTreads);
        }
        var parts = ContentManager.GetItemData(itemId)?.Recipe?.Items;
        if (parts is null)
        {
            return false;
        }
        foreach (var part in parts)
        {
            if (part is not null && part.Id != itemId && part.Id != BootsOfSpeed && Owner.ItemInventory.HasItem(part.Id))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Computes enemy magic-damage share (0..1) and HardCC champion count using public roster tags,
    /// blending in live stats only for enemies currently visible to <paramref name="allyTeam"/>.
    /// </summary>
    internal static (float ApShare, int HardCcCount) EvaluateEnemyThreat(IReadOnlyList<Champion> enemies, TeamId allyTeam)
    {
        if (enemies.Count == 0)
        {
            return (0.5f, 0);
        }

        float totalAp = 0f;
        int hardCcCount = 0;

        foreach (var enemy in enemies)
        {
            var (roles, tags) = Jungle.ReadChampionRoles(enemy.Model);
            bool isMage = roles.Contains("MAGE") || tags.Contains("mage");
            bool isAdCarryOrBruiser = roles.Contains("MARKSMAN") || tags.Contains("marksman")
                || roles.Contains("FIGHTER") || tags.Contains("fighter")
                || roles.Contains("ASSASSIN") || tags.Contains("assassin");

            float apWeight = isMage && !isAdCarryOrBruiser ? 0.90f
                : isAdCarryOrBruiser && !isMage ? 0.15f
                : 0.45f;

            // Fair play: only blend live AP/AD stats when the enemy is visible and has bought real items.
            if (enemy.IsVisibleByTeam(allyTeam)
                && enemy.ItemInventory.GetItems().Any(i => i.ItemData.Id != 3340 && i.ItemData.TotalPrice >= 1200))
            {
                float liveAp = InferDamageType(enemy) == DamageType.DAMAGE_TYPE_MAGICAL ? 0.90f : 0.15f;
                apWeight = apWeight * 0.5f + liveAp * 0.5f;
            }

            totalAp += apWeight;

            bool hasHardCc = false;
            for (int slot = 0; slot < 4; slot++)
            {
                var spell = enemy.Spells[slot];
                if (spell is not null && SafeIntent(spell).HasFlag(BotIntent.HardCC))
                {
                    hasHardCc = true;
                    break;
                }
            }
            if (hasHardCc)
            {
                hardCcCount++;
            }
        }

        return (totalAp / enemies.Count, hardCcCount);
    }

    /// <summary>
    /// Pure adaptation pass over a build order (safe to call from deterministic T0 tests).
    /// Swaps defensive boots, applies extreme-skew swaps, and reorders unlocked Armor/MR slots.
    /// </summary>
    internal static (List<int> Order, List<string> Changes) AdaptBuildOrder(
        IReadOnlyList<int> baseOrder,
        float apShare,
        int hardCcCount,
        Func<int, bool> isLocked)
    {
        var result = new List<int>(baseOrder);
        var changes = new List<string>();

        // 1. Defensive boots swap: 3047 Ninja Tabi <-> 3111 Mercury's Treads (never touches Sorcs/Ionians/Mobis/Zerkers).
        int bootIdx = result.FindIndex(id => id is NinjaTabi or MercTreads);
        if (bootIdx >= 0 && !isLocked(result[bootIdx]))
        {
            int targetBoot = (apShare >= 0.55f || hardCcCount >= 3) ? MercTreads : NinjaTabi;
            if (result[bootIdx] != targetBoot)
            {
                changes.Add($"boots {result[bootIdx]}->{targetBoot}");
                result[bootIdx] = targetBoot;
            }
        }

        // 2. Extreme-skew swaps for redundant off-stat tank slots (only if target item isn't already in the build).
        if (apShare < 0.20f && !result.Contains(Thornmail))
        {
            int mrIdx = result.IndexOf(SpiritVisage);
            if (mrIdx >= 0 && !isLocked(SpiritVisage))
            {
                result[mrIdx] = Thornmail;
                changes.Add($"swap {SpiritVisage}->{Thornmail}");
            }
        }
        else if (apShare > 0.70f && !result.Contains(BansheesVeil))
        {
            int armorIdx = result.IndexOf(RanduinsOmen);
            if (armorIdx >= 0 && !isLocked(RanduinsOmen))
            {
                result[armorIdx] = BansheesVeil;
                changes.Add($"swap {RanduinsOmen}->{BansheesVeil}");
            }
        }

        // 3. Reorder unlocked Armor vs. MR slots while keeping core items & locked/started items anchored.
        bool mrFirst = apShare >= 0.55f;
        bool armorFirst = apShare <= 0.35f;
        if (mrFirst || armorFirst)
        {
            var flexIndices = new List<int>();
            var flexItems = new List<int>();
            for (int i = 0; i < result.Count; i++)
            {
                int id = result[i];
                if ((_armorItems.Contains(id) || _mrItems.Contains(id)) && !isLocked(id))
                {
                    flexIndices.Add(i);
                    flexItems.Add(id);
                }
            }
            if (flexIndices.Count >= 2)
            {
                var sorted = flexItems
                    .OrderBy(id => mrFirst
                        ? (_mrItems.Contains(id) ? 0 : 1)
                        : (_armorItems.Contains(id) ? 0 : 1))
                    .ToList();
                if (!sorted.SequenceEqual(flexItems))
                {
                    for (int k = 0; k < flexIndices.Count; k++)
                    {
                        result[flexIndices[k]] = sorted[k];
                    }
                    changes.Add(mrFirst ? "MR-first" : "Armor-first");
                }
            }
        }

        return (result, changes);
    }
}
