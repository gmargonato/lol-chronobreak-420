using System;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

// Potions, Crystalline Flask and the four elixirs (patch 4.20). Sightstone charges are in the legacy 2045/2049 scripts.
namespace ItemPassives
{
    // Crystalline Flask: 3 charges, refilled at the shop. Charges are the stacks of Buffs.ItemCrystalFlaskCharge.
    public class ItemID_2041 : ItemScript
    {
        float lastTimeExecuted;
        int shown = -1;

        public override void OnActivate() => Refill();

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.5f, ref lastTimeExecuted, false))
            {
                return;
            }
            if (owner is Champion { ShopEnabled: true })
            {
                Refill();
            }
            int charges = GetBuffCountFromAll(owner, nameof(Buffs.ItemCrystalFlaskCharge));
            if (charges != shown)
            {
                shown = charges;
                ApiHandlers.PacketNotifier.NotifyUseItemAns(owner, (byte)slot, 1, charges);
            }
        }

        public override void OnDeactivate() => SpellBuffClear(owner, nameof(Buffs.ItemCrystalFlaskCharge));

        private void Refill()
        {
            int max = (int)Effect(4);
            for (int i = GetBuffCountFromAll(owner, nameof(Buffs.ItemCrystalFlaskCharge)); i < max; i++)
            {
                AddBuff(owner, owner, new Buffs.ItemCrystalFlaskCharge(), max, 1, 25000, BuffAddType.STACKS_AND_RENEWS, BuffType.COUNTER, 0, true, false, false);
            }
        }
    }
}

namespace Spells
{
    public abstract class ConsumableSpell : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CooldownIsAffectedByCDR = false,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
            // An empty flask must not drink by itself after the next refill.
            DropRefusedCast = true,
        };

        // Drinking again while one is running adds its time on top.
        protected void Drink(Buffs.RegenBuff buff, float duration)
        {
            float left = Math.Max(0, GetBuffRemainingDuration(owner, buff.Name));
            AddBuff(owner, owner, buff, 1, 1, left + duration, BuffAddType.REPLACE_EXISTING, BuffType.HEAL, 0, true, false, false);
        }
    }

    public class RegenerationPotion : ConsumableSpell
    {
        public override void SelfExecute() => Drink(new Buffs.RegenerationPotion(), 15);
    }

    public class FlaskOfCrystalWater : ConsumableSpell
    {
        public override void SelfExecute() => Drink(new Buffs.FlaskOfCrystalWater(), 15);
    }

    public class ItemCrystalFlask : ConsumableSpell
    {
        public override bool CanCast() => GetBuffCountFromAll(owner, nameof(Buffs.ItemCrystalFlaskCharge)) > 0;

        public override void SelfExecute()
        {
            SpellBuffRemoveStacks(owner, owner, nameof(Buffs.ItemCrystalFlaskCharge), 1);
            Drink(new Buffs.ItemCrystalFlask(), 12);
        }
    }

    public abstract class ElixirSpell : ConsumableSpell
    {
        protected abstract Buffs.ElixirBuff CreateBuff();

        public override void SelfExecute()
        {
            // Only one flask effect at a time.
            SpellBuffClear(owner, nameof(Buffs.ElixirOfRuin));
            SpellBuffClear(owner, nameof(Buffs.ElixirOfIron));
            SpellBuffClear(owner, nameof(Buffs.ElixirOfSorcery));
            SpellBuffClear(owner, nameof(Buffs.ElixirOfWrath));
            AddBuff(owner, owner, CreateBuff(), 1, 1, 180, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class ElixirOfRuin : ElixirSpell
    {
        protected override Buffs.ElixirBuff CreateBuff() => new Buffs.ElixirOfRuin();
    }

    public class ElixirOfIron : ElixirSpell
    {
        protected override Buffs.ElixirBuff CreateBuff() => new Buffs.ElixirOfIron();
    }

    public class ElixirOfSorcery : ElixirSpell
    {
        protected override Buffs.ElixirBuff CreateBuff() => new Buffs.ElixirOfSorcery();
    }

    public class ElixirOfWrath : ElixirSpell
    {
        protected override Buffs.ElixirBuff CreateBuff() => new Buffs.ElixirOfWrath();
    }
}

namespace Buffs
{
    // Health and mana restored evenly over the buff's duration.
    public abstract class RegenBuff : BuffScript
    {
        protected virtual float HealthPerSecond => 0f;
        protected virtual float ManaPerSecond => 0f;
        private float paidUntil;

        public override void OnUpdateActions()
        {
            if (lifeTime - paidUntil >= 0.5f)
            {
                Pay();
            }
        }

        public override void OnDeactivate(bool expired) => Pay();

        private void Pay()
        {
            float until = Math.Min(lifeTime, Buff.Duration);
            float seconds = until - paidUntil;
            paidUntil = until;
            if (seconds <= 0 || owner.Stats.IsDead)
            {
                return;
            }
            if (HealthPerSecond > 0)
            {
                IncHealth(owner, HealthPerSecond * seconds, owner);
            }
            if (ManaPerSecond > 0)
            {
                IncPAR(owner, ManaPerSecond * seconds, PrimaryAbilityResourceType.MANA);
            }
        }
    }

    public class RegenerationPotion : RegenBuff
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Regenerationpotion_itm.troy", },
            BuffName = "Health Potion",
            BuffTextureName = "2003_Regeneration_Potion.dds",
        };
        protected override float HealthPerSecond => 150f / 15f;
    }

    public class FlaskOfCrystalWater : RegenBuff
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "ManaPotion_itm.troy", },
            BuffName = "Mana Potion",
            BuffTextureName = "2004_Flask_of_Crystal_Water.dds",
        };
        protected override float ManaPerSecond => 100f / 15f;
    }

    public class ItemCrystalFlask : RegenBuff
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "GLOBAL_Item_HealthPotion.troy", "GLOBAL_Item_ManaPotion.troy", },
            BuffName = "ItemCrystalFlask",
            BuffTextureName = "2041_Crystalline_Flask.dds",
        };
        protected override float HealthPerSecond => 10f;
        protected override float ManaPerSecond => 5f;
    }

    public class ItemCrystalFlaskCharge : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemCrystalFlaskCharge",
            BuffTextureName = "2041_Crystalline_Flask.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public abstract class ElixirBuff : BuffScript
    {
    }

    public class ElixirOfRuin : ElixirBuff
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_item_ElixirOfRuin_Buff.troy", },
            BuffName = "ElixirOfRuin",
            BuffTextureName = "2137_ElixirOfRuin.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
        private float lastAura;

        private bool filled;

        public override void OnUpdateStats() => IncFlatHPPoolMod(owner, 250);

        public override void OnUpdateActions()
        {
            // The added health is also filled, once the higher maximum is there.
            if (!filled && !owner.Stats.IsDead && lifeTime > 0.5f)
            {
                filled = true;
                IncHealth(owner, 250, owner);
            }
            if (owner.Stats.IsDead || !ExecutePeriodically(0.5f, ref lastAura, true))
            {
                return;
            }
            // Siege Commander. The aura's radius is not in the data.
            foreach (AttackableUnit unit in GetUnitsInArea(attacker, owner.Position3D, 1000,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectMinions))
            {
                if (unit is LaneMinion)
                {
                    AddBuff(attacker, unit, new Buffs.ElixirOfRuinAura(), 1, 1, 1, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
                }
            }
        }

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (target is BaseTurret)
            {
                damageAmount *= 1.15f;
            }
        }
    }

    public class ElixirOfRuinAura : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ElixirOfRuin",
            BuffTextureName = "2137_ElixirOfRuin.dds",
        };

        public override void OnUpdateStats()
        {
            // The minion keeps up with the champion.
            float bonus = attacker.Stats.MoveSpeed.Total - owner.CharData.BaseMoveSpeed;
            if (bonus > 0)
            {
                IncFlatMovementSpeedMod(owner, bonus);
            }
        }

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (target is BaseTurret)
            {
                damageAmount *= 1.15f;
            }
        }
    }

    public class ElixirOfIron : ElixirBuff
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Item_ElixirOfIron_Buf.troy", },
            BuffName = "ElixirOfIron",
            BuffTextureName = "2138_Elixir_of_Iron.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
        // Path of Iron: how long a piece of the path lasts is not in the data.
        private const float TrailTime = 3f;
        private const float TrailWidth = 120f;
        private readonly List<(Vector2 Position, float End, EffectEmitter Particle)> trail = new();
        private Vector2 lastPoint;
        private float lastTimeExecuted;

        public override void OnActivate() => lastPoint = owner.Position;

        public override void OnUpdateStats()
        {
            IncScaleSkinCoef(0.25f, owner);
            owner.Stats.Tenacity.IncPercentBonus(0.25f);
            owner.Stats.MoveSpeed.IncSlowResist(0.25f);
        }

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.25f, ref lastTimeExecuted, true))
            {
                return;
            }
            float now = GetGameTime();
            while (trail.Count > 0 && trail[0].End <= now)
            {
                SpellEffectRemove(trail[0].Particle);
                trail.RemoveAt(0);
            }
            if (!owner.Stats.IsDead && Vector2.DistanceSquared(owner.Position, lastPoint) >= 75 * 75)
            {
                lastPoint = owner.Position;
                SpellEffectCreate(out EffectEmitter particle, out _, "Global_Item_ElixirOfIron_trail.troy", "", owner.Team,
                    pos: owner.Position3D, targetPos: owner.Position3D);
                trail.Add((lastPoint, now + TrailTime, particle));
            }
            foreach (Champion ally in GetAllChampions())
            {
                if (ally != owner && ally.Team == owner.Team && !ally.Stats.IsDead
                    && trail.Any(point => Vector2.DistanceSquared(point.Position, ally.Position) <= TrailWidth * TrailWidth))
                {
                    AddBuff(attacker, ally, new Buffs.ElixirOfIronTrailBuff(), 1, 1, 0.5f, BuffAddType.RENEW_EXISTING, BuffType.HASTE, 0, true, false, false);
                }
            }
        }

        public override void OnDeactivate(bool expired)
        {
            foreach (var point in trail)
            {
                SpellEffectRemove(point.Particle);
            }
            trail.Clear();
        }
    }

    public class ElixirOfIronTrailBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ElixirOfIron",
            BuffTextureName = "2138_Elixir_of_Iron.dds",
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, 0.15f);
    }

    public class ElixirOfSorcery : ElixirBuff
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Item_ElixirOfSorcery_Buf.troy", },
            BuffName = "ElixirOfSorcery",
            BuffTextureName = "2139_Elixir_of_Sorcery.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
        // The champion cooldown is counted for each enemy champion.
        private readonly Dictionary<uint, float> readyAt = new();
        private bool dealing;

        public override void OnUpdateStats()
        {
            IncFlatMagicDamageMod(owner, 40);
            IncFlatPARRegenMod(owner, 15f / 5f, PrimaryAbilityResourceType.MANA);
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (dealing || target.Team == owner.Team || target is not (Champion or BaseTurret) || target.Stats.CurrentHealth <= 0)
            {
                return;
            }
            if (target is Champion)
            {
                if (GetGameTime() < readyAt.GetValueOrDefault(target.NetId))
                {
                    return;
                }
                readyAt[target.NetId] = GetGameTime() + 5;
            }
            dealing = true;
            SpellEffectCreate(out _, out _, "Global_Item_ElixirOfSorcery_Tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default,
                target, false, target, default, default, target, default, default, false);
            ApplyDamage((ObjAIBase)owner, target, 25, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, (ObjAIBase)owner);
            dealing = false;
        }
    }

    public class ElixirOfWrath : ElixirBuff
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Item_ElixirOfWrath_Buf.troy", },
            BuffName = "ElixirOfWrath",
            BuffTextureName = "2140_Elixir_of_Wrath.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnUpdateStats() => IncFlatPhysicalDamageMod(owner, 25);

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (target is Champion && damageType == DamageType.DAMAGE_TYPE_PHYSICAL)
            {
                IncHealth(owner, 0.1f * damageAmount, owner);
            }
        }

        public override void OnKill(AttackableUnit target) => Extend(target);

        public override void OnAssist(ObjAIBase killer, AttackableUnit target) => Extend(target);

        private void Extend(AttackableUnit dead)
        {
            if (dead is Champion)
            {
                AddBuff(attacker, owner, new Buffs.ElixirOfWrath(), 1, 1, Buff.RemainingDuration + 30, BuffAddType.REPLACE_EXISTING,
                    BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }
}
