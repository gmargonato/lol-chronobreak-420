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
    // Patch 4.20 Tryndamere — Battle Fury, Bloodlust, Mocking Shout, Spinning Slash, Undying Rage.

    // Q — Bloodlust
    public class Bloodlust : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;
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
            float ap = GetFlatMagicDamageMod(owner);
            float baseHeal = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (20f + 10f * rank); // 30/40/50/60/70
            float healPerFury = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : (0.05f + 0.45f * rank); // 0.5/0.95/1.4/1.85/2.3
            float apRatio = data.Coefficient > 0 ? data.Coefficient : 0.3f;
            float apPerFury = data.Coefficient2 > 0 ? data.Coefficient2 : 0.012f;

            float fury = Math.Max(0f, GetPAR(owner, PrimaryAbilityResourceType.Battlefury));
            if (fury > 0f)
            {
                IncPAR(owner, -fury, PrimaryAbilityResourceType.Battlefury);
            }

            float totalHeal = baseHeal + ap * apRatio + fury * (healPerFury + ap * apPerFury);
            IncHealth(owner, totalHeal, owner);

            SpellEffectCreate(out _, out _, "Tryndamere_Heal.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
        }
    }

    // W — Mocking Shout
    public class MockingShout : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        private const float Radius = 850f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float adReduction = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (5f + 15f * rank); // 20/35/50/65/80
            float slowPct = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (22.5f + 7.5f * rank)) / 100f; // 30..60%
            float dur = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 4f;

            SpellEffectCreate(out _, out _, "TryndamereTaunt.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            foreach (var enemy in GetUnitsInArea(owner, GetUnitPosition(owner), Radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (IsDead(enemy)) continue;
                BreakSpellShields(enemy);

                AddBuff(owner, enemy, new Buffs.MockingShoutAD(adReduction), 1, 1, dur,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);

                // IsBehind(enemy, owner) is true when owner is behind enemy (enemy facing away)
                if (IsBehind(enemy, owner))
                {
                    AddBuff(owner, enemy, new Buffs.MockingShoutSlow(slowPct), 1, 1, dur,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }
    }

    // E — Spinning Slash
    public class slashCast : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        private const float MaxDashRange = 660f;
        private const float DashSpeed = 900f;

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
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (40f + 30f * rank); // 70/100/130/160/190
            float bonusAd = GetFlatPhysicalDamageMod(owner);
            float ap = GetFlatMagicDamageMod(owner);
            float damage = baseDmg + bonusAd * 1.2f + ap * (data.Coefficient > 0 ? data.Coefficient : 1.0f);
            float furyPerHit = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 2f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            if (delta.LengthSquared() < 0.001f) delta = owner.Direction;
            float dist = Math.Clamp(delta.Length(), 125f, MaxDashRange);
            Vector3 dest = start + Vector3.Normalize(delta) * dist;
            dest.Y = start.Y;

            FaceDirection(owner, dest);
            float dashDur = Math.Max(0.25f, dist / DashSpeed + 0.1f);
            AddBuff(owner, owner, new Buffs.TryndamereSlashActive(damage, furyPerHit), 1, 1, dashDur,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            Move(owner, dest, DashSpeed, 0f, 0f);
        }
    }

    // ExtraSpell1 — Slash
    public class Slash : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // R — Undying Rage (castable while CC'd)
    public class UndyingRage : SpellScript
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

        public override bool CanCast() => true;

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float furyGain = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (25f + 25f * rank); // 50/75/100
            float minHp = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 1f;
            float dur = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 5f;

            IncPAR(owner, furyGain, PrimaryAbilityResourceType.Battlefury);
            AddBuff(owner, owner, new Buffs.UndyingRage(minHp), 1, 1, dur,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    // Passive — Battle Fury (+0.35% Crit/Fury, +5/AA, +10/Crit, +10/Kill) + Bloodlust Passive AD + E Crit CDR
    public class BattleFury : BuffScript
    {
        private float lastCombatTime;
        private float lastDecayTime;
        private EffectEmitter? flame;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BattleFury",
            BuffTextureName = "Tryndamere_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            lastCombatTime = GetGameTime();
            lastDecayTime = GetGameTime();
        }

        public override void OnDeactivate(bool expired) => ShowFlame(false);

        // The red sparks: there as long as he has Fury. They burn until they are removed.
        private void ShowFlame(bool show)
        {
            if (show && flame == null)
            {
                SpellEffectCreate(out flame, out _, "Tryndamere_Base_BloodLust_Flame.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                    false, false, false, false, false);
            }
            else if (!show && flame != null)
            {
                SpellEffectRemove(flame);
                flame = null;
            }
        }

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase trynd) return;

            // Battle Fury crit chance: +0.35% per Fury (35% at 100 Fury)
            float fury = Math.Clamp(GetPAR(trynd, PrimaryAbilityResourceType.Battlefury), 0f, 100f);
            IncFlatCritChanceMod(trynd, fury * 0.0035f);

            // Bloodlust passive AD: flat + missing HP% scaling
            int qRank = GetSlotSpellLevel(trynd, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (qRank > 0)
            {
                int r = Math.Clamp(qRank, 1, 5);
                var qData = trynd.Spells.Q.Data;
                float flatAd = qData.Effect1Amount[r] > 0 ? qData.Effect1Amount[r] : (5f * r); // 5/10/15/20/25
                float perPct = qData.Effect2Amount[r] > 0 ? qData.Effect2Amount[r] : (0.10f + 0.05f * r); // 0.15..0.35
                float missingPct = (1f - Math.Clamp(GetHealthPercent(trynd), 0f, 1f)) * 100f;
                IncFlatPhysicalDamageMod(trynd, flatAd + missingPct * perPct);
            }
        }

        public override void OnUpdateActions()
        {
            ShowFlame(!IsDead(owner) && GetPAR(owner, PrimaryAbilityResourceType.Battlefury) >= 3f);
            if (IsDead(owner)) return;
            float now = GetGameTime();
            // Decay 5 Fury per second after 8 seconds out of combat
            if (now - lastCombatTime >= 8.0f && now - lastDecayTime >= 1.0f)
            {
                lastDecayTime = now;
                float fury = GetPAR(owner, PrimaryAbilityResourceType.Battlefury);
                if (fury > 0f)
                {
                    IncPAR(owner, -Math.Min(5f, fury), PrimaryAbilityResourceType.Battlefury);
                }
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target == null) return;
            if (owner is not ObjAIBase trynd) return;

            lastCombatTime = GetGameTime();
            bool isCrit = hitResult == HitResult.HIT_Critical;
            IncPAR(trynd, isCrit ? 10f : 5f, PrimaryAbilityResourceType.Battlefury);

            // Spinning Slash cooldown reduction on crit: -1s (-2s vs champions)
            if (isCrit)
            {
                int eRank = GetSlotSpellLevel(trynd, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (eRank > 0)
                {
                    float eCd = GetSlotSpellCooldownTime(trynd, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                    if (eCd > 0f)
                    {
                        float cdr = target is Champion ? 2.0f : 1.0f;
                        SetSlotSpellCooldownTimeVer2(Math.Max(0f, eCd - cdr), 2, SpellSlotType.SpellSlots,
                            SpellbookType.SPELLBOOK_CHAMPION, trynd, false);
                    }
                }
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            lastCombatTime = GetGameTime();
            IncPAR(owner, 10f, PrimaryAbilityResourceType.Battlefury);
        }

        public override void OnTakeDamage(ObjAIBase dmgAttacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageAmount > 0f) lastCombatTime = GetGameTime();
        }
    }

    public class MockingShoutAD : BuffScript
    {
        private readonly float adReduction;

        public MockingShoutAD(float adReduction = 20f) => this.adReduction = adReduction;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MockingShout",
            BuffTextureName = "Tryndamere_W.dds",
        };

        public override void OnUpdateStats() => IncFlatPhysicalDamageMod(owner, -adReduction);
    }

    public class MockingShoutSlow : BuffScript
    {
        private readonly float slowPct;

        public MockingShoutSlow(float slowPct = 0.30f) => this.slowPct = slowPct;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            // The client shows the chicken and the slow of this buff by itself.
            BuffName = "MockingShoutSlow",
            BuffTextureName = "Tryndamere_W.dds",
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, -slowPct);
    }

    public class TryndamereSlashActive : BuffScript
    {
        private readonly float damage;
        private readonly float furyPerHit;
        private readonly HashSet<uint> hitUnits = new();
        private EffectEmitter? fx;

        public TryndamereSlashActive(float damage = 70f, float furyPerHit = 2f)
        {
            this.damage = damage;
            this.furyPerHit = furyPerHit;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TryndamereSlash",
            BuffTextureName = "Tryndamere_E.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "Slash.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
            // The dash replaces the spin of the cast with his run.
            owner.PlayAnimation("Spell3", 0, speedScale: 1, flags: AnimationFlags.Lock);
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
            owner.StopAnimation("Spell3", fade: true);
        }

        public override void OnMoveEnd() => SpellBuffRemoveCurrent(owner);

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase trynd || IsDead(trynd)) return;

            foreach (var enemy in GetUnitsInArea(trynd, GetUnitPosition(trynd), 225f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(enemy) || !hitUnits.Add(enemy.NetId)) continue;

                BreakSpellShields(enemy);
                ApplyDamage(trynd, enemy, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, trynd);
                IncPAR(trynd, furyPerHit, PrimaryAbilityResourceType.Battlefury);
            }
        }
    }

    // Named as the client's own buff, which gives it the icon with the timer.
    public class UndyingRage : BuffScript
    {
        private readonly float minHp;
        private float lastShown = float.MinValue;

        public UndyingRage(float minHp = 1f) => this.minHp = Math.Max(1f, minHp);

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "C_BUFFBONE_GLB_LAYOUT_LOC", "L_BUFFBONE_GLB_FOOT_LOC", "R_BUFFBONE_GLB_FOOT_LOC" },
            AutoBuffActivateEffect = new[] { "UndyingRage_buf.troy", "UndyingRage_glow.troy", "UndyingRage_glow.troy" },
            BuffName = "UndyingRage",
            BuffTextureName = "Tryndamere_R.dds",
            NonDispellable = true,
        };

        public override void OnActivate() => OverrideAnimation("Run", "Run2", owner);
        public override void OnDeactivate(bool expired) => ClearOverrideAnimation("Run", owner);

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            float hp = GetHealth(owner);
            if (hp - damageAmount < minHp)
            {
                damageAmount = Math.Max(0f, hp - minHp);
                if (GetGameTime() - lastShown >= 1f)
                {
                    lastShown = GetGameTime();
                    ApiHandlers.PacketNotifier.NotifyDisplayFloatingText(new FloatingTextData(owner, "Can't die!", FloatTextType.Invulnerable, 1073741833));
                }
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptTryndamere : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [2, 1];       // E -> W (Q heal & R undying rage handled defensively)
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.BattleFury(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1,
                true, false, false, false, false, false);
        }
    }
}
