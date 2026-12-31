using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore.Enums;
using GameServerLib.Services;

namespace Spells
{
    // Absolute Zero (4.20): Nunu channels for up to 3 seconds, slowing nearby enemies' Movement
    // Speed by 50% and Attack Speed by 25%. Press R again (AbsoluteZero2) to detonate early.
    // Damage scales linearly from 12.5% (at 0s) to 100% (at 3s) of 625/875/1125 (+2.5 AP).
    public class AbsoluteZero : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override float BotRange => 500f;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            int enemiesInRange = 0;
            AttackableUnit singleEnemy = null;
            foreach (var u in GetUnitsInArea(owner, owner.Position3D, 500f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (!u.Stats.IsDead)
                {
                    enemiesInRange++;
                    singleEnemy = u;
                }
            }
            if (enemiesInRange == 0) return false;
            if (enemiesInRange >= 2) return true;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.25f) return false;
            float enemyHp = singleEnemy != null && singleEnemy.Stats.HealthPoints.Total > 0
                ? singleEnemy.Stats.CurrentHealth / singleEnemy.Stats.HealthPoints.Total
                : 1f;
            if (enemyHp <= 0.65f) return null;
            foreach (var ally in GetUnitsInArea(owner, owner.Position3D, 800f, SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                if (!ally.Stats.IsDead) return null;
            }
            return false;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            ChannelDuration = 3f,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            SpellFXOverrideSkins = new[] { "NunuBot" },
        };

        private const float AoERadius = 650f;
        private const float MinimumDamageFraction = 0.125f;
        public override void ChannelingStart()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;

            float moveSlowPercent = -data.Effect2Amount[rank] / 100f;
            float attackSpeedSlowPercent = -data.Effect3Amount[rank] / 100f;
            float rCooldown = spell.GetCooldown(rank);
            float rCooldownEndTime = (Time.GameTime / 1000f) + rCooldown;

            AddBuff(owner, owner, new Buffs.AbsoluteZero(moveSlowPercent, attackSpeedSlowPercent, rCooldownEndTime), 1, 1,
                MetaData.ChannelDuration, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            // Swap R slot to AbsoluteZero2 so Nunu can recast R to detonate early.
            SetSpell(owner, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(AbsoluteZero2));
            owner.Spells.R.SetCooldown(0);
        }

        public override void ChannelingSuccessStop()
        {
            Detonate(fullChannel: true);
        }

        public override void ChannelingCancelStop()
        {
            Detonate(fullChannel: false);
        }

        private void Detonate(bool fullChannel)
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float fullDamage = data.Effect1Amount[rank];

            float damageRatio = 1f;
            if (!fullChannel)
            {
                var buffStacks = owner.GetBuffsWithName(nameof(Buffs.AbsoluteZero));
                float elapsedFraction = buffStacks is { Count: > 0 }
                    ? System.Math.Clamp(buffStacks[0].TimeElapsed / MetaData.ChannelDuration, 0f, 1f)
                    : 0f;
                // 4.20 partial-channel scaling: 12.5% at 0s -> 100% at 3s (scales both base damage and AP ratio).
                damageRatio = MinimumDamageFraction + (1f - MinimumDamageFraction) * elapsedFraction;
            }

            float scaledBaseDamage = fullDamage * damageRatio;
            float scaledApRatio = data.Coefficient * damageRatio;

            var nova = new EffectEmitter("Nunu", "AbsoluteZero_nova.troy", owner, owner, owner,
                boneName: "root", flags: FXFlags.BindDirection);
            SpecialEffectService.SpawnFx([nova], owner.NetId);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, AoERadius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes))
            {
                var tar = new EffectEmitter("Nunu", "AbsoluteZero_tar.troy", owner, unit, unit,
                    boneName: "", flags: FXFlags.BindDirection);
                SpecialEffectService.SpawnFx([tar], owner.NetId);

                BreakSpellShields(unit);
                ApplyDamage(owner, unit, scaledBaseDamage, DamageType.DAMAGE_TYPE_MAGICAL,
                    DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, scaledApRatio, 0, false, false, owner);
            }

            SpellBuffClear(owner, nameof(Buffs.AbsoluteZero));
        }
    }

    // Recast of Absolute Zero (Nunu.ini ExtraSpell1=AbsoluteZero2): cancels channel early to detonate immediately.
    public class AbsoluteZero2 : SpellScript
    {
        public override bool? BotWantsRecast(AttackableUnit target)
        {
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            var buffStacks = owner.GetBuffsWithName(nameof(Buffs.AbsoluteZero));
            float elapsed = buffStacks is { Count: > 0 } ? buffStacks[0].TimeElapsed : 0f;
            float closestInZone = float.MaxValue;
            foreach (var u in GetUnitsInArea(owner, owner.Position3D, 650f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (u.Stats.IsDead) continue;
                float d = System.Numerics.Vector2.Distance(owner.Position, u.Position);
                if (d < closestInZone) closestInZone = d;
            }
            if (closestInZone == float.MaxValue) return false;
            if (myHp < 0.18f) return true;
            return elapsed >= 0.75f && closestInZone >= 560f;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Casting);
        }
    }
}

namespace Buffs
{
    public class AbsoluteZero : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "AbsoluteZero3_cas.troy" },
            BuffName = "Absolute Zero",
            BuffTextureName = "Yeti_Shatter.dds",
        };

        private const float AoERadius = 650f;
        private readonly float moveSpeedPercent;
        private readonly float attackSpeedPercent;
        private readonly float rCooldownEndTime;
        private EffectEmitter greenCas;
        private EffectEmitter redCas;

        public AbsoluteZero(float moveSpeedPercent = default, float attackSpeedPercent = default, float rCooldownEndTime = default)
        {
            this.moveSpeedPercent = moveSpeedPercent;
            this.attackSpeedPercent = attackSpeedPercent;
            this.rCooldownEndTime = rCooldownEndTime;
        }

        public override void OnActivate()
        {
            greenCas = new EffectEmitter("Nunu", "AbsoluteZero2_green_cas.troy", owner, owner, owner,
                boneName: "", flags: FXFlags.BindDirection);
            redCas = new EffectEmitter("Nunu", "AbsoluteZero2_red_cas.troy", owner, owner, owner,
                boneName: "", flags: FXFlags.BindDirection);
            SpecialEffectService.SpawnFx([greenCas, redCas], owner.NetId);
        }

        public override void OnDeactivate(bool expired)
        {
            greenCas?.SetToRemove();
            redCas?.SetToRemove();

            var ai = (ObjAIBase)owner;
            SetSpell(ai, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.AbsoluteZero));
            float remainingCooldown = System.Math.Max(0f, rCooldownEndTime - (Time.GameTime / 1000f));
            ai.Spells.R.SetCooldown(remainingCooldown);
        }

        public override void OnUpdateActions()
        {
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, AoERadius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes))
            {
                if (unit == owner) continue;
                AddBuff((Chronobreak.GameServer.GameObjects.AttackableUnits.AI.ObjAIBase)owner, unit,
                    new AbsoluteZeroSlow(moveSpeedPercent, attackSpeedPercent), 1, 1, 0.3f,
                    BuffAddType.RENEW_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }

    public class AbsoluteZeroSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Freeze.troy" },
            BuffName = "AbsoluteZeroSlow",
            BuffTextureName = "Yeti_Shatter.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        private readonly float moveSpeedPercent;
        private readonly float attackSpeedPercent;

        public AbsoluteZeroSlow(float moveSpeedPercent = default, float attackSpeedPercent = default)
        {
            this.moveSpeedPercent = moveSpeedPercent;
            this.attackSpeedPercent = attackSpeedPercent;
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeedPercent);
            IncPercentAttackSpeedMod(owner, attackSpeedPercent);
        }
    }
}
