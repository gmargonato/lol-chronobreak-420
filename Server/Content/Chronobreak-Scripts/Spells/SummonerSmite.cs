using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using Chronobreak.GameServer.GameObjects.SpellNS;
using ItemPassives;

// Smite and the four versions the jungle items put in its slot.
namespace Spells
{
    public class SummonerSmite : SpellScript
    {
        protected virtual float BaseCooldown => 60;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        protected float MonsterDamage => SummonerSpellValues.SmiteDamage(GetLevel(owner));

        public override void UpdateTooltip(int spellSlot)
        {
            SetTooltip(1, MonsterDamage, spellSlot);
            SetTooltip(2, AdjustCooldown(), spellSlot);
        }

        protected void SetTooltip(int index, float value, int spellSlot) =>
            SetSpellToolTipVar(value, index, spellSlot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_SUMMONER, attacker);

        public override float AdjustCooldown() => avatarVars.SummonerCooldown(BaseCooldown);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            SpellEffectCreate(out _, out _, "Global_SS_Smite.troy", bindObject: target, targetObject: target);
            Damage(target, MonsterDamage);
        }

        protected void Damage(AttackableUnit target, float amount, DamageSource source = DamageSource.DAMAGE_SOURCE_SPELL) =>
            ApplyDamage(attacker, target, amount, DamageType.DAMAGE_TYPE_TRUE, source, 1, 0, 1, false, false, attacker);
    }

    /// <summary>Chilling Smite (Stalker's Blade).</summary>
    public class S5_SummonerSmitePlayerGanker : SummonerSmite
    {
        private const float SlowDuration = 2;

        private float ChampionDamage => 20 + 8 * GetLevel(owner);

        public override void UpdateTooltip(int spellSlot)
        {
            base.UpdateTooltip(spellSlot);
            SetTooltip(3, ChampionDamage, spellSlot);
            SetTooltip(4, SlowDuration, spellSlot);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target is not Champion)
            {
                base.TargetExecute(target, missileNetworkID, ref hitResult);
                return;
            }
            SpellEffectCreate(out _, out _, "Global_SS_Smite_Player.troy", bindObject: target, targetObject: target);
            AddBuff(owner, target, new Buffs.ItemSmiteSlow(), 1, 1, SlowDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW);
            Damage(target, ChampionDamage);
        }
    }

    /// <summary>Challenging Smite (Skirmisher's Sabre).</summary>
    public class S5_SummonerSmiteDuel : SummonerSmite
    {
        private const float MarkDuration = 6;

        private float OnHitDamage => 54 + 6 * GetLevel(owner);

        public override void UpdateTooltip(int spellSlot)
        {
            base.UpdateTooltip(spellSlot);
            SetTooltip(4, OnHitDamage, spellSlot);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target is not Champion)
            {
                base.TargetExecute(target, missileNetworkID, ref hitResult);
                return;
            }
            SpellEffectCreate(out _, out _, "global_ss_smite_duel_player.troy", bindObject: target, targetObject: target);
            AddBuff(owner, target, new Buffs.ItemSmiteChallenge(), 1, 1, MarkDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true);
            AddUnitPerceptionBubble(target, 100, MarkDuration, owner.Team);
        }
    }

    /// <summary>Scavenging Smite (Poacher's Knife).</summary>
    public class S5_SummonerSmiteQuick : SummonerSmite
    {
        public const float BonusGold = 20;
        private const float SpeedDuration = 2;
        // A camp counts as enemy jungle when it is clearly nearer to the enemy fountain; the river is not.
        private const float JungleMargin = 2000;

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            base.TargetExecute(target, missileNetworkID, ref hitResult);
            if (target.Stats.CurrentHealth > 0 || !JungleItemRules.IsLargeMonster(target) || !InEnemyJungle(target))
            {
                return;
            }
            spell.SetCooldown(AdjustCooldown() * 0.5f);
            owner.GoldOwner.AddGold(BonusGold);
            AddBuff(owner, owner, new Buffs.ItemPoachersKnifeHarvest(), 255, 1, 25000,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COUNTER, 0, true, false, true);
            AddBuff(owner, owner, new Buffs.ItemPoachersKnifeSpeed(), 1, 1, SpeedDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE);
        }

        private bool InEnemyJungle(AttackableUnit monster)
        {
            Champion? enemy = GetAllChampions().FirstOrDefault(champion => champion.Team != owner.Team);
            return enemy != null && owner is Champion self
                && Vector2.Distance(monster.Position, self.GetSpawnPosition())
                    - Vector2.Distance(monster.Position, enemy.GetSpawnPosition()) > JungleMargin;
        }
    }

    /// <summary>Blasting Smite (Ranger's Trailblazer).</summary>
    public class ItemSmiteAoE : SummonerSmite
    {
        private const float Radius = 500;
        private const float StunDuration = 1.5f;
        private const float SplashRatio = 0.5f;
        private const float RestoreRatio = 0.15f;

        protected override float BaseCooldown => base.BaseCooldown - 15;

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            SpellEffectCreate(out _, out _, "Global_SS_Smite_AoEStun_Monster.troy", bindObject: target, targetObject: target);
            if (target is NeutralMinion)
            {
                Heal(owner, (owner.Stats.HealthPoints.Total - owner.Stats.CurrentHealth) * RestoreRatio, owner);
                IncPAR(owner, (GetMaxPAR(owner) - GetPAR(owner)) * RestoreRatio);
            }

            Vector3 center = target.Position3D;
            var nearby = GetUnitsInArea(owner, center, Radius,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions)
                .Where(unit => unit != target && unit is Minion and not Minion { IsWard: true })
                .ToList();
            foreach (var unit in nearby)
            {
                ApplyStun(owner, unit, StunDuration);
                Damage(unit, MonsterDamage * SplashRatio, DamageSource.DAMAGE_SOURCE_SPELLAOE);
            }
            Damage(target, MonsterDamage);
        }
    }
}

namespace Buffs
{
    public class ItemSmiteSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemSmiteSlow",
            BuffTextureName = "Smite_Blue.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -0.5f);
        }
    }

    /// <summary>On the marked champion: burns when the challenger hits them and weakens their damage to them.</summary>
    public class ItemSmiteChallenge : BuffScript
    {
        private const float BurnDuration = 3;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemSmiteChallenge",
            BuffTextureName = "Smite_Red.dds",
        };

        public override void OnBeingHit(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, HitResult hitResult)
        {
            if (attacker == caster && hitResult is not (HitResult.HIT_Dodge or HitResult.HIT_Miss))
            {
                float total = 54 + 6 * GetLevel(caster);
                AddBuff(caster, owner, new ItemSmiteDuelBurn(total, BurnDuration), 1, 1, BurnDuration,
                    BuffAddType.RENEW_EXISTING, BuffType.DAMAGE, 0, true, false, true);
            }
        }

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            if (target == caster)
            {
                damageAmount *= 0.8f;
            }
        }
    }

    public class ItemSmiteDuelBurn(float total, float duration)
        : ItemDamageOverTime(DamageType.DAMAGE_TYPE_TRUE, total, duration);

    public class ItemPoachersKnifeSpeed : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemPoachersKnifeSpeed",
            BuffTextureName = "Smite_Silver.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, 1.75f * Buff.RemainingDuration / Buff.Duration);
        }
    }

    /// <summary>One stack per harvest, kept while the Poacher's Knife is upgraded.</summary>
    public class ItemPoachersKnifeHarvest : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemPoachersKnifeHarvest",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }
}
