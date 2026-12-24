using System.Collections.Generic;
using System.Linq;

// Ward-placing item spells that had no server script (trinkets, Sightstone, Explorer's Ward).
// Modeled on SightWard.cs / VisionWard.cs. Buff class names match the client's DATA/Spells/*.lua
// so the client can resolve the buff hash.
namespace Spells
{
    public enum WardKind { Stealth, Vision }

    // Per-player ward limits (patch 4.20): 3 stealth wards (incl. trinket/Sightstone wards) and 1 vision ward.
    // Placing one over the limit destroys that player's oldest ward of the same kind.
    public static class WardTracker
    {
        private record Entry(Minion Ward, WardKind Kind, string LifetimeBuffName);
        private static readonly Dictionary<ObjAIBase, List<Entry>> Placed = new();

        private static int LimitFor(WardKind kind) => kind == WardKind.Vision ? 1 : 3;

        // Kill bounty for any player ward. In 4.20 trinket and Sightstone wards were the same unit as
        // bought Stealth Wards, and Vision Wards granted 30 gold; wards gave no experience.
        public const float WardKillGold = 30f;

        public static void Register(ObjAIBase owner, Minion ward, WardKind kind, string lifetimeBuffName)
        {
            if (owner == null || ward == null)
            {
                return;
            }
            if (!Placed.TryGetValue(owner, out var wards))
            {
                wards = new List<Entry>();
                Placed[owner] = wards;
            }
            ward.IsPlacedWard = true;
            ward.Stats.GoldGivenOnDeath.BaseValue = WardKillGold;
            if (owner is Champion champion)
            {
                champion.ChampionStatistics.WardsPlaced++;
            }

            wards.RemoveAll(e => e.Ward.Stats.IsDead || GetBuffCountFromAll(e.Ward, e.LifetimeBuffName) == 0);
            wards.Add(new Entry(ward, kind, lifetimeBuffName));

            while (wards.Count(e => e.Kind == kind) > LimitFor(kind))
            {
                Entry oldest = wards.First(e => e.Kind == kind);
                wards.Remove(oldest);
                // The lifetime buff's OnDeactivate kills the ward; direct damage would be blocked by its OnPreDamage.
                SpellBuffClear(oldest.Ward, oldest.LifetimeBuffName);
            }
        }
    }

    public abstract class WardPlacementBase : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        protected abstract string WardCharacter { get; }
        protected abstract Buffs.WardLifetimeBase CreateLifetimeBuff();
        protected abstract float GetWardDuration();
        protected virtual WardKind Kind => WardKind.Stealth;

        public override void SelfExecute()
        {
            TeamId teamID = GetTeamID_CS(owner);
            Vector3 targetPos = GetSpellTargetPos(spell);
            float duration = GetWardDuration();
            Minion ward = SpawnMinion(WardCharacter, WardCharacter, "idle.lua", targetPos, teamID, true, true, false, false, false, false, 0, true, false, (Champion)owner);
            AddBuff(attacker, ward, new Buffs.SharedWardBuff(), 1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            Buffs.WardLifetimeBase lifetimeBuff = CreateLifetimeBuff();
            AddBuff(attacker, ward, lifetimeBuff, 1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.INVISIBILITY, 0, true, false, false);
            WardTracker.Register(owner, ward, Kind, lifetimeBuff.Name);
            AddBuff(attacker, ward, new Buffs.ItemPlacementMissile(), 1, 1, 2, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            if (avatarVars.Scout)
            {
                AddBuff(attacker, ward, new Buffs.MasteryScoutBuff(), 1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
            SetSpell(owner, 7, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.ItemPlacementMissile));
            FaceDirection(owner, targetPos);
            SpellCast(owner, default, targetPos, targetPos, 7, SpellSlotType.ExtraSlots, 1, true, true, false, false, false, false);
        }
    }

    // Warding Totem (3340): 60s ward, 120s from champion level 9 (patch 4.3+).
    public class TrinketTotemLvl1 : WardPlacementBase
    {
        protected override string WardCharacter => "YellowTrinket";
        protected override Buffs.WardLifetimeBase CreateLifetimeBuff() => new Buffs.RelicYellowWard();
        protected override float GetWardDuration() => GetLevel(owner) >= 9 ? 120f : 60f;
    }

    // Greater Totem.
    public class TrinketTotemLvl2 : WardPlacementBase
    {
        protected override string WardCharacter => "YellowTrinketUpgrade";
        protected override Buffs.WardLifetimeBase CreateLifetimeBuff() => new Buffs.RelicYellowWard();
        protected override float GetWardDuration() => 120f;
    }

    // Greater Stealth Totem (3361).
    public class TrinketTotemLvl3 : WardPlacementBase
    {
        protected override string WardCharacter => "YellowTrinketUpgrade";
        protected override Buffs.WardLifetimeBase CreateLifetimeBuff() => new Buffs.RelicYellowWard();
        protected override float GetWardDuration() => 180f;
    }

    // Greater Vision Totem (3362): visible vision ward that lasts until destroyed.
    public class TrinketTotemLvl3B : WardPlacementBase
    {
        protected override string WardCharacter => "VisionWard";
        protected override Buffs.WardLifetimeBase CreateLifetimeBuff() => new Buffs.TrinketTotemLvl3B();
        protected override float GetWardDuration() => 25000f; // >= 20000 is treated as infinite
        protected override WardKind Kind => WardKind.Vision;
    }

    // Sightstone (2049) / Ruby Sightstone (2045). Charges are not tracked yet.
    public class ItemGhostWard : WardPlacementBase
    {
        protected override string WardCharacter => "SightWard";
        protected override Buffs.WardLifetimeBase CreateLifetimeBuff() => new Buffs.ItemGhostWard();
        protected override float GetWardDuration() => 180f;

        // Charges are the stacks of Buffs.ItemGhostWardCharge, managed by ItemPassives.ItemID_2049/2045.
        public override bool CanCast()
        {
            return GetBuffCountFromAll(owner, nameof(Buffs.ItemGhostWardCharge)) > 0;
        }

        public override void SelfExecute()
        {
            base.SelfExecute();
            SpellBuffRemoveStacks(owner, owner, nameof(Buffs.ItemGhostWardCharge), 1);
        }
    }

    // Explorer's Ward (2050).
    public class ItemMiniWard : WardPlacementBase
    {
        protected override string WardCharacter => "SightWard";
        protected override Buffs.WardLifetimeBase CreateLifetimeBuff() => new Buffs.ItemMiniWard();
        protected override float GetWardDuration() => 60f;
    }
}
namespace Buffs
{
    // Shared ward behaviour, as in Buffs.SightWard: vision bubble, CC immunity from enemies,
    // 1 damage per enemy basic attack, no healing, dies when the buff ends.
    public abstract class WardLifetimeBase : BuffScript
    {
        protected virtual bool Stealthed => true;
        protected virtual bool RevealsStealth => false;

        Region bubbleID;
        float lastTimeExecuted;

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            if (owner.Team == attacker.Team)
            {
                return true;
            }
            if (scriptName == nameof(Buffs.GlobalWallPush))
            {
                return false;
            }
            return type is not (BuffType.FEAR or BuffType.CHARM or BuffType.SILENCE or BuffType.SLEEP
                or BuffType.SLOW or BuffType.SNARE or BuffType.STUN or BuffType.TAUNT or BuffType.BLIND
                or BuffType.SUPPRESSION or BuffType.COMBAT_DEHANCER);
        }

        public override void OnActivate()
        {
            TeamId casterID = GetTeamID_CS(attacker);
            float duration = Buff.Duration;
            bubbleID = AddUnitPerceptionBubble(casterID, 1100, owner, duration, default, default, RevealsStealth);
            bubbleID.RequiresLineOfSight = true;
            SetForceRenderParticles(owner, true);

            // The ward's shield bar counts down its remaining lifetime, one point per second.
            if (!Buff.IsInfiniteDuration)
            {
                float maxPAR = GetMaxPAR(owner, PrimaryAbilityResourceType.Shield);
                IncFlatPARPoolMod(owner, duration - maxPAR, PrimaryAbilityResourceType.Shield);
                IncPAR(owner, duration, PrimaryAbilityResourceType.Shield);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            RemovePerceptionBubble(bubbleID);
            // Only when the buff itself ends the ward (timer, ward limit), not when it was already destroyed.
            if (!owner.Stats.IsDead)
            {
                ApplyDamage((ObjAIBase)owner, owner, 600, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 1, 1, false, false, attacker);
            }
        }

        public override void OnUpdateActions()
        {
            if (Stealthed && lifeTime >= 2)
            {
                AddBuff((ObjAIBase)owner, owner, new Buffs.Stealth(), 1, 1, 600, BuffAddType.RENEW_EXISTING, BuffType.INVISIBILITY, 0, true, false, true);
            }
            if (!Buff.IsInfiniteDuration && ExecutePeriodically(1, ref lastTimeExecuted, false))
            {
                IncPAR(owner, -1, PrimaryAbilityResourceType.Shield);
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            // Any hit counts, even below 1 damage: a fraction would leave the ward alive showing 0 health.
            if (damageAmount > 0 && attacker is not BaseTurret)
            {
                damageAmount = damageSource != DamageSource.DAMAGE_SOURCE_ATTACK ? 0 : 1;
            }
        }

        public override float OnHeal(float health)
        {
            return 0;
        }
    }

    public class RelicYellowWard : WardLifetimeBase
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Ward_Wriggles_Idle.troy", "Global_Trinket_Yellow.troy", },
            BuffName = "RelicYellowWard",
            BuffTextureName = "RelicYellowWard.dds",
        };
    }

    public class TrinketTotemLvl3B : WardLifetimeBase
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Ward_Vision_Idle.troy", },
            BuffName = "Magical Sight Ward",
            BuffTextureName = "096_Eye_of_the_Observer.dds",
        };
        protected override bool Stealthed => false;
        protected override bool RevealsStealth => true;
    }

    public class ItemGhostWard : WardLifetimeBase
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Ward_Sight_Idle.troy", },
            BuffName = "ItemGhostWard",
            BuffTextureName = "2049_Sightstone.dds",
        };
    }

    public class ItemMiniWard : WardLifetimeBase
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Ward_Sight_Idle.troy", },
            BuffName = "ItemMiniWard",
            BuffTextureName = "2050_Explorer_Ward.dds",
        };
    }

    // Sightstone charge counter. Stacks are added/refilled by ItemPassives.ItemID_2049/2045
    // and consumed by Spells.ItemGhostWard.
    public class ItemGhostWardCharge : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ItemGhostWardCharge",
            BuffTextureName = "2049_Sightstone.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }
}
