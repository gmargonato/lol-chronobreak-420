namespace Spells
{
    public class DravenRCast : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Missile: "DravenR", Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Range: 2500f, Radius: 160f, Speed: 2000f, Delay: 0.4f);

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            float dist = System.Numerics.Vector2.Distance(owner.Position, c.Position);
            if (dist > 2500f) return false;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            int rank = System.Math.Clamp(level, 1, 3) - 1;
            float baseDmg = rank == 0 ? 175f : (rank == 1 ? 275f : 375f);
            float bonusAd = System.Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            float estDmg = (baseDmg + 1.1f * bonusAd) * 1.4f;
            return targetHp <= 0.45f || c.Stats.CurrentHealth <= estDmg;
        }

        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = true };
        public override void SelfExecute()
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 direction = GetCastSpellTargetPos(spell) - start;
            direction.Y = 0;
            if (direction.LengthSquared() < 0.001f) direction = owner.Direction;
            if (direction.LengthSquared() < 0.001f) direction = Vector3.UnitX;
            direction = Vector3.Normalize(direction);
            Vector3 destination = start + direction * 25000f;
            var state = Draven.AxeStates.For(owner);
            state.UltimateGeneration++;
            int generation = state.UltimateGeneration;
            state.Ultimate = null;
            state.UltimateHits = 0;
            state.UltimateWasReturning = false;
            state.UltimateCooldownEnd = Time.GameTime / 1000f + spell.GetCooldown(level);
            SpellCast(owner, default, destination, destination, 1, SpellSlotType.ExtraSlots,
                level, true, true, false, false, false, false);
            CreateTimer(0.1f, () =>
            {
                if (state.UltimateGeneration == generation && !owner.Stats.IsDead && state.Ultimate is { Bounced: false })
                {
                    SetSpell(owner, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, "DravenRDoublecast");
                    owner.Spells.R.SetCooldown(0);
                }
            }, false, false);
        }
    }

    public class DravenRDoublecast : SpellScript
    {
        public override bool BotUsesRecast => false;

        public override void SelfExecute()
        {
            var state = Draven.AxeStates.For(owner);
            if (state.Ultimate is { Bounced: false } line) line.SlowReturnToCaster();
        }
    }

    public class DravenR : SpellScript
    {
        private static readonly float[] BaseDamage = { 175, 275, 375 };
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            SpellFXOverrideSkins = new[] { "Draven_Gladiator", "DravenSkin03" }
        };

        public override void SelfExecute()
        {
            Draven.AxeStates.For(owner).Ultimate = spell.CurrentCastInfo?.Missile as SpellLineMissile;
        }

        private void RestoreSlot(Draven.AxeState state)
        {
            if (owner.Spells.R.Name != "DravenRDoublecast") return;
            SetSpell(owner, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, "DravenRCast");
            owner.Spells.R.SetCooldown(System.Math.Max(0, state.UltimateCooldownEnd - Time.GameTime / 1000f));
        }

        public override void OnMissileUpdate(SpellMissile missile)
        {
            var state = Draven.AxeStates.For(owner);
            if (missile is SpellLineMissile line)
            {
                if (line.Bounced && !state.UltimateWasReturning)
                {
                    state.UltimateHits = 0;
                    line.ResetHitHistory();
                    RestoreSlot(state);
                    Draven.Effects.UltimateSound(owner, "recall", line.Position);
                }
                state.UltimateWasReturning = line.Bounced;
                state.Ultimate = line;
            }
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding or BaseTurret || ApiFunctionManager.IsWard(target)) return;
            var state = Draven.AxeStates.For(owner);
            int rank = System.Math.Clamp(level, 1, 3) - 1;
            float bonusAD = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float factor = System.Math.Max(0.4f, 1f - 0.08f * state.UltimateHits++);
            ApplyDamage(owner, target, (BaseDamage[rank] + 1.1f * bonusAD) * factor,
                DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, true, owner);
            Draven.Effects.At(owner, $"Draven_{Draven.Effects.Skin(owner)}_R_tar", target.Position);
            // The falloff starts over when the axes have turned (OnMissileUpdate), not while they are still braking.
            if (target is Champion && missile is SpellLineMissile line && !line.Bounced)
            {
                line.SlowReturnToCaster();
            }
        }

        public override void OnMissileEnd(SpellMissile missile)
        {
            var state = Draven.AxeStates.For(owner);
            state.Ultimate = null;
            state.UltimateGeneration++;
            RestoreSlot(state);
            Draven.Effects.UltimateSound(owner, "end", missile.Position);
        }
    }
}
