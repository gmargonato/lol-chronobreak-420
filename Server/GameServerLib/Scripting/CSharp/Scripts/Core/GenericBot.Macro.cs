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

        // The jungler initiates only with team vision. Never poll an unseen pit for spawn status.
        private void ConsiderObjective(float now)
        {
            if (now < _nextRally || bot.Owner.Experience.Level < 6) return;
            if (_rallyTarget != null && now - _rallyStarted > 12 && !_engaged)
            {
                _nextRally = now + 25;
                Withdraw();
                return;
            }
            if (_rallyTarget is { } active && active.IsVisibleByTeam(bot.Owner.Team) && !active.Stats.IsDead
                && Vector2.Distance(bot.Owner.Position, active.Position) <= 1000f && HealthRatio(active) < 0.98f
                && ObjectiveSafe(active.Position, _rallyBaron, bot.Owner, 1050f))
            {
                BotTeamCoordinator.Rally(bot.Owner, active, _rallyBaron, now);
                return;
            }
            if (HealthRatio(bot.Owner) < 0.7f) return;
            foreach (var camp in JungleCamps.AllCamps().Where(c => JungleCamps.Kind(c) == JungleCampKind.Epic
                && Vector2.Distance(c.Position, bot.Owner.Position) < 2400f))
            {
                string name = JungleCamps.Name(camp);
                if (name is not ("Dragon" or "Baron")) continue;
                var monster = camp.Minions.OfType<NeutralMinion>().FirstOrDefault(m => m.IsVisibleByTeam(bot.Owner.Team) && !m.Stats.IsDead && m.IsTargetable);
                if (monster == null) continue;
                bool baron = name == "Baron";
                if (!ObjectiveSafe(monster.Position, baron, bot.Owner, 2700f)) continue;
                if (_rallyTarget != monster)
                {
                    _rallyTarget = monster;
                    _rallyBaron = baron;
                    _rallyStarted = now;
                    bot.TraceEvent($"rally for {name}");
                }
                BotTeamCoordinator.Rally(bot.Owner, monster, baron, now);
                break;
            }
        }

        private bool ObjectiveSafe(Vector2 pos, bool baron, Champion leader, float radius)
        {
            int healthy = 0, threats = 0;
            foreach (var c in Game.ObjectManager.GetAllChampions())
            {
                if (c.Stats.IsDead) continue;
                if (c.Team == bot.Owner.Team)
                {
                    if (HealthRatio(c) >= 0.5f && !Support.IsChampionRecalling(c) && Vector2.Distance(c.Position, pos) <= radius)
                        healthy++;
                }
                else if (c.IsVisibleByTeam(bot.Owner.Team) && Vector2.Distance(c.Position, pos) < 1650f) threats++;
            }
            return ReadyForObjective(baron, leader.Experience.Level, healthy, threats);
        }

        private NeutralMinion? _participating;
        private bool _engaged;

        internal void Withdraw()
        {
            if (_participating != null)
            {
                if (bot.GetUnitAIAttackTarget(out var prior) && prior == _participating)
                    bot.ClearUnitAIAttackTarget();
                bot.TraceEvent($"withdrew from {_participating.Model}");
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
                || HealthRatio(call.Leader) < .5f || Support.IsChampionRecalling(call.Leader)) return false;

            float distance = Vector2.Distance(bot.Owner.Position, target.Position);
            bool leader = bot.Owner == call.Leader;
            bool protect = bot.Owner.BotRole == BotRole.Support;
            var adc = protect ? bot._support.FindAdc() : null;
            var duty = ObjectiveSchedule.Assignment(bot.Owner.BotRole, false, leader);
            bool accept = distance <= 2700 && !bot.InEnemyTurretRange(target.Position, 150)
                && ObjectiveSafe(target.Position, call.Baron, call.Leader, 2700)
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

            int needed = call.Baron ? 4 : 2;
            if (_engaged && call.Confirmed(now, 1050) < needed)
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
                || call.Confirmed(now, 1050) < needed || !ObjectiveSafe(target.Position, call.Baron, call.Leader, 1050))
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
            if (enemies.Count != 0 || HealthRatio(bot.Owner) < 0.55f || bot._combat.TickChannel()
                || Support.IsChampionRecalling(bot.Owner) || (TestUnitUnderAttack(bot.Owner) && bot.Owner.TargetUnit is not NeutralMinion && _rotation is not BaseTurret)
                || bot._voluntaryRecall || (bot._vision.Destination.HasValue && !bot._vision.PreparingObjective) || bot._farming.LastHitCommitted) return false;
            // A macro attack already winding up owns this tick, including the jungler's camp evaluator.
            if (bot._navigation.IsWindingUp) return bot._mode == Mode.Macro;
            if (jungle && (!bot._jungle.FirstClearDone || bot._jungle.CurrentCampEngaged || bot._jungle.Invading || bot._jungle.GankTarget != null
                || bot._jungle.Choice == Jungle.JungleChoice.Recall)) return false;
            if (!jungle && (bot._trading.Stance is LaneStance.Flee or LaneStance.AllIn || bot._trading.Danger >= BotSettings.Current.DangerLimit
                || bot._lane is { EnemyFront: >= 0 } lane && lane.EnemyFront < lane.AllyTurretProgress + 1100f)) return false;
            if (now >= _nextMacroScan)
            {
                _nextMacroScan = now + 0.6f;
                _rotation = PickRotation(jungle);
                if (jungle && _rotation == null) ConsiderObjective(now);
            }
            // Defending a threatened turret and reinforcing a visible fight outrank a pit assignment.
            if (_rotation == null)
            {
                if (JoinObjective(now)) return true;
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
                int attackers = champions.Count(c => c.Team != bot.Owner.Team && c.TargetUnit == ally);
                if (attackers > 0 && champions.Count(c => c.Team != bot.Owner.Team && Vector2.Distance(c.Position, ally.Position) < 1250f)
                    <= 1 + champions.Count(c => c.Team == bot.Owner.Team && c != bot.Owner && Vector2.Distance(c.Position, ally.Position) < 1250f))
                    return ally;
            }
            if (laning) return null;
            return bot.Units(bot.Owner.Position, radius, false).OfType<BaseTurret>()
                .Where(t => !t.Stats.IsDead && bot.Units(t.Position, 950f, true).OfType<LaneMinion>().Count() >= 3
                    && !champions.Any(c => c.Team == bot.Owner.Team && c != bot.Owner && Vector2.Distance(c.Position, t.Position) < 1100f))
                .OrderBy(t => Vector2.Distance(bot.Owner.Position, t.Position)).FirstOrDefault();
        }
    }
}
