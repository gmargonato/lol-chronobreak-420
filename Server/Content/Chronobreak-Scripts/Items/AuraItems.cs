// 4.20 aura items and the actives of the defensive items.
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace ItemPassives
{
    internal static class AuraHelper
    {
        public const SpellDataFlags AllyChampions = SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes;
        public const SpellDataFlags EnemyUnits = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral
            | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        // Area searches never return turrets, so they are looked up one by one.
        public static List<LaneTurret> Turrets()
        {
            var turrets = new List<LaneTurret>();
            foreach (var team in new[] { TeamId.TEAM_ORDER, TeamId.TEAM_CHAOS })
            {
                for (int lane = 0; lane < 3; lane++)
                {
                    for (int position = 0; position < 10; position++)
                    {
                        var turret = LaneTurret.GetTurret(team, (Lane)lane, position);
                        // The fountain laser is not a turret for any item.
                        if (turret != null && !turret.Name.Contains("Shrine"))
                        {
                            turrets.Add(turret);
                        }
                    }
                }
            }
            return turrets;
        }
    }

    /// <summary>
    /// Keeps a short buff on everyone in range. Each unit is the source of its own buff, so that two owners of the
    /// same aura do not stack on it.
    /// </summary>
    public abstract class AuraItem : ItemScript
    {
        private float lastPulse;

        protected virtual bool AuraActive => true;
        protected abstract float Radius { get; }
        protected abstract SpellDataFlags Affected { get; }
        protected abstract CBuffScript CreateBuff();

        public override void OnUpdateActions()
        {
            if (owner is not Champion || owner.Stats.IsDead || !ExecutePeriodically(0.5f, ref lastPulse, true)
                || !AuraActive)
            {
                return;
            }
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, Radius, Affected))
            {
                if (unit is ObjAIBase ai && unit is not Minion { IsWard: true })
                {
                    AddBuff(ai, ai, CreateBuff(), 1, 1, 1f, BuffAddType.RENEW_EXISTING, BuffType.AURA);
                }
            }
        }
    }

    public abstract class LegionItem : AuraItem
    {
        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["Legion"] = 1 };
        protected override bool AuraActive => IsUniqueActive("Legion");
        protected override float Radius => 1200f;
        protected override SpellDataFlags Affected => AuraHelper.AllyChampions;
        protected override CBuffScript CreateBuff() => new Buffs.ItemLegionAura();
    }

    // Aegis of the Legion
    public class ItemID_3105 : LegionItem
    {
    }

    // Locket of the Iron Solari (active: Spells.IronStylus)
    public class ItemID_3190 : LegionItem
    {
        public override void OnUpdateStats() =>
            SetSpellToolTipVar(10 * GetLevel(owner), 1, slot, SpellSlotType.InventorySlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
    }

    // Banner of Command (active: Spells.ItemPromote)
    public class ItemID_3060 : LegionItem
    {
    }

    // Zeke's Herald
    public class ItemID_3050 : AuraItem
    {
        protected override float Radius => 1200f;
        protected override SpellDataFlags Affected => AuraHelper.AllyChampions;
        protected override CBuffScript CreateBuff() => new Buffs.ItemZekeAura(Effect(2), Effect(3));

        // The cooldown reduction is not in the item data's stats.
        public override void OnUpdateStats() => IncPercentCooldownMod(owner, Effect(1));
    }

    // Frozen Heart
    public class ItemID_3110 : AuraItem
    {
        protected override float Radius => 700f;
        protected override SpellDataFlags Affected => AuraHelper.EnemyUnits;
        protected override CBuffScript CreateBuff() => new Buffs.ItemFrozenHeartAura(Effect(2));

        // The cooldown reduction is not in the item data's stats.
        public override void OnUpdateStats() => IncPercentCooldownMod(owner, Effect(1));
    }

    /// <summary>"Point Runner": movement speed that builds up near turrets of either team.</summary>
    public abstract class PointRunnerItem : ItemScript
    {
        private const float Range = 950f;
        private List<LaneTurret>? turrets;
        private float lastTime = -1;
        private float charge;

        public override IReadOnlyDictionary<string, float> UniquePassives { get; } =
            new Dictionary<string, float> { ["Point Runner"] = 1 };

        public override void OnUpdateActions()
        {
            float now = GetGameTime();
            float passed = lastTime < 0 ? 0 : now - lastTime;
            lastTime = now;
            turrets ??= AuraHelper.Turrets();
            bool near = !owner.Stats.IsDead && turrets.Exists(t =>
                !t.Stats.IsDead && Vector2.DistanceSquared(t.Position, owner.Position) <= Range * Range);
            charge = near ? System.Math.Min(1, charge + passed / 2f) : 0;
        }

        public override void OnUpdateStats()
        {
            if (charge > 0 && IsUniqueActive("Point Runner"))
            {
                IncPercentMovementSpeedMod(owner, 0.3f * charge);
            }
        }
    }

    // Raptor Cloak
    public class ItemID_2053 : PointRunnerItem
    {
    }

    // Ohmwrecker (active: Spells.ItemFaithShaker)
    public class ItemID_3056 : PointRunnerItem
    {
    }

    // Righteous Glory (active: Spells.ItemRighteousGlory)
    public class ItemID_3800 : ValorsRewardItem
    {
        protected override float Health => 150f;
        protected override float Mana => 200f;
        protected override float Duration => 8f;
    }

    // Twin Shadows: only an active (Spells.ItemWraithCollar).
    public class ItemID_3023 : ItemScript
    {
    }
}

namespace Spells
{
    public abstract class DefensiveItemActive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CooldownIsAffectedByCDR = false,
        };
    }

    // Randuin's Omen
    public class RanduinsOmen : DefensiveItemActive
    {
        public override float AdjustCooldown() => 60f;

        public override void SelfExecute()
        {
            SpellEffectCreate(out _, out _, "RanduinsOmen_cas.troy", bindObject: owner, targetObject: owner);
            float duration = 2 + GetArmor(owner) / 200 + GetSpellBlock(owner) / 200;
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, 500, ItemPassives.AuraHelper.EnemyUnits))
            {
                if (unit is Minion { IsWard: true })
                {
                    continue;
                }
                AddBuff(owner, unit, new Buffs.ItemRanduinSlow(), 1, 1, duration,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, true);
                ApplyAssistMarker(owner, unit, 10);
            }
        }
    }

    // Locket of the Iron Solari
    public class IronStylus : DefensiveItemActive
    {
        public override float AdjustCooldown() => 60f;

        public override void SelfExecute()
        {
            float amount = 50 + 10 * GetLevel(owner);
            SpellEffectCreate(out _, out _, "IronStylus_cas.troy", bindObject: owner, targetObject: owner);
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, 700, ItemPassives.AuraHelper.AllyChampions))
            {
                AddBuff(owner, unit, new Buffs.IronStylusBuff(amount), 1, 1, 5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER);
            }
        }
    }

    // Banner of Command - Promote
    public class ItemPromote : DefensiveItemActive
    {
        private bool CanPromote(AttackableUnit? unit) =>
            unit is LaneMinion minion && minion.Team == owner.Team && !minion.Stats.IsDead
            && !minion.Model.Contains("Super") && !minion.HasBuff(nameof(Buffs.ItemPromoteBuff));

        // A refused target does not spend the cooldown.
        public override float AdjustCooldown() => CanPromote(target) ? 120f : 0f;

        public override void TargetExecute(AttackableUnit target, SpellMissile? missile, ref HitResult hitResult)
        {
            if (!CanPromote(target))
            {
                return;
            }
            SpellEffectCreate(out _, out _, "Global_Item_BoC_Activate.troy", bindObject: target, targetObject: target);
            AddBuff(owner, target, new Buffs.ItemPromoteBuff(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER);
        }
    }

    // Ohmwrecker
    public class ItemFaithShaker : DefensiveItemActive
    {
        public override float AdjustCooldown() => 120f;

        public override void SelfExecute()
        {
            foreach (var turret in ItemPassives.AuraHelper.Turrets())
            {
                if (turret.Team == owner.Team || turret.Stats.IsDead
                    || Vector2.Distance(turret.Position, owner.Position) > 950 + turret.CollisionRadius
                    || turret.HasBuff(nameof(Buffs.ItemFaithShakerCooldown)))
                {
                    continue;
                }
                AddBuff(owner, turret, new Buffs.ItemFaithShakerCooldown(), 1, 1, 8f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL);
                AddBuff(owner, turret, new Buffs.ItemFaithShaker(), 1, 1, 3f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER);
            }
        }
    }

    // Righteous Glory: the second cast releases the shockwave early.
    public class ItemRighteousGlory : DefensiveItemActive
    {
        // Runs before SelfExecute: on the first cast the buff is not there yet.
        public override float AdjustCooldown()
        {
            var glory = owner.GetBuffWithName(nameof(Buffs.ItemRighteousGlory));
            return glory == null ? 0.5f : 60f - glory.TimeElapsed;
        }

        public override void SelfExecute()
        {
            if (owner.HasBuff(nameof(Buffs.ItemRighteousGlory)))
            {
                // Ending the buff early releases the shockwave.
                owner.RemoveBuff(nameof(Buffs.ItemRighteousGlory));
                return;
            }
            SpellEffectCreate(out _, out _, "Global_Item_RighteousGlory_Cas.troy", bindObject: owner, targetObject: owner);
            AddBuff(owner, owner, new Buffs.ItemRighteousGlory(), 1, 1, 3f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER);
        }
    }

    // Twin Shadows - Hunt
    public class ItemWraithCollar : DefensiveItemActive
    {
        public override float AdjustCooldown() => 120f;

        public override void SelfExecute()
        {
            var data = GetItemData(3023);
            var targets = GetAllChampions()
                .Where(c => c.Team != owner.Team && !c.Stats.IsDead)
                .OrderBy(c => Vector2.DistanceSquared(c.Position, owner.Position))
                .ToList();
            for (int i = 0; i < (int)data.Effects[0]; i++)
            {
                var ghost = SpawnMinion("TwinShadow", "LesserWraith", "idle.lua", owner.Position3D, owner.Team,
                    false, false, true, true, true, true, 300, false, false, (Champion)owner);
                ghost.SetStatus(StatusFlags.Targetable, false);
                ghost.SetStatus(StatusFlags.Ghosted, true);
                AddBuff(owner, ghost, new Buffs.ItemWraithCollar(i < targets.Count ? targets[i] : null, data.Effects),
                    1, 1, 25000f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL);
            }
        }
    }
}

namespace Buffs
{
    public class ItemLegionAura : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AegisoftheLegionAura",
            BuffTextureName = "3105_AegisOfTheLegion.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatSpellBlockMod(owner, 20);
            IncFlatHPRegenMod(owner, owner.Stats.HealthRegeneration.TotalBase * 0.75f);
        }
    }

    public class ItemZekeAura : BuffScript
    {
        private readonly float attackDamage;
        private readonly float lifeSteal;

        public ItemZekeAura(float attackDamage = 20, float lifeSteal = 0.1f)
        {
            this.attackDamage = attackDamage;
            this.lifeSteal = lifeSteal;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RallyingBannerAura",
            BuffTextureName = "3050_Rallying_Banner.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatPhysicalDamageMod(owner, attackDamage);
            IncPercentLifeStealMod(owner, lifeSteal);
        }
    }

    public class ItemFrozenHeartAura : BuffScript
    {
        private readonly float attackSpeed;

        public ItemFrozenHeartAura(float attackSpeed = -0.15f) => this.attackSpeed = attackSpeed;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FrozenHeartAura",
            BuffTextureName = "122_Frozen_Heart.dds",
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeAttackSpeedMod(owner, attackSpeed);
    }

    public class ItemRanduinSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RanduinsOmen",
            BuffTextureName = "3143_Randuins_Omen.dds",
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, -0.35f);
    }

    public class IronStylusBuff : BuffScript
    {
        private readonly float amount;
        private Shield? shield;

        public IronStylusBuff(float amount = 50) => this.amount = amount;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "IronStylusBuff",
            BuffTextureName = "3190_Crest_of_the_Iron_Solari.dds",
            AutoBuffActivateEffect = new[] { "IronStylus_buf.troy" },
        };

        public override void OnActivate()
        {
            shield = new Shield(attacker, owner, true, true, amount);
            owner.AddShield(shield);
        }

        public override void OnUpdateActions()
        {
            if (shield!.IsConsumed())
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnDeactivate(bool expired) => owner.RemoveShield(shield!);
    }

    // The data gives no numbers for Promote beyond "greatly increases": 50% health and damage.
    public class ItemPromoteBuff : BuffScript
    {
        private const float Bonus = 0.5f;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemPromote",
            BuffTextureName = "3060_Banner_of_Command.dds",
            AutoBuffActivateEffect = new[] { "Global_Item_BoC_Buf.troy" },
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            Buff.SetStatusEffect(StatusFlags.MagicImmune, true);
            float health = owner.Stats.HealthPoints.Total * Bonus;
            owner.Stats.HealthPoints.IncFlatBonusPerm(health);
            IncHealth(owner, health, attacker);
            owner.Stats.AttackDamage.IncFlatBonusPerm(owner.Stats.AttackDamage.Total * Bonus);
        }
    }

    // On a turret: it cannot attack.
    public class ItemFaithShaker : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemFaithShaker",
            BuffTextureName = "3056_Ohmwrecker.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            Buff.SetStatusEffect(StatusFlags.CanAttack, false);
            ((ObjAIBase)owner).CancelAutoAttack(true, true);
        }
    }

    public class ItemFaithShakerCooldown : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemFaithShakerCooldown",
            BuffTextureName = "3056_Ohmwrecker.dds",
            NonDispellable = true,
        };
    }

    // Righteous Glory: allies running at the enemy are hasted until the shockwave.
    public class ItemRighteousGlory : BuffScript
    {
        private const float Radius = 700f;
        private const float EnemySearch = 2000f;
        private List<LaneTurret> turrets = new();

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemRighteousGlory",
            BuffTextureName = "3800_Righteous_Glory.dds",
        };

        public override void OnActivate() => turrets = ItemPassives.AuraHelper.Turrets();

        public override void OnUpdateActions()
        {
            var threats = GetAllChampions().Cast<ObjAIBase>().Concat(turrets)
                .Where(e => e.Team != owner.Team && !e.Stats.IsDead)
                .ToList();
            foreach (var ally in GetUnitsInArea(attacker, owner.Position3D, Radius, ItemPassives.AuraHelper.AllyChampions))
            {
                if (ally.IsPathEnded())
                {
                    continue;
                }
                Vector2 heading = ally.CurrentWaypoint - ally.Position;
                bool charging = heading != Vector2.Zero && threats.Any(enemy =>
                {
                    Vector2 toEnemy = enemy.Position - ally.Position;
                    return toEnemy != Vector2.Zero && toEnemy.Length() <= EnemySearch
                        && Vector2.Dot(Vector2.Normalize(heading), Vector2.Normalize(toEnemy)) > 0.5f;
                });
                if (charging)
                {
                    AddBuff(attacker, ally, new ItemRighteousGlorySpeed(), 1, 1, 0.25f,
                        BuffAddType.RENEW_EXISTING, BuffType.HASTE);
                }
            }
        }

        public override void OnDeactivate(bool expired)
        {
            // The item was on a short lockout for the recast: start the real cooldown, counted from the cast.
            var inventory = attacker.Spells;
            for (int i = 0; i < 7; i++)
            {
                var itemSpell = inventory[(int)SpellSlotType.InventorySlots + i];
                if (itemSpell?.Name == "ItemRighteousGlory")
                {
                    itemSpell.SetCooldown(60f - lifeTime);
                }
            }
            if (owner.Stats.IsDead)
            {
                return;
            }
            SpellEffectCreate(out _, out _, "Global_Item_RighteousGlory_Aoe.troy", bindObject: owner, targetObject: owner);
            foreach (var enemy in GetUnitsInArea(attacker, owner.Position3D, Radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes))
            {
                SpellEffectCreate(out _, out _, "Global_Item_RighteousGlory_Tar.troy", bindObject: enemy, targetObject: enemy);
                AddBuff(attacker, enemy, new ItemRighteousGlorySlow(), 1, 1, 1f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, true);
            }
        }
    }

    public class ItemRighteousGlorySpeed : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemRighteousGlorySpeed",
            BuffTextureName = "3800_Righteous_Glory.dds",
            AutoBuffActivateEffect = new[] { "Global_Item_RighteousGlory_SpeedBuff.troy" },
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, 0.6f);
    }

    public class ItemRighteousGlorySlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemRighteousGlorySlow",
            BuffTextureName = "3800_Righteous_Glory.dds",
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, -0.8f);
    }

    // Drives one ghost of Twin Shadows.
    public class ItemWraithCollar : BuffScript
    {
        private const float Speed = 450f;
        private const float Reach = 100f;
        private readonly float[] effects;
        private Champion? prey;
        private bool returning;
        private float legStart;
        private float lastOrder;

        public ItemWraithCollar(Champion? prey, float[] effects)
        {
            this.prey = prey;
            this.effects = effects;
            returning = prey == null;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemWraithCollar",
            BuffTextureName = "3023_Wraith_Collar.dds",
        };

        public override void OnActivate()
        {
            legStart = GetGameTime();
            SpellEffectCreate(out _, out _, "wraith_trail_green.troy", "wraith_trail_red.troy",
                FOWTeam: attacker.Team, bindObject: owner, targetObject: owner);
        }

        public override void OnUpdateStats()
        {
            IncFlatMovementSpeedMod(owner, Speed - owner.Stats.MoveSpeed.Flat);
        }

        public override void OnUpdateActions()
        {
            if (!returning && (prey!.Stats.IsDead || !prey.GetIsTargetableToTeam(attacker.Team)))
            {
                returning = true;
                legStart = GetGameTime();
            }
            // Each leg lasts at most the hunt duration.
            if (GetGameTime() - legStart >= effects[1])
            {
                owner.SetToRemove();
                return;
            }
            AttackableUnit goal = returning ? attacker : prey!;
            if (Vector2.Distance(owner.Position, goal.Position) <= Reach)
            {
                Arrive(goal);
                return;
            }
            if (ExecutePeriodically(0.25f, ref lastOrder, true))
            {
                // Minions are created with the order to stand still.
                ((ObjAIBase)owner).UpdateMoveOrder(OrderType.MoveTo, false);
                owner.SetWaypoints(new List<Vector2> { owner.Position, goal.Position });
            }
        }

        private void Arrive(AttackableUnit goal)
        {
            owner.SetToRemove();
            if (!returning)
            {
                SpellEffectCreate(out _, out _, "wraith_collar_tar.troy", bindObject: goal, targetObject: goal);
                AddBuff(attacker, goal, new ItemWraithCollarSlow(effects[2]), 1, 1, effects[3],
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, true);
                AddUnitPerceptionBubble(attacker.Team, 100f, goal, effects[3]);
                return;
            }
            if (attacker.Stats.IsDead)
            {
                return;
            }
            for (int i = 0; i < 7; i++)
            {
                var itemSpell = attacker.Spells[(int)SpellSlotType.InventorySlots + i];
                if (itemSpell?.Name == "ItemWraithCollar")
                {
                    itemSpell.SetCooldown(System.Math.Max(0, itemSpell.CurrentCooldown - effects[4]));
                }
            }
        }
    }

    public class ItemWraithCollarSlow : BuffScript
    {
        private readonly float slow;

        public ItemWraithCollarSlow(float slow = 0.4f) => this.slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemWraithCollarSlow",
            BuffTextureName = "3023_Wraith_Collar.dds",
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, -slow);
    }
}
