#nullable enable
// Patch 4.20 Gold Standard implementation for Leona.
// Numbers come from 4.20 spell data (LeonaShieldOfDaybreak, LeonaSolarBarrier,
// LeonaZenithBlade, LeonaSolarFlare) and fontconfig_en_US.txt.
// EffectNAmount is 1-based (index 0 is Level0).
using System;
using System.Collections.Generic;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class LeonaKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public const float SunlightDuration = 3.5f;

        // Per-cast Zenith Blade tracking: last enemy Champion struck by E missile.
        public static readonly Dictionary<uint, AttackableUnit?> ZenithLastChamp = new();

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        // Patch 4.20 Sunlight bonus magic damage: 20/20/35/35/50/50/65/65/80/80/95/95/110/110/125/125/140/140.
        public static float GetSunlightDamage(ObjAIBase leona)
        {
            int lvl = Math.Clamp(GetLevel(leona), 1, 18);
            return 20f + 15f * ((lvl - 1) / 2);
        }

        public static float GrowthAtLevel(int level)
        {
            float growth = 0f;
            for (int i = 2; i <= level; i++)
            {
                growth += 0.65f + 0.035f * i;
            }
            return growth;
        }

        public static Vector3 ClampPoint(Vector3 start, Vector3 target, float maxRange)
        {
            Vector3 delta = target - start;
            delta.Y = 0;
            float len = delta.Length();
            if (len < 1f)
            {
                return start + Vector3.UnitX * maxRange;
            }
            if (len > maxRange)
            {
                Vector3 clamped = start + delta / len * maxRange;
                clamped.Y = start.Y;
                return clamped;
            }
            return target;
        }
    }

    // Passive slot — Sunlight logic lives in Buffs.LeonaSunlight.
    public class LeonaSunlightPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Shield of Daybreak.
    // AA reset + 40/70/100/130/160 (+0.3 AP) bonus magic damage + 1.25s stun + Sunlight.
    public class LeonaShieldOfDaybreak : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect2Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Peel;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float stunDuration = data.Effect1Amount[rank] > 0f ? data.Effect1Amount[rank] : 1.25f;
            float bonusDamage = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            SpellEffectCreate(out _, out _, "Leona_ShieldOfDaybreak_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            CancelAutoAttack(owner, true);
            AddBuff(owner, owner, new Buffs.LeonaShieldOfDaybreak(rank, bonusDamage, stunDuration), 1, 1, 6.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell1 — LeonaShieldOfDaybreakAttack.
    public class LeonaShieldOfDaybreakAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            float baseAd = GetTotalAttackDamage(owner);
            ApplyDamage(owner, target, baseAd, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, owner);
        }
    }

    // W — Eclipse (LeonaSolarBarrier).
    // Gains 20/30/40/50/60 (+20% bonus Armor/MR) Armor & MR for 3s.
    // After 3s, explodes for 60/110/160/210/260 (+0.4 AP) magic damage + Sunlight; hitting an enemy extends buff 3s.
    public class LeonaSolarBarrier : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float flatResist = data.Effect2Amount[rank];
            float duration = data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 3.0f;
            float bonusRatio = data.Coefficient2 > 0f ? data.Coefficient2 : 0.2f;

            int champLevel = GetLevel(owner);
            float baseArmor = owner.CharData.Armor + owner.CharData.ArmorPerLevel * LeonaKit.GrowthAtLevel(champLevel);
            float baseMr = owner.CharData.SpellBlock + owner.CharData.SpellBlockPerLevel * LeonaKit.GrowthAtLevel(champLevel);
            float bonusArmor = flatResist + Math.Max(0f, owner.Stats.Armor.Total - baseArmor) * bonusRatio;
            float bonusMr = flatResist + Math.Max(0f, owner.Stats.MagicResist.Total - baseMr) * bonusRatio;

            AddBuff(owner, owner, new Buffs.LeonaSolarBarrier(bonusArmor, bonusMr, damage, duration), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // E — Zenith Blade.
    // Line skillshot dealing 60/100/140/180/220 (+0.4 AP) magic damage + Sunlight.
    // Last enemy champion hit is rooted for 0.5s and Leona dashes to them.
    public class LeonaZenithBlade : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "LeonaZenithBladeMissile", Range: 875);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = LeonaKit.ClampPoint(start, GetCastSpellTargetPos(spell), 875f);
            FaceDirection(owner, targetPos);

            LeonaKit.ZenithLastChamp[owner.NetId] = null;

            // ExtraSpell2 (slot 1) = LeonaZenithBladeMissile
            SpellCast(owner, default, targetPos, targetPos, 1, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
        }
    }

    // ExtraSpell2 — LeonaZenithBladeMissile.
    public class LeonaZenithBladeMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || LeonaKit.IsBuilding(target))
            {
                return;
            }

            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            var data = owner.Spells.E.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            AddBuff(owner, target, new Buffs.LeonaSunlight(), 1, 1, LeonaKit.SunlightDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);

            SpellEffectCreate(out _, out _, "Leona_ZenithBlade_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            if (target is Champion)
            {
                LeonaKit.ZenithLastChamp[owner.NetId] = target;
                // Refused by a spell shield that blocks the blade: then Leona still dashes, but does not root.
                AddBuff(owner, target, new Buffs.LeonaZenithBladeHit(), 1, 1, 1f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }

        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition)
        {
            if (!LeonaKit.ZenithLastChamp.TryGetValue(owner.NetId, out AttackableUnit? lastChamp) || lastChamp == null)
            {
                return;
            }
            LeonaKit.ZenithLastChamp[owner.NetId] = null;

            // The original script looks for the champion within 3000 units.
            if (owner.Stats.IsDead || lastChamp.Stats.IsDead || DistanceBetweenObjects(owner, lastChamp) > 3000f)
            {
                return;
            }

            if (GetBuffCountFromCaster(lastChamp, owner, nameof(Buffs.LeonaZenithBladeHit)) > 0)
            {
                ApplyRoot(owner, lastChamp, 0.5f);
            }
            Vector3 dest = GetUnitPosition(lastChamp);
            FaceDirection(owner, dest);
            AddBuff(owner, owner, new Buffs.LeonaZenithBladeDash(lastChamp, dest), 1, 1, 1.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            SpellEffectCreate(out _, out _, "Leona_ZenithBlade_arrive.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, lastChamp, default, default, lastChamp, default, default, true, false, false, false, false);
        }
    }

    // R — Solar Flare.
    // 0.625s delay AoE: 150/250/350 (+0.8 AP) magic damage + Sunlight; center (125) 1.5s stun, outer (250) 80% slow for 1.5s.
    public class LeonaSolarFlare : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect4Amount[System.Math.Clamp(level, 1, 3)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 0.625f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            // Breaks spell shields when the flare lands, not at the cast.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float slowPct = (data.Effect1Amount[rank] > 0f ? data.Effect1Amount[rank] : 80f) / 100f;
            float ccDuration = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : 1.5f;
            float damage = data.Effect4Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            Vector3 targetPos = LeonaKit.ClampPoint(GetUnitPosition(owner), GetCastSpellTargetPos(spell), 1200f);

            AddBuff(owner, owner, new Buffs.LeonaSolarFlareDelay(targetPos, damage, slowPct, ccDuration), 1, 1, 0.625f,
                BuffAddType.STACKS_AND_OVERLAPS, BuffType.INTERNAL, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    // Passive — Sunlight debuff (3.5s). Consumed by allied champion damage for 20-140 bonus magic damage.
    public class LeonaSunlight : BuffScript
    {
        private bool consumed;
        private EffectEmitter? fx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeonaSunlight",
            BuffTextureName = "LeonaSunlight.dds",
        };

        public override void OnActivate()
        {
            string troy = owner is Champion ? "Leona_Sunlight_Champion.troy" : "Leona_Sunlight.troy";
            SpellEffectCreate(out fx, out _, troy, default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }

        public override void OnTakeDamage(ObjAIBase damager, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (consumed || damageAmount <= 0f || damager == null || attacker == null)
            {
                return;
            }
            if (damager is not Champion || damager.NetId == attacker.NetId)
            {
                return;
            }
            if (GetTeamID_CS(damager) != GetTeamID_CS(attacker))
            {
                return;
            }

            consumed = true;
            float bonusDmg = Spells.LeonaKit.GetSunlightDamage(attacker);
            ApplyDamage(damager, owner, bonusDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, damager);
            ApplyAssistMarker(attacker, owner, 10f);

            SpellEffectCreate(out _, out _, "LeonaPassive_tar.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            SpellBuffRemoveCurrent(owner);
        }
    }

    public class LeonaShieldOfDaybreak : BuffScript
    {
        private readonly int rank;
        private readonly float bonusDamage;
        private readonly float stunDuration;
        private bool consumed;

        public LeonaShieldOfDaybreak(int rank = 1, float bonusDamage = 40f, float stunDuration = 1.25f)
        {
            this.rank = rank;
            this.bonusDamage = bonusDamage;
            this.stunDuration = stunDuration;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeonaShieldOfDaybreak",
            BuffTextureName = "LeonaShieldOfDaybreak.dds",
        };

        public override void OnActivate()
        {
            if (owner is ObjAIBase ai)
            {
                SealSpellSlot(0, SpellSlotType.SpellSlots, ai, true, SpellbookType.SPELLBOOK_CHAMPION);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is ObjAIBase ai)
            {
                SealSpellSlot(0, SpellSlotType.SpellSlots, ai, false, SpellbookType.SPELLBOOK_CHAMPION);
                int qRank = Math.Clamp(ai.Spells.Q.Level, 1, 5);
                float baseCd = ai.Spells.Q.Data.Cooldown[qRank];
                float cd = baseCd * (1f + GetPercentCooldownMod(ai));
                SetSlotSpellCooldownTimeVer2(Math.Max(0.5f, cd), 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ai, false);
            }
        }

        public override void OnUpdateStats()
        {
            IncFlatAttackRangeMod(owner, 50f);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (consumed || hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss || owner is not ObjAIBase leona)
            {
                return;
            }

            consumed = true;
            BreakSpellShields(target);
            ApplyDamage(leona, target, bonusDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, leona);

            if (!Spells.LeonaKit.IsBuilding(target))
            {
                ApplyStun(leona, target, stunDuration);
                AddBuff(leona, target, new LeonaSunlight(), 1, 1, Spells.LeonaKit.SunlightDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }

            SpellEffectCreate(out _, out _, "Leona_ShieldOfDaybreak_tar.troy", default, GetTeamID_CS(leona), 10, 0,
                TeamId.TEAM_UNKNOWN, default, leona, false, target, default, default, target, default, default, true, false, false, false, false);
            SpellEffectCreate(out _, out _, "Leona_ShieldOfDaybreak_nova.troy", default, GetTeamID_CS(leona), 10, 0,
                TeamId.TEAM_UNKNOWN, default, leona, false, target, default, default, target, default, default, true, false, false, false, false);

            SpellBuffRemoveCurrent(owner);
        }
    }

    // On an enemy champion the blade really hit.
    public class LeonaZenithBladeHit : BuffScript
    {
    }

    public class LeonaZenithBladeDash : BuffScript
    {
        private readonly AttackableUnit? champion;
        private readonly Vector3 destination;
        private OwnDash? dash;

        public LeonaZenithBladeDash(AttackableUnit? champion = null, Vector3 destination = default)
        {
            this.champion = champion;
            this.destination = destination;
        }

        public override void OnActivate() => dash = new OwnDash((ObjAIBase)owner, destination, 2000f);

        public override void OnUpdateActions()
        {
            if (dash == null || !dash.Flying())
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnMoveSuccess()
        {
            if (dash == null || !dash.Arrived)
            {
                return;
            }
            if (champion != null)
            {
                dash.Attack(champion);
            }
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class LeonaSolarBarrier : BuffScript
    {
        private readonly float bonusArmor;
        private readonly float bonusMr;
        private readonly float damage;
        private readonly float extendDuration;
        private EffectEmitter? fx;

        public LeonaSolarBarrier(float bonusArmor = 20f, float bonusMr = 20f, float damage = 60f, float extendDuration = 3f)
        {
            this.bonusArmor = bonusArmor;
            this.bonusMr = bonusMr;
            this.damage = damage;
            this.extendDuration = extendDuration;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeonaSolarBarrier",
            BuffTextureName = "LeonaSolarBarrier.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "Leona_SolarBarrier_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, bonusArmor);
            IncFlatSpellBlockMod(owner, bonusMr);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }

            if (owner is not ObjAIBase leona || leona.Stats.IsDead)
            {
                return;
            }

            bool hitAny = false;
            foreach (AttackableUnit unit in GetUnitsInArea(leona, leona.Position3D, 450f, Spells.LeonaKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || Spells.LeonaKit.IsBuilding(unit))
                {
                    continue;
                }
                hitAny = true;
                BreakSpellShields(unit);
                ApplyDamage(leona, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, leona);
                AddBuff(leona, unit, new LeonaSunlight(), 1, 1, Spells.LeonaKit.SunlightDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);

                SpellEffectCreate(out _, out _, "Leona_SolarBarrier_tar.troy", default, GetTeamID_CS(leona), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, leona, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }

            if (hitAny)
            {
                SpellEffectCreate(out _, out _, "Leona_SolarBarrier_nova.troy", default, GetTeamID_CS(leona), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, leona, false, leona, default, default, leona, default, default, true, false, false, false, false);
                AddBuff(leona, leona, new LeonaSolarBarrier2(bonusArmor, bonusMr), 1, 1, extendDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            else
            {
                SpellEffectCreate(out _, out _, "Leona_SolarBarrier_nova_whiff.troy", default, GetTeamID_CS(leona), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, leona, false, leona, default, default, leona, default, default, true, false, false, false, false);
            }
        }
    }

    public class LeonaSolarBarrier2 : BuffScript
    {
        private readonly float bonusArmor;
        private readonly float bonusMr;
        private EffectEmitter? fx;

        public LeonaSolarBarrier2(float bonusArmor = 20f, float bonusMr = 20f)
        {
            this.bonusArmor = bonusArmor;
            this.bonusMr = bonusMr;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeonaSolarBarrier2",
            BuffTextureName = "LeonaSolarBarrier.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "Leona_SolarBarrier2_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, bonusArmor);
            IncFlatSpellBlockMod(owner, bonusMr);
        }
    }

    public class LeonaSolarFlareDelay : BuffScript
    {
        private readonly Vector3 targetPos;
        private readonly float damage;
        private readonly float slowPct;
        private readonly float ccDuration;
        private EffectEmitter? beamFx;
        private EffectEmitter? beamFxRed;

        public LeonaSolarFlareDelay(Vector3 targetPos = default, float damage = 150f, float slowPct = 0.8f, float ccDuration = 1.5f)
        {
            this.targetPos = targetPos;
            this.damage = damage;
            this.slowPct = slowPct;
            this.ccDuration = ccDuration;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeonaSolarFlareDelay",
            BuffTextureName = "LeonaSolarFlare.dds",
            // The flare still lands if Leona dies during the delay.
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            // The glow on Leona herself, and the focused beam from the sky with the ring on the ground.
            SpellEffectCreate(out _, out _, "Leona_SolarFlare_cas.troy", default, GetTeamID_CS(owner), 100, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, "root", default, owner, default, default, true, false, false, false, false);
            SpellEffectCreate(out beamFx, out beamFxRed, "Leona_SolarFlare_cas_green.troy", "Leona_SolarFlare_cas_red.troy", GetTeamID_CS(owner), 250, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, targetPos, default, default, targetPos, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (beamFx != null)
            {
                SpellEffectRemove(beamFx);
            }
            if (beamFxRed != null)
            {
                SpellEffectRemove(beamFxRed);
            }
            if (owner is not ObjAIBase leona)
            {
                return;
            }

            SpellEffectCreate(out _, out _, "Leona_SolarFlare_tar.troy", default, GetTeamID_CS(leona), 250, 0,
                TeamId.TEAM_UNKNOWN, default, leona, false, default, default, targetPos, default, default, targetPos, true, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(leona, targetPos, 250f, Spells.LeonaKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || Spells.LeonaKit.IsBuilding(unit))
                {
                    continue;
                }

                BreakSpellShields(unit);
                ApplyDamage(leona, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, leona);
                AddBuff(leona, unit, new LeonaSunlight(), 1, 1, Spells.LeonaKit.SunlightDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);

                float dist = Vector3.Distance(new Vector3(targetPos.X, 0, targetPos.Z), new Vector3(unit.Position3D.X, 0, unit.Position3D.Z));
                if (dist <= 125f)
                {
                    ApplyStun(leona, unit, ccDuration);
                }
                else
                {
                    AddBuff(leona, unit, new LeonaSolarFlareSlow(slowPct), 1, 1, ccDuration,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }
    }

    public class LeonaSolarFlareSlow : BuffScript
    {
        private readonly float slowPct;

        public LeonaSolarFlareSlow(float slowPct = 0.8f)
        {
            this.slowPct = slowPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeonaSolarFlareSlow",
            BuffTextureName = "LeonaSolarFlare.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -slowPct);
        }
    }
}

namespace CharScripts
{
    public class CharScriptLeona : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [2, 0, 3, 1]; // E -> Q -> R -> W
        public override int[]? BotSkillOrder => [1, 2, 0];      // Max W -> E -> Q
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.25f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }
    }
}
