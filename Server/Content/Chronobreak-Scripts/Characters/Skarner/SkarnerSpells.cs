// Patch 4.20 Skarner (4.10 rework): Crystallizing Sting passive (Crystal Venom 3-stack stun),
// Crystal Slash Q (Crystal Energy stacks + AA CDR), Crystalline Exoskeleton W (shield + ramping MS),
// Fracture E (line slow + Venom stack), Impale R (suppression drag + Venom stack detonation) + ExtraSpells.
// Numbers verified from 4.20 Skarner .ini spell data and fontconfig_en_US.txt.
using System;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    static class SkarnerKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static void Fx(ObjAIBase caster, string fx, AttackableUnit target) =>
            SpellEffectCreate(out _, out _, fx, default, bindObject: target, caster: caster);

        public static void ApplyCrystalVenom(ObjAIBase skarner, AttackableUnit target)
        {
            if (target == null || target.Stats.IsDead || ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            if (GetBuffCountFromCaster(target, skarner, nameof(Buffs.SkarnerPassiveCooldown)) > 0)
            {
                return;
            }
            AddBuff(skarner, target, new Buffs.SkarnerPassiveBuff(), 3, 1, 5f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }

        public static void DetonateCrystalVenomStun(ObjAIBase skarner, AttackableUnit target)
        {
            if (target == null || target.Stats.IsDead)
            {
                return;
            }
            if (GetBuffCountFromCaster(target, skarner, nameof(Buffs.SkarnerPassiveBuff)) < 3)
            {
                return;
            }
            SpellBuffRemoveStacks(target, skarner, nameof(Buffs.SkarnerPassiveBuff), 0);

            int lvl = GetLevel(skarner);
            // Patch 4.10/4.20: 20-105 magic damage (15 + 5 * level) and 0.5 / 0.75 / 1.0s stun at levels 1 / 6 / 11
            float bonusDmg = 15f + 5f * lvl;
            float stunDuration = lvl >= 11 ? 1.0f : lvl >= 6 ? 0.75f : 0.5f;

            ApplyDamage(skarner, target, bonusDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, skarner);
            ApplyStun(skarner, target, stunDuration);
            AddBuff(skarner, target, new Buffs.SkarnerPassiveStun(), 1, 1, stunDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
            AddBuff(skarner, target, new Buffs.SkarnerPassiveCooldown(), 1, 1, 6f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            Fx(skarner, "Skarner_Base_Passive_Impact.troy", target);
        }
    }

    // Q — Crystal Slash. AoE physical (+ bonus magic when charged), stacks Crystal Energy (AS + MS) up to 3, applies Venom.
    public class SkarnerVirulentSlash : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;

            bool charged = GetBuffCountFromCaster(owner, owner, nameof(Buffs.SkarnerVirulentSlash)) > 0;
            // Physical: 18/28/38/48/58 (+0.4 bonus AD)
            float physDmg = (data.Effect1Amount[rank] > 0f ? data.Effect1Amount[rank] : (8f + 10f * rank))
                + GetFlatPhysicalDamageMod(owner) * 0.4f;
            // Bonus magic when charged: 18/28/38/48/58 (+0.2 AP)
            float magicDmg = (data.Effect5Amount[rank] > 0f ? data.Effect5Amount[rank] : (8f + 10f * rank))
                + GetFlatMagicDamageMod(owner) * 0.2f;

            SkarnerKit.Fx(owner, charged ? "Skarner_Base_Q_Mini_Nova_02.troy" : "Skarner_Base_Q_Mini_Nova.troy", owner);

            bool hitAny = false;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, GetUnitPosition(owner), 350f, SkarnerKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || ApiFunctionManager.IsStructure(unit) || ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                hitAny = true;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, physDmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                if (charged)
                {
                    ApplyDamage(owner, unit, magicDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                }
                SkarnerKit.Fx(owner, "Skarner_Base_Q_tar.troy", unit);
                SkarnerKit.ApplyCrystalVenom(owner, unit);
            }

            if (hitAny)
            {
                float asPerStack = (data.Effect8Amount[rank] > 0f ? data.Effect8Amount[rank] : (6f + 2f * rank)) / 100f;
                float msPerStack = (data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : (1f + 1f * rank)) / 100f;
                AddBuff(owner, owner, new Buffs.SkarnerVirulentSlash(asPerStack, msPerStack), 3, 1, 5f,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    // W — Crystalline Exoskeleton. Grants shield (6s) and ramping Movement Speed (over 3s) while shield persists.
    public class SkarnerExoskeleton : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseShield = data.Effect1Amount[rank] > 0f ? data.Effect1Amount[rank] : (25f + 55f * rank);
            float shieldAmt = baseShield + GetFlatMagicDamageMod(owner) * 0.8f;
            float maxMs = (data.Effect5Amount[rank] > 0f ? data.Effect5Amount[rank] : (12f + 4f * rank)) / 100f;
            float duration = data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : 6f;

            AddBuff(owner, owner, new Buffs.SkarnerExoskeleton(shieldAmt, maxMs), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // E — Fracture. Fires piercing line missile (ExtraSpell1 SkarnerFractureMissile).
    public class SkarnerFracture : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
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
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            Vector3 dir = delta.LengthSquared() > 1f ? Vector3.Normalize(delta) : owner.Direction;
            Vector3 end = start + dir * 980f;
            end.Y = start.Y;

            FaceDirection(owner, end);
            SkarnerKit.Fx(owner, "Skarner_Base_E_cas.troy", owner);
            // ExtraSpell1 = SkarnerFractureMissile (slot index 0)
            SpellCast(owner, default, end, end, 0, SpellSlotType.ExtraSlots, level, true, false, false, false, false, false, default);
        }
    }

    // ExtraSpell1 — Fracture piercing line missile: magic dmg + 45-65% slow for 2.5s + Crystal Venom stack.
    public class SkarnerFractureMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead || ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            var eData = owner.Spells.E.Data;
            float baseDmg = eData.Effect1Amount[rank] > 0f ? eData.Effect1Amount[rank] : (20f + 20f * rank);
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * 0.4f;
            float slowAmt = -(eData.Effect8Amount[rank] > 0f ? eData.Effect8Amount[rank] : (40f + 5f * rank)) / 100f;
            float slowDur = eData.Effect7Amount[rank] > 0f ? eData.Effect7Amount[rank] : 2.5f;

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            SkarnerKit.Fx(owner, "Skarner_Base_E_tar.troy", target);
            AddBuff(owner, target, new Buffs.SkarnerFractureSlow(slowAmt), 1, 1, slowDur,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            SkarnerKit.ApplyCrystalVenom(owner, target);
        }
    }

    // R — Impale. Suppresses and drags enemy champion for 1.75s, deals damage at start & end, consumes Crystal Venom stacks for bonus magic dmg.
    public class SkarnerImpale : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target is not Champion || target.Stats.IsDead)
            {
                return;
            }
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float duration = data.Effect1Amount[rank] > 0f ? data.Effect1Amount[rank] : 1.75f;
            float baseDmg = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : (50f + 50f * rank);
            float perStackDmg = data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : (25f + 25f * rank);
            float halfDmg = baseDmg + GetFlatMagicDamageMod(owner) * 0.5f;
            BreakSpellShields(target);

            int venomStacks = GetBuffCountFromCaster(target, owner, nameof(Buffs.SkarnerPassiveBuff));
            float bonusStackDmg = 0f;
            if (venomStacks > 0)
            {
                bonusStackDmg = venomStacks * perStackDmg;
                SpellBuffRemoveStacks(target, owner, nameof(Buffs.SkarnerPassiveBuff), 0);
            }

            SkarnerKit.Fx(owner, "Skarner_Base_R_cas_01.troy", owner);
            SkarnerKit.Fx(owner, "Skarner_Base_R_tar_01.troy", target);
            ApplyDamage(owner, target, halfDmg + bonusStackDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);

            AddBuff(owner, target, new Buffs.SkarnerImpale(halfDmg), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.SUPPRESSION, 0, true, false, false);
            // Skarner only holds back his attacks while he really drags someone.
            if (GetBuffCountFromCaster(target, owner, nameof(Buffs.SkarnerImpale)) > 0)
            {
                AddBuff(owner, owner, new Buffs.SkarnerImpaleBuff(), 1, 1, duration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    // ExtraSpell2 — SkarnerPassiveAttack (tail sting consuming 3 Crystal Venom stacks).
    public class SkarnerPassiveAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead)
            {
                return;
            }
            ApplyDamage(owner, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, owner);
            // The hit itself sets off the venom (OnHitUnit), so a dodged sting does nothing.
            RemoveOverrideAutoAttack(owner, false);
        }
    }

    // ExtraSpell3 & ExtraSpell4 — Turret attack animation stubs
    public class SkarnerTurretAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class SkarnerTurretAttack2 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }
}

namespace Buffs
{
    public class SkarnerPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SkarnerPassive",
            BuffTextureName = "Skarner_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class SkarnerPassiveBuff : BuffScript
    {
        // Each stack is a buff of its own: it shows the mark for its count until a newer stack replaces it.
        int shownStacks;
        EffectEmitter mark;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SkarnerPassiveBuff",
            BuffTextureName = "Skarner_Passive.dds",
        };

        public override void OnActivate()
        {
            shownStacks = GetBuffCountFromCaster(owner, attacker, nameof(SkarnerPassiveBuff));
            string fx = shownStacks >= 3 ? "Skarner_Base_Passive_Stack_3.troy"
                : shownStacks == 2 ? "Skarner_Base_Passive_Stack_2.troy"
                : "Skarner_Base_Passive_Stack_1.troy";
            SpellEffectCreate(out mark, out _, fx, default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, attacker, false, owner, default, default,
                owner, default, default, false, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            if (mark != null && GetBuffCountFromCaster(owner, attacker, nameof(SkarnerPassiveBuff)) > shownStacks)
            {
                SpellEffectRemove(mark);
                mark = null;
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (mark != null)
            {
                SpellEffectRemove(mark);
            }
        }
    }

    public class SkarnerPassiveStun : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SkarnerPassiveStun",
            BuffTextureName = "Skarner_Passive.dds",
            PopupMessage = new[] { "game_floatingtext_Stunned" },
        };
    }

    public class SkarnerPassiveCooldown : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SkarnerPassiveCooldown",
            BuffTextureName = "Skarner_Passive.dds",
        };
    }

    public class SkarnerVirulentSlash : BuffScript
    {
        readonly float asPerStack;
        readonly float msPerStack;

        public SkarnerVirulentSlash(float asPerStack = 0.08f, float msPerStack = 0.02f)
        {
            this.asPerStack = asPerStack;
            this.msPerStack = msPerStack;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Skarner_Base_Q_Buf.troy" },
            BuffName = "SkarnerVirulentSlash",
            BuffTextureName = "Skarner_Q.dds",
        };

        public override void OnUpdateStats()
        {
            // Runs once for every stack, so each adds one stack's bonus.
            IncPercentAttackSpeedMod(owner, asPerStack);
            IncPercentMovementSpeedMod(owner, msPerStack);
        }
    }

    public class SkarnerExoskeleton : BuffScript
    {
        readonly float shieldAmount;
        readonly float maxMs;
        Shield shield;
        float startTime;

        public SkarnerExoskeleton(float shieldAmount = 80f, float maxMs = 0.16f)
        {
            this.shieldAmount = shieldAmount;
            this.maxMs = maxMs;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Skarner_Base_W_body.troy" },
            BuffName = "SkarnerExoskeleton",
            BuffTextureName = "Skarner_W.dds",
        };

        public override void OnActivate()
        {
            startTime = GetTime();
            shield = AddShield((ObjAIBase)owner, owner, shieldAmount, true, true);
        }

        public override void OnUpdateStats()
        {
            // Ramps up over 3 seconds to full MS bonus while shield persists.
            float ramp = Math.Clamp((GetTime() - startTime) / 3f, 0.25f, 1f);
            IncPercentMovementSpeedMod(owner, maxMs * ramp);
        }

        public override void OnUpdateActions()
        {
            if (shield != null && shield.Amount <= 0f)
            {
                Spells.SkarnerKit.Fx((ObjAIBase)owner, "Skarner_Base_W_shatter.troy", owner);
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (shield != null)
            {
                RemoveShield(owner, shield);
            }
        }
    }

    public class SkarnerFractureSlow : BuffScript
    {
        readonly float slow;

        public SkarnerFractureSlow(float slow = -0.45f)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SkarnerFractureSlow",
            BuffTextureName = "Skarner_E.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }

    public class SkarnerImpaleBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SkarnerImpaleBuff",
            BuffTextureName = "Skarner_R.dds",
        };

        public override void OnActivate() => SetCanAttack(owner, false);
        public override void OnDeactivate(bool expired) => SetCanAttack(owner, true);
    }

    public class SkarnerImpale : BuffScript
    {
        readonly float endDamage;
        readonly System.Collections.Generic.List<EffectEmitter> held = new();

        public SkarnerImpale(float endDamage = 100f)
        {
            this.endDamage = endDamage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SkarnerImpale",
            BuffTextureName = "Skarner_R.dds",
            PopupMessage = new[] { "game_floatingtext_Suppressed" },
        };

        public override void OnActivate()
        {
            SetSuppressed(owner, true);
            SetCanAttack(owner, false);
            SetCanMove(owner, false);
            SetCanCast(owner, false);
            // The crystal shell over the victim, and the tail that holds it.
            Hold("Skarner_Base_R_tar_04.troy", owner, "spine", attacker, null);
            Hold("Skarner_Base_R_beam.troy", owner, "spine", attacker, "tail_t");
            Hold("Skarner_Base_R_tail_tip.troy", attacker, "tail_t", attacker, null);
        }

        void Hold(string fx, AttackableUnit bind, string bone, AttackableUnit target, string targetBone)
        {
            SpellEffectCreate(out var effect, out _, fx, default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, attacker,
                false, bind, bone, default, target, targetBone, default, false, false, false, false, false);
            if (effect != null)
            {
                held.Add(effect);
            }
        }

        public override void OnUpdateActions()
        {
            if (owner.Stats.IsDead || attacker.Stats.IsDead)
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            // Drag victim smoothly behind/near Skarner's tail (~175 units).
            Vector3 skarnerPos = GetUnitPosition(attacker);
            Vector3 victimPos = GetUnitPosition(owner);
            Vector3 delta = victimPos - skarnerPos;
            delta.Y = 0;
            if (delta.Length() > 175f)
            {
                Vector3 dragPos = skarnerPos + Vector3.Normalize(delta) * 160f;
                dragPos.Y = skarnerPos.Y;
                TeleportToPosition(owner, dragPos);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            foreach (var effect in held)
            {
                SpellEffectRemove(effect);
            }
            held.Clear();
            SetSuppressed(owner, false);
            SetCanAttack(owner, true);
            SetCanMove(owner, true);
            SetCanCast(owner, true);
            SpellBuffRemove(attacker, nameof(SkarnerImpaleBuff), attacker, 0);

            if (!owner.Stats.IsDead && !attacker.Stats.IsDead)
            {
                Spells.SkarnerKit.Fx(attacker, "Skarner_Base_R_tar_02.troy", owner);
                ApplyDamage(attacker, owner, endDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptSkarner : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [2, 3, 0, 1]; // E -> R -> Q -> W
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.27f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.SkarnerPassive(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnPreAttack(AttackableUnit target)
        {
            if (target != null && !target.Stats.IsDead && GetBuffCountFromCaster(target, owner, nameof(Buffs.SkarnerPassiveBuff)) >= 3)
            {
                // ExtraSpell2 = SkarnerPassiveAttack (slot index 1)
                OverrideAutoAttack(1, SpellSlotType.ExtraSlots, owner, 1, false);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            if (target is BaseTurret || target is ObjBuilding)
            {
                return;
            }

            // Basic attacks reduce Crystal Slash's cooldown by 0.5s (1.0s vs champions).
            float reduction = target is Champion ? 1.0f : 0.5f;
            float currentCd = GetSlotSpellCooldownTime(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (currentCd > 0f)
            {
                SetSlotSpellCooldownTimeVer2(Math.Max(0f, currentCd - reduction), 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            }

            // The third stack makes this attack the sting.
            if (GetBuffCountFromCaster(target, owner, nameof(Buffs.SkarnerPassiveBuff)) >= 3)
            {
                Spells.SkarnerKit.DetonateCrystalVenomStun(owner, target);
            }
        }
    }
}
