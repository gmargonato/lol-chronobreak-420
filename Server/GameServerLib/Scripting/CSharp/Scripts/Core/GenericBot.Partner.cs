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

public partial class GenericBot
{
    internal sealed partial class Support
    {
        /// <summary>
        /// The team's ADC (searched map-wide so post-lane supports can always rejoin them):
        /// 1. A bot explicitly assigned <see cref="BotRole.Adc"/>.
        /// 2. A human ally who does not carry Smite (e.g. a human playing ADC with 4 bots), preferring marksmen/attackers.
        /// 3. Fallback: nearest non-jungler ally champion.
        /// </summary>
        internal Champion? FindAdc()
        {
            var allies = Game.ObjectManager.GetAllChampions()
                .Where(c => c.Team == bot.Owner.Team && c != bot.Owner)
                .ToList();
            if (allies.Count == 0)
            {
                return null;
            }

            // 1. Explicit bot ADC.
            var botAdc = allies.FirstOrDefault(c => c.IsBot && c.BotRole == BotRole.Adc);
            if (botAdc is not null)
            {
                return botAdc;
            }

            // 2. Human ally without Smite (typical when the human player is ADC alongside a bot support).
            var humanNonJunglers = allies.Where(c => !c.IsBot && !HasSmite(c)).ToList();
            if (humanNonJunglers.Count == 1)
            {
                return humanNonJunglers[0];
            }
            if (humanNonJunglers.Count > 1)
            {
                return humanNonJunglers
                    .OrderByDescending(c => IsMarksmanChampion(c.Model))
                    .ThenBy(c => Vector2.Distance(c.Position, bot.Owner.Position))
                    .First();
            }

            // 3. Fallback: nearest non-jungler ally, or any ally.
            return allies
                .OrderByDescending(c => c.BotRole != BotRole.Jungle && !HasSmite(c))
                .ThenBy(c => Vector2.Distance(c.Position, bot.Owner.Position))
                .FirstOrDefault();
        }

        private static bool IsMarksmanChampion(string championModel)
        {
            var (roles, tags) = Jungle.ReadChampionRoles(championModel);
            return tags.Contains("marksman") || roles.Contains("ATTACKER");
        }

        /// <summary>
        /// Trinket-only support builds matched to <see cref="GetSupportArchetype"/> (no Sightstone or bought wards).
        /// Prioritizes stats, passives, and auras that provide immediate value without requiring item-active AI.
        /// </summary>
        internal List<int> SupportBuild() => GetSupportArchetype() switch
        {
            // Tank / Engage (Leona, Alistar, Blitzcrank, Taric, Braum):
            // Relic Shield -> Potion -> Ninja Tabi -> Face of the Mountain -> Locket -> Frozen Heart -> Randuin's -> Spirit Visage
            SupportArchetype.Aggressive => [3302, 2003, 3047, 3401, 3190, 3110, 3143, 3065],
            // AP / Mage Poke (Morgana, Lux, Brand, Annie, Zyra, Karma):
            // Spellthief's Edge -> Potion -> Sorcerer's Shoes -> Morellonomicon -> Frost Queen's Claim -> Rabadon's -> Zhonya's -> Void Staff
            SupportArchetype.Poke => [3303, 2003, 3020, 3165, 3092, 3089, 3157, 3135],
            // Enchanter / Utility (Janna, Soraka, Sona, Nami, Lulu, Thresh):
            // Ancient Coin -> Potion -> Ionian Boots -> Ardent Censer -> Locket -> Athene's -> Talisman -> Zeke's Herald
            _ => [3301, 2003, 3158, 3504, 3190, 3174, 3069, 3050],
        };
    }
}
