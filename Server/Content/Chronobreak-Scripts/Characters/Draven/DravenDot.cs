using GameServerCore;
using GameServerLib.Services;

namespace Buffs
{
    // Keep a one-second tick cadence even when attacks arrive faster than that.
    internal sealed class BleedPool
    {
        private double remaining;
        private double accrued;
        private double last;
        private double next;
        private double end;

        internal double Advance(double now)
        {
            if (now >= end)
            {
                double final = remaining + accrued;
                remaining = accrued = 0;
                return final;
            }
            double due = 0;
            while (next <= now)
            {
                Accrue(next);
                due += accrued;
                accrued = 0;
                next += 1;
            }
            return due;
        }

        private void Accrue(double now)
        {
            double amount = remaining * (now - last) / (end - last);
            remaining -= amount;
            accrued += amount;
            last = now;
        }

        internal double Hit(double now, int level)
        {
            double due = Advance(now);
            if (now >= end) next = now + 1;
            else Accrue(now);
            remaining += 30 + 4 * level;
            last = now;
            end = now + 4;
            return due;
        }
    }

    public class DravenDot : BuffScript
    {
        internal static bool Enabled => Chronobreak.GameServer.Game.Config.UseWickedBlades;
        private BleedPool pool;
        private EffectEmitter trail;
        private float nextSpray;
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DravenDot", BuffTextureName = "Draven_passive.dds"
        };

        internal static void Apply(SpellScript origin, ObjAIBase source, AttackableUnit victim)
        {
            if (!Enabled || victim.Stats.IsDead || victim.Team == source.Team ||
                victim is not (Champion or Minion) || victim is Minion { IsWard: true } ||
                !victim.CanTakeDamage(DamageType.DAMAGE_TYPE_PHYSICAL)) return;
            origin.AddBuff(source, victim, new DravenDot(), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true);
        }

        public override void OnActivate()
        {
            // Buff replacements activate before the previous script is deactivated.
            var bleeds = Draven.AxeStates.For(attacker).Bleeds;
            if (bleeds.TryGetValue(owner, out var previous))
            {
                pool = previous.pool;
                previous.pool = null;
                bleeds.Remove(owner);
            }
            else pool = new BleedPool();
            bleeds.Add(owner, this);
            Deal(pool.Hit(Time.GameTime / 1000.0, GetLevel(attacker)));
            // The blood on the ground stays for as long as the bleed does; the spray repeats with every tick of damage.
            SpellEffectCreate(out trail, out _, $"Draven_{Draven.Effects.Skin(attacker)}_P_trail.troy", default,
                TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, attacker, false, owner, default, default, owner);
            Spray();
        }

        private void Spray()
        {
            nextSpray = Time.GameTime + 1000f;
            var fx = new EffectEmitter("Draven", $"Draven_{Draven.Effects.Skin(attacker)}_P_tar.troy",
                attacker, owner, owner, boneName: "C_BUFFBONE_GLB_CHEST_LOC", lifetime: 1f, flags: FXFlags.BindDirection);
            SpecialEffectService.SpawnFx([fx], attacker.NetId);
        }

        public override void OnUpdateActions()
        {
            if (Time.GameTime >= nextSpray) Spray();
            if (pool != null) Deal(pool.Advance(Time.GameTime / 1000.0));
        }

        public override void OnDeactivate(bool expired)
        {
            if (trail != null) SpellEffectRemove(trail);
            if (pool == null) return;
            Draven.AxeStates.For(attacker).Bleeds.Remove(owner);
            // The engine skips updates on the expiry frame. Never cash out on removal.
            if (Buff.Elapsed) Deal(pool.Advance(double.PositiveInfinity));
            pool = null;
        }

        private void Deal(double damage)
        {
            if (damage <= 0 || owner.Stats.IsDead) return;
            ApplyDamage(attacker, owner, (float)damage, DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_PERIODIC, 1, 0, 0, false, true, attacker);
        }
    }
}
