using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using GameServerCore;
using GameServerCore.Enums;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.Logging;
using log4net;
using Newtonsoft.Json.Linq;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>The old simple farming/sieging fallback, used only by the jungler (laners use GenericBot.Lane.cs).</summary>
public partial class GenericBot
{
    internal sealed partial class Farming
    {
        #region Farming and sieging

        internal bool LegacyFarmOrSiege()
        {
            // Missing lane geometry must not turn a support into a wave farmer.
            if (bot.Owner.BotRole == BotRole.Support)
            {
                return false;
            }

            float myDamage = bot.Owner.Stats.AttackDamage.Total;
            float range = bot.Owner.GetTotalAttackRange();

            var minions = bot.Units(bot.Owner.Position, 900, enemies: true).OfType<Minion>().Where(m => m is LaneMinion).ToList();
            if (minions.Count > 0)
            {
                // Last hit first; otherwise push with the lowest-health minion that our wave can hold.
                var target = minions
                    .Where(m => bot.EnemyTurretCovering(m.Position) is not { } t || bot.TurretIsTanked(t))
                    .OrderBy(m => m.Stats.CurrentHealth)
                    .FirstOrDefault();
                if (target is not null)
                {
                    bot._mode = Mode.Lane;
                    bot.SetUnitAIAttackTarget(target);

                    // Spend abilities on the wave only when bold and rich in mana.
                    bool manaRich = !bot.UsesMana || bot.ManaRatio() > bot.Style.AbilityFarmMana;
                    // Don't nuke the wave down (pushing the lane) when we're already ahead of our own minions
                    // and alone: that just invites a gank. Only ability-farm with our wave actually there.
                    bool aloneAndPushed = bot._view.Allies.Count == 0;
                    if (manaRich && bot.Style.AbilityFarm && minions.Count >= 3 && !aloneAndPushed)
                    {
                        foreach (int slot in new[] { 0, 2 })
                        {
                            if (bot.Owner.Spells[slot]?.SpellData.TargetingType is TargetingType.SelfAOE or TargetingType.Location or TargetingType.Area
                                && bot._combat.TryCastOn(slot, target))
                            {
                                return true;
                            }
                        }
                    }

                    // Wait for the last hit if the minion is not low yet and our minions are hitting it.
                    bool lastHit = target.Stats.CurrentHealth <= myDamage * 1.05f;
                    bool almost = target.Stats.CurrentHealth <= myDamage * 2.2f;
                    if (lastHit || !almost || Vector2.Distance(target.Position, bot.Owner.Position) > range + 150)
                    {
                        bot.IssueAttackOrder();
                    }
                    return true;
                }
            }

            // Hit an enemy turret or building that friendly minions are tanking.
            var structure = bot.Units(bot.Owner.Position, 1000, enemies: true)
                .Where(u => u is BaseTurret or Inhibitor or Nexus)
                .OrderBy(u => Vector2.Distance(u.Position, bot.Owner.Position))
                .FirstOrDefault();
            if (structure is BaseTurret turret ? bot.TurretIsTanked(turret) && turret.TargetUnit != bot.Owner : structure is not null)
            {
                bot._mode = Mode.Lane;
                bot.SetUnitAIAttackTarget(structure!);
                bot.IssueAttackOrder();
                return true;
            }
            return false;
        }

        #endregion
    }
}
