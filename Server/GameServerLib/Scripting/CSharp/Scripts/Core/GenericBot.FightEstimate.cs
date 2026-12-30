using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Enums;

namespace Chronobreak.GameServer.Scripting.CSharp;

/// <summary>What the bot expects of a fight.</summary>
/// <param name="Margin">-1 (we die first) to +1 (they die first).</param>
/// <param name="Confidence">1 when everyone who could join is in sight.</param>
/// <param name="Kill">Seconds until the target dies (<see cref="Never"/>: it does not).</param>
/// <param name="Die">Seconds until we die.</param>
/// <param name="Taken">Damage we take until the fight ends.</param>
internal readonly record struct FightEstimate(float Margin, float Confidence, float Kill, float Die, float Taken, string[] Why)
{
    internal const float Never = 99f, StartAt = 0.15f, LeaveAt = -0.10f;

    internal bool Winning => Margin >= StartAt;
    internal bool Losing => Margin <= LeaveAt;
    /// <summary>They die clearly before us: worth it at any health.</summary>
    internal bool Finishes => Kill < Never && Kill + 0.5f <= Die;
}

/// <summary>
/// The one fight estimate behind every decision to fight, leave, gank, dive, contest or Teleport: a short simulation of
/// everybody who counts, with the real attackers' stats. Our cooldowns are exact, theirs only what this bot saw.
/// </summary>
public partial class GenericBot
{
    private const float FightHorizon = 8f, FightStep = 0.2f;

    private sealed class Fighter
    {
        internal required Champion Who;
        internal float Health, Start, Ready, Locks;
        internal bool Alive = true;
        internal Champion? Focus;
        internal readonly Dictionary<Champion, (float Burst, float BurstTime, float Rate)> Damage = [];
    }

    private readonly Dictionary<(uint, int), (float At, FightEstimate Result)> _estimates = [];

    /// <summary>The estimate for fighting <paramref name="target"/> now, where it stands, with whoever is around.</summary>
    internal FightEstimate Estimate(Champion target)
    {
        float now = GameSeconds;
        if (_estimates.TryGetValue((target.NetId, 0), out var known) && now - known.At < 0.25f) return known.Result;
        var result = EstimateFight(target, target.Position, 0f);
        if (_estimates.Count > 40) _estimates.Clear();
        _estimates[(target.NetId, 0)] = (now, result);
        return result;
    }

    /// <summary>
    /// Plays the fight at <paramref name="at"/>. With <paramref name="arrive"/> above zero the bot joins that much later
    /// (a gank, a Teleport); below zero it is left out.
    /// </summary>
    internal FightEstimate EstimateFight(Champion target, Vector2 at, float arrive, float radius = 1500f)
    {
        float now = GameSeconds;
        var us = new List<Fighter>();
        var them = new List<Fighter>();
        int missing = 0;
        foreach (var c in Game.ObjectManager.GetAllChampions())
        {
            if (c.Stats.IsDead) continue;
            float distance = Vector2.Distance(c.Position, at);
            if (c.Team == Owner.Team)
            {
                if (c == Owner)
                {
                    if (arrive < 0) continue;
                }
                else if (distance > radius || Support.IsChampionRecalling(c) || HealthRatio(c) < 0.2f && c.TargetUnit is not Champion) continue;
                us.Add(new() { Who = c, Health = c.Stats.CurrentHealth, Start = c == Owner ? arrive : 0f });
            }
            else if (c.IsVisibleByTeam(Owner.Team))
            {
                if (distance <= radius + 250f && c.Stats.CurrentHealth > 0) them.Add(new() { Who = c, Health = c.Stats.CurrentHealth });
            }
            else if (_memory.Sightings.TryGetValue(c, out var seen) && now - seen.Time is > 0.5f and < 25f
                && Vector2.Distance(seen.Pos, at) < (now - seen.Time + 3f) * 380f && Vector2.Distance(seen.Pos, at) < 6000f)
            {
                missing++;
            }
        }
        if (them.All(f => f.Who != target)) them.Add(new() { Who = target, Health = target.Stats.CurrentHealth });
        if (us.Count == 0) return new(-1f, 1f, FightEstimate.Never, 0f, 0f, ["nobody there"]);

        foreach (var f in us) Prepare(f, them, at, arrive > 0 && f.Who == Owner);
        foreach (var f in them) Prepare(f, us, at, false);
        var enemyTurret = CoveringTurret(at, EnemyTeam);
        var allyTurret = CoveringTurret(at, Owner.Team);
        float minions = arrive == 0f ? MinionPressure() : 0f;

        // A hard crowd control lands about two times in three, and takes its victim out for a second.
        var victim = us.FirstOrDefault(f => f.Who == Owner) ?? us[0];
        var prey = them.First(f => f.Who == target);
        prey.Start += Math.Min(2f, us.Sum(f => f.Locks)) * 0.7f;
        victim.Start += Math.Min(2f, them.Sum(f => f.Locks)) * 0.7f;

        float usBefore = us.Sum(f => f.Health), themBefore = them.Sum(f => f.Health);
        float mine = victim.Health, kill = FightEstimate.Never, die = FightEstimate.Never;
        float turretShot = 0f, ourTurretShot = 0f;
        for (float t = 0; t < FightHorizon; t += FightStep)
        {
            Exchange(us, them, prey, t);
            Exchange(them, us, null, t);
            if (enemyTurret is not null && t >= turretShot && Vector2.Distance(at, enemyTurret.Position) < enemyTurret.GetTotalAttackRange() + 50f)
            {
                turretShot = t + Navigation.AttackPeriod(enemyTurret);
                if (t > 0 && us.Where(f => f.Alive && f.Start <= t).OrderByDescending(f => f.Who.Stats.HealthPoints.Total).FirstOrDefault() is { } diver && !TurretIsTanked(enemyTurret))
                    diver.Health -= Navigation.AutoDamage(enemyTurret, diver.Who);
            }
            if (allyTurret is not null && t >= ourTurretShot)
            {
                ourTurretShot = t + Navigation.AttackPeriod(allyTurret);
                if (t > 0.5f && them.FirstOrDefault(f => f.Alive) is { } intruder) intruder.Health -= Navigation.AutoDamage(allyTurret, intruder.Who);
            }
            if (minions > 0 && t < 4f) victim.Health -= minions * FightStep;
            foreach (var f in us) if (f.Alive && f.Health <= 0) { f.Alive = false; if (f.Who == Owner) die = t; }
            foreach (var f in them) if (f.Alive && f.Health <= 0) { f.Alive = false; if (f == prey) kill = t; }
            if (!us.Any(f => f.Alive) || !them.Any(f => f.Alive)) break;
        }

        float usLeft = us.Sum(f => Math.Max(0, f.Health)) / Math.Max(1f, usBefore);
        float themLeft = them.Sum(f => Math.Max(0, f.Health)) / Math.Max(1f, themBefore);
        // Bodies count besides health: a dead champion is worth more than a hurt one.
        float margin = (usLeft - themLeft) * 0.6f
            + (them.Count(f => !f.Alive) / (float)them.Count - us.Count(f => !f.Alive) / (float)us.Count) * 0.4f;
        margin = Math.Clamp(margin - missing * 0.07f, -1f, 1f);
        float confidence = Math.Clamp(1f - missing * 0.2f, 0.2f, 1f);
        return new(margin, confidence, kill, die, mine - Math.Max(0, victim.Health),
        [
            $"{us.Count}v{them.Count}{(missing > 0 ? $"+{missing}?" : "")}",
            $"kill {(kill < 90 ? $"{kill:0.0}s" : "no")}, die {(die < 90 ? $"{die:0.0}s" : "no")}",
            $"left {usLeft:P0} v {themLeft:P0}"
        ]);
    }

    /// <summary>Everyone alive hits their target; the dead one is replaced by the next.</summary>
    private static void Exchange(List<Fighter> side, List<Fighter> others, Fighter? first, float t)
    {
        foreach (var f in side)
        {
            if (!f.Alive || t < f.Start) continue;
            var focus = first is { Alive: true } ? first : others.FirstOrDefault(o => o.Alive && o.Who == f.Focus)
                ?? others.Where(o => o.Alive && o.Start <= t + 1f).OrderBy(o => o.Health).FirstOrDefault();
            if (focus is null || !f.Damage.TryGetValue(focus.Who, out var d)) continue;
            float since = t - f.Start;
            if (since < d.BurstTime) focus.Health -= d.Burst / d.BurstTime * FightStep;
            focus.Health -= d.Rate * FightStep;
        }
    }

    private void Prepare(Fighter f, List<Fighter> others, Vector2 at, bool arriving)
    {
        f.Focus = f.Who.TargetUnit as Champion ?? others.OrderBy(o => Vector2.DistanceSquared(o.Who.Position, f.Who.Position)).First().Who;
        float nearest = float.MaxValue;
        foreach (var o in others)
        {
            float distance = arriving ? 200f : Vector2.Distance(f.Who.Position, o.Who.Position);
            f.Damage[o.Who] = Output(f.Who, o.Who, Math.Min(distance, 1500f), out float locks, out float reach);
            if (o.Who == f.Focus) f.Locks = locks;
            nearest = Math.Min(nearest, Math.Max(0f, distance - reach));
        }
        f.Start += nearest / Math.Max(250f, f.Who.Stats.MoveSpeed.Total);
        if (IsHeld(f.Who, out float held)) f.Start = Math.Max(f.Start, held);
    }

    /// <summary>What <paramref name="attacker"/> can do to <paramref name="defender"/>: the ready abilities up front, then attacks and cooldowns.</summary>
    private (float Burst, float BurstTime, float Rate) Output(Champion attacker, Champion defender, float distance, out float locks, out float reach)
    {
        bool ours = attacker.Team == Owner.Team;
        float now = GameSeconds;
        float attack = Navigation.AutoDamage(attacker, defender) * (1f + Math.Clamp(attacker.Stats.CriticalChance.Total, 0f, 1f));
        float burst = 0f, rate = attack / Math.Max(0.35f, Navigation.AttackPeriod(attacker)) * 0.85f;
        reach = attacker.GetTotalAttackRange() + defender.CollisionRadius;
        locks = 0f;
        int ready = 0;
        float mana = attacker.Stats.PrimaryAbilityResourceType is PrimaryAbilityResourceType.MANA or PrimaryAbilityResourceType.Energy
            ? attacker.Stats.CurrentMana : float.MaxValue;
        for (int slot = 0; slot < 4; slot++)
        {
            if (attacker.Spells[slot] is not { } spell || !Learned(attacker, slot)) continue;
            var intent = SafeIntent(spell);
            bool hits = Harms(spell) || (intent & (BotIntent.HardCC | BotIntent.Finisher | BotIntent.Poke)) != 0;
            if (!hits) continue;
            bool up = (ours ? spell.State == SpellState.READY : _memory.CastConfidence(attacker, slot, now) <= 0f) && spell.ManaCost <= mana;
            float damage = AbilityDamage(attacker, spell, slot, defender);
            float range = Math.Max(SpellReach(spell), 200f);
            if (range > 5000f) range = 1500f;
            if (up && distance <= range + 450f)
            {
                mana -= spell.ManaCost;
                ready++;
                burst += damage;
                reach = Math.Max(reach, Math.Min(range, 900f));
                if (intent.HasFlag(BotIntent.HardCC)) locks++;
            }
            float cooldown = Math.Max(2f, spell.Cooldown);
            if (slot < 3) rate += damage / cooldown * 0.6f;
        }
        if (distance <= 900f && Ignite(attacker, now)) burst += 50f + 20f * attacker.Experience.Level;
        return (burst, 0.3f + 0.4f * ready, rate);
    }

    private bool Learned(Champion champion, int slot)
    {
        if (champion.Team == Owner.Team) return champion.Spells[slot] is { Level: > 0 };
        int level = champion.Experience.Level;
        return slot == 3 ? level >= 6 : slot < level;
    }

    private bool Ignite(Champion champion, float now)
    {
        for (int i = (int)SpellSlotType.SummonerSpellSlots; i < (int)SpellSlotType.SummonerSpellSlots + 2; i++)
            if (champion.Spells[i] is { SpellName: "SummonerDot" } s)
                return champion.Team == Owner.Team ? s.State == SpellState.READY : _memory.CastConfidence(champion, i, now) <= 0f;
        return false;
    }

    /// <summary>
    /// One cast against this defender after resistances, and less for a shot that can be dodged. The script's own number
    /// when it gives one, else the spell data, else a guess by level.
    /// </summary>
    internal static float AbilityDamage(Champion attacker, Spell spell, int slot, AttackableUnit defender)
    {
        var data = spell.SpellData;
        int rank = Math.Clamp((int)spell.Level, 1, slot == 3 ? 3 : 5);
        float raw;
        if (SafeDamage(spell, defender) is { } hinted) raw = hinted;
        else
        {
            float ap = attacker.Stats.AbilityPower.Total, ad = attacker.Stats.AttackDamage.Total;
            float written = data.Effect1Amount.ElementAtOrDefault(rank);
            bool plausible = data.Effect1Amount.Length > rank && written >= 25f + 15f * rank && written <= 220f + 130f * rank
                && data.Effect1Amount[1] < data.Effect1Amount[Math.Min(3, data.Effect1Amount.Length - 1)];
            raw = plausible ? written + Math.Clamp(data.Coefficient, 0f, 1.5f) * Math.Max(ap, (ad - 60f) * 0.8f)
                : slot == 3 ? 110f + 100f * rank + 0.7f * ap + 0.6f * ad
                : data.TargetingType == TargetingType.Self ? 20f + 25f * rank + 0.3f * Math.Max(ap, ad)
                : 40f + 40f * rank + 0.55f * ap + 0.4f * ad;
        }
        if (raw <= 0f) return 0f;
        float lands = data.TargetingType is TargetingType.Target or TargetingType.Self or TargetingType.SelfAOE or TargetingType.TargetOrLocation ? 0.95f : 0.72f;
        return Navigation.SpellDamage(attacker, defender, raw, SafeDamageType(spell) ?? InferDamageType(attacker)) * lands;
    }

    private static DamageType? SafeDamageType(Spell spell)
    {
        try { return Hints(spell)?.BotDamageType; }
        catch (Exception ex) { LogHintErrorOnce(spell, nameof(IBotSpellHints.BotDamageType), ex); return null; }
    }

    private static bool IsHeld(Champion champion, out float seconds)
    {
        seconds = 0f;
        if (champion.Buffs is null) return false;
        foreach (var b in champion.Buffs.All())
            if (b.BuffType is BuffType.STUN or BuffType.KNOCKUP or BuffType.SUPPRESSION or BuffType.TAUNT or BuffType.CHARM or BuffType.FEAR)
                seconds = Math.Max(seconds, b.RemainingDuration);
        return seconds > 0.1f;
    }

    private static BaseTurret? CoveringTurret(Vector2 at, TeamId team) =>
        Game.ObjectManager.GetUnitsInRange(at, 1200f, true).OfType<BaseTurret>()
            .FirstOrDefault(t => t.Team == team && !t.Stats.IsDead && Vector2.Distance(t.Position, at) <= t.GetTotalAttackRange() + 50f);

    /// <summary>Damage per second from enemy lane minions close enough to turn on us.</summary>
    private float MinionPressure() => Units(Owner.Position, 700f, enemies: true).OfType<LaneMinion>().Take(6)
        .Sum(m => Navigation.AutoDamage(m, Owner) / Math.Max(0.5f, Navigation.AttackPeriod(m))) * 0.6f;

    #region Decisions made from it

    private float _commitUntil;
    /// <summary>Dying or finishing: nothing is held back.</summary>
    private bool _allOut;

    private bool ReachableNow(Champion target)
    {
        float gap = Vector2.Distance(target.Position, Owner.Position) - target.CollisionRadius - Owner.CollisionRadius;
        float reach = Owner.GetTotalAttackRange();
        for (int slot = 0; slot < 4; slot++)
            if (Owner.Spells[slot] is { State: SpellState.READY, Level: > 0 } s && Harms(s) && s.ManaCost <= Math.Max(Owner.Stats.CurrentMana, 0f))
                reach = Math.Max(reach, Math.Min(SpellReach(s), 1000f));
        return gap <= reach + 250f || _combat.CanFlashToFinish(target);
    }

    /// <summary>
    /// The enemy we should finish or turn on even though our health says leave: it dies clearly first, or walking away
    /// only means dying with our back turned.
    /// </summary>
    private bool LastStand(List<Champion> enemies, float now, out Champion? target, out string why)
    {
        target = null;
        why = "";
        if (enemies.Count == 0) return false;
        foreach (var e in enemies.Where(ReachableNow).OrderBy(e => e.Stats.CurrentHealth).Take(3))
        {
            var fight = Estimate(e);
            bool turret = EnemyTurretCovering(e.Position) is { } t && !DiveWorks(e, t, fight, now, out _);
            if (turret) continue;
            // One of several going down is no reason to die to the rest, unless the kill is almost done.
            // The estimate walks there; a Flash that puts it within one combo does not.
            if (fight.Finishes && (fight.Kill <= 4f || _combat.CanFlashToFinish(e)) && (fight.Margin > -0.05f || fight.Kill <= 1.5f && fight.Die >= fight.Kill + 1.5f))
            {
                target = e;
                why = "finish the kill";
                return true;
            }
        }
        if (!Cornered(enemies)) return false;
        target = enemies.OrderBy(e => Vector2.Distance(e.Position, Owner.Position) + e.Stats.CurrentHealth * 0.3f).First();
        if (EnemyTurretCovering(target.Position) is not null) return false;
        why = "no way out: turn";
        return true;
    }

    /// <summary>They will kill us before we are safe, and we have nothing left to get away with.</summary>
    private bool Cornered(List<Champion> enemies)
    {
        var chasers = enemies.Where(e => Vector2.Distance(e.Position, Owner.Position) < Math.Max(e.GetTotalAttackRange() + 150f, 450f)
            && (e.TargetUnit == Owner || _navigation.HasAttackedLately(e, Owner)
                || Vector2.Distance(e.Position, Owner.Position) < 300f && !Game.ObjectManager.GetAllChampions().Any(a => a.Team == Owner.Team && a != Owner
                    && !a.Stats.IsDead && Vector2.Distance(a.Position, Owner.Position) < 900f))
            && e.Stats.MoveSpeed.Total >= Owner.Stats.MoveSpeed.Total - 15f).ToList();
        if (chasers.Count == 0 || SummonerReady("SummonerFlash")) return false;
        for (int slot = 0; slot < 3; slot++)
            if (Owner.Spells[slot] is { State: SpellState.READY, Level: > 0 } s && SafeIntent(s).HasFlag(BotIntent.Escape)
                && s.ManaCost <= Owner.Stats.CurrentMana) return false;
        float safe = float.MaxValue;
        foreach (var t in MapPhase.Lanes.SelectMany(l => Enumerable.Range(1, 3).Select(i => LaneTurret.GetTurret(Owner.Team, l, i))))
            if (t is { Stats.IsDead: false }) safe = Math.Min(safe, Vector2.Distance(t.Position, Owner.Position) - 500f);
        safe = Math.Min(safe, Vector2.Distance(Owner.Position, Owner.GetSpawnPosition()) - 900f);
        foreach (var a in Units(Owner.Position, 1500f, enemies: false).OfType<Champion>())
            if (HealthRatio(a) > 0.4f) safe = Math.Min(safe, Vector2.Distance(a.Position, Owner.Position));
        float seconds = Math.Max(0f, safe) / Math.Max(250f, Owner.Stats.MoveSpeed.Total);
        float dps = chasers.Sum(e =>
        {
            var o = Output(e, Owner, Vector2.Distance(e.Position, Owner.Position), out _, out _);
            return o.Burst / 4f + o.Rate;
        });
        return dps * seconds > Owner.Stats.CurrentHealth;
    }

    /// <summary>
    /// Whether going under this turret for the target pays: it dies before the shots add up from entry to exit, somebody
    /// else takes the first ones, it cannot slip away, nobody arrives, and there is a way out.
    /// </summary>
    internal bool DiveWorks(Champion target, BaseTurret turret, FightEstimate fight, float now, out int shots)
    {
        shots = 0;
        if (fight.Kill > 5f || !fight.Finishes) return false;
        float range = turret.GetTotalAttackRange();
        float speed = Math.Max(250f, Owner.Stats.MoveSpeed.Total);
        // Standing just in attack range of the target, how deep are we?
        float depth = Math.Max(0f, range + Owner.CollisionRadius - (Vector2.Distance(turret.Position, target.Position)
            + Math.Max(0f, Math.Min(Vector2.Distance(Owner.Position, target.Position), Owner.GetTotalAttackRange()) - 50f)));
        float under = fight.Kill + depth / speed;
        float period = Math.Max(0.5f, Navigation.AttackPeriod(turret));
        float shot = Navigation.AutoDamage(turret, Owner);
        bool wave = TurretIsTanked(turret);
        var tank = Units(turret.Position, range + 100f, enemies: false).OfType<Champion>()
            .FirstOrDefault(a => HealthRatio(a) > 0.4f && a.Stats.HealthPoints.Total * (1f + a.Stats.Armor.Total / 100f)
                > Owner.Stats.HealthPoints.Total * (1f + Owner.Stats.Armor.Total / 100f));
        bool iTank = tank is null && Units(Owner.Position, 1000f, enemies: false).OfType<Champion>().Any(a => HealthRatio(a) > 0.5f);
        // Reaching in from outside its range is no dive at all.
        float outside = Vector2.Distance(turret.Position, target.Position) - range - Owner.CollisionRadius;
        if (outside < 0f && target.Stats.CurrentHealth <= ReadyDamageBeyond(target, -outside + 40f)) { _expectedShots = 1; return true; }
        shots = (int)MathF.Ceiling(Math.Max(0f, under - (tank is not null ? 2f * period : 0f)) / period) + (wave ? 0 : 1);
        _expectedShots = shots;
        if (!wave && tank is null && !(iTank && shot * 4f < Owner.Stats.CurrentHealth)) return false;
        // The turret's shots grow while it stays on the same champion.
        float bill = shot * shots * (1f + 0.1f * shots);
        if (bill + fight.Taken * 0.5f > Owner.Stats.CurrentHealth * 0.8f) return false;
        bool dash = Enumerable.Range(0, 3).Any(i => Owner.Spells[i] is { State: SpellState.READY, Level: > 0 } s && SafeIntent(s).HasFlag(BotIntent.Escape));
        if (!dash && !SummonerReady("SummonerFlash") && bill + fight.Taken > Owner.Stats.CurrentHealth * 0.65f) return false;
        if (EscapesLeft(target, now) && fight.Kill > 1.4f && fight.Margin < 0.5f) return false;
        return !SomeoneArrives(target.Position, target, under + 1f, now);
    }

    /// <summary>What our ready abilities do to the target from at least this far away.</summary>
    private float ReadyDamageBeyond(Champion target, float distance)
    {
        float total = 0f;
        for (int slot = 0; slot < 4; slot++)
            if (Owner.Spells[slot] is { State: SpellState.READY, Level: > 0 } s && Harms(s) && s.ManaCost <= Owner.Stats.CurrentMana
                && !SafeIntent(s).HasFlag(BotIntent.GapClose) && Math.Min(SpellReach(s), 1500f) + target.CollisionRadius >= distance)
                total += AbilityDamage(Owner, s, slot, target);
        return total * 0.9f;
    }

    /// <summary>As far as this bot knows, the enemy still has Flash, a dash, a moment of immunity or a hard stop.</summary>
    internal bool EscapesLeft(Champion enemy, float now)
    {
        for (int i = (int)SpellSlotType.SummonerSpellSlots; i < (int)SpellSlotType.SummonerSpellSlots + 2; i++)
            if (enemy.Spells[i] is { SpellName: "SummonerFlash" } && _memory.CastConfidence(enemy, i, now) <= 0f) return true;
        for (int slot = 0; slot < 4; slot++)
            if (Learned(enemy, slot) && enemy.Spells[slot] is { } s && _memory.CastConfidence(enemy, slot, now) <= 0f
                && (SafeIntent(s) & (BotIntent.Escape | BotIntent.Untargetable | BotIntent.HardCC)) != 0) return true;
        return false;
    }

    /// <summary>Whether another enemy can be at <paramref name="at"/> within this time: in sight, or missing since long enough.</summary>
    private bool SomeoneArrives(Vector2 at, Champion except, float seconds, float now)
    {
        foreach (var e in Game.ObjectManager.GetAllChampions())
        {
            if (e.Team == Owner.Team || e == except || e.Stats.IsDead) continue;
            bool visible = e.IsVisibleByTeam(Owner.Team);
            if (!visible && !_memory.Sightings.ContainsKey(e)) continue;
            float since = visible ? 0f : now - _memory.Sightings[e].Time;
            if (since > 25f) continue; // gone for so long that it says nothing about this place
            var from = visible ? e.Position : _memory.Sightings[e].Pos;
            float distance = Vector2.Distance(from, at);
            if (distance < 1300f && visible) continue; // already part of the estimate
            if (distance < (seconds + since) * Math.Max(330f, e.Stats.MoveSpeed.Total)) return true;
        }
        return false;
    }

    #endregion
}
