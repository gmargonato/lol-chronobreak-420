#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Patch 4.20 Shen — Ki Strike, Vorpal Blade, Feint, Shadow Dash, Stand United.

    // Q — Vorpal Blade
    public class ShenVorpalStar : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || IsDead(target)) return;

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (20f + 40f * rank); // 60/100/140/180/220
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.6f);

            float baseHeal = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (2f + 4f * rank); // 6/10/14/18/22
            float maxHpRatio = (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 1.5f) / 100f;
            float totalHeal = baseHeal + GetMaxHealth(owner) * maxHpRatio;
            float markDur = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 5f;
            float hotDur = data.Effect5Amount[rank] > 0 ? data.Effect5Amount[rank] : 3f;

            SpellEffectCreate(out _, out _, "shen_vorpalStar_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default,
                true, false, false, false, false);

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);

            if (IsDead(target))
            {
                // Killing an enemy with Vorpal Blade restores 33% of heal immediately
                IncHealth(owner, totalHeal * 0.33f, owner);
                SpellEffectCreate(out _, out _, "shen_vorpalStar_lifetap_tar_02.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                    true, false, false, false, false);
            }
            else
            {
                AddBuff(owner, target, new Buffs.ShenVorpalMark(totalHeal, hotDur), 1, 1, markDur,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }
    }

    // W — Feint
    public class ShenFeint : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseShield = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (20f + 40f * rank); // 60/100/140/180/220
            float shieldAmt = baseShield + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.6f);
            float dur = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 3f;

            AddBuff(owner, owner, new Buffs.ShenFeintShield(shieldAmt), 1, 1, dur,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // E — Shadow Dash
    public class ShenShadowDash : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        private const float MaxDashRange = 600f;
        private const float DashSpeed = 1250f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float tauntDur = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : 1.5f;
            float energyRefund = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 40f;
            float dmgRedPct = (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 50f) / 100f;
            float baseDmg = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : (15f + 35f * rank); // 50/85/120/155/190
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.5f);

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            if (delta.LengthSquared() < 0.001f) delta = owner.Direction;
            float dist = Math.Clamp(delta.Length(), 150f, MaxDashRange);
            Vector3 dest = start + Vector3.Normalize(delta) * dist;
            dest.Y = start.Y;

            FaceDirection(owner, dest);
            SpellEffectCreate(out _, out _, "Shen_shadowdash_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            float dashDur = Math.Max(0.25f, dist / DashSpeed + 0.1f);
            AddBuff(owner, owner, new Buffs.ShenShadowDashActive(damage, tauntDur, energyRefund, dmgRedPct), 1, 1, dashDur,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            Move(owner, dest, DashSpeed, 0f, 0f);
        }
    }

    // R — Stand United
    public class ShenStandUnited : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        private AttackableUnit? channelTarget;
        private EffectEmitter? shenFx;
        private EffectEmitter? targetFx;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = false,
            ChannelDuration = 3.0f,
        };

        public override void ChannelingStart()
        {
            channelTarget = target;
            if (channelTarget == null || IsDead(channelTarget) || channelTarget == owner) return;

            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float baseShield = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (-50f + 300f * rank); // 250/550/850
            float shieldAmt = baseShield + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 1.35f);

            AddBuff(owner, channelTarget, new Buffs.ShenStandUnitedShield(shieldAmt), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            ApplyAssistMarker(owner, channelTarget, 10f);

            SpellEffectCreate(out shenFx, out _, "ShenTeleport_v2.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
            SpellEffectCreate(out targetFx, out _, "shen_Teleport_target_v2.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, channelTarget, false, channelTarget, default, default, channelTarget, default, default,
                false, false, false, false, false);
        }

        public override void ChannelingSuccessStop()
        {
            CleanupEffects();
            if (channelTarget != null && !IsDead(channelTarget) && !IsDead(owner))
            {
                Vector3 allyPos = GetUnitPosition(channelTarget);
                Vector3 dir = channelTarget.Direction;
                dir.Y = 0;
                if (dir.LengthSquared() < 0.001f) dir = Vector3.UnitZ;
                Vector3 dest = allyPos - Vector3.Normalize(dir) * 100f;
                dest.Y = allyPos.Y;

                TeleportToPosition(owner, dest);
                SpellEffectCreate(out _, out _, "ShenPoof.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                    true, false, false, false, false);
            }
            channelTarget = null;
        }

        public override void ChannelingCancelStop()
        {
            CleanupEffects();
            channelTarget = null;
        }

        private void CleanupEffects()
        {
            shenFx?.SetToRemove();
            targetFx?.SetToRemove();
            shenFx = null;
            targetFx = null;
        }
    }

    // ExtraSpell1 — ShenKiAttack
    public class ShenKiAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    // Passive — Ki Strike (9s CD, -1s per AA, -2s per AA while Feint active)
    public class ShenWayOfTheNinjaMarker : BuffScript
    {
        private const float BaseCooldown = 9.0f;
        private float nextReadyTime;
        private bool isReady = true;
        private EffectEmitter? readyFx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShenWayOfTheNinjaMarker",
            BuffTextureName = "Shen_KiStrike.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            isReady = true;
            nextReadyTime = GetGameTime();
            ShowReadyFx();
        }

        public override void OnDeactivate(bool expired)
        {
            readyFx?.SetToRemove();
            readyFx = null;
        }

        public override void OnUpdateActions()
        {
            if (isReady || IsDead(owner)) return;
            if (GetGameTime() >= nextReadyTime)
            {
                isReady = true;
                ShowReadyFx();
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target == null || IsDead(target)) return;
            if (owner is not ObjAIBase shen) return;

            if (!isReady)
            {
                float reduction = GetBuffCountFromAll(shen, nameof(ShenFeintShield)) > 0 ? 2.0f : 1.0f;
                nextReadyTime -= reduction;
                if (GetGameTime() >= nextReadyTime)
                {
                    isReady = true;
                    ShowReadyFx();
                }
                return;
            }

            if (target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }

            // Consume Ki Strike
            isReady = false;
            nextReadyTime = GetGameTime() + BaseCooldown;
            readyFx?.SetToRemove();
            readyFx = null;

            int lvl = Math.Clamp(GetLevel(shen), 1, 18);
            float bonusHp = GetFlatHPPoolMod(shen);
            float bonusDmg = 4f + 4f * lvl + bonusHp * 0.10f;
            float energyGain = lvl >= 13 ? 30f : (lvl >= 7 ? 20f : 10f);

            IncPAR(shen, energyGain, PrimaryAbilityResourceType.Energy);
            ApplyDamage(shen, target, bonusDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                1, 0, 0, false, false, shen);

            SpellEffectCreate(out _, out _, "shen_kiStrike_tar.troy", default, GetTeamID_CS(shen), 10, 0,
                TeamId.TEAM_UNKNOWN, default, shen, false, target, default, default, target, default, default,
                true, false, false, false, false);
        }

        private void ShowReadyFx()
        {
            readyFx?.SetToRemove();
            SpellEffectCreate(out readyFx, out _, "shen_kiStrike_ready_indicator.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }
    }

    public class ShenVorpalMark : BuffScript
    {
        private readonly float totalHeal;
        private readonly float hotDuration;

        public ShenVorpalMark(float totalHeal = 20f, float hotDuration = 3f)
        {
            this.totalHeal = totalHeal;
            this.hotDuration = hotDuration;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShenVorpalMark",
            BuffTextureName = "Shen_VorpalBlade.dds",
        };

        public override void OnTakeDamage(ObjAIBase dmgAttacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (dmgAttacker == null || IsDead(dmgAttacker) || damageAmount <= 0f) return;
            if (GetTeamID_CS(dmgAttacker) != GetTeamID_CS(attacker)) return;
            if (dmgAttacker is not Champion) return;

            AddBuff(attacker, dmgAttacker, new ShenVorpalHeal(totalHeal, hotDuration), 1, 1, hotDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.HEAL, 0, true, false, false);
        }
    }

    public class ShenVorpalHeal : BuffScript
    {
        private readonly float totalHeal;
        private readonly float duration;
        private float lastTick;

        public ShenVorpalHeal(float totalHeal = 20f, float duration = 3f)
        {
            this.totalHeal = totalHeal;
            this.duration = duration > 0 ? duration : 3f;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShenVorpalHeal",
            BuffTextureName = "Shen_VorpalBlade.dds",
        };

        public override void OnActivate()
        {
            lastTick = GetGameTime();
            SpellEffectCreate(out _, out _, "shen_vorpalStar_lifetap_tar_02.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            if (IsDead(owner)) return;
            float now = GetGameTime();
            if (now - lastTick >= 0.5f)
            {
                lastTick = now;
                float tickHeal = totalHeal * (0.5f / duration);
                IncHealth(owner, tickHeal, attacker);
            }
        }
    }

    public class ShenFeintShield : BuffScript
    {
        private readonly float amount;
        private Shield? shield;
        private EffectEmitter? fx;

        public ShenFeintShield(float amount = 60f) => this.amount = amount;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShenFeint",
            BuffTextureName = "Shen_Feint.dds",
        };

        public override void OnActivate()
        {
            shield = AddShield(attacker, owner, amount, true, true);
            SpellEffectCreate(out fx, out _, "shen_Feint_self.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
            if (shield != null) RemoveShield(owner, shield);
        }

        public override void OnUpdateActions()
        {
            if (shield != null && shield.Amount <= 0f) SpellBuffRemoveCurrent(owner);
        }
    }

    public class ShenShadowDashActive : BuffScript
    {
        private readonly float damage;
        private readonly float tauntDur;
        private readonly float energyRefund;
        private readonly float dmgRedPct;
        private readonly HashSet<uint> hitUnits = new();
        private EffectEmitter? trailFx;

        public ShenShadowDashActive(float damage = 50f, float tauntDur = 1.5f, float energyRefund = 40f, float dmgRedPct = 0.5f)
        {
            this.damage = damage;
            this.tauntDur = tauntDur;
            this.energyRefund = energyRefund;
            this.dmgRedPct = dmgRedPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShenShadowDash",
            BuffTextureName = "Shen_ShadowDash.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out trailFx, out _, "shen_shadowDash_mis.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
            owner.PlayAnimation("Dash", 0, speedScale: 1, flags: AnimationFlags.Lock);
        }

        public override void OnDeactivate(bool expired)
        {
            trailFx?.SetToRemove();
            owner.StopAnimation("Dash", fade: true);
        }

        public override void OnMoveEnd() => SpellBuffRemoveCurrent(owner);

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase shen || IsDead(shen)) return;

            foreach (var enemy in GetUnitsInArea(shen, GetUnitPosition(shen), 150f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (IsDead(enemy) || !hitUnits.Add(enemy.NetId)) continue;

                BreakSpellShields(enemy);
                ApplyDamage(shen, enemy, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, shen);
                ApplyTaunt(shen, enemy, tauntDur);
                AddBuff(shen, enemy, new ShenShadowDashTauntDebuff(dmgRedPct), 1, 1, tauntDur,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);

                IncPAR(shen, energyRefund, PrimaryAbilityResourceType.Energy);
                SpellEffectCreate(out _, out _, "shen_shadowDash_unit_impact.troy", default, GetTeamID_CS(shen), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, shen, false, enemy, default, default, enemy, default, default,
                    true, false, false, false, false);
            }
        }
    }

    public class ShenShadowDashTauntDebuff : BuffScript
    {
        private readonly float dmgRedPct;

        public ShenShadowDashTauntDebuff(float dmgRedPct = 0.5f) => this.dmgRedPct = dmgRedPct;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShenShadowDashTaunt",
            BuffTextureName = "Shen_ShadowDash.dds",
        };

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageSource == DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                damageAmount *= (1f - dmgRedPct);
            }
        }
    }

    public class ShenStandUnitedShield : BuffScript
    {
        private readonly float amount;
        private Shield? shield;
        private EffectEmitter? fx;

        public ShenStandUnitedShield(float amount = 250f) => this.amount = amount;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ShenStandUnitedShield",
            BuffTextureName = "Shen_StandUnited.dds",
        };

        public override void OnActivate()
        {
            shield = AddShield(attacker, owner, amount, true, true);
            SpellEffectCreate(out fx, out _, "Shen_StandUnited_shield_v2.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
            if (shield != null) RemoveShield(owner, shield);
        }

        public override void OnUpdateActions()
        {
            if (shield != null && shield.Amount <= 0f) SpellBuffRemoveCurrent(owner);
        }
    }
}

namespace CharScripts
{
    public class CharScriptShen : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [2, 0, 1];    // E -> Q -> W; exclude R
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override int BotSpikeLevel => 3;
        public override float BotEscapeHealth => 0.28f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.ShenWayOfTheNinjaMarker(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1,
                true, false, false, false, false, false);
        }
    }
}
