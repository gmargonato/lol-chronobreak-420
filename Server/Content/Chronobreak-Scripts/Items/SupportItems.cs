using System;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using System.Runtime.CompilerServices;

// Gold income items: Favor (Ancient Coin line), Spoils of War (Relic Shield line), Tribute (Spellthief's line),
// Avarice Blade, and the actives of Talisman of Ascension, Face of the Mountain and Frost Queen's Claim.
namespace ItemPassives
{
    public abstract class SupportItemBase : ItemScript
    {
        protected virtual float GoldPer10 => 0f;
        protected virtual float Cdr => 0f;
        // Stated by the tooltip, missing in the data.
        protected virtual float FlatSpeed => 0f;

        public override void OnUpdateStats()
        {
            if (GoldPer10 > 0)
            {
                IncFlatGoldPer10Mod(owner, GoldPer10);
            }
            if (FlatSpeed > 0)
            {
                IncFlatMovementSpeedMod(owner, FlatSpeed);
            }
            if (Cdr > 0)
            {
                IncPercentCooldownMod(owner, -Cdr);
            }
        }
    }

    public abstract class FavorItem : SupportItemBase
    {
        // EffectRadius of the items.
        private const float Range = 1100f;

        protected abstract float FavorGold { get; }
        protected abstract float FavorHealth { get; }

        public override void OnNearbyDeath(ObjAIBase killer, AttackableUnit dead)
        {
            if (dead is LaneMinion && dead.Team != owner.Team && killer != owner && owner is Champion champion
                && Vector2.DistanceSquared(dead.Position, owner.Position) <= Range * Range)
            {
                champion.GoldOwner.AddGold(FavorGold, true, dead);
                IncHealth(owner, FavorHealth, owner);
            }
        }
    }

    public class ItemID_3301 : FavorItem
    {
        protected override float FavorGold => Effect(1);
        protected override float FavorHealth => Effect(2);
    }

    public class ItemID_3096 : FavorItem
    {
        protected override float FlatSpeed => 10f;
        protected override float GoldPer10 => Effect(1);
        protected override float FavorGold => Effect(2);
        protected override float FavorHealth => Effect(3);
    }

    public class ItemID_3069 : FavorItem
    {
        protected override float FlatSpeed => 20f;
        protected override float GoldPer10 => Effect(2);
        protected override float Cdr => -Effect(1);
        protected override float FavorGold => Effect(3);
        protected override float FavorHealth => Effect(4);
    }

    // Kept per champion so that upgrading inside a line does not refill the charges.
    internal class SpoilsState
    {
        public int Charges = -1;
        public float NextRecharge;
    }

    public abstract class SpoilsItem : SupportItemBase
    {
        private const float ExecuteHealth = 200f;
        private const float AllyRange = 1100f;
        private static readonly ConditionalWeakTable<ObjAIBase, SpoilsState> States = new();

        protected abstract int MaxCharges { get; }
        protected abstract float Recharge { get; }
        protected abstract float Heal { get; }
        private SpoilsState State => States.GetOrCreateValue(owner);

        public override void OnActivate()
        {
            if (State.Charges < 0)
            {
                State.Charges = MaxCharges;
            }
            // An upgrade raises the maximum: the new charge takes its time too.
            else if (State.Charges < MaxCharges && State.NextRecharge <= GetGameTime())
            {
                State.NextRecharge = GetGameTime() + Recharge;
            }
            if (owner is Champion champion)
            {
                SetSpellToolTipVar(ExecuteHealth, 3, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, champion);
            }
        }

        public override void OnDeactivate()
        {
            SpellBuffClear(owner, nameof(Buffs.TalentReaper));
        }

        public override void OnUpdateActions()
        {
            var state = State;
            float now = GetGameTime();
            if (state.Charges < MaxCharges && now >= state.NextRecharge)
            {
                state.Charges++;
                state.NextRecharge = now + Recharge;
            }
            state.Charges = Math.Min(state.Charges, MaxCharges);
            SyncCounter();
        }

        private void SyncCounter()
        {
            int shown = GetBuffCountFromAll(owner, nameof(Buffs.TalentReaper));
            if (shown > State.Charges)
            {
                SpellBuffRemoveStacks(owner, owner, nameof(Buffs.TalentReaper), State.Charges == 0 ? 0 : shown - State.Charges);
            }
            for (int i = shown; i < State.Charges; i++)
            {
                AddBuff(owner, owner, new Buffs.TalentReaper(), MaxCharges, 1, 25000, BuffAddType.STACKS_AND_RENEWS, BuffType.COUNTER, 0, true, false, false);
            }
        }

        private Champion? NearbyAlly()
        {
            return GetAllChampions()
                .Where(c => c != owner && c.Team == owner.Team && !c.Stats.IsDead
                    && Vector2.DistanceSquared(c.Position, owner.Position) <= AllyRange * AllyRange)
                .OrderBy(c => Vector2.DistanceSquared(c.Position, owner.Position))
                .FirstOrDefault();
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (target is LaneMinion && target.Team != owner.Team && !target.Stats.IsDead
                && hitResult is not (HitResult.HIT_Dodge or HitResult.HIT_Miss)
                && IsMelee(owner) && State.Charges > 0 && target.Stats.CurrentHealth < ExecuteHealth && NearbyAlly() != null)
            {
                // A separate hit, so the execute neither crits nor life steals.
                ApplyDamage(owner, target, target.Stats.CurrentHealth * 10, DamageType.DAMAGE_TYPE_TRUE,
                    DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, owner);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            var state = State;
            if (target is not LaneMinion || state.Charges <= 0 || NearbyAlly() is not { } ally)
            {
                return;
            }
            if (state.Charges == MaxCharges)
            {
                state.NextRecharge = GetGameTime() + Recharge;
            }
            state.Charges--;
            IncHealth(owner, Heal, owner);
            IncHealth(ally, Heal, owner);
            ally.GoldOwner.AddGold(target.Stats.GoldGivenOnDeath.Total, true, target);
            SyncCounter();
        }
    }

    public class ItemID_3302 : SpoilsItem
    {
        protected override int MaxCharges => 2;
        protected override float Recharge => 60f;
        protected override float Heal => 40f;
    }

    public class ItemID_3097 : SpoilsItem
    {
        protected override int MaxCharges => (int)Effect(4);
        protected override float Recharge => Effect(3);
        protected override float Heal => Effect(2);
    }

    public class ItemID_3401 : SpoilsItem
    {
        protected override int MaxCharges => 4;
        protected override float Recharge => 30f;
        protected override float Heal => 50f + 0.01f * owner.Stats.HealthPoints.Total;
        // 4.20 stat, missing in the data like on its Kindlegem component.
        protected override float Cdr => 0.1f;
    }

    internal class TributeState
    {
        public int Uses;
        public float WindowEnd;
        public float DisabledUntil;
    }

    public abstract class TributeItem : SupportItemBase
    {
        private static readonly ConditionalWeakTable<ObjAIBase, TributeState> States = new();

        protected abstract float Damage { get; }
        protected abstract float Gold { get; }
        protected virtual bool DisabledByMinionKills => true;
        // All three items state "2" for gold per 10 seconds.
        protected override float GoldPer10 => Effect(1);

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageSource is not (DamageSource.DAMAGE_SOURCE_ATTACK or DamageSource.DAMAGE_SOURCE_SPELL
                    or DamageSource.DAMAGE_SOURCE_SPELLAOE or DamageSource.DAMAGE_SOURCE_SPELLPERSIST)
                || target.Team == owner.Team || target is not (Champion or BaseTurret or ObjBuilding)
                || owner is not Champion champion)
            {
                return;
            }
            var state = States.GetOrCreateValue(owner);
            float now = GetGameTime();
            if (now < state.DisabledUntil)
            {
                return;
            }
            if (now >= state.WindowEnd)
            {
                state.Uses = 0;
                state.WindowEnd = now + 30f;
            }
            if (state.Uses >= 3)
            {
                return;
            }
            state.Uses++;
            champion.GoldOwner.AddGold(Gold, true, target);
            if (target.Stats.CurrentHealth > 0)
            {
                ApplyDamage(owner, target, Damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, owner);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            if (DisabledByMinionKills && target is LaneMinion)
            {
                States.GetOrCreateValue(owner).DisabledUntil = GetGameTime() + 12f;
            }
        }
    }

    public class ItemID_3303 : TributeItem
    {
        protected override float Damage => 10f;
        protected override float Gold => 5f;
    }

    public class ItemID_3098 : TributeItem
    {
        protected override float Damage => Effect(2);
        protected override float Gold => Effect(3);
    }

    public class ItemID_3092 : TributeItem
    {
        protected override float Damage => 15f;
        protected override float Gold => 10f;
        protected override bool DisabledByMinionKills => false;
        // 4.20 stat, missing in the data like on its Fiendish Codex component.
        protected override float Cdr => 0.1f;
    }

    // Avarice Blade
    public class ItemID_3093 : SupportItemBase
    {
        protected override float GoldPer10 => Effect(1);

        public override void OnKill(AttackableUnit target)
        {
            if (owner is Champion champion)
            {
                champion.GoldOwner.AddGold(Effect(3), true, target);
            }
        }
    }
}

namespace Spells
{
    public abstract class SupportActive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CooldownIsAffectedByCDR = false,
            NotSingleTargetSpell = true,
            CastingBreaksStealth = true,
        };
    }

    // Talisman of Ascension (the item's SpellName is lower case).
    public class shurelyascrest : SupportActive
    {
        public override void SelfExecute()
        {
            SpellEffectCreate(out _, out _, "ShurelyasCrest_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default,
                owner, false, owner, default, default, owner, default, default, false);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 700, SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes, default, true))
            {
                ApplyAssistMarker(owner, unit, 10);
                AddBuff(owner, unit, new Buffs.ShurelyasCrest(), 1, 1, 3, BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
        }
    }

    // Face of the Mountain
    public class HealthBomb : SupportActive
    {
        public override void TargetExecute(AttackableUnit target, SpellMissile? missile, ref HitResult hitResult)
        {
            AddBuff(owner, target, new Buffs.HealthBomb(), 1, 1, 4, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            ApplyAssistMarker(owner, target, 10);
        }
    }

    // Frost Queen's Claim: the lance flies to the chosen point and explodes there.
    public class ItemGlacialSpikeCast : SupportActive
    {
        private const int MissileSlot = 15;

        public override void SelfExecute()
        {
            Vector3 targetPos = GetSpellTargetPos(spell);
            SetSpell(owner, MissileSlot, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.ItemGlacialSpikeEnemy));
            FaceDirection(owner, targetPos);
            SpellCast(owner, default, targetPos, targetPos, MissileSlot, SpellSlotType.ExtraSlots, 1, true, true, false, false, false, false);
        }
    }

    public class ItemGlacialSpikeEnemy : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition)
        {
            SpellEffectCreate(out _, out _, "Item_TrueIce_Hit_nova.troy", "", owner.Team, pos: missileEndPosition, targetPos: missileEndPosition);
            float damage = 50 + 5 * GetLevel(owner);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, missileEndPosition, 275,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions))
            {
                if (unit is Minion { IsWard: true })
                {
                    continue;
                }
                BreakSpellShields(unit);
                AddBuff(owner, unit, new Buffs.ItemGlacialSpikeSlow(), 1, 1, 2, BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            }
        }
    }
}

namespace Buffs
{
    // Spoils of War charge counter.
    public class TalentReaper : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TalentReaper",
            BuffTextureName = "Commander_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class ShurelyasCrest : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Spirit Visage",
            BuffTextureName = "3069_Shurelyas_Firecrest.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, 0.4f);
        }
    }

    public class ItemGlacialSpikeSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Freeze.troy", },
            BuffName = "Chilled",
            BuffTextureName = "3092_Kages_Last_Breath.dds",
        };

        public override void OnUpdateStats()
        {
            // 80% decaying to nothing over the duration.
            float left = System.Math.Clamp(1 - lifeTime / Buff.Duration, 0, 1);
            IncPercentMultiplicativeMovementSpeedMod(owner, -0.8f * left);
        }
    }

    // Face of the Mountain: a shield that explodes around the shielded ally when the time is up.
    public class HealthBomb : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "GLOBAL_Item_FoM_Shield.troy", "GLOBAL_Item_FoM_Bomb.troy", },
            BuffName = "HealthBomb",
            BuffTextureName = "3401_MartyrsShroud.dds",
        };
        private Shield? shield;

        public override void OnActivate()
        {
            shield = new Shield(attacker, owner, true, true, 0.1f * attacker.Stats.HealthPoints.Total);
            owner.AddShield(shield);
        }

        public override void OnDeactivate(bool expired)
        {
            if (shield != null)
            {
                owner.RemoveShield(shield);
            }
            if (!expired || owner.Stats.IsDead)
            {
                return;
            }
            SpellEffectCreate(out _, out _, "GLOBAL_Item_FoM_Detonate.troy", "", attacker.Team, pos: owner.Position3D, targetPos: owner.Position3D);
            float damage = owner.Stats.AttackDamage.Total + 0.3f * owner.Stats.AbilityPower.Total;
            foreach (AttackableUnit unit in GetUnitsInArea(attacker, owner.Position3D, 700,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions))
            {
                if (unit is not Minion { IsWard: true })
                {
                    ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                }
            }
        }
    }
}
