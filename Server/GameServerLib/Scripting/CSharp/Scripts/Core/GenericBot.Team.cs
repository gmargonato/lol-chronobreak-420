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

/// <summary>Team play: answering invade help calls.</summary>
public partial class GenericBot
{
    internal sealed partial class TeamPlay(GenericBot bot)
    {
        internal void ProposeHelp(float now)
        {
            if (BotTeamCoordinator.GetHelpCall(bot.Owner.Team, now) is { } call)
                bot._actions.Offer(new(BotAction.Help, 90, "invade help", call.Caller, call.Position));
        }

        internal void Propose(float now)
        {
            ProposeHelp(now);
            if (!bot._farming.LastHitCommitted && (!bot._vision.Destination.HasValue || bot._vision.PreparingObjective))
                bot._actions.Offer(new(BotAction.Rotate, 65, "reinforce, defend or rally", _rotation, Rule: Interruption.Commit));
        }

        #region Team help calls

        internal bool TeamPreFight(float now, List<Champion> enemiesNear) =>
            !bot._voluntaryRecall && !Support.IsChampionRecalling(bot.Owner) && !bot._navigation.IsWindingUp && !bot._farming.LastHitCommitted
            && !bot._vision.Destination.HasValue && bot._trading.Stance is not (LaneStance.Flee or LaneStance.AllIn)
            && AnswerHelpCall(now, enemiesNear);

        /// <summary>
        /// A laner near a jungler that called for help (spotted on an invade) walks over while healthy. Once enemies
        /// are in sight the normal fight logic decides (it counts the allies around).
        /// During laning phase, supports stay between base and bot and only respond to calls very close to bot lane.
        /// </summary>
        private bool AnswerHelpCall(float now, List<Champion> enemiesNear)
        {
            if (bot.Owner.BotRole == BotRole.Jungle)
            {
                return false;
            }
            var call = BotTeamCoordinator.GetHelpCall(bot.Owner.Team, now);
            if (call is null || call.Caller == bot.Owner || HealthRatio(bot.Owner) < 0.5f || enemiesNear.Count > 0)
            {
                return false;
            }
            float maxDist = bot.Owner.BotRole == BotRole.Support && bot.InLaningPhase ? 2600f : 3500f;
            if (Vector2.Distance(bot.Owner.Position, call.Position) > maxDist)
            {
                return false;
            }
            if (bot.Owner.BotRole == BotRole.Support && bot._support.FindAdc() is { } adc && !adc.Stats.IsDead
                && Game.ObjectManager.GetAllChampions().Any(e => e.Team != bot.Owner.Team && !e.Stats.IsDead
                    && e.IsVisibleByTeam(bot.Owner.Team) && Vector2.Distance(e.Position, adc.Position) < SightRange))
            {
                return false; // the ADC is in a fight: stay and peel
            }
            bot.Doing($"help {call.Caller.Model}");
            if (Vector2.Distance(bot.Owner.Position, call.Caller.Position) > 400)
            {
                bot._navigation.MoveVia(call.Caller.Position);
            }
            return true;
        }

        #endregion
    }
}
