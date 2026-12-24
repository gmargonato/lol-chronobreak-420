namespace Spells
{
    public class DravenRCast : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = true };
        public override void SelfExecute()
        {
            Chronobreak.GameServer.Logging.LoggerProvider.GetLogger().Info($"Draven cast {spell.Name}, rank {level}");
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
        public override void SelfExecute()
        {
            Chronobreak.GameServer.Logging.LoggerProvider.GetLogger().Info($"Draven cast {spell.Name}, rank {level}");
            var state = Draven.AxeStates.For(owner);
            if (state.Ultimate is { Bounced: false } line) line.ReturnToCaster();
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
            var state = Draven.AxeStates.For(owner);
            int rank = System.Math.Clamp(level, 1, 3) - 1;
            float bonusAD = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float factor = System.Math.Max(0.4f, 1f - 0.08f * state.UltimateHits++);
            ApplyDamage(owner, target, (BaseDamage[rank] + 1.1f * bonusAD) * factor,
                DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, true, owner);
            Draven.Effects.At(owner, $"Draven_{Draven.Effects.Skin(owner)}_R_tar", target.Position);
            if (target is Champion && missile is SpellLineMissile line && !line.Bounced)
            {
                line.ReturnToCaster();
                state.UltimateHits = 0;
                state.UltimateWasReturning = false;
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
