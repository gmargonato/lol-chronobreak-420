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

        private Champion? _engaged;
        private float _engagedAt;

        /// <summary>Whoever it fought a moment ago. The attack target alone will not do: every cast clears it.</summary>
        internal Champion? Engaged => _engaged is { Stats.IsDead: false } && GameSeconds - _engagedAt < 1f ? _engaged : null;

        internal Champion? PickChampionTarget(List<Champion> enemiesNear)
        {
            // Whoever it already fights is kept down to a lower margin than a fight it has yet to start.
            Champion? sticky = bot.Owner.TargetUnit as Champion ?? Engaged;
            float maxChase = bot.Owner.GetTotalAttackRange() + bot.Style.ChaseReach + 350f;
            foreach (var target in enemiesNear
                .Select(c => (Champ: c, Score: bot.ScoreTargetUnified(c, sticky, maxChase, bot.EnemyTurretCovering(c.Position) is { } t && !bot.TurretIsTanked(t))))
                .Where(x => x.Score > 0f).OrderByDescending(x => x.Score).Take(3).Select(x => x.Champ))
            {
                var fight = bot.Estimate(target);
                // Close enough to hit, healthy and in no danger: an even fight is taken, and one we outnumber too.
                float start = FightEstimate.StartAt;
                if (fight.Die >= FightEstimate.Never && HealthRatio(bot.Owner) >= 0.6f
                    && Vector2.Distance(target.Position, bot.Owner.Position) < Math.Max(500f, bot.Owner.GetTotalAttackRange() + 150f))
                    start = enemiesNear.Count == 1 && Game.ObjectManager.GetAllChampions().Any(a => a.Team == bot.Owner.Team && a != bot.Owner && !a.Stats.IsDead && Vector2.Distance(a.Position, bot.Owner.Position) < 700f) ? FightEstimate.LeaveAt : 0.05f;
                bool worth = fight.Margin + bot.FightBias >= (target == sticky ? FightEstimate.LeaveAt : start)
                    || fight.Finishes && fight.Kill <= 3f && fight.Margin > FightEstimate.LeaveAt;
                if (!worth) continue;
                if (bot.EnemyTurretCovering(target.Position) is { } turret && !bot.DiveWorks(target, turret, fight, GameSeconds, out _)) continue;
                return target;
            }
            return null;
        }

        internal void Fight(Champion target)
        {
            bot._mode = Mode.Fight;
            bot.NoteFight(target, GameSeconds);
            _engaged = target;
            _engagedAt = GameSeconds;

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
                    return;
                }
            }
            if (TryFlashFor(target)) return;
            // A shooter with somebody in its face steps back between shots.
            if (!bot.Owner.IsMelee && bot.IsLaner && bot.EnemyChampions(450f).Any(e => e.IsMelee))
            {
                bot._navigation.Orbwalk(target, bot._navigation.SafeWalkable(bot._trading.KiteStep(target, GameSeconds)));
                return;
            }
            if (SafeDesiredStep(bot.Owner, target) is { } desiredStep
                && Vector2.Distance(bot.Owner.Position, desiredStep) <= 750f
                && !bot.InEnemyTurretRange(desiredStep, 50))
            {
                bot._navigation.Orbwalk(target, desiredStep);
                return;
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
                if (!kit.CanInitiate(slot, SafeIntent(spell), hp,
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
            var intent = SafeIntent(spell);
            bool? wants = SafeWantsCast(spell, target);
            // An order the script itself refuses would only queue up and walk us to the target.
            if (wants == false || spell.Script?.CanCast() == false)
            {
                return false;
            }
            // Stance, vision, and relocate spells are never pressed blindly by generic offense.
            if (wants != true && offensiveTarget is not null
                && (intent.HasFlag(BotIntent.Stance) || intent.HasFlag(BotIntent.Vision) || intent.HasFlag(BotIntent.Relocate)))
            {
                return false;
            }
            // Reserve dedicated escapes when healthy unless it's a near-certain kill.
            if (wants != true && offensiveTarget is not null && intent.HasFlag(BotIntent.Escape)
                && !intent.HasFlag(BotIntent.Engage) && HealthRatio(offensiveTarget) > bot.Style.KillThreshold)
            {
                return false;
            }
            // Avoid overlapping HardCC onto an enemy that is already hard-CC'd [S18] (applies to Supports too!).
            if (wants != true && target is Champion ccTarget && ccTarget.Team != bot.Owner.Team && HealthRatio(ccTarget) > bot.Style.KillThreshold && ShouldHoldHardCC(spell, ccTarget))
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
            if (isUltimate && toggle is null && target is Champion && HealthRatio(target) > bot.Style.UltimateHoldHealth && HealthRatio(bot.Owner) > 0.4f
                && !bot._allOut && !UltimateDecides(spell, (Champion)target))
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
                        bool slip = false;
                        Vector2 meant = scriptAim;
                        var shot = ProfileOf(spell);
                        if (shot is { Shape: not ShotShape.Dash } && target is Champion && target.Team != bot.Owner.Team)
                        {
                            scriptAim = WithError(shot, target, scriptAim, TargetMotion.Of(target), out slip);
                        }
                        bot.SetUnitAIAttackTarget(target);
                        var scripted = BotAimTrace.Enabled && shot is { Shape: not ShotShape.Dash }
                            ? TraceAim(slot, spell, target, meant, scriptAim, shot, slip) : null;
                        bool castScript = bot.CastPositionSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot,
                            scriptAim.ToVector3(0));
                        scripted?.Ordered(castScript);
                        return CompleteCast(castScript, scriptAim);
                    }
                    var profile = ProfileOf(spell);
                    if (profile is null) return false;
                    bool deliberate = false;
                    Vector2 predicted, aim;
                    if (profile.Shape == ShotShape.Dash)
                    {
                        // Mostly movement: lead the target, with no blockers to mind and no error.
                        predicted = aim = PredictPosition(target, range + target.CollisionRadius, data.MissileSpeed);
                        if (Vector2.Distance(bot.Owner.Position, target.Position) > range + target.CollisionRadius * 2)
                        {
                            return false;
                        }
                    }
                    else if (!TryAim(profile, target, out predicted, out aim, out deliberate))
                    {
                        return false;
                    }
                    // Clamp cast position inside the engine's actual CastRange so Spell.TryCast never rejects
                    // an AoE or skillshot aimed at a target slightly past CastRange yet inside the spell's radius.
                    float engineMax = Math.Max(50f, spell.CastRange - 5f);
                    Vector2 toAim = aim - bot.Owner.Position;
                    if (toAim.Length() > engineMax && toAim.LengthSquared() > 1f)
                    {
                        aim = bot.Owner.Position + Vector2.Normalize(toAim) * engineMax;
                    }

                    bot.SetUnitAIAttackTarget(target);
                    var traced = BotAimTrace.Enabled && profile.Shape != ShotShape.Dash
                        ? TraceAim(slot, spell, target, predicted, aim, profile, deliberate) : null;
                    bool castAim = bot.CastPositionSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot, aim.ToVector3(0));
                    traced?.Ordered(castAim);
                    return CompleteCast(castAim, aim);
                }
                case TargetingType.DragDirection:
                {
                    // Start on the target and drag the line out along its direction of travel, so the tail of the
                    // drag still threatens where it is heading.
                    var profile = ProfileOf(spell);
                    if (profile is null || !TryAim(profile, target, out Vector2 predicted, out Vector2 aim,
                            out bool deliberate))
                    {
                        return false;
                    }
                    Vector2 travel = PredictPosition(target, range + radius, data.MissileSpeed) - target.Position;
                    Vector2 way = travel.LengthSquared() > 1 ? Vector2.Normalize(travel)
                        : Vector2.Normalize(target.Position - bot.Owner.Position + Vector2.UnitX);
                    Vector2 end = aim + way * Math.Max(range * 0.5f, 200);

                    bot.SetUnitAIAttackTarget(target);
                    Spell? s = bot.Owner.Spells[slot];
                    var dragged = BotAimTrace.Enabled && s is not null
                        ? TraceAim(slot, s, target, predicted, aim, profile, deliberate) : null;
                    bool cast = s is not null && TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot)
                        && s.TryCast(null, aim.ToVector3(0), end.ToVector3(0));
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
                bot.TraceCast(slot, spell.SpellName, "offense", $"{target.Model} ({HealthRatio(target):P0} hp)");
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

        /// <summary>BOT_AIM_LOG: records an aimed cast just before it is ordered. <paramref name="predicted"/> is the aim without error.</summary>
        private BotAimTrace.Cast TraceAim(int slot, Spell spell, AttackableUnit target, Vector2 predicted, Vector2 aim,
            ShotProfile profile, bool deliberate) =>
            BotAimTrace.Aim(bot.Owner, slot, spell, target, predicted, aim, profile, deliberate);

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
            if (!SafeUsesRecast(spell))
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
                    || !SafeUsesRecast(spell))
                {
                    continue; // not in a recast state or is a stance/manual-only swap
                }

                var enemies = bot.EnemyChampions(SightRange).ToList();
                var closest = enemies.OrderBy(e => Vector2.Distance(e.Position, bot.Owner.Position)).FirstOrDefault();
                bool? scriptRecast = SafeWantsRecast(spell, closest);
                if (scriptRecast == false)
                {
                    continue;
                }

                Vector2 anchor = _castAnchor.GetValueOrDefault(slot, bot.Owner.Position);
                float radius = Math.Max(spell.SpellData.CastRadius.ElementAtOrDefault(Math.Max(0, spell.Level - 1)), 325);
                bool enemyInside = enemies.Any(e => Vector2.Distance(e.Position, anchor) <= radius);
                float remaining = bot.Owner.GetBuffsWithName(baseName).Select(b => b.RemainingDuration).DefaultIfEmpty(float.MaxValue).Min();
                bool aboutToExpire = remaining < 0.4f;

                // A second form that stays (a summoned pet's orders) would otherwise be pressed on every decision.
                if (scriptRecast != true && GameSeconds - _recastAt[slot] < 2f)
                {
                    continue;
                }

                if (scriptRecast == true || enemyInside || aboutToExpire)
                {
                    _recastAt[slot] = GameSeconds;
                    bot.SetUnitAIAttackTarget(bot.Owner);
                    if (bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                    {
                        bot.TraceCast(slot, spell.SpellName, "recast", "self");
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
                if (data.ChannelDuration.Max() > 0 || !HelpsAllies(data, Hints(spell)?.BotHelpsAllies))
                {
                    continue;
                }
                if (data.TargetingType is TargetingType.Self or TargetingType.SelfAOE)
                {
                    continue; // these are cast in the normal fight loop already
                }
                var ally = BestAllyForBuff(SpellReach(spell));
                if (ally is null || Hints(spell)?.BotWantsCast(ally) == false
                    || SafeIntent(spell).HasFlag(BotIntent.Shield) && !Threatened(ally))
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
                    bot.TraceCast(slot, spell.SpellName, "ally", ally.Model);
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
        /// <summary>Somebody is hitting this unit or about to: a shield put up before that has run out when it is needed.</summary>
        private bool Threatened(AttackableUnit ally) => TestUnitUnderAttack(ally)
            || bot.EnemyChampions(1200f).Any(e => e.TargetUnit == ally || ally == bot.Owner && IsCastingAtUs(e));

        private AttackableUnit? BestAllyForBuff(float range)
        {
            var allies = bot.Units(bot.Owner.Position, Math.Max(range, 300), enemies: false).OfType<Champion>().ToList();
            allies.Add(bot.Owner);
            var fighting = allies.Where(a => TestUnitUnderAttack(a) || (a is ObjAIBase ai && ai.TargetUnit is Champion)).ToList();
            var pool = fighting.Count > 0 ? fighting : allies;
            // Healthy ourselves, with somebody hurt next to an enemy: they are about to need it more.
            if (HealthRatio(bot.Owner) > 0.8f && allies.Where(a => a != bot.Owner && HealthRatio(a) < 0.6f && Close(a, 900f) > 0).ToList() is { Count: > 0 } hurt) pool = hurt;
            // Nearly dead with several on them is lost either way; the carry counts for more than the rest.
            return pool.OrderBy(a => HealthRatio(a) < 0.12f && Close(a, 700f) >= 2 ? 1 : 0)
                .ThenBy(a => HealthRatio(a) - (a.BotRole is BotRole.Adc or BotRole.Mid ? 0.15f : 0f)).FirstOrDefault();

            int Close(AttackableUnit a, float range) => bot.EnemyChampions(2500f).Count(e => Vector2.Distance(e.Position, a.Position) < range);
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
                // Ultimates are never spent blindly by reactive defence.
                if (slot == 3)
                {
                    continue;
                }
                var data = spell.SpellData;
                var intent = SafeIntent(spell);
                bool isEscapeDash = intent.HasFlag(BotIntent.Escape)
                    && data.TargetingType is TargetingType.Location or TargetingType.Area or TargetingType.Direction;
                if (!isEscapeDash && data.TargetingType is not (TargetingType.Self or TargetingType.SelfAOE)
                    || data.ChannelDuration.Max() > 0
                    // Standing still to heal is for when there is something to heal and nobody to finish.
                    || spell.ChannelDuration > 0 && (HealthRatio(bot.Owner) > 0.6f || bot.EnemyChampions(700f).Any(e => bot.Estimate(e).Finishes)))
                {
                    continue;
                }
                // None of the toggles and attack steroids is a shield, and a second press can switch one off.
                if (data.IsToggleSpell || intent.HasFlag(BotIntent.Stance) || intent.HasFlag(BotIntent.Relocate)
                    || Hints(spell) is { } hints && (hints.BotToggle is not null || SafeWantsCast(spell, bot.Owner) == false))
                {
                    continue;
                }
                // Require positive defensive evidence: explicit Defensive intent, or unhinted spell that clearly
                // shields/heals/protects rather than an offensive self-AOE or steroid.
                bool allowedDefense = (intent & BotIntent.Defensive) != 0
                    || (intent == BotIntent.None && IsLikelyDefensiveSelfSpell(spell));
                if (!allowedDefense)
                {
                    continue;
                }
                if (isEscapeDash)
                {
                    // Aim escape dash away from the closest threat (or toward spawn).
                    var nearest = bot.EnemyChampions(1200f)
                        .OrderBy(e => Vector2.DistanceSquared(e.Position, bot.Owner.Position)).FirstOrDefault();
                    Vector2 away = nearest is not null
                        ? bot.Owner.Position - nearest.Position
                        : bot.Owner.GetSpawnPosition() - bot.Owner.Position;
                    Vector2 dir = away.LengthSquared() > 1f ? Vector2.Normalize(away) : Vector2.Normalize(bot.Owner.GetSpawnPosition() - bot.Owner.Position + Vector2.UnitX);
                    if (intent.HasFlag(BotIntent.Recoil)) dir = -dir;
                    float dashRange = Math.Min(Math.Max(SpellReach(spell), 350f), 450f);
                    Vector2 escapePos = Hints(spell)?.BotAim(bot.Owner) is { } customEscape
                        ? bot._navigation.SafeWalkable(customEscape)
                        : bot._navigation.SafeWalkable(bot.Owner.Position + dir * dashRange);
                    if (bot.CastPositionSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot, escapePos.ToVector3(0)))
                    {
                        bot.TraceCast(slot, spell.SpellName, "defence", "escape-dash");
                        return true;
                    }
                    continue;
                }
                bot.SetUnitAIAttackTarget(bot.Owner);
                if (bot.CastUnitSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot))
                {
                    bot.TraceCast(slot, spell.SpellName, "defence", "self");
                    return true;
                }
            }
            return false;
        }

        private static bool IsLikelyDefensiveSelfSpell(Spell spell)
        {
            if (HelpsAllies(spell.SpellData, Hints(spell)?.BotHelpsAllies))
                return true;
            if (spell.SpellData.TargetingType == TargetingType.SelfAOE && spell.SpellData.Flags.HasFlag(SpellDataFlags.AffectEnemies))
                return false;
            string n = spell.SpellName;
            return n.Contains("shield", StringComparison.OrdinalIgnoreCase)
                || n.Contains("heal", StringComparison.OrdinalIgnoreCase)
                || n.Contains("barrier", StringComparison.OrdinalIgnoreCase)
                || n.Contains("aegis", StringComparison.OrdinalIgnoreCase)
                || n.Contains("wrought", StringComparison.OrdinalIgnoreCase)
                || n.Contains("counter", StringComparison.OrdinalIgnoreCase)
                || n.Contains("rip", StringComparison.OrdinalIgnoreCase)
                || n.Contains("defend", StringComparison.OrdinalIgnoreCase)
                || n.Contains("courage", StringComparison.OrdinalIgnoreCase)
                || n.Contains("reflect", StringComparison.OrdinalIgnoreCase)
                || n.Contains("shroud", StringComparison.OrdinalIgnoreCase)
                || n.Contains("prismatic", StringComparison.OrdinalIgnoreCase)
                || n.Contains("eclipse", StringComparison.OrdinalIgnoreCase);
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
        private readonly float[] _recastAt = [-10f, -10f, -10f, -10f];

        /// <summary>Gives up a channel that only heals or shields: there is something better to do right now.</summary>
        internal void DropHealingChannel()
        {
            for (int slot = 0; slot < 4; slot++)
                if (bot.Owner.Spells[slot] is { State: SpellState.CHANNELING } spell && (SafeIntent(spell) & (BotIntent.Defensive | BotIntent.Heal)) != 0 && !Harms(spell))
                    spell.StopChanneling(ChannelingStopCondition.Cancel, ChannelingStopSource.Move);
        }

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
            // The point being walked to now: earlier ones are already behind the target.
            Vector2 dest = target.Waypoints is { Count: > 0 } && !target.IsPathEnded() ? target.CurrentWaypoint : current;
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

        /// <summary>A hard stop that catches several, in a fight worth taking, is what the ultimate is for.</summary>
        private bool UltimateDecides(Spell spell, Champion target)
        {
            if (!SafeIntent(spell).HasFlag(BotIntent.HardCC)) return false;
            int near = bot.Units(target.Position, 450f, enemies: true).OfType<Champion>().Count();
            return near >= 2 && bot.Units(bot.Owner.Position, 1100f, enemies: false).OfType<Champion>().Any()
                && bot.Estimate(target).Margin > 0f;
        }

        /// <summary>
        /// Flash forward for a kill that is just out of reach, or to land the ultimate that opens a clearly won team fight.
        /// </summary>
        /// <summary>A target out of reach that Flash puts within reach of enough damage to die.</summary>
        internal bool CanFlashToFinish(Champion target) => FlashSpotFor(target, out bool finish,
            3f * Math.Max(0f, bot.Owner.Stats.MoveSpeed.Total - target.Stats.MoveSpeed.Total)) is not null && finish;

        private bool TryFlashFor(Champion target)
        {
            if (FlashSpotFor(target, out bool finish) is not { } landing || !FlashTo(landing, finish ? "finish" : "engage")) return false;
            // The path from before the Flash leads back to where it was going.
            bot.SetUnitAIAttackTarget(target);
            bot.IssueAttackOrder();
            return true;
        }

        /// <param name="gain">Ground a chase may still win before the Flash; 0 to flash now.</param>
        private Vector2? FlashSpotFor(Champion target, out bool finish, float gain = 0f)
        {
            finish = false;
            if (!bot.SummonerReady("SummonerFlash")) return null;
            float gap = Vector2.Distance(target.Position, bot.Owner.Position) - target.CollisionRadius - bot.Owner.CollisionRadius;
            var fight = bot.Estimate(target);
            float reach = bot.Owner.GetTotalAttackRange();
            float now = Navigation.AutoDamage(bot.Owner, target);
            bool opener = false;
            for (int slot = 0; slot < 4; slot++)
            {
                if (bot.Owner.Spells[slot] is not { Level: > 0 } s || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_CHAMPION, slot) || !Harms(s)) continue;
                float r = SpellReach(s);
                float damage = AbilityDamage(bot.Owner, s, slot, target);
                if (damage <= 0f && !SafeIntent(s).HasFlag(BotIntent.HardCC)) continue; // the order to a pet, a second press: nothing that lands
                if (gap <= r) return null; // no need
                // 400 of Flash, less what they run until we act again.
                if (gap <= r + 400f - 0.4f * target.Stats.MoveSpeed.Total + gain) now += damage;
                if (slot == 3 && gap <= r + 350f && (SafeIntent(s) & (BotIntent.HardCC | BotIntent.Engage)) == (BotIntent.HardCC | BotIntent.Engage)) opener = true;
            }
            if (gap <= reach + 60f || gap > reach + 420f + gain) return null;
            // Running, and not caught on foot within two seconds.
            bool running = target.TargetUnit != bot.Owner
                && gap - reach > 2f * (bot.Owner.Stats.MoveSpeed.Total - target.Stats.MoveSpeed.Total);
            // Judged from where the Flash lands: on foot the same fight can be hopeless.
            finish = running && now * 0.9f >= target.Stats.CurrentHealth
                && (fight.Margin > 0f || bot.EstimateFight(target, target.Position, 0.25f).Margin > 0f);
            bool start = opener && HealthRatio(bot.Owner) >= 0.25f && fight.Margin >= 0.35f && fight.Confidence >= 0.8f
                && bot.Units(bot.Owner.Position, 1000f, enemies: false).OfType<Champion>().Count() >= 2
                && bot.Units(target.Position, 450f, enemies: true).OfType<Champion>().Count() >= 2;
            if (!finish && !start) return null;
            var landing = bot.Owner.Position + Vector2.Normalize(target.Position - bot.Owner.Position) * 400f;
            if (!Game.Map.NavigationGrid.IsWalkable(landing, bot.Owner.PathfindingRadius)
                || bot.InEnemyTurretRange(landing, 50f) && !(finish && bot.EnemyTurretCovering(target.Position) is { } t && bot.DiveWorks(target, t, fight, GameSeconds, out _))) return null;
            return landing;
        }

        internal bool FlashTo(Vector2 where, string reason)
        {
            for (int i = 0; i < 2; i++)
            {
                if (bot.Owner.Spells[(int)SpellSlotType.SummonerSpellSlots + i]?.SpellName != "SummonerFlash"
                    || !TestCanCastSpell(bot.Owner, SpellbookType.SPELLBOOK_SUMMONER, i)) continue;
                if (!bot.CastPositionSpell(bot.Owner, SpellbookType.SPELLBOOK_SUMMONER, i, where.ToVector3(0))) continue;
                bot.NoteSummoner("FLASH", reason);
                return true;
            }
            return false;
        }

        /// <summary>Flash away when the next second or two would be the last ones and walking does not help.</summary>
        internal bool TryFlashOut(List<Champion> enemies, Vector2 away)
        {
            if (HealthRatio(bot.Owner) > 0.45f || !bot.SummonerReady("SummonerFlash")) return false;
            var close = enemies.Where(e => Vector2.Distance(e.Position, bot.Owner.Position) < Math.Max(600f, e.GetTotalAttackRange() + 250f)
                && (e.TargetUnit == bot.Owner || IsCastingAtUs(e) || bot._navigation.HasAttackedLately(e, bot.Owner))).ToList();
            if (close.Count == 0) return false;
            var fight = bot.Estimate(close[0]);
            if (fight.Die > 2f || fight.Finishes) return false;
            return FlashTo(away, "escape");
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
            // At the pace of the last second, dead within the next one or so: 20% may never be seen.
            float pace = bot.RecentDamageRatio(GameSeconds, 1f);
            bool dying = hp <= 0.2f || hp <= 0.5f && pace >= 0.1f && hp - 1.3f * pace <= 0.05f;
            for (int i = 0; i < 2; i++)
            {
                TryCastSummoner(i, bot.Owner, (name, _) => name switch
                {
                    "SummonerHeal" or "SummonerBarrier" => dying && enemiesNear.Count > 0,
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
            // Whoever empties everything into the wave fights the next ten seconds with bare hands.
            bool watched = !isMonster && bot.EnemyChampions(1300f).Any();
            if (watched && Enumerable.Range(0, 3).Any(i => bot.Kit.Offense.Contains(i)
                && bot.Owner.Spells[i] is { Level: > 0, State: SpellState.COOLDOWN } spent && Harms(spent))) return false;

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
                var purpose = EffectiveFlags(spell);
                if (!purpose.HasFlag(flags) && !purpose.HasFlag(SpellDataFlags.AlwaysSelf))
                {
                    continue;
                }
                if (!isMonster && data.TargetingType != TargetingType.Self && !Harms(spell))
                {
                    continue; // a buff for allies does nothing to a wave
                }
                if (!isMonster && slot == 3 && wants != true && spell.Cooldown > 30f)
                {
                    continue; // a wave comes every half minute, this does not
                }
                if (watched && wants != true && data.TargetingType == TargetingType.Target && !SafeIntent(spell).HasFlag(BotIntent.WaveClear))
                {
                    continue; // one minion less is not worth it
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
