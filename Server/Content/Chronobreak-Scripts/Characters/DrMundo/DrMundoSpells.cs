// Patch 4.20 Gold Standard — Dr. Mundo
// Verified against DrMundo.ini, InfectedCleaverMissileCast.ini, BurningAgony.ini, Masochism.ini, Sadism.ini, and 4.20 tooltips.
using System;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Q — Infected Cleaver (HP cost, fires ExtraSpell1: InfectedCleaverMissile)
    public class InfectedCleaverMissileCast : SpellScript
    {
        private static readonly float[] BotMonsterCap = { 300f, 400f, 500f, 600f, 700f };

        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float minDamage = data.Effect1Amount[rank];
            float percentCurHp = data.Effect2Amount[rank] / 100f;
            float targetHealth = target?.Stats != null ? target.Stats.CurrentHealth : 0f;
            float damage = Math.Max(minDamage, targetHealth * percentCurHp);
            if (target != null && target is not Champion)
            {
                damage = Math.Min(damage, BotMonsterCap[rank - 1]);
            }
            return damage;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units, Delay: 0.25f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            SpellFXOverrideSkins = new[] { "MundoMundo" },
            SpellVOOverrideSkins = new[] { "CorporateMundo" },
        };

        public override bool CanCast()
        {
            int rank = GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank < 1)
            {
                return true;
            }
            float healthCost = spell.Data.Effect3Amount[Math.Clamp(rank, 1, 5)];
            return GetHealth(owner, PrimaryAbilityResourceType.MANA) > healthCost;
        }

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            float healthCost = spell.Data.Effect3Amount[rank];
            IncHealth(owner, -healthCost, owner);

            Vector3 targetPos = GetSpellTargetPos(spell);
            FaceDirection(owner, targetPos);
            targetPos = GetPointByUnitFacingOffset(owner, 975f, 0f);
            SpellCast(owner, default, targetPos, targetPos, 0, SpellSlotType.ExtraSlots, level, true, false, false, false, false, false);
        }
    }

    // ExtraSpell1 — Infected Cleaver missile
    public class InfectedCleaverMissile : SpellScript
    {
        private static readonly float[] MonsterDamageCap = { 300f, 400f, 500f, 600f, 700f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
            SpellFXOverrideSkins = new[] { "MundoMundo" },
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (GetStealthed(target) && target is not Champion && !CanSeeTarget(owner, target))
            {
                return;
            }

            var qData = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);

            float minDamage = qData.Effect1Amount[rank];
            float percentCurHp = qData.Effect2Amount[rank] / 100f;
            float healthCost = qData.Effect3Amount[rank];
            float slowMod = -qData.Effect4Amount[rank] / 100f;
            float slowDuration = qData.Effect5Amount[rank] > 0f ? qData.Effect5Amount[rank] : 2f;

            float targetHealth = GetHealth(target, PrimaryAbilityResourceType.MANA);
            float damage = Math.Max(minDamage, targetHealth * percentCurHp);
            if (target is not Champion)
            {
                damage = Math.Min(damage, MonsterDamageCap[rank - 1]);
            }

            BreakSpellShields(target);
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            AddBuff(attacker, target, new Buffs.InfectedCleaverMissile(slowMod), 1, 1, slowDuration, BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);

            // Refund 50% of Health cost on hit
            IncHealth(owner, healthCost * 0.5f, owner);

            TeamId teamID = GetTeamID_CS(owner);
            string hitVfx = GetSkinID(owner) == 4
                ? "dr_mundo_as_mundo_infected_cleaver_tar.troy"
                : "dr_mundo_infected_cleaver_tar.troy";
            SpellEffectCreate(out _, out _, hitVfx, default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // W — Burning Agony (HP/s toggle AoE magic damage + tenacity)
    public class BurningAgony : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            // Per-second AoE burn estimated over a 3s skirmish window.
            return (data.Effect3Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient) * 3f;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override BotToggle BotToggle => new(HasBuff(owner, nameof(Buffs.BurningAgony)), 325f, Waves: true, CostsHealth: true);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.BurningAgony)) > 0)
            {
                return true;
            }
            int rank = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank < 1)
            {
                return true;
            }
            float healthCost = spell.Data.Effect1Amount[Math.Clamp(rank, 1, 5)];
            return GetHealth(owner, PrimaryAbilityResourceType.MANA) > healthCost;
        }

        public override float AdjustCooldown()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.BurningAgony)) == 0)
            {
                return 0f;
            }
            return float.NaN;
        }

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.BurningAgony)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.BurningAgony), owner, 0);
            }
            else
            {
                AddBuff(owner, owner, new Buffs.BurningAgony(), 1, 1, 25000f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    // E — Masochism (HP cost, 5s flat AD + bonus AD per 1% missing HP)
    public class Masochism : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast()
        {
            int rank = GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank < 1)
            {
                return true;
            }
            float healthCost = spell.Data.Effect2Amount[Math.Clamp(rank, 1, 5)];
            return GetHealth(owner, PrimaryAbilityResourceType.MANA) > healthCost;
        }

        public override void SelfExecute()
        {
            var data = spell.Data;
            int rank = Math.Clamp(level, 1, 5);
            float baseAd = data.Effect1Amount[rank];
            float healthCost = data.Effect2Amount[rank];
            float adPerMissingPct = data.Effect3Amount[rank];
            float duration = data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : 5f;

            IncHealth(owner, -healthCost, owner);
            AddBuff(owner, owner, new Buffs.Masochism(adPerMissingPct, baseAd), 1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell2 — Masochism headbutt attack override
    public class DrMundoMasochismAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            float totalAd = GetTotalAttackDamage(owner);
            ApplyDamage(attacker, target, totalAd, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
        }
    }

    // R — Sadism (no health cost, 12s regen 40/50/60% max HP + 15/25/35% MS)
    public class Sadism : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            SpellVOOverrideSkins = new[] { "CorporateMundo" },
        };

        public override void SelfExecute()
        {
            var data = spell.Data;
            int rank = Math.Clamp(level, 1, 3);
            float totalHealPct = data.Effect1Amount[rank] / 100f;
            float duration = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : 12f;
            float speedMod = data.Effect3Amount[rank] / 100f;

            AddBuff(owner, owner, new Buffs.Sadism(totalHealPct, duration, speedMod), 1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);

            SpellEffectCreate(out _, out _, "dr_mundo_sadism_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "pelvis", default, owner, default, default, true, false, false, false, false);
            SpellEffectCreate(out _, out _, "dr_mundo_sadism_cas_02.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "R_hand", default, owner, default, default, true, false, false, false, false);
            SpellEffectCreate(out _, out _, "dr_mundo_sadism_cas_02.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "L_hand", default, owner, default, default, true, false, false, false, false);
        }
    }
}

namespace Buffs
{
    // Passive — Adrenaline Rush (0.3% max HP/sec)
    public class Nevershade : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Nevershade",
            BuffTextureName = "DrMundo_AdrenalineRush.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private float lastTimeExecuted;

        public override void OnUpdateStats()
        {
            if (!IsDead(owner) && ExecutePeriodically(1f, ref lastTimeExecuted, false))
            {
                float maxHealth = GetMaxHealth(owner, PrimaryAbilityResourceType.MANA);
                IncHealth(owner, maxHealth * 0.003f, owner);
            }
        }
    }

    public class InfectedCleaverMissile : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "InfectedCleaverDebuff",
            BuffTextureName = "DrMundo_InfectedCleaver.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        private readonly float moveMod;
        private EffectEmitter slowVfx;

        public InfectedCleaverMissile(float moveMod = -0.4f)
        {
            this.moveMod = moveMod;
        }

        public override void OnActivate()
        {
            SpellEffectCreate(out slowVfx, out _, "Global_Slow.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnDeactivate(bool expired)
        {
            if (slowVfx != null)
            {
                SpellEffectRemove(slowVfx);
            }
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, moveMod);
        }
    }

    public class BurningAgony : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "", "root" },
            AutoBuffActivateEffect = new[] { "dr_mundo_burning_agony_cas_02.troy", "" },
            BuffName = "BurningAgony",
            BuffTextureName = "DrMundo_BurningAgony.dds",
            SpellToggleSlot = 2,
        };

        private float lastTimeExecuted;

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            if (attacker != null && owner.Team != attacker.Team)
            {
                if (type == BuffType.SNARE || type == BuffType.SLOW || type == BuffType.FEAR
                    || type == BuffType.CHARM || type == BuffType.SLEEP || type == BuffType.STUN
                    || type == BuffType.TAUNT || type == BuffType.SILENCE || type == BuffType.BLIND)
                {
                    var ai = (ObjAIBase)owner;
                    int rank = Math.Clamp(GetSlotSpellLevel(ai, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
                    float tenacity = ai.Spells.W.Data.Effect2Amount[rank] / 100f;
                    duration = Math.Max(0.3f, duration * (1f - tenacity));
                }
            }
            return true;
        }

        public override void OnActivate()
        {
            DealAgonyTick(payCost: false);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1f, ref lastTimeExecuted, false))
            {
                DealAgonyTick(payCost: true);
            }
        }

        private void DealAgonyTick(bool payCost)
        {
            var ai = (ObjAIBase)owner;
            int rank = Math.Clamp(GetSlotSpellLevel(ai, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = ai.Spells.W.Data;

            if (payCost)
            {
                float healthCost = data.Effect1Amount[rank];
                if (GetHealth(owner, PrimaryAbilityResourceType.MANA) <= healthCost)
                {
                    SpellBuffRemoveCurrent(owner);
                    return;
                }
                IncHealth(owner, -healthCost, owner);
            }

            float damage = data.Effect3Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 325f;

            foreach (AttackableUnit unit in GetUnitsInArea(ai, owner.Position3D, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                ApplyDamage(ai, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, ai);
            }
        }
    }

    public class Masochism : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "R_hand", "L_hand" },
            AutoBuffActivateEffect = new[] { "dr_mundo_masochism_cas.troy", "dr_mundo_masochism_cas.troy" },
            BuffName = "Masochism",
            BuffTextureName = "DrMundo_Masochism.dds",
            IsDeathRecapSource = true,
        };

        private readonly float adPerMissingPct;
        private readonly float baseAd;

        public Masochism(float adPerMissingPct = 0.4f, float baseAd = 40f)
        {
            this.adPerMissingPct = adPerMissingPct;
            this.baseAd = baseAd;
        }

        public override void OnActivate()
        {
            OverrideAutoAttack(1, SpellSlotType.ExtraSlots, owner, 1, true);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, true);
        }

        public override void OnUpdateStats()
        {
            float healthPct = GetHealthPercent(owner, PrimaryAbilityResourceType.MANA);
            float missingPct = Math.Clamp((1f - healthPct) * 100f, 0f, 100f);
            IncFlatPhysicalDamageMod(owner, baseAd + missingPct * adPerMissingPct);
        }
    }

    public class Sadism : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "dr_mundo_heal.troy" },
            BuffName = "Sadism",
            BuffTextureName = "DrMundo_Sadism.dds",
            NonDispellable = true,
        };

        private readonly float totalHealPct;
        private readonly float duration;
        private readonly float speedMod;
        private float lastTimeExecuted;

        public Sadism(float totalHealPct = 0.4f, float duration = 12f, float speedMod = 0.15f)
        {
            this.totalHealPct = totalHealPct;
            this.duration = duration > 0f ? duration : 12f;
            this.speedMod = speedMod;
        }

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, speedMod);
            if (!IsDead(owner) && ExecutePeriodically(0.5f, ref lastTimeExecuted, false))
            {
                float maxHealth = GetMaxHealth(owner, PrimaryAbilityResourceType.MANA);
                float healPerTick = maxHealth * (totalHealPct / (duration * 2f));
                IncHealth(owner, healPerTick, owner);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptDrMundo : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [0, 2, 1];    // Q -> E -> W (R heal handled defensively)
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.25f;

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.Nevershade(), 1, 1, 25000f, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
