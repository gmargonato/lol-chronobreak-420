using System;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

// 4.20 trinkets. Ward placing is in CBProject-Converted (WardPlacement.cs); the items only fix its cooldown rules
// and switch to the level 9 spell. Sweeping and scrying trinkets are implemented here.
namespace ItemPassives
{
    public abstract class TrinketItem : ItemScript
    {
        // The engine does not give trinket scripts their item id, so the slot is fixed.
        private const int TrinketSlot = (int)SpellSlotType.InventorySlots + 6;

        public override void OnActivate()
        {
            Prepare(owner.Spells[TrinketSlot]);
        }

        // Cooldown reduction does not work on trinkets.
        private static void Prepare(Chronobreak.GameServer.GameObjects.SpellNS.Spell spell)
        {
            spell.Script.MetaData.CooldownIsAffectedByCDR = false;
        }

        protected void SwapSpell(string name)
        {
            var old = owner.Spells[TrinketSlot];
            if (old.SpellName == name)
            {
                return;
            }
            float cooldown = old.CurrentCooldown;
            var spell = owner.SetSpell(name, TrinketSlot, true);
            Prepare(spell);
            if (cooldown > 0)
            {
                spell.SetCooldown(cooldown);
            }
        }
    }

    public abstract class LevelNineTrinket : TrinketItem
    {
        protected abstract string LevelNineSpell { get; }
        float lastTimeExecuted;

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(0.5f, ref lastTimeExecuted, true) && GetLevel(owner) >= 9)
            {
                SwapSpell(LevelNineSpell);
            }
        }
    }

    // Warding Totem
    public class ItemID_3340 : TrinketItem
    {
    }

    // Sweeping Lens
    public class ItemID_3341 : LevelNineTrinket
    {
        protected override string LevelNineSpell => nameof(Spells.TrinketSweeperLvl2);
    }

    // Scrying Orb
    public class ItemID_3342 : LevelNineTrinket
    {
        protected override string LevelNineSpell => nameof(Spells.TrinketOrbLvl2);
    }

    // Odin revive trinket
    public class ItemID_3345 : ItemScript
    {
    }

    // Greater Stealth Totem
    public class ItemID_3361 : TrinketItem
    {
    }

    // Greater Vision Totem
    public class ItemID_3362 : TrinketItem
    {
        public override void OnActivate()
        {
            base.OnActivate();
            // The spell's data says 120 seconds, the item 180.
            Array.Fill(owner.Spells[(int)SpellSlotType.InventorySlots + 6].Data.Cooldown, 180f);
        }
    }

    // Farsight Orb
    public class ItemID_3363 : TrinketItem
    {
    }

    // Oracle's Lens
    public class ItemID_3364 : TrinketItem
    {
    }
}

namespace Spells
{
    public abstract class TrinketSweeperBase : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CooldownIsAffectedByCDR = false,
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            NotSingleTargetSpell = true,
        };
        protected abstract float Radius { get; }
        protected virtual float Duration => 6f;
        protected virtual string Particle => "Global_Trinket_Spotter.troy";

        public override void SelfExecute()
        {
            Vector3 position = GetSpellTargetPos(spell);
            SpellEffectCreate(out _, out _, Particle, "", owner.Team, Radius, pos: position, targetPos: position);
            AddBuff(owner, owner, new Buffs.TrinketSweeperArea(position, Radius), 1, 1, Duration, BuffAddType.REPLACE_EXISTING,
                BuffType.INTERNAL, 0, true, false, false);
        }
    }

    public class TrinketSweeperLvl1 : TrinketSweeperBase
    {
        protected override float Radius => 450f;
    }

    // Sweeping Lens from level 9.
    public class TrinketSweeperLvl2 : TrinketSweeperBase
    {
        protected override float Radius => 675f;
        public override float AdjustCooldown() => 60f;
    }

    // Oracle's Lens: also detects invisible units around the champion for 10 seconds.
    public class TrinketSweeperLvl3 : TrinketSweeperBase
    {
        protected override float Radius => 600f;
        protected override string Particle => "Global_Trinket_GreaterSpotter.troy";

        public override void SelfExecute()
        {
            base.SelfExecute();
            AddUnitPerceptionBubble(owner.Team, 600, owner, 10, default, default, true);
        }
    }

    // Bonetooth Necklace sweeper, and its upgrade.
    public class RelicMinorSpotter : TrinketSweeperBase
    {
        protected override float Radius => 450f;
        protected override float Duration => 4f;
        public override float AdjustCooldown() => 90f;
    }

    public class RelicSpotter : TrinketSweeperBase
    {
        protected override float Radius => 600f;
        public override float AdjustCooldown() => 60f;
    }

    public abstract class TrinketOrbBase : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            CooldownIsAffectedByCDR = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            // The cast range of each level is in the spell's data.
            Vector3 position = GetSpellTargetPos(spell);
            AddPosPerceptionBubble(owner.Team, 1200, position, 2, default, false);
            SpellEffectCreate(out _, out _, "Global_Trinket_ItemMiniClairvoyance.troy", "", owner.Team, 1200, pos: position, targetPos: position);
            AddBuff(owner, owner, new Buffs.TrinketOrbSight(position), 1, 1, 2, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    public class TrinketOrbLvl1 : TrinketOrbBase
    {
    }

    public class TrinketOrbLvl2 : TrinketOrbBase
    {
    }

    public class TrinketOrbLvl3 : TrinketOrbBase
    {
    }
}

namespace Buffs
{
    // Reveals the enemy wards and traps inside the swept circle, and nothing else.
    public class TrinketSweeperArea : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            PersistsThroughDeath = true,
        };
        private readonly Vector3 position;
        private readonly float radius;
        float lastTimeExecuted;

        public TrinketSweeperArea(Vector3 position = default, float radius = 0)
        {
            this.position = position;
            this.radius = radius;
        }

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.25f, ref lastTimeExecuted, true))
            {
                return;
            }
            foreach (AttackableUnit unit in GetUnitsInArea(attacker, position, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectMinions | SpellDataFlags.AffectWards | SpellDataFlags.AffectUntargetable))
            {
                if (unit is Minion and not (LaneMinion or NeutralMinion or Pet))
                {
                    AddUnitPerceptionBubble(attacker.Team, 50, unit, 0.3f, default, unit, true);
                    if (unit is Minion { IsWard: true } ward)
                    {
                        AddBuff(ward, ward, new TrinketSweeperDisable(), 1, 1, 0.6f, BuffAddType.RENEW_EXISTING, BuffType.INTERNAL);
                    }
                }
            }
        }
    }

    /// <summary>A swept ward gives no vision. Traps are only revealed: what arms them is up to each champion's script.</summary>
    public class TrinketSweeperDisable : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new();

        public override void OnUpdateStats() =>
            owner.Stats.PerceptionRange.IncFlatBonus(-owner.Stats.PerceptionRange.Total);
    }

    // Enemy champions found by a scrying orb stay revealed for 5 seconds.
    public class TrinketOrbSight : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            PersistsThroughDeath = true,
        };
        private readonly Vector3 position;
        private readonly HashSet<uint> found = new();
        float lastTimeExecuted;

        public TrinketOrbSight(Vector3 position = default)
        {
            this.position = position;
        }

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.25f, ref lastTimeExecuted, true))
            {
                return;
            }
            foreach (AttackableUnit unit in GetUnitsInArea(attacker, position, 1200, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes))
            {
                if (found.Add(unit.NetId))
                {
                    AddUnitPerceptionBubble(attacker.Team, 100, unit, 5, default, unit, false);
                }
            }
        }
    }
}
