// Patch 4.20 Gold Standard — Galio
// Verified against Galio.ini, GalioResoluteSmite.ini, GalioBulwark.ini, GalioRighteousGust.ini, GalioIdolOfDurand.ini, and 4.20 tooltips.
using System;
using System.Collections.Generic;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Q — Resolute Smite (AoE magic dmg + slow)
    public class GalioResoluteSmite : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 940f, Radius: 230f, Speed: 1300f, Delay: 0.25f);
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition)
        {
            var data = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slowMod = -data.Effect2Amount[rank] / 100f;
            float slowDuration = data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 2.5f;
            float radius = data.CastRadius[0] > 0f ? Math.Max(data.CastRadius[0], 230f) : 230f;

            TeamId teamID = GetTeamID_CS(owner);
            SpellEffectCreate(out _, out _, "galio_concussiveBlast_mis_tar.troy", default, teamID, 250, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, missileEndPosition, owner, default, default, true, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, missileEndPosition, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                SpellEffectCreate(out _, out _, "galio_concussiveBlast_unit_tar.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, "head", unit.Position3D, unit, default, default, true, false, false, false, false);
                SpellEffectCreate(out _, out _, "galio_concussiveBlast_unit_tar_02.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, unit.Position3D, unit, default, default, true, false, false, false, false);
                AddBuff(attacker, unit, new Buffs.GalioResoluteSmite(slowMod), 1, 1, slowDuration, BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }

    // W — Bulwark (ally/self Armor & MR buff; Galio heals on hits taken, -20% per consecutive hit)
    public class GalioBulwark : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override bool? BotHelpsAllies => true;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target.Team != owner.Team || target is not Champion) return false;
            if (HasBuff(target, nameof(Buffs.GalioBulwark))) return false;
            float targetHp = target.Stats.HealthPoints.Total > 0 ? target.Stats.CurrentHealth / target.Stats.HealthPoints.Total : 1f;
            if (targetHp < 0.85f) return true;
            foreach (var u in GetUnitsInArea(owner, target.Position3D, 850f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (!u.Stats.IsDead) return true;
            }
            return false;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            var data = spell.Data;
            int rank = Math.Clamp(level, 1, 5);
            float bonusDefense = data.Effect1Amount[rank];
            float healAmount = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float duration = data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : 4f;

            AddBuff(attacker, target, new Buffs.GalioBulwark(bonusDefense, healAmount), 1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // E — Righteous Gust (line magic damage + 5s directional ally haste trail)
    public class GalioRighteousGust : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Missile: "GalioRighteousGustMissile", Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Range: 1180f, Radius: 120f, Speed: 1200f, Delay: 0.25f);
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            var data = spell.Data;
            int rank = Math.Clamp(level, 1, 5);
            float moveSpeedMod = data.Effect2Amount[rank] / 100f;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            TeamId teamID = GetTeamID_CS(owner);
            Vector3 targetPos = GetSpellTargetPos(spell);
            Vector3 ownerPos = GetUnitPosition(owner);
            FaceDirection(owner, targetPos);
            targetPos = GetPointByUnitFacingOffset(owner, 1180f, 0f);

            Minion launcher = SpawnMinion("RighteousGustLauncher", "TestCubeRender", "idle.lua", ownerPos, teamID, false, true, false, true, true, true, 0, false, false, (Champion)owner);
            AddBuff(owner, launcher, new Buffs.GalioRighteousGust(targetPos, damage, moveSpeedMod, rank), 1, 1, 5f, BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.GalioRighteousGustHaste(moveSpeedMod), 1, 1, 1f, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }
    }

    // E missile spawned by launcher minion
    public class GalioRighteousGustMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        private const float TrailNodeSpacing = 100f;
        private Vector3? lastNodePosition;

        public override void OnMissileUpdate(SpellMissile missileNetworkID, Vector3 missilePosition)
        {
            if (lastNodePosition is Vector3 last && Vector3.Distance(last, missilePosition) < TrailNodeSpacing)
            {
                return;
            }
            lastNodePosition = missilePosition;

            TeamId teamID = GetTeamID_CS(owner);
            Vector3 targetPos = GetSpellTargetPos(spell);
            int rank = Math.Clamp(GetSpellLevelPlusOne(spell), 1, 5);

            // The caster here is the launcher dummy, whose owner is Galio.
            ObjAIBase galio = ((Minion)owner).Owner;
            float moveSpeedMod = galio.Spells.E.Data.Effect2Amount[rank] / 100f;

            Minion trailNode = SpawnMinion("RighteousGust", "TestCube", "idle.lua", missilePosition, teamID, false, false, false, true, true, true, 100, false, true);
            FaceDirection(trailNode, targetPos);
            AddBuff(owner, trailNode, new Buffs.GalioRighteousGustMissile(galio, moveSpeedMod), 1, 1, 5f, BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // R — Idol of Durand (2s channel AoE taunt + 50% DR; detonates for magic dmg + 5% per hit up to +40%)
    public class GalioIdolOfDurand : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override float BotRange => 525f;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            int enemiesInRange = 0;
            AttackableUnit singleEnemy = null;
            foreach (var u in GetUnitsInArea(owner, owner.Position3D, 525f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (!u.Stats.IsDead)
                {
                    enemiesInRange++;
                    singleEnemy = u;
                }
            }
            if (enemiesInRange == 0) return false;
            if (enemiesInRange >= 2) return true;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.30f) return false;
            float enemyHp = singleEnemy != null && singleEnemy.Stats.HealthPoints.Total > 0
                ? singleEnemy.Stats.CurrentHealth / singleEnemy.Stats.HealthPoints.Total
                : 1f;
            if (enemyHp <= 0.55f) return true;
            foreach (var ally in GetUnitsInArea(owner, owner.Position3D, 900f, SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                if (!ally.Stats.IsDead) return true;
            }
            return false;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            ChannelDuration = 2f,
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void ChannelingStart()
        {
            var data = spell.Data;
            int rank = Math.Clamp(level, 1, 3);
            float baseDamage = data.Effect1Amount[rank];
            float apRatio = data.Coefficient;
            float perHitBonus = data.Effect2Amount[rank] / 100f;
            float maxBonus = data.Effect3Amount[rank] / 100f;
            float drFraction = data.Effect4Amount[rank] / 100f;
            float radius = data.CastRadius[0] > 0f ? data.CastRadius[0] : 550f;

            var statue = new Buffs.GalioIdolOfDurand(baseDamage, apRatio, perHitBonus, maxBonus, drFraction);
            AddBuff(owner, owner, statue, 1, 1, 2f, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                if (ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                ApplyAssistMarker(owner, unit, 10);
                AddBuff(owner, unit, new Buffs.GalioIdolOfDurandMarker(), 1, 1, 2f, BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                BreakSpellShields(unit);
                ApplyTaunt(owner, unit, 2f);
                statue.Taunted(unit);
                AddBuff(owner, unit, new Buffs.GalioIdolOfDurandTaunt(), 1, 1, 2f, BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }

        public override void ChannelingSuccessStop()
        {
            SpellBuffRemove(owner, nameof(Buffs.GalioIdolOfDurand), owner, 0);
        }

        public override void ChannelingCancelStop()
        {
            SpellBuffRemove(owner, nameof(Buffs.GalioIdolOfDurand), owner, 0);
        }
    }
}

namespace Buffs
{
    // Passive — Runic Skin (50% of total MR -> AP)
    public class GalioRunicSkin : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GalioRunicSkin",
            BuffTextureName = "Galio_RunicSkin.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private float totalMr;

        public override void OnActivate()
        {
            totalMr = GetSpellBlock(owner);
        }

        public override void OnUpdateStats()
        {
            float apBonus = totalMr * 0.5f;
            IncFlatMagicDamageMod(owner, apBonus);
            SetBuffToolTipVar(1, apBonus);
        }

        public override void OnUpdateActions()
        {
            totalMr = GetSpellBlock(owner);
        }
    }

    public class GalioResoluteSmite : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "GalioResoluteSmite",
            BuffTextureName = "Galio_ResoluteSmite.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        private readonly float moveSpeedMod;

        public GalioResoluteSmite(float moveSpeedMod = -0.24f)
        {
            this.moveSpeedMod = moveSpeedMod;
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeedMod);
        }
    }

    public class GalioBulwark : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GalioBulwark",
            BuffTextureName = "Galio_Bulwark.dds",
        };

        private readonly float bonusDefense;
        private float healAmount;
        private EffectEmitter shieldVfx;

        public GalioBulwark(float bonusDefense = 30f, float healAmount = 25f)
        {
            this.bonusDefense = bonusDefense;
            this.healAmount = healAmount;
        }

        public override void OnActivate()
        {
            TeamId teamID = GetTeamID_CS(owner);
            if (owner != attacker)
            {
                ApplyAssistMarker(attacker, owner, 10);
                SpellEffectCreate(out shieldVfx, out _, "galio_bullwark_target_shield_01.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            }
            else
            {
                SpellEffectCreate(out shieldVfx, out _, "galio_bullwark_target_shield_01_self.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "chest", default, owner, default, default, false, false, false, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (shieldVfx != null)
            {
                SpellEffectRemove(shieldVfx);
            }
        }

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, bonusDefense);
            IncFlatSpellBlockMod(owner, bonusDefense);
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageAmount <= 0f || damageSource == DamageSource.DAMAGE_SOURCE_INTERNALRAW)
            {
                return;
            }

            ObjAIBase caster = GetBuffCasterUnit();
            if (caster != null && !IsDead(caster))
            {
                IncHealth(caster, healAmount, caster);
                SpellEffectCreate(out _, out _, "galio_bulwark_heal.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, caster, false, caster, default, default, caster, default, default, true, false, false, false, false);
            }

            healAmount = Math.Max(1f, healAmount * 0.8f);

            if (owner == caster)
            {
                SpellEffectCreate(out _, out _, "galio_bullwark_shield_activate_self.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "C_BUFFBONE_GLB_CHEST_LOC", default, owner, default, default, true, false, false, false, false);
            }
            else
            {
                SpellEffectCreate(out _, out _, "galio_bullwark_shield_activate.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            }
        }
    }

    public class GalioRighteousGust : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GalioRighteousGust",
            BuffTextureName = "",
        };

        private readonly Vector3 targetPos;
        private readonly float damage;
        private readonly float moveSpeedMod;
        private readonly int spellRank;

        private bool fired;

        public GalioRighteousGust(Vector3 targetPos = default, float damage = 60f, float moveSpeedMod = 0.2f, int spellRank = 1)
        {
            this.targetPos = targetPos;
            this.damage = damage;
            this.moveSpeedMod = moveSpeedMod;
            this.spellRank = spellRank;
        }

        public override void OnActivate()
        {
            SetNoRender(owner, true);
            SetForceRenderParticles(owner, true);
            SetGhosted(owner, true);
            SetTargetable(owner, false);
            SetSuppressCallForHelp(owner, true);
            SetIgnoreCallForHelp(owner, true);
            SetStealthed(owner, true);

            FaceDirection(owner, targetPos);
            var ai = (ObjAIBase)owner;
            SetSpell(ai, 0, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.GalioRighteousGustMissile));
        }

        public override void OnUpdateActions()
        {
            var ai = (ObjAIBase)owner;
            // A spell set this tick is still disabled and a cast would be dropped.
            if (!fired && ai.Spells[(int)SpellSlotType.ExtraSlots].Enabled)
            {
                fired = true;
                SpellCast(ai, default, targetPos, targetPos, 0, SpellSlotType.ExtraSlots, spellRank, true, true, false, false, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            SetInvulnerable(owner, false);
            ApplyDamage((ObjAIBase)owner, owner, 5000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, attacker);
        }

        public override void OnUpdateStats()
        {
            SetGhosted(owner, true);
            SetIgnoreCallForHelp(owner, true);
            SetSuppressCallForHelp(owner, true);
            SetStealthed(owner, true);
        }

        public override void OnSpellHit(AttackableUnit target)
        {
            ObjAIBase galio = GetBuffCasterUnit();
            if (galio == null)
            {
                return;
            }
            BreakSpellShields(target);
            ApplyDamage(galio, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, galio);
            SpellEffectCreate(out _, out _, "galio_windTunnel_unit_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    public class GalioRighteousGustMissile : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GalioRighteousGustMissile",
            BuffTextureName = "",
        };

        private readonly float moveSpeedMod;
        private EffectEmitter windVfxAlly;
        private EffectEmitter windVfxEnemy;
        private float lastTimeExecuted;
        private readonly ObjAIBase galio;

        public GalioRighteousGustMissile(ObjAIBase galio = null, float moveSpeedMod = 0.2f)
        {
            this.galio = galio;
            this.moveSpeedMod = moveSpeedMod;
        }

        public override void OnActivate()
        {
            SetNoRender(owner, false);
            SetGhosted(owner, true);
            SetTargetable(owner, false);
            SetSuppressCallForHelp(owner, true);
            SetIgnoreCallForHelp(owner, true);
            SetStealthed(owner, true);

            TeamId teamID = GetTeamID_CS(owner);
            Vector3 orientationPoint = GetPointByUnitFacingOffset(owner, 10000f, 0f);
            SpellEffectCreate(out windVfxAlly, out windVfxEnemy, "galio_windTunnel_rune.troy", "galio_windTunnel_rune_team_red.troy", teamID, 240, 0, TeamId.TEAM_UNKNOWN, default, default, false, default, "head", owner.Position3D, owner, default, default, false, false, false, false, false, orientationPoint);
        }

        public override void OnDeactivate(bool expired)
        {
            if (windVfxAlly != null) SpellEffectRemove(windVfxAlly);
            if (windVfxEnemy != null) SpellEffectRemove(windVfxEnemy);
            SetInvulnerable(owner, false);
            ApplyDamage((ObjAIBase)owner, owner, 5000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, attacker);
        }

        public override void OnUpdateStats()
        {
            SetGhosted(owner, true);
            SetSuppressCallForHelp(owner, true);
            SetIgnoreCallForHelp(owner, true);
            SetStealthed(owner, true);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(0.25f, ref lastTimeExecuted, true))
            {
                foreach (AttackableUnit unit in GetUnitsInArea(attacker, owner.Position3D, 175f,
                    SpellDataFlags.AffectFriends | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, nameof(Buffs.GalioRighteousGustMissile), false))
                {
                    if (unit != attacker && IsInFront(attacker, unit) && IsBehind(unit, attacker))
                    {
                        AddBuff(galio, unit, new Buffs.GalioRighteousGustHaste(moveSpeedMod), 1, 1, 0.35f, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
                        ApplyAssistMarker(galio, unit, 10);
                    }
                }
            }
        }
    }

    public class GalioRighteousGustHaste : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GalioRighteousGustHaste",
            BuffTextureName = "Galio_RighteousGust.dds",
        };

        private readonly float moveSpeedMod;
        private EffectEmitter buffVfxAlly;
        private EffectEmitter buffVfxEnemy;

        public GalioRighteousGustHaste(float moveSpeedMod = 0.2f)
        {
            this.moveSpeedMod = moveSpeedMod;
        }

        public override void OnActivate()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeedMod);
            TeamId teamID = GetTeamID_CS(owner);
            SpellEffectCreate(out buffVfxAlly, out _, "galio_windTunnel_speed_buf.troy", default, GetEnemyTeam(teamID), 0, 0, teamID, default, owner, false, owner, "root", default, owner, default, default, false, false, false, false, false);
            SpellEffectCreate(out buffVfxEnemy, out _, "galio_windTunnel_speed_buf_team_red.troy", default, teamID, 0, 0, GetEnemyTeam(teamID), default, owner, false, owner, "root", default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (buffVfxAlly != null) SpellEffectRemove(buffVfxAlly);
            if (buffVfxEnemy != null) SpellEffectRemove(buffVfxEnemy);
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeedMod);
        }
    }

    public class GalioIdolOfDurand : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GalioIdolOfDurand",
            BuffTextureName = "Galio_IdolOfDurand.dds",
            NonDispellable = true,
        };

        private readonly float baseDamage;
        private readonly float apRatio;
        private readonly float perHitBonus;
        private readonly float maxBonus;
        private readonly float drFraction;
        private int hitCount;
        private float lastTimeExecuted;
        private EffectEmitter areaVfxAlly;
        private EffectEmitter areaVfxEnemy;
        private EffectEmitter channelVfx;
        private readonly HashSet<AttackableUnit> taunted = new();

        public GalioIdolOfDurand(float baseDamage = 220f, float apRatio = 0.6f, float perHitBonus = 0.05f, float maxBonus = 0.40f, float drFraction = 0.50f)
        {
            this.baseDamage = baseDamage;
            this.apRatio = apRatio;
            this.perHitBonus = perHitBonus;
            this.maxBonus = maxBonus;
            this.drFraction = drFraction;
        }

        public override void OnActivate()
        {
            hitCount = 0;
            taunted.Clear();
            TeamId teamID = GetTeamID_CS(owner);
            SpellEffectCreate(out areaVfxAlly, out areaVfxEnemy, "galio_beguilingStatue_taunt_indicator_team_green.troy", "galio_beguilingStatue_taunt_indicator_team_red.troy", teamID, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            SpellEffectCreate(out channelVfx, out _, "galio_talion_channel.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            TeamId teamID = GetTeamID_CS(owner);
            if (channelVfx != null) SpellEffectRemove(channelVfx);
            if (areaVfxAlly != null) SpellEffectRemove(areaVfxAlly);
            if (areaVfxEnemy != null) SpellEffectRemove(areaVfxEnemy);

            SpellEffectCreate(out _, out _, "galio_talion_breakout.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            SpellEffectCreate(out _, out _, "galio_builingStatue_impact_01.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            var ai = (ObjAIBase)owner;
            float bonusMultiplier = 1f + Math.Min(hitCount * perHitBonus, maxBonus);
            float totalDamage = (baseDamage + GetFlatMagicDamageMod(owner) * apRatio) * bonusMultiplier;

            foreach (AttackableUnit unit in GetUnitsInArea(ai, owner.Position3D, 575f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                BreakSpellShields(unit);
                ApplyDamage(ai, unit, totalDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, ai);
                SpellEffectCreate(out _, out _, "galio_builingStatue_unit_impact_01.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }

            // The taunt ends with the statue, also for units no longer in range.
            foreach (AttackableUnit unit in taunted)
            {
                SpellBuffRemove(unit, "Taunt", ai, 0);
                SpellBuffRemove(unit, nameof(Buffs.GalioIdolOfDurandTaunt), ai, 0);
            }
        }

        public void Taunted(AttackableUnit unit)
        {
            taunted.Add(unit);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(0.5f, ref lastTimeExecuted, false))
            {
                var ai = (ObjAIBase)owner;
                foreach (AttackableUnit unit in GetUnitsInArea(ai, owner.Position3D, 550f,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, nameof(Buffs.GalioIdolOfDurandMarker), false))
                {
                    if (ApiFunctionManager.IsWard(unit))
                    {
                        continue;
                    }
                    ApplyAssistMarker(ai, unit, 10);
                    AddBuff(ai, unit, new Buffs.GalioIdolOfDurandMarker(), 1, 1, 2f, BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                    BreakSpellShields(unit);
                    float remaining = Math.Min(1.5f, GetBuffRemainingDuration(owner, nameof(Buffs.GalioIdolOfDurand)));
                    ApplyTaunt(ai, unit, remaining);
                    taunted.Add(unit);
                    AddBuff(ai, unit, new Buffs.GalioIdolOfDurandTaunt(), 1, 1, remaining, BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                }
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType != DamageType.DAMAGE_TYPE_TRUE)
            {
                damageAmount *= (1f - drFraction);
            }
            if (damageSource != DamageSource.DAMAGE_SOURCE_PERIODIC && damageSource != DamageSource.DAMAGE_SOURCE_INTERNALRAW)
            {
                hitCount++;
            }
        }
    }

    public class GalioIdolOfDurandMarker : BuffScript
    {
    }

    public class GalioIdolOfDurandTaunt : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffTextureName = "Galio_IdolOfDurand.dds",
        };

        private EffectEmitter tauntVfx;

        public override void OnActivate()
        {
            SpellEffectCreate(out tauntVfx, out _, "galio_taunt_unit_indicator.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "head", default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (tauntVfx != null)
            {
                SpellEffectRemove(tauntVfx);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptGalio : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [3, 0, 2];    // R -> Q -> E (W shield handled defensively)
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.22f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.GalioRunicSkin(), 1, 1, 25000f, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
