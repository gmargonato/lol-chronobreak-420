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

        internal List<int>? SupportBuild()
        {
            var order = new List<int>();
            (bool isTank, bool isMage) = ReadChampionClass();

            // 4.20 support gold item lines (DATA/Items/330x.ini): Spellthief's Edge for a damage-dealing support,
            // Relic Shield for a tank/melee support (heals off minions), Ancient Coin otherwise (utility/healer).
            int goldItem = isTank ? 3302 /* Relic Shield */ : isMage ? 3303 /* Spellthief's Edge */ : 3301 /* Ancient Coin */;
            order.Add(goldItem);
            order.Add(2003); // Health Potion
            order.Add(2049); // Sightstone, if the server implements it; otherwise simply never bought

            order.Add(1001); // Boots
            if (isTank)
            {
                order.AddRange([3401, 3067, 3075]); // Remnant of the Watchers / Kindlegem->tank, Aegis of the Legion, Thornmail
            }
            else
            {
                order.AddRange([3222, 3174, 1052]); // Mikael's Crucible, Athene's Unholy Grail, Amp. Tome
            }

            return order;
        }

        /// <summary>
        /// Reads whether the champion is a tank/fighter or a mage/caster from DATA/Characters/{Champion}/{Champion}.ini
        /// (Roles=/SearchTags= lines), champion-agnostically (no champion names).
        /// </summary>
        private (bool IsTank, bool IsMage) ReadChampionClass()
        {
            string file = Path.Combine(ContentManager.ContentPath, "DATA", "Characters", bot.Owner.Model, $"{bot.Owner.Model}.ini");
            try
            {
                if (File.Exists(file))
                {
                    string text = File.ReadAllText(file);
                    string roles = ExtractIniValue(text, "Roles") + "," + ExtractIniValue(text, "SearchTags");
                    bool isTank = roles.Contains("tank", StringComparison.OrdinalIgnoreCase) ||
                                  roles.Contains("fighter", StringComparison.OrdinalIgnoreCase);
                    bool isMage = roles.Contains("mage", StringComparison.OrdinalIgnoreCase) ||
                                  roles.Contains("support", StringComparison.OrdinalIgnoreCase);
                    return (isTank, isMage);
                }
            }
            catch (Exception e)
            {
                _logger.Warn($"Bot {bot.Owner.Name}: could not read {file}: {e.Message}");
            }
            // Fall back to the one stat every champion exposes: a caster leans on mana/AP, a tank/fighter doesn't need mana.
            return (bot.Owner.Stats.ManaPoints.Total <= 0, bot.Owner.Stats.ManaPoints.Total > 0);
        }

        private static string ExtractIniValue(string iniText, string key)
        {
            foreach (string line in iniText.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                {
                    return trimmed[(key.Length + 1)..].Trim();
                }
            }
            return "";
        }
    }
}
