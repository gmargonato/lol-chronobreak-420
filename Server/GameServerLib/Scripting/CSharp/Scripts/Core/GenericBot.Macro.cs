using Chronobreak.GameServer.GameObjects;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore.Enums;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;

namespace Chronobreak.GameServer.Scripting.CSharp;

public partial class GenericBot
{
    internal sealed partial class TeamPlay
    {
        internal void OnDeath()
        {
            Withdraw();
            _rotation = null;
        }

        private float _nextMacroScan, _rallyStarted, _nextRally;
        private NeutralMinion? _rallyTarget;
        private bool _rallyBaron;

        internal static bool ReadyForObjective(bool baron, int level, int healthy, int threats) =>
            level >= (baron ? 12 : 6) && healthy >= (baron ? 4 : 2) && threats == 0;

        /// <summary>
        /// True when an objective is clearly uncontestable (enemies outnumber us near the pit),
        /// signaling a cross-map trade (push opposite lane / take turret) rather than suiciding [S16].
        /// </summary>
        internal static bool ShouldCrossMapTrade(int alliesReady, int enemiesAtPit) =>
            enemiesAtPit >= 2 && enemiesAtPit > alliesReady;

        /// <summary>
        /// Mid roam permission rule [S15]: never roam when an enemy wave is crashing into our turret;
        /// require wave pushed or neutral and a valid overextended/hurt side-lane target.
        /// </summary>
        internal bool CanMidRoam(float now, out Champion? target)
        {
            target = null;
            if (bot.Owner.BotRole != BotRole.Mid || bot._lane is not { } lane)
                return false;
            if (HealthRatio(bot.Owner) < 0.55f || bot.ManaRatio() < 0.30f)
                return false;
            // Never roam on a crashing wave.
            if (lane.EnemyMinions.Count >= 4 && lane.ClashRatio < 0.35f)
                return false;
            if (lane.WaveBalance < -2.0f)
                return false;

            target = Game.ObjectManager.GetAllChampions()
                .Where(e => e.Team != bot.Owner.Team && !e.Stats.IsDead && e.IsVisibleByTeam(bot.Owner.Team)
                    && Vector2.Distance(e.Position, bot.Owner.Position) > 1600f
                    && AreaName(e.Position) != "mid lane"
                    && HealthRatio(e) < 0.65f)
                .OrderBy(e => HealthRatio(e))
                .FirstOrDefault();
            return target is not null;
        }

        /// <summary>
        /// Purposeful Teleport decision [S16], for whoever carries it:
        /// - Save a large wave (>= 4 minions) crashing into our standing turret when nobody is there.
        /// - Flip a close skirmish in another lane/objective.
        /// - Otherwise hold Teleport (never waste on a neutral wave or already-lost fight).
        /// </summary>
        private const float TeleportSeconds = 4.5f;

        internal bool TryUseTeleport(float now)
        {
            int tpSlot = -1;
            for (int i = 0; i < 2; i++)
            {
                var s = bot.Owner.Spells[(int)SpellSlotType.SummonerSpellSlots + i];
                if (s is not null && s.SpellName.Equals("SummonerTeleport", StringComparison.OrdinalIgnoreCase)
                    && TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_SUMMONER, i))
                {
                    tpSlot = i;
                    break;
                }
            }
            if (tpSlot < 0) return false;

            // 1. A real wave reaches our turret, nobody is there and walking takes too long.
            if (HealthRatio(bot.Owner) > 0.75f && bot.WorkLane is { } lane)
            {
                var turret = Enumerable.Range(1, 3).Reverse().Select(i => LaneTurret.GetTurret(bot.Owner.Team, lane, i)).FirstOrDefault(t => t is { Stats.IsDead: false });
                if (turret is not null && Vector2.Distance(turret.Position, bot.Owner.Position) > 5000f)
                {
                    int crashing = Game.ObjectManager.GetUnitsInRange(turret.Position, 950f, true)
                        .OfType<LaneMinion>().Count(m => m.Team != bot.Owner.Team && !m.Stats.IsDead);
                    bool covered = Game.ObjectManager.GetAllChampions().Any(a => a.Team == bot.Owner.Team && a != bot.Owner && !a.Stats.IsDead
                        && Vector2.Distance(a.Position, turret.Position) < 2500f);
                    if (crashing >= 4 && !covered)
                    {
                        bot.SetUnitAIAttackTarget(turret);
                        if (bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_SUMMONER, tpSlot))
                        {
                            bot.TraceCast(tpSlot, "SummonerTeleport", "macro", $"save wave ({crashing})");
                            bot.NoteSummoner("TELEPORT", $"save wave ({crashing})");
                            return true;
                        }
                    }
                }
            }

            // 2. A fight elsewhere that we decide: close now, still going when we land, and won with us in it.
            if (HealthRatio(bot.Owner) >= 0.60f && !bot.InEnemyTurretRange(bot.Owner.Position, 100f) && !bot.EnemyChampions(1300f).Any())
            {
                foreach (var ally in Game.ObjectManager.GetAllChampions().Where(a => a.Team == bot.Owner.Team && a != bot.Owner && !a.Stats.IsDead
                    && Vector2.Distance(a.Position, bot.Owner.Position) > 3500f && (TestUnitUnderAttack(a) || Game.ObjectManager.GetAllChampions().Any(e => e.Team != a.Team && !e.Stats.IsDead && e.IsVisibleByTeam(a.Team) && Vector2.Distance(e.Position, a.Position) < 900f)) && HealthRatio(a) > 0.25f))
                {
                    var foe = Game.ObjectManager.GetAllChampions().Where(e => e.Team != bot.Owner.Team && !e.Stats.IsDead && e.IsVisibleByTeam(bot.Owner.Team)
                        && Vector2.Distance(e.Position, ally.Position) < 1100f).OrderBy(HealthRatio).FirstOrDefault();
                    if (foe is null || !TeamPlan.For(bot.Owner.Team).RealFight(ally.Position, now)) continue;
                    var anchor = Game.ObjectManager.GetUnitsInRange(ally.Position, 1000f, true)
                        .Where(u => u.Team == bot.Owner.Team && !u.Stats.IsDead && (u is LaneMinion m && HealthRatio(m) > 0.6f || u is BaseTurret))
                        .OrderByDescending(u => u is BaseTurret).FirstOrDefault();
                    if (anchor is null) continue;
                    var without = bot.EstimateFight(foe, ally.Position, -1f);
                    var with = bot.EstimateFight(foe, ally.Position, TeleportSeconds);
                    // It has to matter: not already won, not over before we arrive, and won with us.
                    if (without.Margin >= 0.35f || without.Kill < TeleportSeconds || with.Margin < 0.05f || with.Margin < without.Margin + 0.15f) continue;
                    bot.SetUnitAIAttackTarget(anchor);
                    if (!bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_SUMMONER, tpSlot)) continue;
                    bot.TraceCast(tpSlot, "SummonerTeleport", "macro", $"flip fight near {ally.Model}");
                    bot.NoteSummoner("TELEPORT", $"fight near {ally.Model} ({without.Margin:0.00} to {with.Margin:0.00})");
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Split-push safety check [S16]: returns true when it's safe to push a side lane opposite the active objective.
        /// Uses raw enemy threat too so a solo split-pusher's own body does not mask collapsing fog enemies.
        /// </summary>
        internal bool SafeToSplitPush(Vector2 pos) =>
            bot.ThreatGrid.EnemyThreatAt(pos) < 0.30f && bot.ThreatGrid.NetDangerAt(pos) < 0.55f;

        /// <summary>
        /// Macro relocate ultimate (e.g., Twisted Fate Destiny -> Gate, Pantheon/Nocturne-style):
        /// reads <see cref="BotIntent.Relocate"/> so it works without champion-name checks [S13].
        /// </summary>
        private bool TryMacroRelocate(float now)
        {
            var r = bot.Owner.Spells[3];
            if (r is null || r.Level <= 0 || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, 3))
                return false;
            var intent = SafeIntent(r);
            if (!intent.HasFlag(BotIntent.Relocate))
                return false;
            if (HealthRatio(bot.Owner) < 0.65f || bot.InEnemyTurretRange(bot.Owner.Position, 100f))
                return false;

            // Find an overextended/low-HP enemy champion in another lane that is a clean pick.
            // Use the spell's actual reach (global relocates like TF Gate can cross the map; shorter ults stay in range).
            float maxRelocateRange = r.CastRange >= 10000f || r.SpellData.TargetingType is TargetingType.Self or TargetingType.SelfAOE
                ? 16000f
                : Math.Max(5500f, r.CastRange);
            var pick = Game.ObjectManager.GetAllChampions()
                .Where(e => e.Team != bot.Owner.Team && !e.Stats.IsDead && e.IsVisibleByTeam(bot.Owner.Team)
                    && Vector2.Distance(e.Position, bot.Owner.Position) is >= 1400f and <= 16000f
                    && Vector2.Distance(e.Position, bot.Owner.Position) <= maxRelocateRange
                    && HealthRatio(e) <= 0.55f
                    && !bot.InEnemyTurretRange(e.Position, 120f))
                .OrderBy(e => HealthRatio(e))
                .FirstOrDefault();
            if (pick is null) return false;

            // Make sure it's not a suicide into 3+ enemies.
            int enemiesNearPick = Game.ObjectManager.GetAllChampions()
                .Count(e => e.Team != bot.Owner.Team && !e.Stats.IsDead && e.IsVisibleByTeam(bot.Owner.Team)
                    && Vector2.Distance(e.Position, pick.Position) < 1200f);
            int alliesNearPick = Game.ObjectManager.GetAllChampions()
                .Count(a => a.Team == bot.Owner.Team && !a.Stats.IsDead && a != bot.Owner
                    && Vector2.Distance(a.Position, pick.Position) < 1200f);
            if (enemiesNearPick > alliesNearPick + 1) return false;

            // Phase 1 (Self/Vision reveal like Destiny) vs Phase 2 (Location/Dash like Gate).
            if (r.SpellData.TargetingType is TargetingType.Self or TargetingType.SelfAOE)
            {
                bot.SetUnitAIAttackTarget(bot.Owner);
                if (bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, 3))
                {
                    bot.TraceCast(3, r.SpellName, "macro", $"relocate reveal for {pick.Model}");
                    return true;
                }
            }
            else
            {
                // Flank slightly behind the pick target toward their spawn (cut off escape) on walkable ground.
                Vector2 toEnemySpawn = pick.GetSpawnPosition() - pick.Position;
                Vector2 flankDir = toEnemySpawn.LengthSquared() > 1f ? Vector2.Normalize(toEnemySpawn) : Vector2.UnitX;
                Vector2 dest = bot._navigation.SafeWalkable(pick.Position + flankDir * 320f);
                if (!bot.InEnemyTurretRange(dest, 100f)
                    && bot.CastPositionSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, 3, new Vector3(dest.X, 0, dest.Y)))
                {
                    bot.TraceCast(3, r.SpellName, "macro", $"relocate gate behind {pick.Model}");
                    return true;
                }
            }
            return false;
        }

        // The jungler initiates only with team vision. Never poll an unseen pit for spawn status.
        private void ConsiderObjective(float now)
        {
            if (now < _nextRally || bot.Owner.Experience.Level < 6) return;
            // Never overwrite another teammate's active objective rally (which would reset its confirmed replies!).
            if (BotTeamCoordinator.GetRally(bot.Owner.Team, now) is { } existing && existing.Leader != bot.Owner)
                return;
            if (_rallyTarget != null && now - _rallyStarted > 12 && !_engaged)
            {
                _nextRally = now + 25;
                Withdraw();
                return;
            }
            if (_rallyTarget is { } active && active.IsVisibleByTeam(bot.Owner.Team) && !active.Stats.IsDead
                && Vector2.Distance(bot.Owner.Position, active.Position) <= 1000f && HealthRatio(active) < 0.99f
                && ObjectiveSafe(active.Position, _rallyBaron, bot.Owner, 1050f, engaged: true))
            {
                BotTeamCoordinator.Rally(bot.Owner, active, _rallyBaron, now);
                return;
            }
            if (HealthRatio(bot.Owner) < 0.65f) return;
            foreach (var camp in JungleCamps.AllCamps().Where(c => JungleCamps.Kind(c) == JungleCampKind.Epic
                && Vector2.Distance(c.Position, bot.Owner.Position) < 3400f))
            {
                string name = JungleCamps.Name(camp);
                if (name is not ("Dragon" or "Baron")) continue;
                var monster = camp.Minions.OfType<NeutralMinion>().FirstOrDefault(m => m.IsVisibleByTeam(bot.Owner.Team) && !m.Stats.IsDead && m.IsTargetable);
                if (monster == null) continue;
                bool baron = name == "Baron";
                CountObjectiveForces(monster.Position, 2700f, out int healthy, out int threats);
                if (!ReadyForObjective(baron, bot.Owner.Experience.Level, healthy, threats)) continue;
                if (_rallyTarget != monster)
                {
                    _rallyTarget = monster;
                    _rallyBaron = baron;
                    _rallyStarted = now;
                    BotDecisions.Write("OBJECTIVE", bot.Owner, ("what", name), ("us", healthy), ("them", threats), ("call", "take"));
                }
                BotTeamCoordinator.Rally(bot.Owner, monster, baron, now);
                break;
            }
        }

        private void CountObjectiveForces(Vector2 pos, float radius, out int healthy, out int threats, float minHp = 0.5f)
        {
            healthy = 0;
            threats = 0;
            foreach (var c in Game.ObjectManager.GetAllChampions())
            {
                if (c.Stats.IsDead) continue;
                if (c.Team == bot.Owner.Team)
                {
                    if (HealthRatio(c) >= minHp && !Support.IsChampionRecalling(c) && Vector2.Distance(c.Position, pos) <= radius)
                        healthy++;
                }
                else if (c.IsVisibleByTeam(bot.Owner.Team) && Vector2.Distance(c.Position, pos) < 1650f)
                {
                    threats++;
                }
            }
        }

        private bool ObjectiveSafe(Vector2 pos, bool baron, Champion leader, float radius, bool engaged = false)
        {
            CountObjectiveForces(pos, radius, out int healthy, out int threats, engaged ? 0.32f : 0.5f);
            // When starting an objective, also respect fading fog threat on the ThreatGrid [S5].
            if (!engaged && bot.ThreatGrid.EnemyThreatAt(pos) >= 0.85f)
                return false;
            int needed = baron ? (engaged ? 3 : 4) : 2;
            return leader.Experience.Level >= (baron ? 12 : 6) && healthy >= needed && threats == 0;
        }

        private NeutralMinion? _participating;
        private bool _engaged;

        internal void Withdraw()
        {
            if (_participating != null)
            {
                if (bot.GetUnitAIAttackTarget(out var prior) && prior == _participating)
                    bot.ClearUnitAIAttackTarget();
                BotDecisions.Write("OBJECTIVE", bot.Owner, ("what", _participating.Model), ("call", "over"), ("result", _participating.Stats.IsDead ? "taken" : "left"));
                _participating = null;
            }
            _engaged = false;
            _rallyTarget = null;
            BotTeamCoordinator.Withdraw(bot.Owner);
            if (bot._vision.PreparingObjective) bot._vision.CancelWard();
        }

        private bool JoinObjective(float now)
        {
            var call = BotTeamCoordinator.GetRally(bot.Owner.Team, now);
            if (call == null) return false;
            var target = call.Target;
            if (!target.IsVisibleByTeam(bot.Owner.Team) || !target.IsTargetable
                || HealthRatio(call.Leader) < (_engaged ? 0.32f : 0.5f) || Support.IsChampionRecalling(call.Leader)) return false;

            float distance = Vector2.Distance(bot.Owner.Position, target.Position);
            bool leader = bot.Owner == call.Leader;
            bool protect = bot.Owner.BotRole == BotRole.Support;
            var adc = protect ? bot._support.FindAdc() : null;
            var duty = ObjectiveSchedule.Assignment(bot.Owner.BotRole, false, leader);
            bool accept = distance <= 2700 && !bot.InEnemyTurretRange(target.Position, 150)
                && ObjectiveSafe(target.Position, call.Baron, call.Leader, 2700, _engaged)
                && (!protect || adc != null && !adc.Stats.IsDead && !bot._support.NeedsPeel(adc)
                    && Vector2.Distance(adc.Position, target.Position) <= 900);
            call.Respond(bot.Owner, accept, duty, now);
            if (!accept) return false;

            if (_participating != target)
            {
                _engaged = false;
                bot.TraceEvent($"committed to {target.Model} as {duty}");
            }
            _participating = target;
            if (bot._vision.PreparingObjective) bot._vision.CancelWard();

            // A human attacking the visible objective has demonstrated participation.
            // Proximity alone never counts as a reply.
            foreach (var ally in Game.ObjectManager.GetAllChampions())
                if (ally.Team == bot.Owner.Team && ally != bot.Owner && !ally.IsBot && ally != call.Leader
                    && !ally.Stats.IsDead && ally.TargetUnit == target && HealthRatio(ally) >= .5f
                    && !Support.IsChampionRecalling(ally))
                    call.Respond(ally, true, ObjectiveDuty.Damage, now);

            int startNeeded = call.Baron ? 4 : 2;
            int keepNeeded = call.Baron ? 3 : 2;
            if (_engaged && call.Confirmed(now, 1050) < keepNeeded)
            {
                _nextRally = now + 5;
                return false;
            }
            bot.Doing(call.Baron ? "group for Baron" : "group for Dragon");
            if (distance > 800)
            {
                bot._navigation.MoveVia(target.Position);
                return true;
            }
            if (Vector2.Distance(call.Leader.Position, target.Position) > 900
                || call.Confirmed(now, 1050) < (_engaged ? keepNeeded : startNeeded)
                || !ObjectiveSafe(target.Position, call.Baron, call.Leader, 1050, _engaged))
                return bot._navigation.HoldPosition();

            if (!_engaged) bot.TraceEvent($"start {target.Model}: {call.Confirmed(now, 1050)} confirmed, duty {duty}");
            _engaged = true;
            if (protect)
            {
                bot.Doing("protect objective damage dealer");
                return bot._combat.TryCastAllySpell() || bot._navigation.HoldPosition();
            }
            if (leader) bot._jungle.TrySmite(target);
            bot.SetUnitAIAttackTarget(target);
            if (!bot._combat.UseAbilitiesOn(target, isMonster: true) && !bot.IssueAttackOrder())
                bot.IssueMoveFine(bot._navigation.SafeWalkable(target.Position));
            return true;
        }

        internal bool MacroTick(float now, List<Champion> enemies)
        {
            bool acted = TryMacro(now, enemies);
            if (acted && _rotation != null) _rotatingAt = now;
            if (!acted)
            {
                if (_rotation != null && now - _rotatingAt < 0.3f)
                {
                    // Something just made us drop this rotation (often an enemy at the edge of sight). Leave it for a
                    // moment instead of stepping in and out of it on every decision.
                    _rotation = null;
                    _nextMacroScan = now + 3f;
                }
                if (_participating != null || _rallyTarget != null || bot._vision.PreparingObjective) Withdraw();
                else BotTeamCoordinator.GetRally(bot.Owner.Team, now)?.Respond(bot.Owner, false, ObjectiveDuty.Damage, now);
            }
            return acted;
        }

        private bool TryMacro(float now, List<Champion> enemies)
        {
            bool jungle = bot.Owner.BotRole == BotRole.Jungle;
            if (enemies.Count != 0 || HealthRatio(bot.Owner) < (_engaged ? 0.32f : 0.55f) || bot._combat.TickChannel()
                || Support.IsChampionRecalling(bot.Owner) || (TestUnitUnderAttack(bot.Owner) && bot.Owner.TargetUnit is not NeutralMinion && !_engaged && _rotation is not BaseTurret)
                || bot._voluntaryRecall || (!jungle && bot._vision.Destination.HasValue && !bot._vision.PreparingObjective) || bot._farming.LastHitCommitted) return false;
            // A macro attack already winding up owns this tick, including the jungler's camp evaluator.
            if (bot._navigation.IsWindingUp) return _engaged || bot._mode == Mode.Macro;
            if (jungle && (!bot._jungle.FirstClearDone || bot._jungle.CurrentCampEngaged || bot._jungle.Invading || bot._jungle.GankTarget != null
                || bot._jungle.Choice == Jungle.JungleChoice.Recall)) return false;
            if (!jungle && (bot._trading.Stance is LaneStance.Flee or LaneStance.AllIn || bot._trading.Danger >= BotSettings.Current.DangerLimit
                || bot._lane is { EnemyFront: >= 0 } lane && lane.EnemyFront < lane.AllyTurretProgress + 1100f)) return false;
            // Keep an active rally heartbeat refreshed every tick so teammates never drop out mid-Dragon/Baron.
            if (_rallyTarget is not null && _engaged) ConsiderObjective(now);
            if (now >= _nextMacroScan)
            {
                _nextMacroScan = now + 0.6f;
                _rotation = PickRotation(jungle);
                if (_rotation == null) ConsiderObjective(now);
            }
            if (TryMacroRelocate(now)) return true;
            // Defending a threatened turret and reinforcing a visible fight outrank a pit assignment.
            if (_rotation == null)
            {
                if (JoinObjective(now)) return true;
                if (bot.Owner.BotRole == BotRole.Jungle && bot._vision.JungleWardTick(now)) return true;
                if (ObjectiveSchedule.Assignment(bot.Owner.BotRole, true) == ObjectiveDuty.Vision
                    && bot.PreparingPit(now) is { } pit
                    && bot._support.FindAdc() is { } adc && !adc.Stats.IsDead && !bot._support.NeedsPeel(adc)
                    && Vector2.Distance(adc.Position, bot.Owner.Position) <= 950
                    && bot._vision.PrepareObjective(pit, now)) return true;
                return false;
            }
            Withdraw();
            if (bot.Owner.BotRole == BotRole.Support) return false;
            if (_rotation is not { Stats.IsDead: false } ally || !ally.IsVisibleByTeam(bot.Owner.Team)
                || bot.InEnemyTurretRange(ally.Position, 150)) return false;
            if (ally is BaseTurret turret)
            {
                var wave = bot.Units(turret.Position, 950f, true).OfType<LaneMinion>()
                    .Where(m => !bot.InEnemyTurretRange(m.Position, 100))
                    .OrderBy(m => Vector2.Distance(bot.Owner.Position, m.Position)).FirstOrDefault();
                if (wave == null) return false;
                if (Vector2.Distance(bot.Owner.Position, turret.Position) <= 900f)
                {
                    bot.Doing("defend allied turret");
                    return bot._navigation.Orbwalk(wave, bot._navigation.InAttackRange(wave) ? null : bot._farming.AttackSpotFor(wave));
                }
            }
            else if (Vector2.Distance(bot.Owner.Position, ally.Position) < 500f) return false;
            bot.Doing(ally is BaseTurret ? "rotate to defend" : "reinforce ally");
            bot._navigation.MoveVia(ally.Position);
            return true;
        }

        private float _rotatingAt = -10f;
        private AttackableUnit? _rotation;
        private AttackableUnit? PickRotation(bool jungle)
        {
            bool laning = !jungle && bot.InLaningPhase;
            float radius = laning ? 1900f : BotSettings.Current.RotationRange;
            var champions = Game.ObjectManager.GetAllChampions().Where(c => !c.Stats.IsDead
                && (c.Team == bot.Owner.Team || c.IsVisibleByTeam(bot.Owner.Team))).ToList();
            foreach (var ally in champions.Where(c => c.Team == bot.Owner.Team && c != bot.Owner
                && Vector2.Distance(c.Position, bot.Owner.Position) < radius).OrderBy(c => HealthRatio(c)))
            {
                // Somebody walking home needs no escort, and a wave of our own needs its owner unless the fight is worth it.
                if (HealthRatio(ally) < 0.25f || Support.IsChampionRecalling(ally)) continue;
                if (!laning && bot._order is { Job: TeamJob.Lane or TeamJob.Split or TeamJob.Cover } && bot._lane is { EnemyMinions.Count: >= 3 }
                    && Vector2.Distance(ally.Position, bot.Owner.Position) > 1500f
                    && (champions.Where(c => c.Team != bot.Owner.Team && c.TargetUnit == ally).MinBy(HealthRatio) is not { } foe
                        || bot.EstimateFight(foe, ally.Position, Vector2.Distance(ally.Position, bot.Owner.Position) / Math.Max(300f, bot.Owner.Stats.MoveSpeed.Total)).Margin < 0.1f)) continue;
                int attackers = champions.Count(c => c.Team != bot.Owner.Team && c.TargetUnit == ally);
                if (attackers > 0 && bot.ThreatGrid.NetDangerAt(ally.Position) < 2.2f
                    && champions.Count(c => c.Team != bot.Owner.Team && Vector2.Distance(c.Position, ally.Position) < 1250f)
                    <= 1 + champions.Count(c => c.Team == bot.Owner.Team && c != bot.Owner && Vector2.Distance(c.Position, ally.Position) < 1250f))
                    return ally;
            }
            // Mid wave-permission roam toward overextended/hurt side lanes [S15].
            if (bot.Owner.BotRole == BotRole.Mid && CanMidRoam(GameSeconds, out var roamTarget) && roamTarget is not null)
            {
                if (bot.ThreatGrid.NetDangerAt(roamTarget.Position) < 1.6f)
                    return roamTarget;
            }
            // Top / side-lane split-push guard: pull back if threat spikes when enemies go missing [S16].
            if (bot.Owner.BotRole == BotRole.Top && AnyOuterTurretDown && !SafeToSplitPush(bot.Owner.Position))
            {
                return null;
            }
            if (laning) return null;
            return bot.Units(bot.Owner.Position, radius, false).OfType<BaseTurret>()
                .Where(t => !t.Stats.IsDead && bot.Units(t.Position, 950f, true).OfType<LaneMinion>().Count() >= 3
                    && !champions.Any(c => c.Team == bot.Owner.Team && c != bot.Owner && Vector2.Distance(c.Position, t.Position) < 1100f))
                .OrderBy(t => Vector2.Distance(bot.Owner.Position, t.Position)).FirstOrDefault();
        }
    }
}
