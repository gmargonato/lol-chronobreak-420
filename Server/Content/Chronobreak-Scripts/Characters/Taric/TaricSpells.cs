// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Taric).
// Numbers come from Imbue.ini, Shatter.ini, Dazzle.ini, TaricHammerSmash.ini.
// Spell4 in Taric.ini is TaricHammerSmash; its tooltip is Radiance.
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    public class Imbue : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;
        public override bool? BotHelpsAllies => true;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target.Team != owner.Team) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (target == owner) return myHp < 0.72f;
            if (target is Champion c)
            {
                float allyHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
                return allyHp < 0.78f || (myHp < 0.55f && allyHp < 0.95f);
            }
            return false;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float bonusHealth = GetFlatHPPoolMod(owner) * data.Effect6Amount[rank] / 100f;
            float heal;
            if (target == owner)
            {
                float selfBonus = 1f + data.Effect4Amount[rank] / 100f;
                heal = data.Effect2Amount[rank] + ap * data.Coefficient2 + bonusHealth * selfBonus;
                IncHealth(owner, heal, owner);
                SpellEffectCreate(out _, out _, "Global_Heal.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
                return;
            }

            heal = data.Effect1Amount[rank] + ap * data.Coefficient + bonusHealth;
            IncHealth(owner, heal, owner);
            IncHealth(target, heal, owner);
            ApplyAssistMarker(attacker, target, 10);
            SpellEffectCreate(out _, out _, "Global_Heal.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, false, false, false, false, false);
        }
    }

    public class Shatter : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float armor = GetArmor(owner);
            float damage = data.Effect1Amount[rank] + armor * data.Effect7Amount[rank];
            float shred = -(data.Effect2Amount[rank] + armor * data.Effect6Amount[rank]);
            float duration = data.Effect5Amount[rank];
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 400f;
            SpellBuffRemove(owner, nameof(Buffs.ShatterSelfBonus), owner);
            SpellEffectCreate(out _, out _, "Shatter_nova.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                AddBuff(attacker, unit, new Buffs.Shatter(shred), 1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
            }
        }
    }

    public class Dazzle : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override float BotRange => 625f;

        public override bool? BotWantsCast(AttackableUnit target) => target is Champion ? null : false;
        private const float FullDamageRange = 250f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float minDamage = data.Effect1Amount[rank] + ap * data.Coefficient;
            float distance = DistanceBetweenObjects(owner, target);
            float castRange = GetCastRange(owner, 2, SpellSlotType.SpellSlots);
            float multiplier = 2f;
            if (distance > FullDamageRange && castRange > FullDamageRange)
            {
                float t = System.Math.Clamp((distance - FullDamageRange) / (castRange - FullDamageRange), 0f, 1f);
                multiplier = 2f - t;
            }
            ApplyDamage(attacker, target, minDamage * multiplier, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            ApplyStun(attacker, target, data.Effect2Amount[rank]);
            SpellEffectCreate(out _, out _, "Dazzle_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, false, false, false, false, false);
        }
    }

    // ExtraSpell1 — Dazzle stun missile slot.
    public class TaricDazzleStunMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };
    }

    // Bound as Spell4. The 4.20 tooltip is Radiance.
    public class TaricHammerSmash : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            return System.Numerics.Vector2.Distance(owner.Position, c.Position) <= 425f;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 400f;
            float stats = data.Effect3Amount[rank];
            TeamId team = GetTeamID_CS(owner);
            SpellEffectCreate(out _, out _, "TaricHammerSmash_shatter.troy", default, team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            SpellEffectCreate(out _, out _, "TaricHammerSmash_nova.troy", default, TeamId.TEAM_NEUTRAL, 900, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, owner.Position3D, owner, default, default, true, false, false, false, false);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                SpellEffectCreate(out _, out _, "Taric_GemStorm_Tar.troy", default, team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }
            AddBuff(attacker, owner, new Buffs.Radiance(stats, stats), 1, 1, data.Effect2Amount[rank],
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class Shatter : BuffScript
    {
        private readonly float armorReduction;

        public Shatter(float armorReduction = 0)
        {
            this.armorReduction = armorReduction;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Shatter",
            BuffTextureName = "GemKnight_Shatter.dds",
        };

        public override void OnActivate()
        {
            ApplyAssistMarker(attacker, owner, 10);
            TeamId team = GetTeamID_CS(owner);
            SpellEffectCreate(out _, out _, "Shatter_tar.troy", default, team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, armorReduction);
        }
    }

    public class ShatterSelfBonus : BuffScript
    {
        private EffectEmitter ready;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShatterSelfBonus",
            BuffTextureName = "GemKnight_Shatter.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out ready, out _, "ShatterReady_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            ready?.SetToRemove();
        }

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase taric)
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(taric, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            IncFlatArmorMod(owner, taric.Spells.W.Data.Effect3Amount[rank]);
        }
    }

    public class ShatterAura : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShatterAura",
            BuffTextureName = "GemKnight_Shatter.dds",
        };

        public override void OnUpdateStats()
        {
            if (attacker is not ObjAIBase taric)
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(taric, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            float percent = taric.Spells.W.Data.Effect4Amount[rank] / 100f;
            IncFlatArmorMod(owner, GetArmor(taric) * percent);
        }
    }

    public class Radiance : BuffScript
    {
        private readonly float attackDamage;
        private readonly float abilityPower;
        private EffectEmitter storm;
        private float tickTimer;

        public Radiance(float attackDamage = 0, float abilityPower = 0)
        {
            this.attackDamage = attackDamage;
            this.abilityPower = abilityPower;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "BUFFBONE_CSTM_WEAPON_1", "BUFFBONE_CSTM_WEAPON_2", "spine" },
            AutoBuffActivateEffect = new[] { "Taric_HammerFlare.troy", "Taric_HammerFlare.troy", "Taric_ShoulderFlare.troy" },
            BuffName = "Radiance",
            BuffTextureName = "GemKnight_Radiance.dds",
            NonDispellable = true,
            SpellToggleSlot = 4,
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out storm, out _, "taricgemstorm.troy", default, GetTeamID_CS(owner), 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            PulseAllies();
        }

        public override void OnDeactivate(bool expired)
        {
            storm?.SetToRemove();
        }

        public override void OnUpdateStats()
        {
            IncFlatPhysicalDamageMod(owner, attackDamage);
            IncFlatMagicDamageMod(owner, abilityPower);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1, ref tickTimer, false))
            {
                PulseAllies();
            }
        }

        private void PulseAllies()
        {
            float ad = attackDamage * 0.5f;
            float ap = abilityPower * 0.5f;
            foreach (AttackableUnit unit in GetUnitsInArea((ObjAIBase)owner, owner.Position3D, 1000,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                AddBuff(attacker, unit, new Buffs.RadianceAura(ad, ap), 1, 1, 1.25f,
                    BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
                ApplyAssistMarker(attacker, unit, 10);
            }
        }
    }

    public class RadianceAura : BuffScript
    {
        private readonly float attackDamage;
        private readonly float abilityPower;
        private float attackDamageMod;
        private float abilityPowerMod;
        private EffectEmitter aura;

        public RadianceAura(float attackDamage = 0, float abilityPower = 0)
        {
            this.attackDamage = attackDamage;
            this.abilityPower = abilityPower;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RadianceAura",
            BuffTextureName = "GemKnight_Radiance.dds",
        };

        public override void OnActivate()
        {
            attackDamageMod = attackDamage;
            abilityPowerMod = abilityPower;
            if (owner is not Champion)
            {
                attackDamageMod /= 3f;
                abilityPowerMod = 0;
            }
            else
            {
                SpellEffectCreate(out aura, out _, "Taric_GemStorm_Aura.troy", default, GetTeamID_CS(owner), 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            aura?.SetToRemove();
        }

        public override void OnUpdateStats()
        {
            IncFlatPhysicalDamageMod(owner, attackDamageMod);
            IncFlatMagicDamageMod(owner, abilityPowerMod);
        }
    }

    // Next basic attack after a spell. 20% of armor as magic damage, then -2s on every ability.
    // Gemcraft.ini also lists 25 and 30 with no level breakpoints, so those ranks are unused.
    public class Gemcraft : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Gemcraft",
            BuffTextureName = "GemKnight_Gemcraft.dds",
        };

        public override void OnActivate()
        {
            float bonus = GetArmor(owner) * 0.2f;
            SetBuffToolTipVar(1, bonus);
            SetBuffToolTipVar(2, 20);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK
                || hitResult == HitResult.HIT_Miss
                || hitResult == HitResult.HIT_Dodge
                || ApiFunctionManager.IsStructure(target)
                || ApiFunctionManager.IsWard(target)
                || owner is not ObjAIBase taric)
            {
                return;
            }
            float bonus = GetArmor(owner) * 0.2f;
            ApplyDamage(taric, target, bonus, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, taric);
            for (int slot = 0; slot < 4; slot++)
            {
                float cooldown = GetSlotSpellCooldownTime(taric, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (cooldown > 0)
                {
                    SetSlotSpellCooldownTime(taric, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, System.Math.Max(0, cooldown - 2f));
                }
            }
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class TaricGemcraftBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Gemcraft",
            BuffTextureName = "GemKnight_Gemcraft.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (!spellVars.TriggersSpellCasts || spell.Slot < 0 || spell.Slot > 3)
            {
                return;
            }
            AddBuff((ObjAIBase)owner, owner, new Buffs.Gemcraft(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace CharScripts
{
    public class CharScriptTaric : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [2, 1, 3];    // E -> W -> R; exclude Q
        public override int[]? BotSkillOrder => [1, 0, 2];      // Max W -> Q -> E
        public override float BotManaReserve => 0.25f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.30f;

        private float auraTimer;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.TaricGemcraftBuff(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public override void OnUpdateActions()
        {
            int qRank = GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (qRank > 0)
            {
                var qData = owner.Spells.Q.Data;
                int clampedQ = System.Math.Clamp(qRank, 1, 5);
                float bonusHp = GetFlatHPPoolMod(owner) * qData.Effect6Amount[clampedQ] / 100f;
                SetSpellToolTipVar(bonusHp, 1, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
                SetSpellToolTipVar(bonusHp * (1f + qData.Effect4Amount[clampedQ] / 100f), 2, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            }

            int shatterRank = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (shatterRank > 0)
            {
                var wData = owner.Spells.W.Data;
                int clampedW = System.Math.Clamp(shatterRank, 1, 5);
                float armor = GetArmor(owner);
                SetSpellToolTipVar(armor * wData.Effect4Amount[clampedW] / 100f, 1, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
                SetSpellToolTipVar(armor * wData.Effect7Amount[clampedW], 2, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
                SetSpellToolTipVar(armor * wData.Effect6Amount[clampedW], 3, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            }

            if (shatterRank <= 0 || IsDead(owner))
            {
                return;
            }
            // Checked every update so the armor comes back the moment W is off cooldown.
            if (GetSlotSpellCooldownTime(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) <= 0
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.ShatterSelfBonus)) == 0)
            {
                AddBuff(owner, owner, new Buffs.ShatterSelfBonus(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            if (!ExecutePeriodically(1, ref auraTimer, true))
            {
                return;
            }
            // The aura is for allies only: on Taric it would feed his own armor back into itself.
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 1000, SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                AddBuff(owner, unit, new Buffs.ShatterAura(), 1, 1, 1.25f, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }

    }
}
