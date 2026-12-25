using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chronobreak.GameServer;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects;
using Chronobreak.GameServer.GameObjects.AttackableUnits;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using Chronobreak.GameServer.Scripting.CSharp;
using GameServerCore.Enums;

namespace ChampionLab;

internal sealed record Hit(AttackableUnit Target, AttackableUnit Attacker, float Raw, float Mitigated, float ToHealth,
    DamageType Type, DamageSource Source, string Script);

/// <summary>Turns what the server does into log lines. It only reads; nothing here changes the game.</summary>
internal sealed class Observer(HashSet<string> particleFiles)
{
    private sealed class Slot
    {
        public string Name; public SpellState State; public int Level, Ammo; public bool Sealed, Enabled; public float Cooldown;
    }

    private sealed class Unit
    {
        public string Name;
        public AttackableUnit Ref;
        public Dictionary<string, float> Stats;
        public StatusFlags Status;
        public bool Dead;
        public float Health, Mana, Explained;
        public byte TeleportId;
        public object Dash;
        public Vector2 Position;
        public readonly Dictionary<int, Slot> Slots = [];
        public readonly Dictionary<Buff, (float Start, float Duration)> Buffs = [];
        public readonly Dictionary<object, float> Shields = [];
        public float[] FlatShields = new float[3];
        public readonly Dictionary<string, float> Renewed = [];
    }

    private sealed class Pending { public float Raw, Mitigated, Health; public string Script; }

    public static readonly string[] SlotNames = ["Q", "W", "E", "R", "D", "F", "item1", "item2", "item3", "item4", "item5", "item6", "trinket"];

    private readonly Dictionary<AttackableUnit, Unit> _units = [];
    private readonly Dictionary<string, int> _modelCount = [];
    private readonly ConditionalWeakTable<DamageData, Pending> _damage = [];
    private readonly List<(DamageData Data, Pending Info)> _open = [];
    private readonly Dictionary<SpellMissile, (int Id, Vector2 Start, float Time, int Hits)> _missiles = [];
    private int _missileCount;
    private readonly HashSet<(AttackableUnit, AddHealthType, string)> _fullHeals = [];
    private float _lastPoll;

    public readonly List<Hit> Hits = [];
    public readonly HashSet<string> MissingParticles = [];
    public bool Armed;

    public IEnumerable<(string Name, AttackableUnit Unit)> Units => _units.Values.Select(u => (u.Name, u.Ref));

    public string Name(GameObject o) => o switch
    {
        null => "-",
        AttackableUnit u when _units.TryGetValue(u, out var known) => known.Name,
        AttackableUnit u => $"{u.Model}({u.NetId:x})",
        SpellMissile m when _missiles.TryGetValue(m, out var info) => $"missile#{info.Id}",
        _ => o.GetType().Name
    };

    private static string At(Vector2 p) => $"({p.X - World.Origin.X:0},{p.Y - World.Origin.Y:0})";

    /// <summary>The script on the call stack that caused what is being logged.</summary>
    private static string Script()
    {
        foreach (var frame in new StackTrace(false).GetFrames())
        {
            var type = frame.GetMethod()?.DeclaringType;
            while (type?.IsNested == true) type = type.DeclaringType;
            if (type?.Namespace is "Spells" or "Buffs" or "CharScripts" or "ItemPassives" or "Talents" or "AIScripts")
                return $"{type.Namespace}.{type.Name}";
        }
        return null;
    }

    private static string From(string script) => script is null ? "" : $" [by {script}]";

    public void Track(AttackableUnit unit, string name = null)
    {
        if (_units.ContainsKey(unit)) return;
        if (name is null)
        {
            _modelCount[unit.Model] = _modelCount.GetValueOrDefault(unit.Model) + 1;
            name = $"{unit.Model}#{_modelCount[unit.Model]}";
        }
        var u = new Unit { Name = name, Ref = unit };
        _units[unit] = u;

        ApiEventManager.OnPreMitigationDamage.AddListener(this, unit, d =>
        {
            var p = _damage.GetOrCreateValue(d);
            p.Raw = d.Damage;
            p.Script = Script();
            _open.Add((d, p));
        });
        ApiEventManager.OnPreTakeDamage.AddListener(this, unit, d =>
        {
            if (!_damage.TryGetValue(d, out var p)) return;
            p.Mitigated = d.Damage;
            p.Health = d.Target.Stats.CurrentHealth;
        });
        ApiEventManager.OnTakeDamage.AddListener(this, unit, Damaged);
        ApiEventManager.OnHeal.AddListener(this, unit, Healed);
        ApiEventManager.OnDeath.AddListener(this, unit, d =>
        {
            if (Armed) Log.Event($"DEATH {Name(d.Unit)} killed by {Name(d.Killer)}");
        });
        ApiEventManager.OnUnitBuffActivated.AddListener(this, unit, BuffAdded);
        ApiEventManager.OnUnitBuffDeactivated.AddListener(this, unit, BuffRemoved);
        if (unit is ObjAIBase ai)
        {
            ApiEventManager.OnUnitSpellCast.AddListener(this, ai, s =>
            {
                if (!Armed || s.IsAutoAttack) return;
                var cast = s.CurrentCastInfo;
                Log.Event($"CAST  {Name(ai)} {s.SpellName} (rank {s.Level}) target={Name(cast?.Target?.Unit)}"
                    + (cast is null ? "" : $" point={At(new(cast.TargetPosition.X, cast.TargetPosition.Z))}") + From(Script()));
            });
            ApiEventManager.OnLaunchAttack.AddListener(this, ai, (_, s, target) =>
            {
                if (Armed) Log.Event($"ATTACK {Name(ai)} -> {Name(target)} ({s.SpellName}{(ai.IsNextAutoCrit ? ", crit" : "")})");
            });
            ApiEventManager.OnUnitSpellHit.AddListener(this, ai, (_, s, target, missile) =>
            {
                if (Armed && !s.IsAutoAttack)
                    Log.Event($"HIT   {Name(ai)} {s.SpellName} -> {Name(target)}{(missile is null ? "" : $" ({Name(missile)})")}");
            });
        }
        Snapshot(u);
    }

    private void Damaged(DamageData d)
    {
        if (!_damage.TryGetValue(d, out var p)) return;
        _damage.Remove(d);
        _open.RemoveAll(o => o.Data == d);
        if (_units.TryGetValue(d.Target, out var u)) u.Explained -= d.Damage;
        if (!Armed) return;
        Hits.Add(new(d.Target, d.Attacker, p.Raw, p.Mitigated, d.Damage, d.DamageType, d.DamageSource, p.Script));
        float absorbed = p.Mitigated - d.Damage;
        Log.Event($"DMG   {Name(d.Attacker)} -> {Name(d.Target)}: raw {p.Raw:0.0} -> {p.Mitigated:0.0} {d.DamageType.ToString()[12..].ToLower()}"
            + $" {d.DamageSource.ToString()[14..]}{(d.DamageResultType == DamageResultType.RESULT_NORMAL ? "" : " " + d.DamageResultType.ToString()[7..])}"
            + (absorbed > 0.05f ? $", shields took {absorbed:0.0}" : "")
            + $", hp {p.Health:0.0} -> {d.Target.Stats.CurrentHealth:0.0}{From(p.Script)}");
    }

    private void Healed(HealData heal)
    {
        var unit = heal.TargetUnit;
        // Regeneration and life steal are published after they are applied, every other heal before.
        float applied = heal.HealType == AddHealthType.RGEN ? heal.HealAmount
            : Math.Clamp(heal.HealAmount, 0, Math.Max(0, unit.Stats.HealthPoints.Total - unit.Stats.CurrentHealth));
        if (_units.TryGetValue(unit, out var u)) u.Explained += applied;
        if (!Armed || (heal.HealType == AddHealthType.RGEN && applied < 1)) return;
        // A heal on a full unit (auras, passives) is reported once.
        if (applied == 0 && !_fullHeals.Add((unit, heal.HealType, Script()))) return;
        Log.Event($"HEAL  {Name(heal.SourceUnit)} -> {Name(unit)}: {heal.HealAmount:0.0} {heal.HealType}, applied {applied:0.0}{From(Script())}");
    }

    private void BuffAdded(AttackableUnit unit, Buff b)
    {
        if (!_units.TryGetValue(unit, out var u)) return;
        u.Buffs[b] = (b.StartTime, b.Duration);
        if (!Armed) return;
        Log.Event($"BUFF+ {u.Name} {b.Name} x{unit.Buffs.Count(b.Name)} {Duration(b.Duration)} {b.BuffType}{(b.IsHidden ? " hidden" : "")}"
            + $" from {Name(b.SourceUnit)}{From(Script())}");
    }

    private void BuffRemoved(AttackableUnit unit, Buff b)
    {
        if (!_units.TryGetValue(unit, out var u)) return;
        u.Buffs.Remove(b);
        if (Armed) Log.Event($"BUFF- {u.Name} {b.Name} {(b.Elapsed ? "expired" : "removed")} after {b.TimeElapsed:0.00}s{From(Script())}");
    }

    private static string Duration(float d) => d >= 20000 ? "permanent" : $"{d:0.00}s";

    public void Added(GameObject o)
    {
        switch (o)
        {
            case SpellMissile m:
                var start = new Vector2(m.StartPoint.X, m.StartPoint.Z);
                _missiles[m] = (++_missileCount, start, Game.Time.GameTime, 0);
                ApiEventManager.OnSpellMissileHit.AddListener(this, m, (missile, target) =>
                {
                    var info = _missiles.GetValueOrDefault(missile);
                    _missiles[missile] = info with { Hits = info.Hits + 1 };
                    if (Armed) Log.Event($"MISSILE#{info.Id} hit {Name(target)}");
                });
                if (Armed)
                    Log.Event($"MISSILE#{_missileCount} {m.SpellOrigin.SpellName} {m.Type} by {Name(m.CastInfo.Caster)} from {At(start)}"
                        + $" to {At(new(m.EndPoint.X, m.EndPoint.Z))} target={Name(m.TargetUnit)} speed {m.Speed:0} width {m.SpellOrigin.Data.LineWidth:0}{From(Script())}");
                break;
            case EffectEmitter e:
                string name = e.Name;
                bool missing = !particleFiles.Contains(name.ToLowerInvariant());
                if (missing) MissingParticles.Add(name);
                if (Armed)
                    Log.Event($"FX    {name}{(missing ? "  !! NO SUCH .troy IN CONTENT" : "")} by {Name(e.Caster)}"
                        + (e.BindObject is AttackableUnit bound ? $" on {Name(bound)}" : $" at {At(e.Position)}")
                        + $" lifetime {e.Lifetime:0.00}{From(Script())}");
                break;
            case AttackableUnit unit when Armed:
                Track(unit);
                Log.Event($"SPAWN {Name(unit)} {unit.Team.ToString()[5..]} at {At(unit.Position)} hp {unit.Stats.HealthPoints.Total:0}{From(Script())}");
                break;
        }
    }

    public void Removed(GameObject o)
    {
        if (!Armed) return;
        if (o is SpellMissile m && _missiles.Remove(m, out var info))
            Log.Event($"MISSILE#{info.Id} {m.SpellOrigin.SpellName} ended at {At(m.Position)} after {(Game.Time.GameTime - info.Time) / 1000f:0.00}s,"
                + $" {Vector2.Distance(info.Start, m.Position):0} units from its start, {info.Hits} hit(s)");
        else if (o is AttackableUnit unit and not Champion && _units.ContainsKey(unit))
            Log.Event($"GONE  {Name(unit)}");
    }

    /// <summary>Everything that has no event: compared after every tick and after every action.</summary>
    public void Poll()
    {
        // Damage that started but never reached health (fully prevented by a script or mitigation).
        foreach (var (data, info) in _open)
        {
            if (Armed) Log.Event($"DMG   {Name(data.Attacker)} -> {Name(data.Target)}: raw {info.Raw:0.0} PREVENTED{From(info.Script)}");
            _damage.Remove(data);
        }
        _open.Clear();

        float dt = (Game.Time.GameTime - _lastPoll) / 1000f;
        _lastPoll = Game.Time.GameTime;
        foreach (var u in _units.Values.ToArray()) Poll(u, dt);
    }

    private static Dictionary<string, float> StatsOf(AttackableUnit unit)
    {
        var s = unit.Stats;
        return new()
        {
            ["MaxHealth"] = s.HealthPoints.Total,
            ["MaxMana"] = s.ManaPoints.Total,
            ["AD"] = s.AttackDamage.Total,
            ["BonusAD"] = s.AttackDamage.TotalBonus,
            ["AP"] = s.AbilityPower.Total,
            ["Armor"] = s.Armor.Total,
            ["MR"] = s.MagicResist.Total,
            ["MoveSpeed"] = s.MoveSpeed.Total,
            ["AttackSpeed"] = s.GetTotalAttackSpeed(),
            ["Range"] = s.Range.Total,
            ["CritChance"] = s.CriticalChance.Total,
            ["CritDamage"] = s.CriticalDamage.Total,
            ["CDR"] = s.CooldownReduction.Total,
            ["LifeSteal"] = s.LifeSteal.Total,
            ["SpellVamp"] = s.SpellVamp.Total,
            ["ArmorPenFlat"] = s.ArmorPenetration.TotalFlat,
            ["ArmorPen%"] = s.ArmorPenetration.TotalPercent,
            ["MagicPenFlat"] = s.MagicPenetration.TotalFlat,
            ["MagicPen%"] = s.MagicPenetration.TotalPercent,
        };
    }

    private static Slot Read(Spell s) => new()
    {
        Name = s.SpellName, State = s.State, Level = s.Level, Ammo = s.CurrentAmmo, Sealed = s.Sealed, Enabled = s.Enabled, Cooldown = s.CurrentCooldown
    };

    private static void Snapshot(Unit u)
    {
        var unit = u.Ref;
        u.Stats = StatsOf(unit);
        u.Status = unit.Status;
        u.Dead = unit.Stats.IsDead;
        u.Health = unit.Stats.CurrentHealth;
        u.Mana = unit.Stats.CurrentMana;
        u.Explained = 0;
        u.TeleportId = unit is ObjAIBase a ? a.TeleportID : (byte)0;
        u.Position = unit.Position;
    }

    private static string Flags(StatusFlags flags) => flags == 0 ? "" : flags.ToString();

    private void Poll(Unit u, float dt)
    {
        var unit = u.Ref;
        if (!Armed) { Snapshot(u); PollSlots(u, dt); return; }

        if (unit.Stats.IsDead != u.Dead && u.Dead) Log.Event($"ALIVE {u.Name} at {At(unit.Position)} hp {unit.Stats.CurrentHealth:0}");

        if (unit.Status != u.Status)
        {
            string on = Flags(unit.Status & ~u.Status), off = Flags(u.Status & ~unit.Status);
            Log.Event($"STATUS {u.Name}{(on == "" ? "" : $" +[{on}]")}{(off == "" ? "" : $" -[{off}]")}");
        }

        var stats = StatsOf(unit);
        var changed = stats.Where(kv => MathF.Abs(kv.Value - u.Stats[kv.Key]) > 0.005f)
            .Select(kv => $"{kv.Key} {u.Stats[kv.Key]:0.##} -> {kv.Value:0.##}").ToList();
        if (changed.Count > 0) Log.Event($"STATS {u.Name}: {string.Join(", ", changed)}");

        // Health and resource changes that no damage or heal event explains (regeneration is small).
        float unexplained = unit.Stats.CurrentHealth - u.Health - u.Explained;
        if (!unit.Stats.IsDead && !u.Dead && MathF.Abs(unexplained) > 3)
            Log.Event($"HP    {u.Name} {u.Health:0.0} -> {unit.Stats.CurrentHealth:0.0} ({unexplained:+0.0;-0.0} outside damage/heal events)");
        float mana = unit.Stats.CurrentMana - u.Mana;
        if (MathF.Abs(mana) > 3) Log.Event($"MANA  {u.Name} {u.Mana:0.0} -> {unit.Stats.CurrentMana:0.0}");

        var dash = (unit as ObjAIBase)?.MovementParameters;
        if (!ReferenceEquals(dash, u.Dash))
        {
            if (dash != null)
                Log.Event($"DASH+ {u.Name} from {At(dash.ParabolicStartPoint)} to "
                    + (dash.FollowUnit != null ? $"follow {Name(dash.FollowUnit)}" : At(dash.FollowPosition)) + $" speed {dash.PathSpeedOverride:0}");
            else Log.Event($"DASH- {u.Name} ended at {At(unit.Position)}");
        }
        if (unit is ObjAIBase ai && ai.TeleportID != u.TeleportId)
            Log.Event($"BLINK {u.Name} {At(u.Position)} -> {At(unit.Position)} (TeleportTo)");
        else if (dash is null && u.Dash is null && !u.Dead && Vector2.Distance(u.Position, unit.Position) > MathF.Max(120, stats["MoveSpeed"] * dt * 3))
            Log.Event($"BLINK {u.Name} {At(u.Position)} -> {At(unit.Position)} (position set)");

        PollShields(u);
        PollSlots(u, dt);
        foreach (var buff in u.Buffs.Keys.ToArray())
        {
            var (start, duration) = u.Buffs[buff];
            if (buff.StartTime == start && buff.Duration == duration) continue;
            u.Buffs[buff] = (buff.StartTime, buff.Duration);
            // Auras renew their buff over and over: report the first renewal of a run only.
            bool repeat = u.Renewed.TryGetValue(buff.Name, out var last) && Game.Time.GameTime - last < 1500;
            u.Renewed[buff.Name] = Game.Time.GameTime;
            if (!repeat) Log.Event($"BUFF~ {u.Name} {buff.Name} renewed, {Duration(buff.Duration)}");
        }

        u.Dash = dash;
        Snapshot(u);
    }

    private void PollShields(Unit u)
    {
        var current = u.Ref.Shields.ToDictionary(s => (object)s, s => s.Amount);
        foreach (var shield in u.Ref.Shields)
        {
            string kind = shield.Physical && shield.Magical ? "all" : shield.Physical ? "physical" : "magic";
            if (!u.Shields.TryGetValue(shield, out var before))
                Log.Event($"SHIELD+ {u.Name} {shield.Amount:0.0} {kind} from {Name(shield.SourceUnit)}");
            else if (MathF.Abs(before - shield.Amount) > 0.05f)
                Log.Event($"SHIELD~ {u.Name} {kind} {before:0.0} -> {shield.Amount:0.0}");
        }
        foreach (var (shield, amount) in u.Shields)
            if (!current.ContainsKey(shield)) Log.Event($"SHIELD- {u.Name} removed, {((Shield)shield).Amount:0.0} unused (was {amount:0.0})");
        u.Shields.Clear();
        foreach (var kv in current) u.Shields[kv.Key] = kv.Value;

        // The legacy per-type shield totals (SetShield / IncShield).
        (bool P, bool M, string Name)[] kinds = [(true, false, "physical"), (false, true, "magic"), (true, true, "all")];
        for (int i = 0; i < kinds.Length; i++)
        {
            float amount = u.Ref.GetShield(kinds[i].P, kinds[i].M);
            if (MathF.Abs(amount - u.FlatShields[i]) > 0.05f)
                Log.Event($"SHIELDBAR {u.Name} {kinds[i].Name} {u.FlatShields[i]:0.0} -> {amount:0.0} (SetShield/IncShield)");
            u.FlatShields[i] = amount;
        }
    }

    private void PollSlots(Unit u, float dt)
    {
        if (u.Ref is not (Champion or Pet)) return;
        var ai = (ObjAIBase)u.Ref;
        for (int i = 0; i < SlotNames.Length; i++)
        {
            var spell = ai.Spells[i];
            if (spell is null || (i >= 4 && spell.SpellName == "BaseSpell")) continue;
            var now = Read(spell);
            if (Armed && u.Slots.TryGetValue(i, out var was))
            {
                string slot = $"SLOT  {u.Name} {SlotNames[i]} {now.Name}";
                if (was.Name != now.Name) Log.Event($"SLOT  {u.Name} {SlotNames[i]} SWAPPED {was.Name} -> {now.Name} ({now.State}, cd {now.Cooldown:0.00})");
                else if (was.State != now.State)
                    Log.Event($"{slot} {was.State} -> {now.State}{(now.State == SpellState.COOLDOWN ? $" {now.Cooldown:0.00}s" : "")}");
                else if (now.State == SpellState.COOLDOWN && MathF.Abs(was.Cooldown - dt - now.Cooldown) > 0.05f)
                    Log.Event($"{slot} cooldown changed {was.Cooldown:0.00} -> {now.Cooldown:0.00}");
                if (was.Level != now.Level) Log.Event($"{slot} rank {was.Level} -> {now.Level}");
                if (was.Sealed != now.Sealed) Log.Event($"{slot} {(now.Sealed ? "SEALED" : "unsealed")}");
                else if (was.Name == now.Name && was.Enabled != now.Enabled) Log.Event($"{slot} {(now.Enabled ? "enabled" : "disabled")}");
                if (was.Ammo != now.Ammo) Log.Event($"{slot} ammo {was.Ammo} -> {now.Ammo}");
            }
            u.Slots[i] = now;
        }
    }
}
