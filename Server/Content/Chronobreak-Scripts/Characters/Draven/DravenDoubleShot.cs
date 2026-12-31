namespace Spells
{
    public class DravenDoubleShot : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Missile: "DravenDoubleShotMissile", Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Range: 1050f, Radius: 130f, Speed: 1400f, Delay: 0.25f);

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target == owner)
            {
                foreach (var u in ApiFunctionManager.GetUnitsInRange(owner, 500f, true))
                {
                    if (u is Champion e && e.Team != owner.Team && !e.Stats.IsDead) return true;
                }
                return false;
            }
            if (target is not Champion c) return false;
            for (int slot = 0; slot < 4; slot++)
            {
                if (c.Spells[slot]?.State == SpellState.CHANNELING) return true;
            }
            float dist = System.Numerics.Vector2.Distance(owner.Position, c.Position);
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            if (dist <= 550f || targetHp <= 0.45f) return true;
            return null;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            SpellFXOverrideSkins = new[] { "Draven_Gladiator", "DravenSkin03" }
        };

        public override void SelfExecute()
        {
            Vector3 destination = GetCastSpellTargetPos(spell);
            FaceDirection(owner, destination);
            SpellCast(owner, default, destination, destination, 0, SpellSlotType.ExtraSlots,
                level, true, true, false, false, false, false);
        }
    }

    public class DravenDoubleShotMissile : SpellScript
    {
        private static readonly float[] BaseDamage = { 70, 105, 140, 175, 210 };
        private static readonly float[] Slow = { 0.20f, 0.25f, 0.30f, 0.35f, 0.40f };
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            SpellFXOverrideSkins = new[] { "Draven_Gladiator", "DravenSkin03" }
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            // Wards are not touched at all: no damage, knockaside, slow or effect.
            if (target is Minion { IsWard: true } or Minion { IsPlacedWard: true }) return;
            int rank = System.Math.Clamp(level, 1, 5) - 1;
            float bonusAttackDamage = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            ApplyDamage(attacker, target, BaseDamage[rank] + 0.5f * bonusAttackDamage,
                DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, true, attacker);
            Draven.Effects.At(owner, $"Draven_{Draven.Effects.Skin(owner)}_E_tar", target.Position);
            if (target.Stats.IsDead) return;
            Vector3 line = missile?.Direction ?? (GetCastSpellTargetPos(spell) - GetUnitPosition(owner));
            Vector3 relative = GetUnitPosition(target) - (missile?.StartPoint ?? GetUnitPosition(owner));
            Vector3 side = new Vector3(-line.Z, 0, line.X);
            if (side.LengthSquared() > 0.001f && target is ObjAIBase)
            {
                side = Vector3.Normalize(side);
                if (Vector3.Dot(relative, side) < 0) side = -side;
                Vector3 destination = GetUnitPosition(target) + side * 200f;
                Move(target, destination, 1000, 0, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                    ForceMovementOrdersType.CANCEL_ORDER, 200, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            }
            AddBuff(attacker, target, new Buffs.DravenDoubleBump(Slow[rank]), 1, 1, 2f,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true);
        }
    }
}

namespace Buffs
{
    public class DravenDoubleBump : BuffScript
    {
        private readonly float slow;
        public DravenDoubleBump(float slow = 0) { this.slow = slow; }
        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, -slow);
    }
}