using System;
using System.Collections.Generic;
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

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>Fighting, ability casting and summoner spells. Champion-agnostic: reads targeting data, never champion names.</summary>
public partial class GenericBot
{
    internal sealed partial class Combat(GenericBot bot)
    {
        // Per champion-spell-slot bookkeeping for recast handling (e.g. a spin that can be cancelled early,
        // or a placed zone that can be detonated). None of this is champion-specific: it only remembers what
        // name/position was in a slot the first time we saw it ready, so a later different name in the same
        // slot is recognised as "this is now a recast".
        private readonly Dictionary<int, string> _baseSpellName = new();
        private readonly Dictionary<int, Vector2> _castAnchor = new();
        private Champion? _comboTarget;
        private float _comboReadyAt;

        #region Fighting

        internal Champion? PickChampionTarget(List<Champion> enemiesNear)
        {
            if (enemiesNear.Count == 0)
            {
                return null;
            }

            float myHp = HealthRatio(bot.Owner);
            int allies = bot.Units(bot.Owner.Position, SightRange, enemies: false).OfType<Champion>().Count() + 1;
            int enemies = enemiesNear.Count;

            var target = enemiesNear
                .OrderBy(c => HealthRatio(c) + Vector2.Distance(c.Position, bot.Owner.Position) / 4000f)
                .First();

            float advantage = myHp - HealthRatio(target) + 0.15f * (allies - enemies);
            bool canKillSoon = HealthRatio(target) < bot.Style.KillThreshold;
            float reach = bot.Owner.GetTotalAttackRange() + bot.Style.ChaseReach;
            bool inReach = Vector2.Distance(target.Position, bot.Owner.Position) - target.CollisionRadius - bot.Owner.CollisionRadius <= reach;

            if (!inReach && !canKillSoon)
            {
                return null;
            }

            // Never chase into an enemy turret that is not busy with minions, unless it's a quick execute while healthy.
            var turret = bot.EnemyTurretCovering(target.Position);
            if (turret is not null && !bot.TurretIsTanked(turret)
                && !(HealthRatio(target) < 0.22f && myHp > 0.70f && Vector2.Distance(target.Position, bot.Owner.Position) <= bot.Owner.GetTotalAttackRange() + 250f))
            {
                return null;
            }

            if (bot.Kit.Escape(myHp, enemies, allies - 1, bot.UltimateReady)) return null;
            return advantage + bot.Kit.OpeningBonus(bot.Owner.Experience.Level, bot.UltimateReady)
                >= bot.EngageAdvantage || canKillSoon ? target : null;
        }

        internal void Fight(Champion target)
        {
            bot._mode = Mode.Fight;

            // Mid-channel: keep channelling (or cancel) instead of issuing any other order.
            if (TickChannel())
            {
                return;
            }

            bot.SetUnitAIAttackTarget(target);
            UseOffensiveSummoners(target);

            // Support ally first (a shield/heal lands better before damage than after), then recast
            // decisions on slots already in a "second stage", then the normal offensive rotation.
            if (TryCastAllySpell())
            {
                return;
            }
            if (TryRecast())
            {
                return;
            }

            foreach (int slot in bot.Kit.Offense)
            {
                if (TryOffensiveSpell(slot, target, isUltimate: slot == 3))
                {
                    bot.TraceEvent($"cast {bot.Owner.Spells[slot]?.SpellName} on {target.Model} ({HealthRatio(target):P0} hp)");
                    return;
                }
            }
            bot.IssueAttackOrder();
        }

        /// <summary>
        /// Casts an ability at <paramref name="target"/> if it is ready and the target is in range for its kind of targeting.
        /// Aims line/area/direction spells with simple lead prediction instead of only point-and-click casting.
        /// </summary>
        internal bool TryCastOn(int slot, AttackableUnit target, bool isUltimate = false) =>
            TryCast(slot, target, isUltimate, null);

        internal bool TryOffensiveSpell(int slot, Champion target, bool isUltimate = false)
        {
            if (target.Team == bot.Owner.Team || !target.IsVisibleByTeam(bot.Owner.Team) || target.Stats.IsDead)
                return false;
            var kit = bot.Kit;
            if (kit.Style != CombatStyle.Generic)
            {
                if (!kit.Offense.Contains(slot) || bot.Owner.Spells[slot] is not { Level: > 0 } spell) return false;
                float hp = HealthRatio(target);
                if (bot.UsesMana && !kit.CanSpend(bot.Owner.Stats.CurrentMana, bot.Owner.Stats.ManaPoints.Total,
                        spell.ManaCost, hp <= bot.Style.KillThreshold)) return false;
                if ((slot is 2 or 3) && !kit.CanInitiate(slot, hp,
                        bot.Units(target.Position, 1000, false).OfType<Champion>().Count(),
                        bot.InEnemyTurretRange(target.Position, 100))) return false;
            }
            return TryCast(slot, target, isUltimate, bot.Owner.BotRole == BotRole.Support ? null : target);
        }

        internal void ResetCombo()
        {
            _comboTarget = null;
            _comboReadyAt = 0f;
        }

        private bool ComboReady(Champion target, float now) =>
            bot._skill.Combo >= 1f || _comboTarget != target || now >= _comboReadyAt;

        private void RememberComboCast(Champion target, float now)
        {
            if (bot._skill.Combo >= 1f)
            {
                return;
            }
            _comboTarget = target;
            _comboReadyAt = now + (1f - bot._skill.Combo) * 0.8f;
        }

        private bool TryCast(int slot, AttackableUnit target, bool isUltimate, Champion? offensiveTarget)
        {
            Spell? spell = bot.Owner.Spells[slot];
            if (spell is null || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
            {
                return false;
            }
            RememberBaseName(slot, spell);
            var data = spell.SpellData;

            var hints = Hints(spell);
            bool? wants = hints?.BotWantsCast(target);
            // An order the script itself refuses would only queue up and walk us to the target.
            if (wants == false || spell.Script?.CanCast() == false)
            {
                return false;
            }
            var toggle = hints?.BotToggle;
            if (toggle is not null)
            {
                if (toggle.On && wants != true || !toggle.On && !CanSustain(toggle) || !ToggleSettled(slot))
                {
                    return false; // already on, can't pay for it, or only just switched
                }
            }
            // The data calls many one-shot and recast spells toggles. While the effect is up, pressing again wastes it.
            else if (data.IsToggleSpell && wants != true && IsToggleActive(slot, spell))
            {
                return false;
            }
            if (data.ChannelDuration.Max() > 0 && hints is not { BotRange: > 0f })
            {
                return TryStartOffensiveChannel(slot, spell, data, target);
            }
            if (isUltimate && toggle is null && target is Champion && HealthRatio(target) > bot.Style.UltimateHoldHealth && HealthRatio(bot.Owner) > 0.4f)
            {
                return false; // save the ultimate for a kill or for saving ourselves
            }

            if (offensiveTarget is not null && data.TargetingType is (TargetingType.Self or TargetingType.SelfAOE)
                && !data.Flags.HasFlag(SpellDataFlags.AffectEnemies))
            {
                offensiveTarget = null;
            }

            float now = GameSeconds;
            if (offensiveTarget is not null && !ComboReady(offensiveTarget, now))
            {
                return false;
            }

            // A buff for allies is refused on an enemy (or lands on nobody): not an attack.
            if (target.Team != bot.Owner.Team && target.Team != TeamId.TEAM_NEUTRAL && wants != true && !Harms(spell)
                && data.TargetingType is not (TargetingType.Self or TargetingType.SelfAOE))
            {
                return false;
            }

            float range = SpellReach(spell);
            float radius = data.CastRadius.ElementAtOrDefault(Math.Max(0, spell.Level - 1));
            Vector2 predicted = PredictPosition(target, range, data.MissileSpeed);

            switch (data.TargetingType)
            {
                case TargetingType.Self:
                case TargetingType.SelfAOE:
                {
                    float distance = Vector2.Distance(bot.Owner.Position, target.Position) - target.CollisionRadius - bot.Owner.CollisionRadius;
                    float effRadius = data.TargetingType == TargetingType.SelfAOE
                        ? Math.Max(radius, Math.Max(range, 300))
                        : Math.Max(bot.Owner.GetTotalAttackRange() + 200, radius);
                    if (wants != true && distance > effRadius)
                    {
                        return false;
                    }
                    break;
                }
                case TargetingType.Target:
                case TargetingType.LineTargetToCaster:
                case TargetingType.TargetOrLocation:
                {
                    // A unit-targeted spell that can't affect this kind of unit (e.g. a monster-only "eat" ability
                    // on a champion) is refused by the engine; don't waste the decision on it.
                    var unitFlags = SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectTurrets;
                    if ((data.Flags & unitFlags) != 0 && target is Champion && !data.Flags.HasFlag(SpellDataFlags.AffectHeroes))
                    {
                        return false;
                    }
                    float distance = Vector2.Distance(bot.Owner.Position, target.Position) - target.CollisionRadius - bot.Owner.CollisionRadius;
                    if (distance > Math.Max(range, 150))
                    {
                        return false;
                    }
                    break;
                }
                case TargetingType.Direction:
                case TargetingType.Area:
                case TargetingType.Cone:
                case TargetingType.Location:
                case (TargetingType)10 when hints is { BotRange: > 0f }: // a vector cast such as Azir's Q
                {
                    if (hints?.BotAim(target) is { } scriptAim)
                    {
                        bot.SetUnitAIAttackTarget(target);
                        var scripted = BotAimTrace.Enabled ? TraceAim(slot, spell, target, scriptAim, scriptAim, true) : null;
                        bool castScript = bot.CastPositionSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot,
                            scriptAim.ToVector3(0));
                        scripted?.Ordered(castScript);
                        return CompleteCast(castScript, scriptAim);
                    }
                    float maxReach = data.TargetingType == TargetingType.Area
                        ? range + radius * 0.7f
                        : range + target.CollisionRadius;
                    if (Vector2.Distance(bot.Owner.Position, predicted) > maxReach)
                    {
                        return false;
                    }
                    Vector2 aim = offensiveTarget is null ? predicted : SkillshotAim(predicted, maxReach);
                    // Clamp cast position inside the engine's actual CastRange so Spell.TryCast never rejects
                    // an AoE or skillshot aimed at a target slightly past CastRange yet inside the spell's radius.
                    float engineMax = Math.Max(50f, spell.CastRange - 5f);
                    Vector2 toAim = aim - bot.Owner.Position;
                    if (toAim.Length() > engineMax && toAim.LengthSquared() > 1f)
                    {
                        aim = bot.Owner.Position + Vector2.Normalize(toAim) * engineMax;
                    }

                    bot.SetUnitAIAttackTarget(target);
                    var traced = BotAimTrace.Enabled ? TraceAim(slot, spell, target, predicted, aim, false) : null;
                    bool castAim = bot.CastPositionSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot, aim.ToVector3(0));
                    traced?.Ordered(castAim);
                    return CompleteCast(castAim, aim);
                }
                case TargetingType.DragDirection:
                {
                    // Start near the target's current position and drag the line out along its direction
                    // of travel, so the tail of the drag still threatens where it is heading.
                    Vector2 start = target.Position;
                    Vector2 travel = predicted - start;
                    Vector2 end = travel.LengthSquared() > 1 ? start + Vector2.Normalize(travel) * Math.Max(range * 0.5f, 200) : start;
                    if (Vector2.Distance(bot.Owner.Position, start) > range + radius * 0.5f)
                    {
                        return false;
                    }
                    Vector2 aim = offensiveTarget is null ? start : SkillshotAim(start, range + radius * 0.5f);

                    bot.SetUnitAIAttackTarget(target);
                    Spell? s = bot.Owner.Spells[slot];
                    var dragged = BotAimTrace.Enabled && s is not null ? TraceAim(slot, s, target, start, aim, false) : null;
                    bool cast = s is not null && TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot)
                        && s.TryCast(null, aim.ToVector3(0), (end + (aim - start)).ToVector3(0));
                    dragged?.Ordered(cast);
                    return CompleteCast(cast, aim);
                }
                default:
                    return false;
            }

            bot.SetUnitAIAttackTarget(target);
            bool result = bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot);
            return CompleteCast(result, target.Position);

            bool CompleteCast(bool cast, Vector2 anchor)
            {
                if (!cast)
                {
                    return false;
                }
                _castAnchor[slot] = anchor;
                if (toggle is not null)
                {
                    _toggleNext[slot] = now + 1f;
                }
                if (offensiveTarget is not null)
                {
                    RememberComboCast(offensiveTarget, now);
                }
                return true;
            }
        }

        /// <summary>BOT_AIM_LOG: records an aimed cast just before it is ordered. <paramref name="predicted"/> is the aim without noise.</summary>
        private BotAimTrace.Cast TraceAim(int slot, Spell spell, AttackableUnit target, Vector2 predicted, Vector2 aim, bool scripted)
        {
            // Same clamp as the real aim, so the only difference between the two is the noise.
            var toPredicted = predicted - bot.Owner.Position;
            float engineMax = Math.Max(50f, spell.CastRange - 5f);
            if (toPredicted.Length() > engineMax) predicted = bot.Owner.Position + Vector2.Normalize(toPredicted) * engineMax;
            float speed = spell.SpellData.MissileSpeed;
            string assumed = scripted ? "script"
                : $"speed={speed:0} time={LeadTime(Vector2.Distance(bot.Owner.Position, target.Position), speed):0.00}";
            return BotAimTrace.Aim(bot.Owner, slot, spell, target, predicted, aim, assumed);
        }

        /// <summary>Offsets an aimed cast laterally, within the spell's reach.</summary>
        private Vector2 SkillshotAim(Vector2 predicted, float range)
        {
            var ray = predicted - bot.Owner.Position;
            float distance = ray.Length();
            if (bot._skill.Accuracy >= 1f || distance < 1f)
            {
                return predicted;
            }

            Vector2 side = new Vector2(-ray.Y, ray.X) / distance;
            float error = Math.Min(distance, 400f) * (1f - bot._skill.Accuracy);
            var aim = ray + side * ((bot._mechanics.NextSingle() * 2f - 1f) * error);
            if (aim.LengthSquared() > range * range)
            {
                aim = Vector2.Normalize(aim) * range;
            }
            return bot.Owner.Position + aim;
        }

        /// <summary>
        /// A self-centred/AoE channel (e.g. a long channelled ultimate) is worth starting offensively when
        /// several enemies are caught in it, they are slowed/immobile or low, and few enough of them remain
        /// that hard CC interrupting us is unlikely. Otherwise only the existing defensive (low-health) use applies.
        /// </summary>
        private bool TryStartOffensiveChannel(int slot, Spell spell, SpellData data, AttackableUnit primaryTarget)
        {
            if (data.TargetingType == TargetingType.Self && HealthRatio(bot.Owner) <= 0.5f)
            {
                bot.SetUnitAIAttackTarget(bot.Owner);
                return bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot);
            }
            if (data.TargetingType != TargetingType.Self && data.TargetingType != TargetingType.SelfAOE)
            {
                return false; // directed channels need champion-specific aiming
            }

            float radius = Math.Max(data.CastRadius.ElementAtOrDefault(Math.Max(0, spell.Level - 1)), spell.CastRange);
            var caught = bot.EnemyChampions(radius).ToList();
            if (caught.Count == 0)
            {
                return false;
            }
            bool worthwhile = caught.Any(e => HealthRatio(e) < bot.Style.KillThreshold)
                || caught.Count(e => IsCrowdControlled(e) || HasMovementImpairment(e)) >= Math.Min(2, caught.Count);
            int totalEnemiesNear = bot.EnemyChampions(SightRange).Count();
            bool safeToChannel = totalEnemiesNear <= caught.Count + 1; // not walking into a crowd that can interrupt us
            if (!worthwhile || !safeToChannel)
            {
                return false;
            }
            bot.SetUnitAIAttackTarget(bot.Owner);
            return bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot);
        }

        /// <summary>Records the first ability name ever seen in a slot, so a later swap can be recognised as a recast.</summary>
        private void RememberBaseName(int slot, Spell spell)
        {
            // Never a baseline: the first ability back in the slot would look like the recast.
            if (Hints(spell) is { BotUsesRecast: false })
            {
                return;
            }
            if (!_baseSpellName.TryGetValue(slot, out string? name) || bot.Owner.GetBuffsWithName(name).Count == 0)
            {
                _baseSpellName[slot] = spell.SpellName;
            }
        }

        /// <summary>
        /// Decides whether to recast a slot whose ability name changed from its remembered baseline (a spin that
        /// can be cancelled early, a placed zone that can be detonated, etc). Detonate/stop when an enemy champion
        /// is inside the effect's radius around the anchor it was cast at (or self, for self-centred effects);
        /// otherwise let it run its course rather than getting stuck re-casting every tick.
        /// </summary>
        private bool TryRecast()
        {
            for (int slot = 0; slot < 4; slot++)
            {
                Spell? spell = bot.Owner.Spells[slot];
                if (spell is null || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                {
                    continue;
                }
                if (!_baseSpellName.TryGetValue(slot, out string? baseName) || spell.SpellName == baseName
                    || Hints(spell) is { BotUsesRecast: false })
                {
                    continue; // not in a recast state
                }

                Vector2 anchor = _castAnchor.GetValueOrDefault(slot, bot.Owner.Position);
                float radius = Math.Max(spell.SpellData.CastRadius.ElementAtOrDefault(Math.Max(0, spell.Level - 1)), 325);
                bool enemyInside = bot.EnemyChampions(SightRange).Any(e => Vector2.Distance(e.Position, anchor) <= radius);
                float remaining = bot.Owner.GetBuffsWithName(baseName).Select(b => b.RemainingDuration).DefaultIfEmpty(float.MaxValue).Min();
                bool aboutToExpire = remaining < 0.4f;

                if (enemyInside || aboutToExpire)
                {
                    bot.SetUnitAIAttackTarget(bot.Owner);
                    if (bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Casts a self/ally buff (shield, heal, attack-speed or movement-speed boost) on the most useful target.</summary>
        internal bool TryCastAllySpell()
        {
            for (int slot = 0; slot < 4; slot++)
            {
                Spell? spell = bot.Owner.Spells[slot];
                if (spell is null || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                {
                    continue;
                }
                var data = spell.SpellData;
                if (data.ChannelDuration.Max() > 0 || !data.Flags.HasFlag(SpellDataFlags.AffectFriends))
                {
                    continue;
                }
                if (data.TargetingType is TargetingType.Self or TargetingType.SelfAOE)
                {
                    continue; // these are cast in the normal fight loop already
                }
                if (data.IsToggleSpell && Harms(spell))
                {
                    continue; // attacks and dashes that merely list allies in their data (Vayne and Riven Q)
                }

                var ally = BestAllyForBuff(SpellReach(spell));
                if (ally is null || Hints(spell)?.BotWantsCast(ally) == false)
                {
                    continue;
                }

                bool cast = data.TargetingType switch
                {
                    TargetingType.Target or TargetingType.TargetOrLocation or TargetingType.LineTargetToCaster
                        => CastOn(spell, slot, ally),
                    TargetingType.Direction or TargetingType.Area or TargetingType.Location or TargetingType.Cone
                        => bot.CastPositionSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot, ally.Position3D),
                    _ => false
                };
                if (cast)
                {
                    if (BotAimTrace.Enabled && data.TargetingType is TargetingType.Direction or TargetingType.Area
                            or TargetingType.Location or TargetingType.Cone)
                        BotAimTrace.Other(bot.Owner, slot, spell, "ally-buff", ally);
                    _castAnchor[slot] = ally.Position;
                    return true;
                }
            }
            return false;

            bool CastOn(Spell spell, int slot, AttackableUnit ally)
            {
                bot.SetUnitAIAttackTarget(ally);
                return bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot);
            }
        }

        /// <summary>The nearby ally most worth buffing: one fighting, else the lowest-health one, else self.</summary>
        private AttackableUnit? BestAllyForBuff(float range)
        {
            var allies = bot.Units(bot.Owner.Position, Math.Max(range, 300), enemies: false).OfType<Champion>().ToList();
            allies.Add(bot.Owner);
            var fighting = allies.Where(a => TestUnitUnderAttack(a) || (a is ObjAIBase ai && ai.TargetUnit is Champion)).ToList();
            var pool = fighting.Count > 0 ? fighting : allies;
            return pool.OrderBy(HealthRatio).FirstOrDefault();
        }

        /// <summary>
        /// Reactive self defence: shields/spell-shields/heals cast in response to incoming burst rather than at fight
        /// start. Returns true if a defensive cast was made (and the caller should hold off on other actions this tick).
        /// </summary>
        internal bool UseReactiveDefense(float now)
        {
            bool threatened = bot.RecentDamageRatio(now, 0.6f) >= bot.Style.BurstRetreat * 0.6f
                || bot.EnemyChampions(900).Any(IsCastingAtUs);
            if (!threatened)
            {
                return false;
            }
            for (int slot = 0; slot < 4; slot++)
            {
                Spell? spell = bot.Owner.Spells[slot];
                if (spell is null || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                {
                    continue;
                }
                var data = spell.SpellData;
                if (data.TargetingType is not (TargetingType.Self or TargetingType.SelfAOE) || data.ChannelDuration.Max() > 0)
                {
                    continue;
                }
                // None of the toggles and attack steroids is a shield, and a second press can switch one off.
                if (data.IsToggleSpell || Hints(spell) is { } hints
                    && (hints.BotToggle is not null || hints.BotWantsCast(bot.Owner) == false))
                {
                    continue;
                }
                bot.SetUnitAIAttackTarget(bot.Owner);
                if (bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>True if a self-toggle spell is currently active (via engine Toggle flag or its active toggle buff).</summary>
        private bool IsToggleActive(int slot, Spell spell) =>
            spell.Toggle
            || (bot.Owner.Buffs is not null
                && (bot.Owner.GetBuffsWithName(spell.SpellName).Count > 0
                    || bot.Owner.Buffs.All().Any(b => b.Script is BuffScript bs && bs.MetaData.SpellToggleSlot == slot + 1)));

        private readonly float[] _toggleNext = new float[4];

        /// <summary>
        /// Whether we can pay for a sustained ability: clearly more to switch it on than to leave it on,
        /// so it doesn't flicker around one threshold.
        /// </summary>
        private bool CanSustain(BotToggle toggle) => toggle.Free || (toggle.CostsHealth
            ? HealthRatio(bot.Owner) >= (toggle.On ? 0.25f : 0.40f)
            : bot.ManaRatio() >= (toggle.On ? 0.18f : 0.28f));

        private bool ToggleSettled(int slot) => GameSeconds >= _toggleNext[slot];

        /// <summary>Whether anything worth hitting is still in reach of an ability that is on.</summary>
        private bool ToggleInUse(int slot, Spell spell, BotToggle toggle, bool inCombat)
        {
            Vector2 origin = spell.SpellData.TargetingType is TargetingType.Self or TargetingType.SelfAOE
                ? bot.Owner.Position
                : _castAnchor.GetValueOrDefault(slot, bot.Owner.Position);
            float reach = toggle.Reach + (inCombat ? 400f : 200f);
            return bot.EnemyChampions(SightRange).Any(e => Vector2.Distance(e.Position, origin) <= reach)
                || bot.Owner.TargetUnit is NeutralMinion { Stats.IsDead: false } monster
                    && Vector2.Distance(monster.Position, origin) <= reach
                || toggle.Waves && (toggle.CostsHealth || bot.ManaRatio() >= 0.5f)
                    && bot.Units(origin, toggle.Reach, enemies: true).OfType<LaneMinion>().Count() >= 3;
        }

        /// <summary>Switches off sustained abilities (auras, trails, storms) that hit nothing or that we can't afford.</summary>
        internal void DisableTogglesIfIdle(bool inCombat)
        {
            for (int slot = 0; slot < 4; slot++)
            {
                Spell? spell = bot.Owner.Spells[slot];
                if (spell is null || Hints(spell)?.BotToggle is not { On: true, Free: false } toggle || !ToggleSettled(slot)
                    || CanSustain(toggle) && ToggleInUse(slot, spell, toggle, inCombat)
                    || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                {
                    continue;
                }
                bot.SetUnitAIAttackTarget(bot.Owner);
                if (bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                {
                    _toggleNext[slot] = GameSeconds + 1f;
                }
            }
        }

        /// <summary>Presses abilities whose script wants them up at all times, such as a bot Draven's first axe.</summary>
        internal void KeepUp()
        {
            if (bot.Owner.ShopEnabled || Support.IsChampionRecalling(bot.Owner) || TickChannel())
            {
                return;
            }
            for (int slot = 0; slot < 4; slot++)
            {
                Spell? spell = bot.Owner.Spells[slot];
                if (spell is null || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot)
                    || Hints(spell)?.BotKeepUp != true || !ToggleSettled(slot))
                {
                    continue;
                }
                bot.SetUnitAIAttackTarget(bot.Owner);
                if (bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                {
                    _toggleNext[slot] = GameSeconds + 1f;
                }
            }
        }

        /// <summary>True while a slot is mid-recast-able channel/spin and should keep us from issuing other orders.</summary>
        internal bool TickChannel()
        {
            for (int slot = 0; slot < 4; slot++)
            {
                Spell? spell = bot.Owner.Spells[slot];
                if (spell is not null && spell.State == SpellState.CHANNELING)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Leads a moving target: aims where it will be after the missile (or a flat 0.25s) travels, clamped to range.</summary>
        internal Vector2 PredictPosition(AttackableUnit target, float range, float missileSpeed)
        {
            Vector2 current = target.Position;
            Vector2 dest = target.Waypoints is { Count: > 1 } wp ? wp[1] : (target.Waypoints is { Count: > 0 } wp0 ? wp0[^1] : current);
            Vector2 travel = dest - current;
            float targetSpeed = target is AttackableUnit u ? GetUnitMoveSpeed(u) : 0;
            if (travel.LengthSquared() < 1 || targetSpeed <= 0)
            {
                Vector2 toCur = current - bot.Owner.Position;
                if (toCur.Length() > range && toCur.LengthSquared() > 1f)
                {
                    return bot.Owner.Position + Vector2.Normalize(toCur) * range;
                }
                return current;
            }
            Vector2 dir = Vector2.Normalize(travel);
            float distanceToUs = Vector2.Distance(bot.Owner.Position, current);
            float travelTime = LeadTime(distanceToUs, missileSpeed);
            float leadDistance = Math.Min(targetSpeed * travelTime, Vector2.Distance(current, dest));
            Vector2 predicted = current + dir * leadDistance;

            // Never aim beyond our own cast range.
            Vector2 toPredicted = predicted - bot.Owner.Position;
            if (toPredicted.Length() > range && toPredicted.LengthSquared() > 0)
            {
                predicted = bot.Owner.Position + Vector2.Normalize(toPredicted) * range;
            }
            return predicted;
        }

        // Account for typical cast wind-up (~0.22s) plus missile travel time for crisp skillshot leads.
        private static float LeadTime(float distance, float missileSpeed) =>
            Math.Clamp(missileSpeed > 0 ? 0.22f + distance / missileSpeed : 0.28f, 0f, 1.5f);

        private static float GetUnitMoveSpeed(AttackableUnit unit) => unit.Stats.MoveSpeed.Total;

        private static bool IsCrowdControlled(AttackableUnit unit) =>
            unit.Status.HasFlag(StatusFlags.Stunned) || unit.Status.HasFlag(StatusFlags.Rooted)
            || unit.Status.HasFlag(StatusFlags.Netted) || unit.Status.HasFlag(StatusFlags.Sleep)
            || unit.Status.HasFlag(StatusFlags.Taunted) || unit.Status.HasFlag(StatusFlags.Feared)
            || unit.Status.HasFlag(StatusFlags.Charmed) || unit.Status.HasFlag(StatusFlags.Suppressed);

        /// <summary>No generic "slowed" flag; a unit unable to move at all (rooted/etc) counts as immobile too.</summary>
        private static bool HasMovementImpairment(AttackableUnit unit) =>
            !unit.Status.HasFlag(StatusFlags.CanMove) || IsCrowdControlled(unit);

        /// <summary>True if an enemy champion is currently mid-cast or mid-channel on any of its abilities.</summary>
        private static bool IsCastingAtUs(Champion enemy)
        {
            for (int slot = 0; slot < 4; slot++)
            {
                if (enemy.Spells[slot]?.State is SpellState.CASTING or SpellState.CHANNELING)
                {
                    return true;
                }
            }
            return false;
        }

        internal void UseOffensiveSummoners(Champion target)
        {
            float distance = Vector2.Distance(bot.Owner.Position, target.Position);
            float igniteDmg = 50f + 20f * bot.Owner.Experience.Level;
            for (int i = 0; i < 2; i++)
            {
                TryCastSummoner(i, target, (name, dist) => name switch
                {
                    "SummonerDot" => dist <= 600 && (HealthRatio(target) <= 0.42f || target.Stats.CurrentHealth <= igniteDmg * 1.4f),
                    "SummonerExhaust" => dist <= 650 && (target.TargetUnit is Champion || HealthRatio(target) <= 0.45f),
                    _ => false
                }, distance);
            }
        }

        internal void UseDefensiveSummoners(List<Champion> enemiesNear)
        {
            float hp = HealthRatio(bot.Owner);
            for (int i = 0; i < 2; i++)
            {
                TryCastSummoner(i, bot.Owner, (name, _) => name switch
                {
                    "SummonerHeal" or "SummonerBarrier" => hp <= 0.2f && enemiesNear.Count > 0,
                    "SummonerBoost" => !bot.Owner.CanMove() && enemiesNear.Count > 0,
                    _ => false
                }, 0);
            }
        }

        /// <summary>Casts summoner slot <paramref name="index"/> on <paramref name="target"/> if <paramref name="shouldUse"/> allows it.</summary>
        private bool TryCastSummoner(int index, AttackableUnit target, Func<string, float, bool> shouldUse, float distance)
        {
            Spell? spell = bot.Owner.Spells[(int)SpellSlotType.SummonerSpellSlots + index];
            if (spell is null || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_SUMMONER, index))
            {
                return false;
            }
            if (!shouldUse(spell.SpellName, distance))
            {
                return false;
            }
            bot.SetUnitAIAttackTarget(target);
            return bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_SUMMONER, index);
        }

        /// <summary>Casts Smite (if held) on an enemy champion about to die and otherwise uncatchable. Jungle Smite-on-monsters is handled by the jungle role.</summary>
        private bool TryCastSummoner(string name, AttackableUnit target)
        {
            for (int i = 0; i < 2; i++)
            {
                Spell? spell = bot.Owner.Spells[(int)SpellSlotType.SummonerSpellSlots + i];
                if (spell is not null && spell.SpellName == name && TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_SUMMONER, i))
                {
                    bot.SetUnitAIAttackTarget(target);
                    return bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_SUMMONER, i);
                }
            }
            return false;
        }

        #endregion

        /// <summary>
        /// Casts the best ready ability at a jungle monster or minion wave: damage spells that can hit the target per
        /// their AffectMinions/AffectNeutral flags, and single-target "consume" style executes (high flat damage to
        /// non-champions, from a Target spell with AffectNeutral/AffectMinions but not AffectHeroes) on big monsters.
        /// </summary>
        internal bool UseAbilitiesOn(AttackableUnit target, bool isMonster)
        {
            if (target is null)
            {
                return false;
            }
            var flags = isMonster ? SpellDataFlags.AffectNeutral : SpellDataFlags.AffectMinions;

            for (int slot = 0; slot < 4; slot++)
            {
                Spell? spell = bot.Owner.Spells[slot];
                if (spell is null || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                {
                    continue;
                }
                var data = spell.SpellData;
                var hints = Hints(spell);
                bool? wants = hints?.BotWantsCast(target);
                if (wants == false || spell.Script?.CanCast() == false)
                {
                    continue;
                }
                var toggle = hints?.BotToggle;
                if (toggle is not null)
                {
                    if (toggle.On || !isMonster && !toggle.Waves || !CanSustain(toggle) || !ToggleSettled(slot))
                    {
                        continue;
                    }
                }
                else if (data.IsToggleSpell && wants != true && IsToggleActive(slot, spell))
                {
                    continue;
                }
                if (data.IsToggleSpell && slot == 3 && data.TargetingType != TargetingType.Self)
                {
                    continue; // Tibbers, Cataclysm, Paranoia and the like are for champions
                }
                if (data.TargetingType == TargetingType.DragDirection || data.ChannelDuration.Max() > 0)
                {
                    continue;
                }
                if (!data.Flags.HasFlag(flags) && !data.Flags.HasFlag(SpellDataFlags.AlwaysSelf))
                {
                    continue;
                }
                if (!isMonster && data.TargetingType != TargetingType.Self && !Harms(spell))
                {
                    continue; // a buff for allies does nothing to a wave
                }
                if (!isMonster && bot.Kit.Style != CombatStyle.Generic &&
                    (!bot.Kit.Offense.Contains(slot) || slot == 3 || bot.UsesMana &&
                        !bot.Kit.CanSpend(bot.Owner.Stats.CurrentMana, bot.Owner.Stats.ManaPoints.Total, spell.ManaCost, false)))
                    continue;
                // Respect mana thresholds while farming (not when clearing a monster we are committed to).
                if (!isMonster && bot.ManaRatio() < bot.Style.AbilityFarmMana)
                {
                    continue;
                }
                if (!bot.Style.AbilityFarm && !isMonster)
                {
                    continue;
                }

                float range = SpellReach(spell);
                float radius = data.CastRadius.ElementAtOrDefault(Math.Max(0, spell.Level - 1));
                float distance = Vector2.Distance(bot.Owner.Position, target.Position) - target.CollisionRadius - bot.Owner.CollisionRadius;

                bool inRange = data.TargetingType switch
                {
                    TargetingType.Self or TargetingType.SelfAOE => distance <= Math.Max(radius, Math.Max(range, 300)),
                    _ => distance <= Math.Max(range, 150)
                };
                if (!inRange)
                {
                    continue;
                }

                bot.SetUnitAIAttackTarget(target);
                if (data.TargetingType is TargetingType.Direction or TargetingType.Area or TargetingType.Location or TargetingType.Cone)
                {
                    if (bot.CastPositionSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot, target.Position3D))
                    {
                        if (BotAimTrace.Enabled) BotAimTrace.Other(bot.Owner, slot, spell, isMonster ? "monster" : "wave", target);
                        if (isMonster) bot.TraceEvent($"cast {spell.SpellName} on {target.Model}");
                        return true;
                    }
                    continue;
                }
                if (bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                {
                    if (toggle is not null) _toggleNext[slot] = GameSeconds + 1f;
                    if (isMonster) bot.TraceEvent($"cast {spell.SpellName} on {target.Model}");
                    return true;
                }
            }
            return false;
        }
    }
}
