// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Ryze).
// Numbers come from the 4.20 spell data: Overload.ini, runeprison.ini, spellflux.ini,
// desperatepower.ini. EffectNAmount is 1-based (index 0 is Level0).
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    // Q — Overload. Effect1 + AP * Coefficient + max mana * Effect3%.
    public class Overload : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            float damage = RyzeKit.SpellDamage(spell.Data, rank, owner);
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, attacker);
            RyzeKit.DesperateSplash(owner, attacker, target, damage);
        }
    }

    // W — Rune Prison. Effect1 is the root. Effect2 is the base damage. Effect3 is mana%.
    public class RunePrison : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            AddBuff(attacker, target, new Buffs.RunePrison(), 1, 1, data.Effect1Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.SNARE, 0, true, false, false);
            float damage = data.Effect2Amount[rank]
                + GetFlatMagicDamageMod(owner) * data.Coefficient
                + GetMaxPAR(owner, PrimaryAbilityResourceType.MANA) * data.Effect3Amount[rank] / 100f;
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, attacker);
            RyzeKit.DesperateSplash(owner, attacker, target, damage);
        }
    }

    // E — Spell Flux. Bounces come from ChainMissileParameters and BounceRadius.
    public class SpellFlux : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            ChainMissileParameters = new()
            {
                CanHitCaster = true,
                CanHitEnemies = true,
                CanHitFriends = false,
                CanHitSameTarget = true,
                CanHitSameTargetConsecutively = false,
                MaximumHits = 5,
            },
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == owner || target.Team == owner.Team)
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = owner.Spells.E.Data;
            float shred = -data.Effect2Amount[rank];
            AddBuff(attacker, target, new Buffs.SpellFlux(shred), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
            float damage = RyzeKit.SpellDamage(data, rank, owner);
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, attacker);
            RyzeKit.DesperateSplash(owner, attacker, target, damage);
        }
    }

    // R — Desperate Power. A short self buff: spell vamp (Effect2) and flat move speed (Effect4).
    public class DesperatePower : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float vamp = data.Effect2Amount[rank] / 100f;
            float moveSpeed = data.Effect4Amount[rank];
            AddBuff(owner, owner, new Buffs.DesperatePower(vamp, moveSpeed), 1, 1, data.Effect3Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell1 — Desperate Power attack slot (overrides CBProject fallback).
    public class RyzeDesperatePowerAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            float baseDamage = GetBaseAttackDamage(owner);
            float apRatio = rank == 1 ? 0.3f : (rank == 2 ? 0.4f : 0.5f);
            ApplyDamage(attacker, target, baseDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, apRatio, 0, false, false, attacker);
        }
    }

    // ExtraSpell2 — Spell Flux bounce missile slot.
    public class SpellFluxMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target == owner || target.Team == owner.Team)
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = owner.Spells.E.Data;
            float shred = -data.Effect2Amount[rank];
            AddBuff(attacker, target, new Buffs.SpellFlux(shred), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
            float damage = RyzeKit.SpellDamage(data, rank, owner);
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, attacker);
            RyzeKit.DesperateSplash(owner, attacker, target, damage);
        }
    }

    internal static class RyzeKit
    {
        public static float SpellDamage(SpellData data, int rank, ObjAIBase ryze)
        {
            return data.Effect1Amount[rank]
                + GetFlatMagicDamageMod(ryze) * data.Coefficient
                + GetMaxPAR(ryze, PrimaryAbilityResourceType.MANA) * data.Effect3Amount[rank] / 100f;
        }

        public static void DesperateSplash(ObjAIBase ryze, ObjAIBase caster, AttackableUnit primary, float damage)
        {
            if (GetBuffCountFromCaster(ryze, ryze, nameof(Buffs.DesperatePower)) <= 0)
            {
                return;
            }
            var flags = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
            foreach (var unit in GetUnitsInArea(ryze, primary.Position3D, 300f, flags, default, true))
            {
                if (unit == primary || unit == ryze)
                {
                    continue;
                }
                ApplyDamage(caster, unit, damage * 0.5f, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, caster);
            }
        }

        public static void EnsureOverload(ObjAIBase ryze)
        {
            if (GetSlotSpellLevel(ryze, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) <= 0)
            {
                return;
            }
            if (GetBuffCountFromCaster(ryze, ryze, nameof(Buffs.Overload)) > 0)
            {
                return;
            }
            AddBuff(ryze, ryze, new Buffs.Overload(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class Overload : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase ryze)
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(ryze, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            float cdr = -ryze.Spells.Q.Data.Effect2Amount[rank] / 100f;
            IncPercentCooldownMod(owner, cdr);
        }
    }

    public class RunePrison : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "RunePrison_tar.troy" },
            BuffName = "Rune Prison",
            BuffTextureName = "Ryze_PowerOverwhelming.dds",
            PopupMessage = new[] { "game_floatingtext_Snared" },
        };

        public override void OnActivate()
        {
            SetCanMove(owner, false);
            SetRooted(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetCanMove(owner, false);
            SetRooted(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
            SetRooted(owner, false);
        }
    }

    public class SpellFlux : BuffScript
    {
        private readonly float resistanceMod;

        public SpellFlux(float resistanceMod = 0)
        {
            this.resistanceMod = resistanceMod;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Spell Flux",
            BuffTextureName = "Ryze_LightningFlux.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatSpellBlockMod(owner, resistanceMod);
        }
    }

    public class DesperatePower : BuffScript
    {
        private readonly float vamp;
        private readonly float moveSpeed;

        public DesperatePower(float vamp = 0, float moveSpeed = 0)
        {
            this.vamp = vamp;
            this.moveSpeed = moveSpeed;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "ManaLeach_tar2.troy" },
            BuffName = "DesperatePower",
            BuffTextureName = "Ryze_DesperatePower.dds",
            NonDispellable = true,
        };

        public override void OnUpdateStats()
        {
            IncPercentSpellVampMod(owner, vamp);
            IncFlatMovementSpeedMod(owner, moveSpeed);
        }
    }

    public class ArcaneMastery : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Arcane Mastery",
            BuffTextureName = "Ryze_SpellStrike.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase ryze)
            {
                return;
            }
            float maxMana = GetMaxPAR(ryze, PrimaryAbilityResourceType.MANA);
            int qRank = System.Math.Clamp(GetSlotSpellLevel(ryze, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            int wRank = System.Math.Clamp(GetSlotSpellLevel(ryze, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            int eRank = System.Math.Clamp(GetSlotSpellLevel(ryze, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            SetSpellToolTipVar(maxMana * ryze.Spells.Q.Data.Effect3Amount[qRank] / 100f, 1, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ryze);
            SetSpellToolTipVar(maxMana * ryze.Spells.W.Data.Effect3Amount[wRank] / 100f, 1, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ryze);
            SetSpellToolTipVar(maxMana * ryze.Spells.E.Data.Effect3Amount[eRank] / 100f, 1, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ryze);
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (!spellVars.TriggersSpellCasts || spell.Slot < 0 || spell.Slot > 3)
            {
                return;
            }
            if (owner is not ObjAIBase ryze)
            {
                return;
            }
            for (int slot = 0; slot < 4; slot++)
            {
                if (slot == spell.Slot)
                {
                    continue;
                }
                float cooldown = GetSlotSpellCooldownTime(ryze, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (cooldown > 0f)
                {
                    SetSlotSpellCooldownTimeVer2(System.Math.Max(0f, cooldown - 1f), slot, SpellSlotType.SpellSlots,
                        SpellbookType.SPELLBOOK_CHAMPION, ryze, false);
                }
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptRyze : CharScript
    {
        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.ArcaneMastery(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            Spells.RyzeKit.EnsureOverload(owner);
        }

        public override void OnLevelUpSpell(int slot)
        {
            if (slot == 0)
            {
                Spells.RyzeKit.EnsureOverload(owner);
            }
        }
    }
}
