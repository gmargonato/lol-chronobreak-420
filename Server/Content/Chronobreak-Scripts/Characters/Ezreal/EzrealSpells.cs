// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba.
// Numbers come from the 4.20 spell data on the parent spell, not the vestigial missile ini.
// EffectNAmount is 1-based (index 0 is Level0).
using System;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    static class EzrealKit
    {
        public static void Stack(ObjAIBase owner)
        {
            AddBuff(owner, owner, new Buffs.EzrealRisingSpellForce(), 5, 1, 6f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public static Vector3 Clamp(ObjAIBase owner, Vector3 end, float max)
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 delta = end - start;
            delta.Y = 0;
            if (delta.Length() > max && delta.Length() > 1f)
            {
                end = start + Vector3.Normalize(delta) * max;
            }
            end.Y = start.Y;
            return end;
        }
    }

    // Passive slot. Stacks are granted by the spells.
    public class EzrealRisingSpellForceBuff : SpellScript
    {
    }

    // Q — Mystic Shot. ExtraSpell1 (slot 0) is the line missile.
    public class EzrealMysticShot : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units, Delay: 0.25f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 end = EzrealKit.Clamp(owner, GetCastSpellTargetPos(spell), 1150f);
            FaceDirection(owner, end);
            SpellCast(owner, default, end, end, 0, SpellSlotType.ExtraSlots, level, true, false, false, false, false, false, default);
        }
    }

    public class EzrealMysticShotMissile : SpellScript
    {
        bool reduced;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // Broken by hand below: a broken shield does not stop attack damage by itself.
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void SelfExecute() => reduced = false;

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            // Skillshots fly past wards.
            if (ApiFunctionManager.IsWard(target))
            {
                return;
            }
            var data = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetTotalAttackDamage(owner) * data.Coefficient + GetFlatMagicDamageMod(owner) * data.Coefficient2;
            BreakSpellShields(target);
            // A spell shield refuses this marker.
            if (HasBuff(target, "SpellShieldMarker"))
            {
                ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, true, attacker);
            }
            if (!reduced)
            {
                reduced = true;
                for (int slot = 0; slot < 4; slot++)
                {
                    float cooldown = GetSlotSpellCooldownTime(owner, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                    if (cooldown > 0f)
                    {
                        SetSlotSpellCooldownTimeVer2(Math.Max(0f, cooldown - 1f), slot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
                    }
                }
                EzrealKit.Stack(owner);
            }
            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // ExtraSpell4 — Pulsefire Mystic Shot missile (ported locally so no CBProject-Converted fallback remains).
    public class EzrealMysticShotPulseMissile : EzrealMysticShotMissile
    {
    }

    // W — Essence Flux. ExtraSpell3 is slot 2. Allied champions gain attack speed; enemy champions are damaged.
    public class EzrealEssenceFlux : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        // Bots: the missile's own wind-up.
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Delay: 0.25f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 end = EzrealKit.Clamp(owner, GetCastSpellTargetPos(spell), 1000f);
            FaceDirection(owner, end);
            SpellCast(owner, default, end, end, 2, SpellSlotType.ExtraSlots, level, true, false, false, false, false, false, default);
        }
    }

    public class EzrealEssenceFluxMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target is not Champion)
            {
                return;
            }
            var data = owner.Spells.W.Data;
            int rank = Math.Clamp(owner.Spells.W.Level, 1, 5);
            float attackSpeed = data.Effect2Amount[rank] / 100f;
            if (target.Team == owner.Team)
            {
                AddBuff(owner, target, new Buffs.EzrealEssenceFlux(attackSpeed), 1, 1, 5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            else
            {
                float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
                ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            }
            EzrealKit.Stack(owner);
        }
    }

    // E — Arcane Shift. Blink, then ExtraSpell2 (slot 1) at the nearest visible enemy.
    public class EzrealArcaneShift : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 destination = EzrealKit.Clamp(owner, GetCastSpellTargetPos(spell), 475f);
            SpellEffectCreate(out _, out _, "Ezreal_arcaneshift_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, default, false, default, default, owner.Position3D, default, default, owner.Position3D, true);
            TeleportToPosition(owner, destination);
            SpellEffectCreate(out _, out _, "Ezreal_arcaneshift_flash.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, default, false, owner, default, default, owner, default, default, true);
            AttackableUnit nearest = null;
            float best = 750f;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 750f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                if (unit.Stats.IsDead || !unit.IsVisibleByTeam(owner.Team) || ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                float distance = DistanceBetweenObjectAndPoint(unit, owner.Position3D);
                if (distance <= best)
                {
                    best = distance;
                    nearest = unit;
                }
            }
            if (nearest != null)
            {
                SpellCast(owner, nearest, nearest.Position3D, nearest.Position3D, 1, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
            }
        }
    }

    public class EzrealArcaneShiftMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            var data = owner.Spells.E.Data;
            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            EzrealKit.Stack(owner);
            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // R — Trueshot Barrage. CastType 3, so this class is the missile.
    public class EzrealTrueshotBarrage : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        int hits;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute() => hits = 0;

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (ApiFunctionManager.IsWard(target))
            {
                return;
            }
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float falloff = 1f - 0.1f * Math.Min(hits, 7);
            hits++;
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            // The ini coefficient 0.9 is the AP ratio. Bonus AD stays at 1.0.
            float damage = (data.Effect1Amount[rank] + bonusAd + GetFlatMagicDamageMod(owner) * data.Coefficient) * falloff;
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
            EzrealKit.Stack(owner);
        }
    }
}

namespace Buffs
{
    public class EzrealRisingSpellForce : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EzrealRisingSpellForce",
            BuffTextureName = "Ezreal_RisingSpellForce.dds",
        };

        public override void OnActivate()
        {
            int count = Math.Max(1, GetBuffCountFromAll(owner, nameof(EzrealRisingSpellForce)));
            SetBuffToolTipVar(1, count * 10f);
        }

        // Runs once for every stack, so each adds only its own share.
        public override void OnUpdateStats()
        {
            int count = Math.Max(1, GetBuffCountFromAll(owner, nameof(EzrealRisingSpellForce)));
            IncPercentAttackSpeedMod(owner, 0.1f);
            SetBuffToolTipVar(1, count * 10f);
        }
    }

    public class EzrealEssenceFlux : BuffScript
    {
        readonly float attackSpeed;

        public EzrealEssenceFlux(float attackSpeed = 0)
        {
            this.attackSpeed = attackSpeed;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EzrealEssenceFluxBuff",
            BuffTextureName = "Ezreal_EssenceFlux.dds",
        };

        public override void OnUpdateStats() => IncPercentAttackSpeedMod(owner, attackSpeed);
    }

}

namespace CharScripts
{
    public class CharScriptEzreal : CharScript
    {
        public override string? BotCombatStyle => "Marksman";
        public override int[]? BotOffenseOrder => [0, 1, 3]; // Q -> W -> R; E (Arcane Shift) omitted from offense
        public override int[]? BotSkillOrder => [0, 2, 1];
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }
    }
}
