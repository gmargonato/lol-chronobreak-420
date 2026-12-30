// Sivir W - Ricochet (4.20).
// Fixes vs. the CBProject-Converted baseline (Spells/Ricochet.cs, Spells/RicochetAttack.cs):
//  - Buffs.Ricochet requested "SivirRicochetBuff.troy", which doesn't exist in
//    ContentCache.json; the real 4.20 particle is "Sivir_Base_W_Buff.troy".
//  - RicochetAttack's per-level damage table {20,35,50,65,80} was actually copy-pasted from
//    the orphaned/unused SivirWMarker.ini (not referenced by any spell/extraspell slot on
//    Sivir.ini) instead of the real W spell, SivirW.ini. The live data (Effect3Level =
//    50/55/60/65/70, matching the tooltip's "@Effect3Amount@% of total Attack Damage" for
//    bounced hits) is used instead.
using System.Collections.Generic;
using System.Linq;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using Chronobreak.GameServer.API;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    public class SivirW : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            // Effect4 = 3 empowered attacks (SivirW.ini, 1-indexed).
            int attacks = (int)spell.Data.Effect4Amount[rank];
            if (attacks <= 0) attacks = 3;

            // Put the spell on cooldown once all empowered attacks are consumed (or window expires).
            SetSlotSpellCooldownTimeVer2(0, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            float fullCooldown = spell.GetCooldown(rank); // CDR already applied
            AddBuff(owner, owner, new Buffs.Ricochet(fullCooldown), attacks, attacks, 6f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    /// <summary>
    /// The bounces of one empowered attack. Each is its own missile, from the unit just hit to the next one: the
    /// engine's chain missile starts every bounce higher than the last, until it falls from the sky, and also
    /// bounces to turrets.
    /// </summary>
    internal static class SivirRicochet
    {
        private const int MaxHits = 6;

        private sealed record Bounce(AttackableUnit Target, HashSet<AttackableUnit> Hit, float Launched);

        private static readonly Dictionary<uint, List<Bounce>> InFlight = new();

        /// <summary>The bounce that has just reached this unit.</summary>
        public static HashSet<AttackableUnit> Land(ObjAIBase sivir, AttackableUnit target)
        {
            if (!InFlight.TryGetValue(sivir.NetId, out var bounces))
            {
                return null;
            }
            bounces.RemoveAll(b => GetGameTime() - b.Launched > 5f); // its target was gone before it arrived
            var bounce = bounces.Find(b => b.Target == target);
            bounces.Remove(bounce);
            return bounce?.Hit;
        }

        public static void Next(ObjAIBase sivir, AttackableUnit from, HashSet<AttackableUnit> hit)
        {
            hit.Add(from);
            if (hit.Count >= MaxHits)
            {
                return;
            }
            var next = GetUnitsInArea(sivir, from.Position3D, sivir.Spells.W.Data.BounceRadius,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true)
                .Where(unit => !hit.Contains(unit) && ApiFunctionManager.IsValidEnemyTarget(sivir, unit))
                .MinBy(unit => DistanceBetweenObjects(from, unit));
            if (next == null)
            {
                return;
            }
            if (!InFlight.TryGetValue(sivir.NetId, out var bounces))
            {
                InFlight[sivir.NetId] = bounces = new();
            }
            bounces.Add(new Bounce(next, hit, GetGameTime()));
            int rank = System.Math.Clamp(sivir.Spells.W.Level, 1, 5);
            SpellCast(sivir, next, next.Position3D, next.Position3D, 2, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, true, from.Position3D);
        }
    }

    // ExtraSpell1: the empowered attack itself.
    public class SivirWAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        // The blade leaves her hand: a cancelled wind-up costs no stack. Here and not on the Ricochet buff,
        // where every stack would listen and spend one each.
        public override void SelfExecute()
        {
            SpellBuffRemoveStacks(owner, owner, nameof(Buffs.Ricochet), 1);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            // A normal basic attack (ApplyAttackDamage=0 in the ini means the engine won't apply it, so the script must).
            ApplyDamage(attacker, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
            SivirRicochet.Next(owner, target, new());
        }
    }

    // ExtraSpell3: one bounce.
    public class SivirWAttackBounce : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            var hit = SivirRicochet.Land(owner, target);
            if (hit == null)
            {
                return;
            }
            // SivirW.ini Effect3Level1-5 = 50/55/60/65/70% of total AD (1-indexed).
            int rank = System.Math.Clamp(level, 1, 5);
            float percent = owner.Spells.W.Data.Effect3Amount[rank] / 100f;
            ApplyDamage(attacker, target, GetTotalAttackDamage(owner) * percent, DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, attacker);
            SivirRicochet.Next(owner, target, hit);
        }
    }
}

namespace Buffs
{
    public class Ricochet : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "weapon", "" },
            // Was "SivirRicochetBuff.troy" (doesn't exist); real 4.20 particle below.
            AutoBuffActivateEffect = new[] { "Sivir_Base_W_Buff.troy", "" },
            BuffName = "Ricochet",
            BuffTextureName = "Sivir_Ricochet.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private readonly float spellCooldown;

        public Ricochet(float spellCooldown = default)
        {
            this.spellCooldown = spellCooldown;
        }

        public override void OnActivate()
        {
            int wLevel = GetSlotSpellLevel((ObjAIBase)owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, wLevel, false);
            SealSpellSlot(1, SpellSlotType.SpellSlots, (ObjAIBase)owner, true, SpellbookType.SPELLBOOK_CHAMPION);
            CancelAutoAttack(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            // Each stack is its own instance: only the last one to go ends Ricochet.
            if (GetBuffCountFromCaster(owner, owner, nameof(Ricochet)) > 1) // this one still counts
            {
                return;
            }
            SetSlotSpellCooldownTimeVer2(spellCooldown, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, (ObjAIBase)owner, false);
            RemoveOverrideAutoAttack(owner, false);
            SealSpellSlot(1, SpellSlotType.SpellSlots, (ObjAIBase)owner, false, SpellbookType.SPELLBOOK_CHAMPION);
        }
    }
}
