using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.Logging;
using log4net;
using Newtonsoft.Json.Linq;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>
/// Jungling, champion-agnostic, in two phases:
/// 1. The clear: start solo on our red or blue buff (no leash), then take every camp on our side
///    once in a fixed order: from blue, Blue > Great Wraith > Wolves > Wraiths > Red > Golems; from red the
///    reverse direction, Red > Golems > Wraiths > Wolves > Blue > Great Wraith. No ganks and no invades yet.
/// 2. After the clear, an evaluator scores every option once a second (farm a camp, wait for a respawn, go
///    home, gank a lane, invade a safe enemy camp) and does the best one. A strong gank can pull the jungler
///    off a camp it is fighting. Ganks are in GenericBot.Gank.cs.
/// </summary>
public partial class GenericBot
{
    internal sealed partial class Jungle(GenericBot bot)
    {
        internal void OnDeath(float now)
        {
            if (GankTarget != null) EndGank("jungler died", now, 20f);
            if (InvadeCamp != null) EndInvade("jungler died", now);
            CurrentCamp = null;
            CurrentCampEngaged = false;
            ResetChoice(); // Preserve the clear route and its index across respawn.
        }

        private bool _jungleStarted;
        private NeutralMinionCamp? _openerCamp;
        private bool _openerDone;
        internal NeutralMinionCamp? CurrentCamp { get; private set; }
        internal bool CurrentCampEngaged { get; private set; }
        private readonly Dictionary<int, float> _campClearedAt = new();
        internal int CampsCleared { get; private set; }
        private float _jungleStartTime;

        // Phase 1: the clear.
        private List<NeutralMinionCamp> _clearRoute = [];
        internal IReadOnlyList<NeutralMinionCamp> Route => _clearRoute;
        internal int ClearIndex { get; private set; }
        internal bool FirstClearDone { get; private set; }

        // Phase 2: the evaluator's current choice (kept between evaluations so it is not re-picked every tick).
        internal enum JungleChoice { None, Farm, Wait, Recall, Gank, Invade }
        internal JungleChoice Choice { get; private set; } = JungleChoice.None;
        internal NeutralMinionCamp? ChoiceCamp { get; private set; }
        /// <summary>No camp is up: it only walks to where the next one will be.</summary>
        internal bool Waiting => Choice == JungleChoice.Wait;

        /// <summary>This jungler has no camp to clear and nobody to gank. Going shopping while healthy can wait too.</summary>
        internal bool IsIdle => bot.Owner.BotRole == BotRole.Jungle
            && (Waiting || Choice == JungleChoice.Recall && HealthRatio(bot.Owner) >= 0.6f && !Support.IsChampionRecalling(bot.Owner)) && FirstClearDone && GankTarget is null;
        internal string ChoiceKey { get; private set; } = "";
        private float _nextEvaluate;
        private float _nextGankInterruptCheck;

        internal NeutralMinionCamp? InvadeCamp { get; private set; }
        private float _invadeStart;
        private float _invadeCooldownUntil;

        internal bool Invading => InvadeCamp is not null;
        /// <summary>All camps on our side (kept for the trace).</summary>
        private List<NeutralMinionCamp> _jungleRoute = [];

        // A jungler doesn't start a camp below these health ratios; it heals up at base first.
        private const float MinHealthForBuff = 0.45f;
        private const float MinHealthForSmall = 0.30f;
        // During the clear, wait (hidden) for a camp that is back within this many seconds; skip it otherwise.
        private const float ClearWaitLimit = 30f;
        // Gold at which going home to shop starts to be worth it.
        private const float RecallGold = 1100f;
        // Evaluator: a switch away from the current choice needs to be this much better (no flip-flopping).
        private const float ChoiceStickiness = 0.15f;

        internal bool JungleTick(float now, List<Champion> enemiesNear)
        {
            if (bot._mode == Mode.Macro && bot._navigation.IsWindingUp) return true;
            bot._mode = Mode.Jungle;
            if (!_jungleStarted)
            {
                StartJungle(now);
            }

            if (InvadeCamp is not null && InvadeTick(now, enemiesNear, out bool acted))
            {
                return acted;
            }

            // If spotted by an enemy while contesting a river Scuttle Crab, call nearby Top/Mid/Bot laners to help.
            if (CurrentCamp is not null && JungleCamps.IsScuttle(CurrentCamp) && enemiesNear.Count > 0)
            {
                BotTeamCoordinator.CallForHelp(bot.Owner, bot.Owner.Position, now);
            }

            if (!FirstClearDone)
            {
                return ClearTick(now, enemiesNear);
            }

            // Fighting a camp: finish it, unless a strong gank shows up.
            if (CurrentCamp is not null && CurrentCampEngaged)
            {
                if (JungleCamps.IsUp(CurrentCamp))
                {
                    if (TryLeaveCampForGank(now))
                    {
                        return true;
                    }
                    return WorkCamp(CurrentCamp, now);
                }
                MarkCleared(CurrentCamp, now);
            }

            return AfterClear(now, enemiesNear);
        }

        private bool AfterClear(float now, List<Champion> enemiesNear)
        {
            if (!bot._teamPlay.MacroTick(now, enemiesNear)) return EvaluateAndAct(now, enemiesNear);
            bot._mode = Mode.Macro;
            return true;
        }

        #region Phase 1: the clear

        /// <summary>
        /// Builds the clear route on our side from the opener, picking BLUE or RED from "jungleStart" in
        /// GameInfo.json (random otherwise). The jungler clears solo with no leash.
        /// </summary>
        private void StartJungle(float now)
        {
            _jungleStarted = true;
            _jungleStartTime = now;
            _jungleRoute = JungleCamps.OwnSideCamps(bot.Owner.Team);
            if (_jungleRoute.Count == 0)
            {
                bot.TraceEvent($"no own-side camps found ({JungleCamps.AllCamps().Count} camps on the map)");
                _openerDone = true;
                FirstClearDone = true;
                return;
            }
            bot.TraceEvent("camps: " + string.Join(", ", JungleCamps.AllCamps().OrderBy(c => c.CampIndex)
                .Select(c => $"#{c.CampIndex} {JungleCamps.Name(c)} {JungleCamps.Side(c)} ({c.Position.X:0},{c.Position.Y:0})")));
            bot.TraceEvent($"brushes found: {JungleCamps.Brushes.Count}");

            string asked = (bot.Owner.BotJungleStart ?? "RANDOM").Trim().ToUpperInvariant();
            string want = asked is "BLUE" or "RED" ? asked : (bot._jungleRng.Next(2) == 0 ? "BLUE" : "RED");

            // The two directions around our jungle. Each ends on the far side from where it started, next to a lane.
            string[] order = want == "BLUE"
                ? ["Blue", "GreatWraith", "Wolves", "Wraiths", "Red", "Golems"]
                : ["Red", "Golems", "Wraiths", "Wolves", "Blue", "GreatWraith"];
            _clearRoute = order
                .Select(name => _jungleRoute.FirstOrDefault(c => JungleCamps.Name(c) == name))
                .OfType<NeutralMinionCamp>()
                .ToList();
            // Any own camp the order doesn't name (another map): append at the end.
            foreach (var extra in _jungleRoute.Where(c => !_clearRoute.Contains(c)))
            {
                _clearRoute.Add(extra);
            }
            // On Map 11, finish the clear with the Scuttle Crab nearest the end of our route (can spark river skirmishes).
            if (_clearRoute.Count > 0)
            {
                Vector2 routeEnd = _clearRoute[^1].Position;
                var scuttle = JungleCamps.AllCamps()
                    .Where(JungleCamps.IsScuttle)
                    .OrderBy(c => Vector2.DistanceSquared(c.Position, routeEnd))
                    .FirstOrDefault();
                if (scuttle is not null)
                {
                    _clearRoute.Add(scuttle);
                }
            }
            _openerCamp = _clearRoute[0];
            bot.TraceEvent($"clear route (asked {asked}): " + string.Join(" > ", _clearRoute.Select(c => $"{JungleCamps.Name(c)} #{c.CampIndex}")));
        }

        /// <summary>
        /// Takes the camps of the clear route in order. Waits hidden for a camp that is about to spawn, skips one
        /// that someone else took (not back soon), and goes home if too hurt for the next camp, then carries on
        /// from where it stopped. Ends phase 1 after the last camp.
        /// </summary>
        private bool ClearTick(float now, List<Champion> enemiesNear)
        {
            while (ClearIndex < _clearRoute.Count)
            {
                var camp = _clearRoute[ClearIndex];
                if (JungleCamps.IsUp(camp))
                {
                    if (!(CurrentCampEngaged && CurrentCamp == camp) && HealthRatio(bot.Owner) < NeedHealth(camp))
                    {
                        bot.Doing($"recall mid-clear: too hurt for {JungleCamps.Name(camp)}");
                        bot.GoHome(enemiesNear);
                        return true;
                    }
                    CurrentCamp = camp;
                    return WorkCamp(camp, now);
                }
                if (CurrentCampEngaged && CurrentCamp == camp)
                {
                    MarkCleared(camp, now);
                    ClearIndex++;
                    continue;
                }
                float back = SecondsUntilUp(camp, now);
                bool isOpener = camp == _openerCamp && !_openerDone;
                if (back <= ClearWaitLimit || (isOpener && !_openerDone && bot.Owner.Experience.Level == 1 && !AnyOuterTurretDown))
                {
                    CurrentCamp = camp;
                    WaitHiddenNear(camp, $"clear: wait for {JungleCamps.Name(camp)} (up in {back:0}s)");
                    return true;
                }
                bot.TraceEvent($"clear: skipping {JungleCamps.Name(camp)} #{camp.CampIndex} (down, back in {back:0}s)");
                if (isOpener)
                {
                    _openerDone = true;
                }
                ClearIndex++;
            }

            FirstClearDone = true;
            CurrentCamp = null;
            CurrentCampEngaged = false;
            bot.TraceEvent($"CLEAR DONE at {now:0}s: {CampsCleared} camps, lvl {bot.Owner.Experience.Level}, hp {HealthRatio(bot.Owner):P0}, gold {bot.Owner.GoldOwner.Gold:0}, at {AreaName(bot.Owner.Position)}");
            return AfterClear(now, enemiesNear);
        }

        private static float NeedHealth(NeutralMinionCamp camp) =>
            JungleCamps.Kind(camp) == JungleCampKind.Buff ? MinHealthForBuff : MinHealthForSmall;

        #endregion

        #region Phase 2: the evaluator

        private readonly record struct JungleOption(JungleChoice Kind, float Value, string Key, string Label, NeutralMinionCamp? Camp, Champion? Target);

        /// <summary>
        /// Scores every option and acts on the best. Values are on one scale (about 0-2, 1 = "a normal camp right
        /// here"); every option pays for its walk at 1 point per 40 s of travel. The current choice gets a small
        /// bonus so the jungler doesn't flip between two close options.
        /// </summary>
        private bool EvaluateAndAct(float now, List<Champion> enemiesNear)
        {
            if (now >= _nextEvaluate || !ChoiceStillValid(now))
            {
                _nextEvaluate = now + 1f;
                var options = ScoreOptions(now);
                var best = options.OrderByDescending(o => o.Value + (o.Key == ChoiceKey ? ChoiceStickiness : 0f)).FirstOrDefault();
                if (best.Key is null)
                {
                    bot.Doing("nothing to do");
                    return false;
                }
                if (best.Key != ChoiceKey)
                {
                    bot.TraceEvent($"decide: {best.Label} {best.Value:0.00} | " + string.Join(" | ",
                        options.Where(o => o.Key != best.Key).OrderByDescending(o => o.Value).Take(4).Select(o => $"{o.Label} {o.Value:0.00}")));
                    ChoiceKey = best.Key;
                    Choice = best.Kind;
                    ChoiceCamp = best.Camp;
                    if (best.Kind == JungleChoice.Gank && best.Target is not null)
                    {
                        StartGank(best.Target, best.Value, now);
                    }
                    else if (best.Kind == JungleChoice.Invade && best.Camp is not null)
                    {
                        StartInvade(best.Camp, now);
                    }
                }
            }

            switch (Choice)
            {
                case JungleChoice.Recall:
                    bot.Doing("recall to heal/shop");
                    bot.GoHome(enemiesNear);
                    return true;
                case JungleChoice.Gank:
                    // Later ticks run the gank from GankTick (before JungleTick); this is the tick it started on.
                    if (GankTarget is not null && ContinueGank(now))
                    {
                        return true;
                    }
                    ResetChoice();
                    return false;
                case JungleChoice.Invade:
                    if (InvadeCamp is not null)
                    {
                        return WorkCamp(InvadeCamp, now);
                    }
                    ResetChoice();
                    return false;
                case JungleChoice.Farm when ChoiceCamp is not null:
                    CurrentCamp = ChoiceCamp;
                    return WorkCamp(ChoiceCamp, now);
                case JungleChoice.Wait when ChoiceCamp is not null:
                    CurrentCamp = ChoiceCamp;
                    WaitHiddenNear(ChoiceCamp, $"wait for {JungleCamps.Name(ChoiceCamp)} (back in {SecondsUntilUp(ChoiceCamp, now):0}s)");
                    return true;
            }
            return false;
        }

        private bool ChoiceStillValid(float now) => Choice switch
        {
            JungleChoice.None => false,
            JungleChoice.Farm => ChoiceCamp is not null && JungleCamps.IsUp(ChoiceCamp),
            JungleChoice.Wait => ChoiceCamp is not null && !JungleCamps.IsUp(ChoiceCamp),
            JungleChoice.Gank => GankTarget is not null,
            JungleChoice.Invade => InvadeCamp is not null,
            JungleChoice.Recall => !InBase(),
            _ => true
        };

        private void ResetChoice()
        {
            Choice = JungleChoice.None;
            ChoiceCamp = null;
            ChoiceKey = "";
            _nextEvaluate = 0f;
        }

        private bool InBase() => Vector2.Distance(bot.Owner.Position, bot.Owner.GetSpawnPosition()) < 1500;

        /// <summary>Seconds to walk to a point at the current move speed.</summary>
        private float TravelSeconds(Vector2 pos) =>
            Vector2.Distance(bot.Owner.Position, pos) / Math.Max(300f, bot.Owner.Stats.MoveSpeed.Total);

        // Keep the route near the pit when equally useful camps are available.
        internal static float ObjectiveCampBonus(Vector2? objectivePit, Vector2 campPosition) =>
            objectivePit is { } pit ? 0.24f * Math.Max(0f, 1f - Vector2.Distance(pit, campPosition) / 2400f) : 0f;

        private List<JungleOption> ScoreOptions(float now)
        {
            var options = new List<JungleOption>();
            float hp = HealthRatio(bot.Owner);
            Vector2? objectivePit = bot.PreparingPit(now);

            // Farm or wait for our own camps.
            foreach (var camp in _jungleRoute)
            {
                string name = $"{JungleCamps.Name(camp)} #{camp.CampIndex}";
                float travel = TravelSeconds(camp.Position);
                float hurt = hp < NeedHealth(camp) ? 1f : 0f; // too hurt for it: only once healed
                if (JungleCamps.IsUp(camp))
                {
                    float value = 1f + (bot._personality.Greed - 0.5f) * 0.32f + (JungleCamps.Kind(camp) == JungleCampKind.Buff ? 0.25f : 0f) - travel / 40f - hurt;
                    value += ObjectiveCampBonus(objectivePit, camp.Position);
                    options.Add(new JungleOption(JungleChoice.Farm, value, "farm" + camp.CampIndex, "farm " + name, camp, null));
                }
                else
                {
                    // Always an option (the fallback when nothing else is worth doing), cheap when it is back soon.
                    float back = SecondsUntilUp(camp, now);
                    float value = 0.75f - Math.Max(back, travel) / 40f - hurt;
                    options.Add(new JungleOption(JungleChoice.Wait, value, "wait" + camp.CampIndex, $"wait {name} ({back:0}s)", camp, null));
                }
            }

            // Contest live river Scuttle Crabs on Map 11 for vision and objective control — factoring in lane prio / threat [S14].
            foreach (var crab in JungleCamps.AllCamps().Where(c => JungleCamps.IsScuttle(c) && JungleCamps.IsUp(c)))
            {
                float travel = TravelSeconds(crab.Position);
                float hurt = hp < NeedHealth(crab) ? 1f : 0f;
                float threatPenalty = bot.ThreatGrid.NetDangerAt(crab.Position) * 0.55f;
                int alliesNear = Game.ObjectManager.GetAllChampions().Count(a => a.Team == bot.Owner.Team && a != bot.Owner
                    && !a.Stats.IsDead && Vector2.Distance(a.Position, crab.Position) < 2200f);
                int enemiesNearCrab = Game.ObjectManager.GetAllChampions().Count(e => e.Team != bot.Owner.Team
                    && !e.Stats.IsDead && e.IsVisibleByTeam(bot.Owner.Team) && Vector2.Distance(e.Position, crab.Position) < 1600f);
                float prioBonus = (alliesNear - enemiesNearCrab) * 0.18f;
                float value = 1.05f + ObjectiveCampBonus(objectivePit, crab.Position) + prioBonus - travel / 40f - hurt - threatPenalty;
                options.Add(new JungleOption(JungleChoice.Farm, value, "farm" + crab.CampIndex, $"farm Scuttle #{crab.CampIndex}", crab, null));
            }

            // Go home: must when low, worth it when hurt or with gold to spend.
            float recall = 0f;
            if (hp < 0.35f)
            {
                recall = 3f;
            }
            else
            {
                if (hp < 0.6f)
                {
                    recall = 0.8f + (0.6f - hp) * 2f;
                }
                float gold = bot.Owner.GoldOwner.Gold;
                if (gold >= RecallGold && NextItemAffordable())
                {
                    recall = Math.Max(recall, 1.1f + Math.Min(gold - RecallGold, 1000f) / 2000f);
                }
            }
            if (recall > 0f && !InBase())
            {
                options.Add(new JungleOption(JungleChoice.Recall, recall, "recall", $"recall (hp {hp:P0}, gold {bot.Owner.GoldOwner.Gold:0})", null, null));
            }

            // Gank: the best lane target, if it clears the playstyle's bar.
            if (now >= _gankCooldownUntil && hp >= 0.6f && bot.Owner.Experience.Level >= 3)
            {
                var target = PickGankTarget(out float score);
                if (target is not null)
                {
                    options.Add(new JungleOption(JungleChoice.Gank, score + 0.25f + (bot._personality.Aggression + bot._personality.Initiative - 1f) * 0.24f, "gank" + target.NetId, $"gank {target.Model} ({AreaName(target.Position)})", null, target));
                }
            }

            // Invade: only a camp that passes every safety check.
            if (now >= _invadeCooldownUntil)
            {
                foreach (var camp in JungleCamps.EnemySideCamps(bot.Owner.Team))
                {
                    if (!InvadeIsSafe(camp, now, out _))
                    {
                        continue;
                    }
                    float value = 0.95f + bot.Style.InvadeChance + (JungleCamps.Kind(camp) == JungleCampKind.Buff ? 0.2f : 0f) - TravelSeconds(camp.Position) / 40f;
                    options.Add(new JungleOption(JungleChoice.Invade, value, "invade" + camp.CampIndex, $"invade {JungleCamps.Name(camp)} #{camp.CampIndex}", camp, null));
                }
            }
            return options;
        }

        /// <summary>
        /// While fighting a camp: every 2 s, check for a gank much better than the usual bar. Finishes a monster
        /// that is nearly dead first (leaving it would waste the work and hand it to the enemy).
        /// </summary>
        private bool TryLeaveCampForGank(float now)
        {
            if (now < _nextGankInterruptCheck || now < _gankCooldownUntil || HealthRatio(bot.Owner) < 0.6f || CurrentCamp is null)
            {
                return false;
            }
            _nextGankInterruptCheck = now + 2f;
            var monsters = JungleCamps.AliveMinions(CurrentCamp);
            if (monsters.Any(m => HealthRatio(m) < 0.35f))
            {
                return false;
            }
            var target = PickGankTarget(out float score, 0.5f);
            if (target is null)
            {
                return false;
            }
            bot.TraceEvent($"leaving {JungleCamps.Name(CurrentCamp)} #{CurrentCamp.CampIndex} for a gank on {target.Model} (score {score:0.00})");
            CurrentCampEngaged = false;
            CurrentCamp = null;
            bot.ClearUnitAIAttackTarget();
            Choice = JungleChoice.Gank;
            ChoiceKey = "gank" + target.NetId;
            ChoiceCamp = null;
            StartGank(target, score, now);
            return ContinueGank(now);
        }

        #endregion

        /// <summary>Which lane's laners stand closest to a point (used to pick who leashes the first camp).</summary>
        private Lane ClosestLaneTo(Vector2 pos)
        {
            float DistanceFromLane(Lane lane) =>
                Game.Map.NavigationPoints.TryGetValue(lane, out var points) && points.Count > 0
                    ? points.Min(p => Vector2.Distance(p.Position, pos))
                    : float.MaxValue;

            return DistanceFromLane(Lane.LANE_L) <= DistanceFromLane(Lane.LANE_R) ? Lane.LANE_L : Lane.LANE_R;
        }

        /// <summary>Seconds until a camp is (expected to be) up again: the later of our own clear and the camp's own timer,
        /// which also knows about kills by others.</summary>
        internal float SecondsUntilUp(NeutralMinionCamp camp, float now)
        {
            if (JungleCamps.IsUp(camp))
            {
                return 0f;
            }
            float timer = JungleCamps.SpawnsIn(camp, now);
            return _campClearedAt.TryGetValue(camp.CampIndex, out float clearedAt)
                ? Math.Max(timer, clearedAt + JungleCamps.RespawnSeconds(camp) - now)
                : timer;
        }

        private void MarkCleared(NeutralMinionCamp camp, float now)
        {
            if (!_campClearedAt.TryGetValue(camp.CampIndex, out float t) || now - t > 5f)
            {
                _campClearedAt[camp.CampIndex] = now;
                CampsCleared++;
                bot.TraceEvent($"camp {JungleCamps.Name(camp)} #{camp.CampIndex} cleared ({CampsCleared} total), hp {HealthRatio(bot.Owner):P0}, lvl {bot.Owner.Experience.Level}");
            }
            if (camp == _openerCamp && !_openerDone)
            {
                _openerDone = true;
                bot.TraceEvent("opener done");
            }
            if (camp == CurrentCamp)
            {
                CurrentCamp = null;
            }
            CurrentCampEngaged = false;
        }

        private bool NextItemAffordable()
        {
            bot._buildOrder ??= bot.LoadBuildOrder();
            int next = bot._buildOrder.FirstOrDefault(id => !bot.OwnsOrBuiltInto(id));
            var data = next == 0 ? null : ContentManager.GetItemData(next);
            return data is not null && bot.Owner.GoldOwner.Gold >= Math.Min(data.TotalPrice, 900);
        }

        /// <summary>Waits for a camp out of sight: in the nearest brush close to it, otherwise at the camp.</summary>
        private void WaitHiddenNear(NeutralMinionCamp camp, string why)
        {
            bot.Doing(why);
            Vector2 spot = JungleCamps.BrushNear(camp.Position, 900) ?? camp.Position;
            if (Vector2.Distance(bot.Owner.Position, spot) > 80)
            {
                bot._navigation.MoveVia(spot);
            }
        }

        /// <summary>Walks to/fights the given camp. Always returns true: there is always something to do (walk, wait, fight).</summary>
        private bool WorkCamp(NeutralMinionCamp camp, float now)
        {
            bot._mode = Mode.Jungle;
            var monsters = JungleCamps.AliveMinions(camp);
            if (monsters.Count == 0)
            {
                WaitHiddenNear(camp, $"wait for camp {JungleCamps.Name(camp)}");
                return true;
            }
            CurrentCamp ??= camp;

            // Fight whatever is already attacking us, otherwise the biggest (buff/boss) monster first.
            var target = monsters.FirstOrDefault(m => m.TargetUnit == bot.Owner)
                         ?? monsters.OrderByDescending(m => m.Stats.HealthPoints.Total).First();

            float distance = Vector2.Distance(bot.Owner.Position, target.Position) - target.CollisionRadius - bot.Owner.CollisionRadius;
            if (distance > bot.Owner.GetTotalAttackRange() + 500)
            {
                bot.Doing($"walk to {JungleCamps.Name(camp)} #{camp.CampIndex}{(Invading ? " (invade)" : "")}");
                bot._navigation.MoveVia(target.Position);
                return true;
            }

            CurrentCampEngaged = true;
            bot.Doing($"clear {JungleCamps.Name(camp)} #{camp.CampIndex}: {target.Model}");
            TrySmite(target);
            bot.SetUnitAIAttackTarget(target);
            if (!bot._combat.UseAbilitiesOn(target, isMonster: true) && !bot.IssueAttackOrder())
            {
                // The attack order is refused while the monster is out of sight (e.g. waiting in a brush behind a
                // wall): walk into the camp first.
                bot.Doing($"walk into {JungleCamps.Name(camp)} #{camp.CampIndex} (monster not in sight)");
                bot.IssueMoveToPositionOrder(target.Position);
            }
            return true;
        }

        /// <summary>Dragon or Baron within reach of one Smite is taken, whatever else the bot is doing and whoever is coming.</summary>
        internal void SnatchEpic()
        {
            foreach (var camp in JungleCamps.AllCamps())
                if (JungleCamps.Name(camp) is "Dragon" or "Baron" && Vector2.Distance(camp.Position, bot.Owner.Position) < 1500f)
                    foreach (var m in camp.Minions.OfType<NeutralMinion>().Where(m => !m.Stats.IsDead && m.IsVisibleByTeam(bot.Owner.Team)).ToList()) TrySmite(m);
        }

        /// <summary>Casts Smite on a monster it can finish off, or to deny/secure a near-death big monster.</summary>
        internal void TrySmite(NeutralMinion target)
        {
            for (int i = 0; i < 2; i++)
            {
                Spell? spell = bot.Owner.Spells[(int)SpellSlotType.SummonerSpellSlots + i];
                if (spell is null || !SummonerSpellValues.IsSmite(spell.SpellName) || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_SUMMONER, i))
                {
                    continue;
                }
                float smiteDamage = SummonerSpellValues.SmiteDamage(bot.Owner.Experience.Level);
                bool inRange = Vector2.Distance(bot.Owner.Position, target.Position) - target.CollisionRadius <= Math.Max(spell.CastRange, 500f);
                if (inRange && target.Stats.CurrentHealth <= smiteDamage)
                {
                    bot.SetUnitAIAttackTarget(target);
                    bot.TraceEvent($"smite {target.Model} at {target.Stats.CurrentHealth:0} hp (smite {smiteDamage:0})");
                    bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_SUMMONER, i);
                }
                return;
            }
        }

        #region Invade

        /// <summary>
        /// An enemy camp is safe to take only when all of these hold: we are level 4+ with 70%+ health; no enemy
        /// champion is seen near it; their jungler is dead, or was seen in the last 15 s far from the camp (an
        /// unknown jungler position is not safe), or they have no jungler; and an ally laner with half health or
        /// more is close enough to come and help.
        /// </summary>
        private bool InvadeIsSafe(NeutralMinionCamp camp, float now, out string why, float junglerSeenWithin = 15f)
        {
            why = "";
            if (bot.Owner.Experience.Level < 4 || HealthRatio(bot.Owner) < 0.7f)
            {
                why = "not strong enough";
                return false;
            }
            if (!JungleCamps.IsUp(camp) || Vector2.Distance(camp.Position, bot.Owner.Position) > 6000)
            {
                why = "camp down or too far";
                return false;
            }
            foreach (var enemy in Game.ObjectManager.GetAllChampions())
            {
                if (enemy.Team == bot.Owner.Team || enemy.Stats.IsDead)
                {
                    continue;
                }
                if (bot._memory.ApproachRisk(camp.Position, now) > .6f)
                {
                    why = "recent repeated ambushes";
                    return false;
                }
                if (enemy.IsVisibleByTeam(bot.Owner.Team) && Vector2.Distance(enemy.Position, camp.Position) < 2500)
                {
                    why = $"{enemy.Model} is near it";
                    return false;
                }
                if (HasSmite(enemy))
                {
                    bool knownFar = bot._memory.Sightings.TryGetValue(enemy, out var seen)
                                    && now - seen.Time <= junglerSeenWithin
                                    && Vector2.Distance(seen.Pos, camp.Position) > 5000;
                    if (!knownFar)
                    {
                        why = $"don't know where their jungler {enemy.Model} is";
                        return false;
                    }
                }
            }
            bool helpNear = Game.ObjectManager.GetAllChampions().Any(a =>
                a.Team == bot.Owner.Team && a != bot.Owner && !a.Stats.IsDead && a.BotRole != BotRole.Jungle
                && HealthRatio(a) >= 0.5f && Vector2.Distance(a.Position, camp.Position) < 4000);
            if (!helpNear)
            {
                why = "no ally laner close enough to help";
                return false;
            }
            return true;
        }

        private void StartInvade(NeutralMinionCamp camp, float now)
        {
            InvadeCamp = camp;
            _invadeStart = now;
            CurrentCampEngaged = false;
            CurrentCamp = null;
            bot.TraceEvent($"invading enemy {JungleCamps.Name(camp)} #{camp.CampIndex} at ({camp.Position.X:0},{camp.Position.Y:0})");
        }

        /// <summary>
        /// Runs an invade. Returns true when it handled this tick (<paramref name="acted"/> is then JungleTick's result);
        /// false when the invade just ended and the rest of JungleTick should decide.
        /// </summary>
        private bool InvadeTick(float now, List<Champion> enemiesNear, out bool acted)
        {
            acted = true;
            var camp = InvadeCamp!;
            if (!JungleCamps.IsUp(camp))
            {
                if (CurrentCampEngaged)
                {
                    MarkCleared(camp, now);
                    EndInvade("camp cleared", now);
                }
                else
                {
                    EndInvade("camp is down", now);
                }
                return false;
            }
            if (enemiesNear.Count > 0)
            {
                // Spotted: ask the nearest laners to come, and leave the fight call to the normal combat logic.
                BotTeamCoordinator.CallForHelp(bot.Owner, bot.Owner.Position, now);
                EndInvade($"{enemiesNear[0].Model} showed up, called for help", now);
                return false;
            }
            if (HealthRatio(bot.Owner) < (CurrentCampEngaged ? 0.2f : 0.5f))
            {
                // Before the fight: not healthy enough to go in. Mid-fight: only bail when really low,
                // otherwise finish the camp (leaving after Smite would hand it back).
                EndInvade("low health", now);
                return false;
            }
            if (!CurrentCampEngaged)
            {
                // On the way: the jungler sighting may be up to 40 s old (it was fresh when we set out).
                if (!InvadeIsSafe(camp, now, out string why, junglerSeenWithin: 40f))
                {
                    EndInvade($"no longer safe: {why}", now);
                    return false;
                }
                if (now - _invadeStart > 45f)
                {
                    EndInvade("took too long to get there", now);
                    return false;
                }
            }
            acted = WorkCamp(camp, now);
            return true;
        }

        private void EndInvade(string why, float now)
        {
            bot.TraceEvent($"invade over: {why}");
            InvadeCamp = null;
            CurrentCampEngaged = false;
            CurrentCamp = null;
            _invadeCooldownUntil = now + 60f;
            ResetChoice();
        }

        #endregion

        /// <summary>
        /// 4.20 jungle build: Hunter's Machete and potions to start, a Spirit item matched to the champion's class
        /// (tank/fighter/mage, read from the champion's Roles/SearchTags, never its name), boots, then the rest of
        /// the champion's recommended build (skipping its own starting items).
        /// </summary>
        internal List<int>? JungleBuild()
        {
            var order = new List<int> { 1039 /* Hunter's Machete */, 2003 /* Health Potion */, 2003 /* Health Potion */ };
            order.Add(JungleItemFor(bot.Owner.Model));
            order.Add(1001); // Boots of Speed

            foreach (int id in RecommendedCoreItems(bot.Owner))
            {
                if (!order.Contains(id))
                {
                    order.Add(id);
                }
            }

            return order;
        }

        /// <summary>Picks the Stalker's Blade enchantment matching the champion's class (tank/fighter/mage), by role tags, never by name.</summary>
        private int JungleItemFor(string championModel)
        {
            var (roles, tags) = ReadChampionRoles(championModel);
            bool isTank = roles.Contains("TANK") || tags.Contains("tank");
            bool isMage = roles.Contains("MAGE") || tags.Contains("mage") || tags.Contains("support");
            if (isTank)
            {
                return 3709; // Juggernaut
            }
            if (isMage)
            {
                return 3708; // Magus
            }
            return 3707; // Warrior (fighters/assassins/marksmen default)
        }

        /// <summary>Reads the Roles=/SearchTags= lines from the champion's DATA ini (e.g. "Roles=TANK", "SearchTags=fighter").</summary>
        internal static (HashSet<string> Roles, HashSet<string> Tags) ReadChampionRoles(string championModel)
        {
            var roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string file = Path.Combine(ContentManager.ContentPath, "DATA", "Characters", championModel, $"{championModel}.ini");
            try
            {
                if (File.Exists(file))
                {
                    foreach (string line in File.ReadAllLines(file))
                    {
                        string trimmed = line.Trim();
                        if (trimmed.StartsWith("Roles=", StringComparison.OrdinalIgnoreCase))
                        {
                            foreach (string r in trimmed["Roles=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
                            {
                                roles.Add(r.Trim());
                            }
                        }
                        else if (trimmed.StartsWith("SearchTags=", StringComparison.OrdinalIgnoreCase))
                        {
                            foreach (string t in trimmed["SearchTags=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
                            {
                                tags.Add(t.Trim());
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                _logger.Warn($"Jungle build: could not read {file}: {e.Message}");
            }
            return (roles, tags);
        }

        /// <summary>The champion's recommended-build items beyond the "starting"/"consumables" blocks, honoring
        /// showIfSummonerSpell/hideIfSummonerSpell so junglers never pull lane-only boots/items.</summary>
        private static List<int> RecommendedCoreItems(Champion champ)
        {
            var order = new List<int>();
            string file = Path.Combine(ContentManager.ContentPath, "DATA", "Characters", champ.Model, "Recommended", $"{champ.Model}SR.json");
            try
            {
                if (File.Exists(file))
                {
                    var json = JObject.Parse(File.ReadAllText(file));
                    foreach (var block in json["blocks"] ?? new JArray())
                    {
                        string type = block.Value<string>("type") ?? "";
                        if (type is "consumables" or "starting" or "startingjungle" || !MatchesRecommendedBlockSummoners(block, champ))
                        {
                            continue;
                        }
                        foreach (var item in block["items"] ?? new JArray())
                        {
                            if (int.TryParse(item.Value<string>("id"), out int id) && !order.Contains(id))
                            {
                                order.Add(id);
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
                // No recommended build to borrow from: the jungle opener above is still a usable build.
            }
            return order;
        }
    }
}
