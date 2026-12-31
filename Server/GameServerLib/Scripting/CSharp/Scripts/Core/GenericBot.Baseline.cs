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

/// <summary>
/// The role-agnostic layer: things any player does without thinking about their job. Get around whoever is in the way,
/// walk down the lane instead of through the jungle, drink a potion, know what an item costs, and know what a spell
/// does and how far it reaches.
/// </summary>
public partial class GenericBot
{
    #region Spells

    /// <summary>True if one of our abilities is winding up (a new order now would cancel or be delayed by it).</summary>
    private bool IsCasting
    {
        get
        {
            for (int slot = 0; slot < 4; slot++)
            {
                if (Owner.Spells[slot]?.State == SpellState.CASTING) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// How far a spell really reaches. Many scripts carry a huge CastRange so that the click is never refused and keep the
    /// real reach in CastRangeDisplayOverride (Draven's E: 10000 and 1050).
    /// </summary>
    internal static float SpellReach(Spell spell)
    {
        if (Hints(spell) is { BotRange: > 0f } hints)
        {
            return hints.BotRange;
        }
        // An aimed attack reaches as far as what it launches, which is often not what its own data says.
        var shot = Hints(spell)?.BotShot;
        if (Aimed(spell.SpellData.TargetingType) && (shot is not null || MissileOf(spell, shot) is not null)
            && ProfileOf(spell) is { } profile)
        {
            return profile.Range;
        }
        return DataReach(spell);
    }

    /// <summary>What the champion's script tells bots about this ability, if anything.</summary>
    internal static IBotSpellHints? Hints(Spell spell) => spell.Script as IBotSpellHints;

    private static readonly HashSet<string> _loggedHintErrors = new(StringComparer.Ordinal);

    private static void LogHintErrorOnce(Spell spell, string member, Exception ex)
    {
        string key = $"{spell.Script?.GetType().FullName ?? spell.SpellName}.{member}";
        if (_loggedHintErrors.Add(key))
        {
            _logger.Warn($"Bot hint {key} threw {ex.GetType().Name}: {ex.Message} (falling back to generic behavior; suppressed for rest of session).");
        }
    }

    internal static BotIntent SafeIntent(Spell spell)
    {
        if (Hints(spell) is { } hints)
        {
            try
            {
                var explicitIntent = hints.BotIntent;
                if (explicitIntent != BotIntent.None) return explicitIntent;
            }
            catch (Exception ex)
            {
                LogHintErrorOnce(spell, nameof(IBotSpellHints.BotIntent), ex);
                return BotIntent.None;
            }
        }
        return InferIntent(spell);
    }

    /// <summary>
    /// Infers obvious intent tags from spell data + BotShot when a spell has no explicit <see cref="IBotSpellHints.BotIntent"/>.
    /// Explicit tags always win.
    /// </summary>
    internal static BotIntent InferIntent(Spell spell)
    {
        var data = spell.SpellData;
        BotIntent inferred = BotIntent.None;

        var hints = Hints(spell);
        BotShot? shot = null;
        bool? helpsHint = null;
        try
        {
            shot = hints?.BotShot;
            helpsHint = hints?.BotHelpsAllies;
        }
        catch (Exception ex)
        {
            LogHintErrorOnce(spell, "InferIntent", ex);
        }

        if (HelpsAllies(data, helpsHint))
        {
            inferred |= BotIntent.Shield | BotIntent.Heal;
        }
        if (shot is { Shape: BotShape.Dash })
        {
            inferred |= BotIntent.GapClose;
        }
        var flags = EffectiveFlags(spell);
        if (!inferred.HasFlag(BotIntent.Shield) && flags.HasFlag(SpellDataFlags.AffectEnemies)
            && data.TargetingType is TargetingType.Area or TargetingType.Direction or TargetingType.Cone or TargetingType.Location)
        {
            inferred |= BotIntent.Poke;
            if (flags.HasFlag(SpellDataFlags.AffectMinions))
                inferred |= BotIntent.WaveClear;
        }
        string n = spell.SpellName;
        if (flags.HasFlag(SpellDataFlags.AffectEnemies))
        {
            if (n.Contains("stun", StringComparison.OrdinalIgnoreCase)
                || n.Contains("dazzle", StringComparison.OrdinalIgnoreCase)
                || n.Contains("root", StringComparison.OrdinalIgnoreCase)
                || n.Contains("bind", StringComparison.OrdinalIgnoreCase)
                || n.Contains("snare", StringComparison.OrdinalIgnoreCase)
                || n.Contains("taunt", StringComparison.OrdinalIgnoreCase)
                || n.Contains("charm", StringComparison.OrdinalIgnoreCase)
                || n.Contains("fear", StringComparison.OrdinalIgnoreCase)
                || n.Contains("knockup", StringComparison.OrdinalIgnoreCase)
                || n.Contains("suppress", StringComparison.OrdinalIgnoreCase))
            {
                inferred |= BotIntent.HardCC;
            }
            else if (n.Contains("slow", StringComparison.OrdinalIgnoreCase)
                || n.Contains("silence", StringComparison.OrdinalIgnoreCase))
            {
                inferred |= BotIntent.SoftCC;
            }
        }
        return inferred;
    }

    internal static ChampionKit SafeChampionKit(Champion owner)
    {
        var baseKit = ChampionKit.For(owner.Model);
        if (owner.CharScript is not IBotChampionGuide guide) return baseKit;
        try
        {
            var style = baseKit.Style;
            if (!string.IsNullOrWhiteSpace(guide.BotCombatStyle)
                && Enum.TryParse<CombatStyle>(guide.BotCombatStyle, ignoreCase: true, out var parsed))
            {
                style = parsed;
            }
            int[] offense = guide.BotOffenseOrder is { Length: > 0 } off ? off : baseKit.Offense;
            int[] training = guide.BotSkillOrder is { Length: > 0 } tr ? tr : baseKit.Training;
            float reserve = guide.BotManaReserve >= 0f ? guide.BotManaReserve : baseKit.Reserve;
            int spike = guide.BotSpikeLevel > 0 ? guide.BotSpikeLevel : baseKit.SpikeLevel;
            float escapeHp = guide.BotEscapeHealth >= 0f ? guide.BotEscapeHealth : baseKit.EscapeHealth;
            return new ChampionKit(style, offense, training, reserve, spike, escapeHp);
        }
        catch (Exception ex)
        {
            string key = $"{owner.CharScript.GetType().FullName}.IBotChampionGuide";
            if (_loggedHintErrors.Add(key))
            {
                _logger.Warn($"Bot guide {key} threw {ex.GetType().Name}: {ex.Message} (falling back to ChampionKit defaults).");
            }
            return baseKit;
        }
    }

    internal static Vector2? SafeDesiredStep(Champion owner, AttackableUnit? target)
    {
        if (owner.CharScript is not IBotChampionGuide guide) return null;
        try
        {
            return guide.BotDesiredStep(target);
        }
        catch (Exception ex)
        {
            string key = $"{owner.CharScript.GetType().FullName}.{nameof(IBotChampionGuide.BotDesiredStep)}";
            if (_loggedHintErrors.Add(key))
            {
                _logger.Warn($"Bot guide {key} threw {ex.GetType().Name}: {ex.Message} (suppressed for rest of session).");
            }
            return null;
        }
    }

    internal static bool? SafeWantsCast(Spell spell, AttackableUnit target)
    {
        if (Hints(spell) is not { } hints) return null;
        try { return hints.BotWantsCast(target); }
        catch (Exception ex) { LogHintErrorOnce(spell, nameof(IBotSpellHints.BotWantsCast), ex); return null; }
    }

    internal static bool? SafeWantsRecast(Spell spell, AttackableUnit? target)
    {
        if (Hints(spell) is not { } hints) return null;
        try { return hints.BotWantsRecast(target); }
        catch (Exception ex) { LogHintErrorOnce(spell, nameof(IBotSpellHints.BotWantsRecast), ex); return null; }
    }

    internal static float? SafeDamage(Spell spell, AttackableUnit target)
    {
        if (Hints(spell) is not { } hints) return null;
        try { return hints.BotDamage(target); }
        catch (Exception ex) { LogHintErrorOnce(spell, nameof(IBotSpellHints.BotDamage), ex); return null; }
    }

    internal static bool SafeUsesRecast(Spell spell)
    {
        if (Hints(spell) is not { } hints) return true;
        try { return hints.BotUsesRecast && !hints.BotIntent.HasFlag(BotIntent.Stance); }
        catch (Exception ex) { LogHintErrorOnce(spell, nameof(IBotSpellHints.BotUsesRecast), ex); return true; }
    }

    /// <summary>Whether the spell is meant for enemies (false for a buff such as Nunu's Blood Boil).</summary>
    internal static bool Harms(Spell spell) => EffectiveFlags(spell).HasFlag(SpellDataFlags.AffectEnemies);

    /// <summary>Whether a pointed or aimed spell can hurt an enemy champion.</summary>
    internal static bool HarmsChampions(Spell spell) => Harms(spell)
        && EffectiveFlags(spell).HasFlag(SpellDataFlags.AffectHeroes)
        && spell.SpellData.TargetingType != TargetingType.Self;

    #endregion

    #region Potions

    private const int HealthPotion = 2003;
    private float _nextPotion;

    /// <summary>Drinks a health potion once enough health is missing for all of it to count.</summary>
    private void DrinkPotion(float now)
    {
        if (now < _nextPotion || Owner.ShopEnabled || HealthRatio(Owner) > 0.65f
            || Owner.Stats.HealthPoints.Total - Owner.Stats.CurrentHealth < 170f
            || Support.IsChampionRecalling(Owner) || IsCasting || _navigation.IsWindingUp
            || Owner.ItemInventory?.HasItem(HealthPotion) != true)
        {
            return;
        }
        _nextPotion = now + 1f;
        if (TestUnitAICanUseItem(HealthPotion) && IssueUseItemOrder(HealthPotion))
        {
            _nextPotion = now + 15.5f; // one at a time
            TraceEvent($"drank a potion at {HealthRatio(Owner):P0} health");
        }
    }

    #endregion

    #region Shopping plan

    /// <summary>Game time of the last visit to the shop.</summary>
    private float _lastShopVisit;

    /// <summary>What the bot still has to pay for an item, counting the components it already carries.</summary>
    private float CostToComplete(int itemId)
    {
        var data = ContentManager.GetItemData(itemId);
        if (data is null) return float.MaxValue;
        return data.TotalPrice - (data.Recipe?.Items is { } parts
            ? Owner.ItemInventory.GetAvailableItems(parts).Sum(i => i.ItemData.TotalPrice) : 0);
    }

    /// <summary>The most expensive thing toward <paramref name="itemId"/> that <paramref name="gold"/> can buy (0: nothing).</summary>
    private float BestPurchase(int itemId, float gold, int depth = 0)
    {
        float cost = CostToComplete(itemId);
        if (cost <= gold) return cost;
        var parts = ContentManager.GetItemData(itemId)?.Recipe?.Items;
        if (parts is null || depth > 4) return 0;
        return parts.Where(p => p is not null && !Owner.ItemInventory.HasItem(p.Id))
            .Select(p => BestPurchase(p.Id, gold, depth + 1)).DefaultIfEmpty(0).Max();
    }

    private static bool IsConsumable(int itemId) => ContentManager.GetItemData(itemId)?.Consumed == true;

    /// <summary>The next item of the build the bot does not have yet (potions and wards never justify a trip).</summary>
    private int? NextBuildItem()
    {
        _buildOrder ??= LoadBuildOrder();
        foreach (int itemId in _buildOrder)
        {
            if (ContentManager.GetItemData(itemId) is not null && !IsConsumable(itemId) && !OwnsOrBuiltInto(itemId))
                return itemId;
        }
        return null;
    }

    /// <summary>
    /// Whether going shopping is worth leaving the lane: enough gold for a real step of the build, something that gold can
    /// actually buy, and not straight after the last visit.
    /// </summary>
    private bool WorthShopping(float now)
    {
        if (now - _lastShopVisit < 100f || NextBuildItem() is not { } next) return false;
        float gold = Owner.GoldOwner.Gold;
        float least = Owner.BotRole == BotRole.Support ? 600f : 900f;
        return gold >= Math.Clamp(CostToComplete(next), least, 1500f) && BestPurchase(next, gold) >= least * 0.4f;
    }

    /// <summary>So close to the fountain that walking there is about as fast as the 8 second recall.</summary>
    private const float WalkHomeRange = 4200f;

    private bool CloseToHome => Vector2.Distance(Owner.Position, Owner.GetSpawnPosition()) < WalkHomeRange;

    #endregion

    internal sealed partial class Navigation
    {
        #region Travel along the lane

        /// <summary>
        /// Where to walk next to reach <paramref name="destination"/> on our lane: a point further along the lane. The
        /// shortest path from base (or across the bend of a side lane) runs through the jungle, where no laner should be.
        /// </summary>
        internal Vector2 AlongLane(Vector2 destination)
        {
            if (bot._lane is not { } lane || lane.Path is null || Vector2.Distance(bot.Owner.Position, destination) < 1500f
                || OffLane(lane, destination) > 1200f)
            {
                return destination;
            }
            float goal = ProgressOn(lane, destination);
            float gap = goal - lane.MyProgress;
            return Math.Abs(gap) <= 1300f ? destination : SafeWalkable(PointAt(lane, lane.MyProgress + Math.Sign(gap) * 1300f));
        }

        internal bool TravelLane(Vector2 destination) => bot.IssueMoveToPositionOrder(AlongLane(destination));

        #endregion

        #region Getting unstuck

        private Vector2 _watchPos;
        private float _watchAt, _blockedFor, _lastSidestep = -10f;
        private int _sidestepSide = 1;

        /// <summary>Seconds spent trying to walk without getting anywhere, and how often the bot stepped around something.</summary>
        internal float BlockedSeconds { get; private set; }
        internal int Sidesteps { get; private set; }

        /// <summary>
        /// Units push each other apart about as fast as they walk, so two champions (or a champion and a minion line) that
        /// meet head-on stop dead and repeating the order never helps. When walking gets us nowhere, step around.
        /// </summary>
        internal void WatchProgress(float now)
        {
            float elapsed = now - _watchAt;
            if (elapsed is >= 0 and < 0.2f) return;
            Vector2 pos = bot.Owner.Position;
            float moved = Vector2.Distance(pos, _watchPos);
            _watchAt = now;
            _watchPos = pos;
            bool walking = elapsed is > 0 and < 0.5f && !IsWindingUp && !bot.IsCasting && bot.Owner.CanMove() && !bot.Owner.IsPathEnded()
                && bot.Owner.MoveOrder is OrderType.MoveTo or OrderType.AttackTo or OrderType.AttackMove
                && Vector2.Distance(pos, bot.Owner.Waypoints[^1]) > 60f;
            if (!walking || moved > bot.Owner.Stats.MoveSpeed.Total * elapsed * 0.4f)
            {
                _blockedFor = 0;
                return;
            }
            _blockedFor += elapsed;
            BlockedSeconds += elapsed;
            if (_blockedFor >= 0.4f) Sidestep(pos, now);
        }

        private void Sidestep(Vector2 pos, float now)
        {
            Vector2 heading = bot.Owner.CurrentWaypoint - pos;
            if (heading.LengthSquared() < 1f) return;
            heading = Vector2.Normalize(heading);
            var near = Game.ObjectManager.GetUnitsInRange(pos, 350f, true).Where(u => u != bot.Owner && !bot.Owner.PassesThrough(u)).ToList();
            var blocker = near.Where(u => Vector2.Dot(u.Position - pos, heading) > 0
                    && Vector2.Distance(u.Position, pos) < u.CollisionRadius + bot.Owner.CollisionRadius + 50f)
                .MinBy(u => Vector2.DistanceSquared(u.Position, pos));
            // Nobody in the way: more likely small steps back and forth. Give it longer before calling it stuck.
            if (blocker is null && _blockedFor < 1f) return;

            // Go round on the open side. Dead ahead, everyone keeps right, so two bots facing each other both get by.
            // If the last sidestep did not help, try the other side.
            int side = -1;
            if (blocker is not null)
            {
                Vector2 to = blocker.Position - pos;
                float cross = heading.X * to.Y - heading.Y * to.X;
                side = cross < -0.25f * to.Length() ? 1 : -1;
            }
            if (now - _lastSidestep < 1.5f) side = -_sidestepSide;
            _sidestepSide = side;
            _lastSidestep = now;
            _blockedFor = 0;

            Vector2? best = null;
            float bestRoom = float.MinValue;
            int rank = 0;
            foreach (float degrees in new[] { 60f * side, 95f * side, -75f * side, 150f * side })
            {
                float a = degrees * MathF.PI / 180f;
                var step = pos + 170f * new Vector2(heading.X * MathF.Cos(a) - heading.Y * MathF.Sin(a),
                    heading.X * MathF.Sin(a) + heading.Y * MathF.Cos(a));
                rank++;
                if (!Game.Map.NavigationGrid.IsWalkable(step, bot.Owner.PathfindingRadius) || bot.InEnemyTurretRange(step, 50)) continue;
                float room = near.Select(u => Vector2.Distance(u.Position, step) - u.CollisionRadius - bot.Owner.CollisionRadius)
                    .DefaultIfEmpty(200f).Min();
                float score = Math.Min(room, 40f) - rank * 12f;
                if (score <= bestRoom) continue;
                bestRoom = score;
                best = step;
            }
            if (best is not { } spot) return;
            Sidesteps++;
            bot.TraceEvent($"blocked by {blocker?.Model ?? "nothing visible"} at ({pos.X:0},{pos.Y:0}) while \"{bot._activity}\", stepping around");
            bot.StepAside(spot, Math.Clamp(170f / Math.Max(200f, bot.Owner.Stats.MoveSpeed.Total), 0.3f, 0.6f));
        }

        #endregion
    }
}
