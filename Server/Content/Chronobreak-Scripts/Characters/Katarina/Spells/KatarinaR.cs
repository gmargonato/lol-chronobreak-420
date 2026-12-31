using System;
using System.Collections.Generic;
using System.Linq;
using GameServerCore;
using Katarina;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class KatarinaR : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float basePerDagger = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (15f + 20f * rank);
            float ap = GetFlatMagicDamageMod(owner);
            float bonusAd = Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            // Estimate 8 of 10 channel ticks (2.0s of 2.5s channel).
            float damage = (basePerDagger + ap * 0.25f + bonusAd * 0.375f) * 8f;
            if (target != null && owner.Spells.Q.Level > 0 && GetBuffCountFromCaster(target, owner, nameof(Buffs.KatarinaQMark)) > 0)
            {
                damage += KatarinaPackage.GetQMarkDamage(owner, owner.Spells.Q.Level);
            }
            return damage;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override float BotRange => LotusRadius;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            int inRange = 0;
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, 500f, KatarinaPackage.EnemyChampions))
            {
                if (unit is Champion && !IsDead(unit)) inRange++;
            }
            if (inRange == 0) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            foreach (var obj in GetUnitsInArea(owner, owner.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && System.Numerics.Vector2.Distance(t.Position, owner.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.55f && targetHp > 0.35f) return false;
                }
            }
            return inRange >= 2 || targetHp <= 0.65f
                || (myHp >= 0.35f && System.Numerics.Vector2.Distance(owner.Position, c.Position) <= 450f);
        }
        private const float LotusRadius = 550f;
        private const float TickInterval = 0.25f;
        private const int TotalTicks = 10;
        private const int MaxTargets = 3;

        private float nextTick;
        private int ticksFired;
        private EffectEmitter? lotusFx;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            ChannelDuration = 2.5f,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast()
        {
            if (!GetCanCast(owner))
            {
                return false;
            }
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, LotusRadius, KatarinaPackage.EnemyChampions))
            {
                if (unit is Champion && !IsDead(unit))
                {
                    return true;
                }
            }
            return false;
        }

        public override void ChannelingStart()
        {
            ticksFired = 0;
            nextTick = GetGameTime();
            SpellEffectCreate(out lotusFx, out _, "Katarina_deathLotus_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
            FireDaggers();
        }

        public override void ChannelingUpdateActions()
        {
            if (IsDead(owner))
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Die);
                return;
            }
            if (!GetCanCast(owner))
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.StunnedOrSilencedOrTaunted);
                return;
            }
            if (GetGameTime() < nextTick || ticksFired >= TotalTicks)
            {
                return;
            }
            FireDaggers();
        }

        public override void ChannelingSuccessStop() => Cleanup();

        public override void ChannelingCancelStop() => Cleanup();

        private void FireDaggers()
        {
            nextTick = GetGameTime() + TickInterval;
            ticksFired++;

            var targets = new List<AttackableUnit>();
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, LotusRadius, KatarinaPackage.EnemyChampions))
            {
                if (unit is Champion && !IsDead(unit))
                {
                    targets.Add(unit);
                }
            }

            if (targets.Count == 0)
            {
                return;
            }

            targets.Sort((a, b) =>
                Vector2.DistanceSquared(owner.Position, a.Position).CompareTo(
                Vector2.DistanceSquared(owner.Position, b.Position)));

            int count = Math.Min(MaxTargets, targets.Count);
            for (int i = 0; i < count; i++)
            {
                var victim = targets[i];
                // ExtraSpell1 = KatarinaRMis (Extra[0])
                owner.Spells.Extra[0].TryCast(
                    victim,
                    victim.Position3D,
                    victim.Position3D,
                    0,
                    false,
                    true,
                    false,
                    false,
                    false,
                    true,
                    owner.Position3D
                );
            }
        }

        private void Cleanup()
        {
            if (lotusFx is not null)
            {
                SpellEffectRemove(lotusFx);
                lotusFx = null;
            }
        }
    }

    public class KatarinaRMis : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (target is null || IsDead(target))
            {
                return;
            }

            int rank = Math.Clamp(GetSlotSpellLevel(caster, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            var data = caster.Spells.R.Data;
            float basePerDagger = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (15f + 20f * rank); // 35/55/75
            float ap = GetFlatMagicDamageMod(caster);
            float bonusAd = GetTotalAttackDamage(caster) - GetBaseAttackDamage(caster);
            float damage = basePerDagger + ap * 0.25f + bonusAd * 0.375f; // Total over 10 ticks: 350/550/750 + 2.5 AP + 3.75 Bonus AD

            ApplyDamage(caster, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, caster);
            KatarinaPackage.ConsumeQMark(caster, target);

            AddBuff(caster, target, new Buffs.KatarinaRGrievousWounds(), 1, 1, 3.0f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);

            SpellEffectCreate(out _, out _, "katarina_deathlotus_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default,
                true, false, false, false, false);
        }
    }

    public class KatarinaRTrigger : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    public class KatarinaRTriggerSound : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    public class KatarinaRGrievousWounds : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Internal_50MS",
            BuffTextureName = "Katarina_R.dds",
            PopupMessage = new[] { "game_floatingtext_GrievousWounds" },
        };

        public override float OnHeal(float health)
        {
            return health > 0f ? health * 0.5f : health;
        }
    }
}
