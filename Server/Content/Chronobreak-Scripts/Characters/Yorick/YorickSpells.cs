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
    // Patch 4.20 Yorick — Unholy Covenant, Omen of War, Omen of Pestilence, Omen of Famine, Omen of Death.

    // Q — Omen of War
    public class YorickSpectral : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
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
            float bonusDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (30f * rank); // 30/60/90/120/150
            float ghoulBonusDmg = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (8f * rank); // 8/16/24/32/40
            float msPct = (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (10f + 5f * rank)) / 100f; // 15..35%

            CancelAutoAttack(owner, true);
            AddBuff(owner, owner, new Buffs.YorickSpectralEmpower(bonusDmg, ghoulBonusDmg, msPct), 1, 1, 10f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // W — Omen of Pestilence
    public class YorickDecayed : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        private const float ExplosionRadius = 200f;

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
            float burstSlowPct = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (15f + 5f * rank)) / 100f; // 20..40%
            float baseDmg = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (25f + 35f * rank); // 60/95/130/165/200
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 1.0f);
            float auraSlowPct = (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (7.5f + 2.5f * rank)) / 100f; // 10..20%

            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 start = GetUnitPosition(owner);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            if (delta.Length() > 600f)
            {
                targetPos = start + Vector3.Normalize(delta) * 600f;
            }
            targetPos.Y = start.Y;

            SpellEffectCreate(out _, out _, "yorick_necroExplosion.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, targetPos, default, default, targetPos,
                true, false, false, false, false);

            foreach (var enemy in GetUnitsInArea(owner, targetPos, ExplosionRadius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(enemy)) continue;
                BreakSpellShields(enemy);
                ApplyDamage(owner, enemy, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
                AddBuff(owner, enemy, new Buffs.YorickDecayedSlow(burstSlowPct), 1, 1, 1.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }

            // Summon Decayed Ghoul (35% of Yorick's AD & HP, 5s lifetime)
            var ghoul = SpawnMinion("Decayed Ghoul", "YorickDecayedGhoul", "Minion.lua", targetPos, GetTeamID_CS(owner),
                false, false, false, false, false, false, 0, false, false, owner as Champion);
            if (ghoul != null)
            {
                AddBuff(owner, ghoul, new Buffs.YorickGhoulBrain(Buffs.YorickGhoulKind.Decayed, 0f, 0f, auraSlowPct), 1, 1, 5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }
    }

    // E — Omen of Famine
    public class YorickRavenous : SpellScript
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
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (25f + 30f * rank); // 55/85/115/145/175
            float bonusAd = GetFlatPhysicalDamageMod(owner);
            float damage = baseDmg + bonusAd * 1.0f;
            float healRatio = (data.Effect5Amount[rank] > 0 ? data.Effect5Amount[rank] : 40f) / 100f;

            SpellEffectCreate(out _, out _, "yorick_ravenousGhoul_cas_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default,
                true, false, false, false, false);

            BreakSpellShields(target);
            float healthBefore = target.Stats.CurrentHealth;
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);

            // Heals from the damage actually dealt, not the pre-mitigation number.
            IncHealth(owner, Math.Clamp(healthBefore - target.Stats.CurrentHealth, 0f, healthBefore) * healRatio, owner);
            SpellEffectCreate(out _, out _, "yorick_ravenousGhoul_activeHeal.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            // Summon Ravenous Ghoul behind target
            Vector3 tPos = GetUnitPosition(target);
            Vector3 toTarget = tPos - GetUnitPosition(owner);
            toTarget.Y = 0;
            Vector3 dir = toTarget.LengthSquared() > 0.001f ? Vector3.Normalize(toTarget) : Vector3.UnitZ;
            Vector3 spawnPos = tPos + dir * 100f;
            spawnPos.Y = tPos.Y;

            var ghoul = SpawnMinion("Ravenous Ghoul", "YorickRavenousGhoul", "Minion.lua", spawnPos, GetTeamID_CS(owner),
                false, false, false, false, false, false, 0, false, false, owner as Champion);
            if (ghoul != null)
            {
                AddBuff(owner, ghoul, new Buffs.YorickGhoulBrain(Buffs.YorickGhoulKind.Ravenous, 0f, 0f, 0f), 1, 1, 5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }
    }

    // R — Omen of Death
    public class YorickReviveAlly : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override bool? BotHelpsAllies => true;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion ally || ally.Team != owner.Team || ally.Stats.IsDead) return false;
            float allyHp = ally.Stats.HealthPoints.Total > 0 ? ally.Stats.CurrentHealth / ally.Stats.HealthPoints.Total : 1f;
            if (allyHp > 0.45f) return false;
            foreach (var obj in GetUnitsInArea(owner, ally.Position3D, 900f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (obj is Champion && !obj.Stats.IsDead) return true;
            }
            return false;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || IsDead(target) || target is not Champion ally) return;

            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float adRatio = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (30f + 15f * rank)) / 100f; // 45/60/75%
            float dur = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 10f;

            Vector3 allyPos = GetUnitPosition(ally);
            Vector3 spawnPos = allyPos + new Vector3(100f, 0f, 0f);
            spawnPos.Y = allyPos.Y;

            var revenant = CloneUnitPet(ally, nameof(Buffs.YorickRARevive), dur, spawnPos, 0f, 0f, false);
            if (revenant != null)
            {
                AddBuff(owner, revenant, new Buffs.YorickRevenantBrain(adRatio), 1, 1, dur,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                AddBuff(owner, ally, new Buffs.YorickReviveAllyMark(revenant, dur), 1, 1, dur,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                ApplyAssistMarker(owner, ally, 10f);
            }
        }
    }

    // ExtraSpell1..4 stubs
    public class YorickSummonDecayed : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class YorickSummonRavenous : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class YorickSummonSpectral : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class YorickRARevive : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
}

namespace Buffs
{
    public enum YorickGhoulKind { Spectral, Decayed, Ravenous }

    // Passive — Unholy Covenant (+5% AA dmg & +5% DR per active summon; ghouls have 35% of Yorick's AD & HP)
    public class YorickUnholySymbiosis : BuffScript
    {
        private static readonly Dictionary<uint, HashSet<uint>> ActiveSummons = new();

        static YorickUnholySymbiosis()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => ActiveSummons.Remove(c.NetId);
        }

        public static void Reset(uint yorickNetId) => ActiveSummons[yorickNetId] = new HashSet<uint>();

        public static void RegisterSummon(uint yorickNetId, uint summonNetId)
        {
            if (!ActiveSummons.TryGetValue(yorickNetId, out var set))
            {
                set = new HashSet<uint>();
                ActiveSummons[yorickNetId] = set;
            }
            set.Add(summonNetId);
        }

        public static void UnregisterSummon(uint yorickNetId, uint summonNetId)
        {
            if (ActiveSummons.TryGetValue(yorickNetId, out var set))
            {
                set.Remove(summonNetId);
            }
        }

        public static int GetSummonCount(uint yorickNetId)
        {
            return ActiveSummons.TryGetValue(yorickNetId, out var set) ? set.Count : 0;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "YorickUnholySymbiosis",
            BuffTextureName = "YorickUnholyCovenant.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK) return;
            int count = GetSummonCount(owner.NetId);
            if (count > 0)
            {
                damageAmount *= (1f + 0.05f * count);
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            int count = GetSummonCount(owner.NetId);
            if (count > 0)
            {
                damageAmount *= Math.Max(0.5f, 1f - 0.05f * count);
            }
        }
    }

    public class YorickSpectralEmpower : BuffScript
    {
        private readonly float bonusDmg;
        private readonly float ghoulBonusDmg;
        private readonly float msPct;
        private EffectEmitter? fx;

        public YorickSpectralEmpower(float bonusDmg = 30f, float ghoulBonusDmg = 8f, float msPct = 0.15f)
        {
            this.bonusDmg = bonusDmg;
            this.ghoulBonusDmg = ghoulBonusDmg;
            this.msPct = msPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "YorickSpectral",
            BuffTextureName = "YorickOmenOfWar.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "yorick_spectralGhoul_attack_buf_self.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => fx?.SetToRemove();

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target == null || owner is not ObjAIBase yorick) return;
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;

            // Bonus physical damage: Effect1 + 0.2 total AD (total 1.2 AD + Effect1)
            float extra = bonusDmg + GetTotalAttackDamage(yorick) * 0.2f;
            damageAmount += extra;

            SpellEffectCreate(out _, out _, "yorick_spectralGhoul_attack_buf_tar.troy", default, GetTeamID_CS(yorick), 10, 0,
                TeamId.TEAM_UNKNOWN, default, yorick, false, target, default, default, target, default, default,
                true, false, false, false, false);

            // Summon Spectral Ghoul if target is not a building
            if (!ApiFunctionManager.IsStructure(target) && !ApiFunctionManager.IsWard(target))
            {
                Vector3 pos = GetUnitPosition(target);
                var ghoul = SpawnMinion("Spectral Ghoul", "YorickSpectralGhoul", "Minion.lua", pos, GetTeamID_CS(yorick),
                    false, false, false, false, false, false, 0, false, false, yorick as Champion);
                if (ghoul != null)
                {
                    AddBuff(yorick, ghoul, new YorickGhoulBrain(YorickGhoulKind.Spectral, ghoulBonusDmg, msPct, 0f), 1, 1, 5f,
                        BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                    AddBuff(yorick, yorick, new YorickSpectralSpeedBuff(msPct, ghoul), 1, 1, 5f,
                        BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
                }
            }

            SpellBuffRemoveCurrent(yorick);
        }
    }

    public class YorickSpectralSpeedBuff : BuffScript
    {
        private readonly float msPct;
        private readonly AttackableUnit? ghoul;
        private EffectEmitter? fx;

        public YorickSpectralSpeedBuff(float msPct = 0.15f, AttackableUnit? ghoul = null)
        {
            this.msPct = msPct;
            this.ghoul = ghoul;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "YorickSpectralSpeed",
            BuffTextureName = "YorickOmenOfWar.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "yorick_spectralGhoul_speed_buf.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => fx?.SetToRemove();
        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, msPct);

        public override void OnUpdateActions()
        {
            if (ghoul == null || IsDead(ghoul))
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class YorickDecayedSlow : BuffScript
    {
        private readonly float slowPct;

        public YorickDecayedSlow(float slowPct = 0.20f) => this.slowPct = slowPct;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "YorickDecayedSlow",
            BuffTextureName = "YorickOmenOfPestilence.dds",
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, -slowPct);
    }

    // The Decayed Ghoul's weaker slow; the summoning burst's slow comes first and the two do not stack.
    public class YorickDecayedAuraSlow : BuffScript
    {
        private readonly float slowPct;

        public YorickDecayedAuraSlow(float slowPct = 0.10f) => this.slowPct = slowPct;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "YorickDecayedSlow",
            BuffTextureName = "YorickOmenOfPestilence.dds",
        };

        public override void OnUpdateStats()
        {
            if (!owner.HasBuff(nameof(YorickDecayedSlow)))
            {
                IncPercentMovementSpeedMod(owner, -slowPct);
            }
        }
    }

    public class YorickGhoulBrain : BuffScript
    {
        private readonly YorickGhoulKind kind;
        private readonly float bonusDmg;
        private readonly float msPct;
        private readonly float auraSlowPct;
        private float targetAd;
        private float targetHp;
        private float lastTick;
        private EffectEmitter? idleFx;

        public YorickGhoulBrain(YorickGhoulKind kind = YorickGhoulKind.Spectral, float bonusDmg = 0f, float msPct = 0f, float auraSlowPct = 0f)
        {
            this.kind = kind;
            this.bonusDmg = bonusDmg;
            this.msPct = msPct;
            this.auraSlowPct = auraSlowPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "YorickGhoul",
            BuffTextureName = "YorickUnholyCovenant.dds",
        };

        public override void OnActivate()
        {
            YorickUnholySymbiosis.RegisterSummon(attacker.NetId, owner.NetId);
            // Ghouls have 35% of Yorick's AD and HP
            targetAd = Math.Max(0f, GetTotalAttackDamage(attacker) * 0.35f - GetBaseAttackDamage(owner));
            targetHp = Math.Max(0f, GetMaxHealth(attacker) * 0.35f - GetMaxHealth(owner));
            IncPermanentFlatPhysicalDamageMod(owner, targetAd);
            IncPermanentFlatHPPoolMod(owner, targetHp);
            IncHealth(owner, targetHp, owner);
            lastTick = GetGameTime();

            string troy = kind switch
            {
                YorickGhoulKind.Decayed => "yorick_necroCloud.troy",
                YorickGhoulKind.Ravenous => "yorick_ravenousGhoul_idle.troy",
                _ => "yorick_spectralGhoul_idle.troy",
            };
            SpellEffectCreate(out idleFx, out _, troy, default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnUpdateStats()
        {
            if (kind == YorickGhoulKind.Spectral && msPct > 0f)
            {
                IncPercentMovementSpeedMod(owner, msPct);
            }
        }

        public override void OnUpdateActions()
        {
            if (IsDead(owner)) return;
            float now = GetGameTime();
            if (now - lastTick >= 0.5f)
            {
                lastTick = now;
                // Ghouls decay 20% max HP per second (10% per 0.5s)
                IncHealth(owner, -GetMaxHealth(owner) * 0.10f, owner);

                if (kind == YorickGhoulKind.Decayed && auraSlowPct > 0f)
                {
                    foreach (var enemy in GetUnitsInArea(attacker, GetUnitPosition(owner), 250f,
                        SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                        default, true))
                    {
                        if (IsDead(enemy)) continue;
                        AddBuff(attacker, enemy, new YorickDecayedAuraSlow(auraSlowPct), 1, 1, 0.75f,
                            BuffAddType.RENEW_EXISTING, BuffType.SLOW, 0, true, false, false);
                    }
                }
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource == DamageSource.DAMAGE_SOURCE_ATTACK && kind == YorickGhoulKind.Spectral)
            {
                damageAmount += bonusDmg;
            }
        }

        // The Ravenous Ghoul heals Yorick from the damage actually dealt.
        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageSource == DamageSource.DAMAGE_SOURCE_ATTACK && kind == YorickGhoulKind.Ravenous && !IsDead(attacker))
            {
                float heal = target is Champion ? damageAmount : damageAmount * 0.5f;
                IncHealth(attacker, heal, attacker);
                SpellEffectCreate(out _, out _, "yorick_ravenousGhoul_lifesteal_self.troy", default, GetTeamID_CS(attacker), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, attacker, false, attacker, default, default, attacker, default, default,
                    true, false, false, false, false);
            }
        }

        public override void OnDeath(ObjAIBase killer, ref bool becomeZombie)
        {
            YorickUnholySymbiosis.UnregisterSummon(attacker.NetId, owner.NetId);
        }

        public override void OnDeactivate(bool expired)
        {
            idleFx?.SetToRemove();
            YorickUnholySymbiosis.UnregisterSummon(attacker.NetId, owner.NetId);
            if (!IsDead(owner))
            {
                ApplyDamage(attacker, owner, GetMaxHealth(owner) + 999f, DamageType.DAMAGE_TYPE_TRUE,
                    DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true, attacker);
            }
        }
    }

    // Marks the pet for the client. The engine creates it by name, so it takes no arguments.
    public class YorickRARevive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "YorickRARevive",
            BuffTextureName = "YorickOmenOfDeath.dds",
            IsPetDurationBuff = true,
        };
    }

    public class YorickRevenantBrain : BuffScript
    {
        private readonly float adRatio;
        private EffectEmitter? fx;

        public YorickRevenantBrain(float adRatio = 0.45f) => this.adRatio = adRatio;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "YorickRevenant",
            BuffTextureName = "YorickOmenOfDeath.dds",
        };

        public override void OnActivate()
        {
            YorickUnholySymbiosis.RegisterSummon(attacker.NetId, owner.NetId);
            SpellEffectCreate(out fx, out _, "yorick_revive_skin.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            damageAmount *= adRatio;
        }

        public override void OnDeath(ObjAIBase killer, ref bool becomeZombie)
        {
            YorickUnholySymbiosis.UnregisterSummon(attacker.NetId, owner.NetId);
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
            YorickUnholySymbiosis.UnregisterSummon(attacker.NetId, owner.NetId);
        }
    }

    public class YorickReviveAllyMark : BuffScript
    {
        private readonly AttackableUnit? revenant;
        private readonly float reanimateDur;
        private EffectEmitter? fx;
        private bool triggered;

        public YorickReviveAllyMark(AttackableUnit? revenant = null, float reanimateDur = 10f)
        {
            this.revenant = revenant;
            this.reanimateDur = reanimateDur;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "YorickReviveAlly",
            BuffTextureName = "YorickOmenOfDeath.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "yorick_ult_01.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => fx?.SetToRemove();

        public override void OnUpdateActions()
        {
            if (revenant == null || IsDead(revenant))
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnLethalDamage(ObjAIBase lethalAttacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (triggered || revenant == null || IsDead(revenant)) return;

            // Sacrifice revenant to reanimate ally for 10 seconds
            triggered = true;
            damageAmount = 0f;

            ApplyDamage(attacker, revenant, GetMaxHealth(revenant) + 999f, DamageType.DAMAGE_TYPE_TRUE,
                DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true, attacker);

            IncHealth(owner, GetMaxHealth(owner), attacker);
            SpellEffectCreate(out _, out _, "yorick_ult_revive_tar.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            AddBuff(attacker, owner, new YorickReanimatedBuff(reanimateDur, lethalAttacker), 1, 1, reanimateDur,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class YorickReanimatedBuff : BuffScript
    {
        private readonly float duration;
        private readonly ObjAIBase? killer; // Whoever dealt the lethal hit gets the kill, not Yorick
        private float lastTick;
        private EffectEmitter? fx;

        public YorickReanimatedBuff(float duration = 10f, ObjAIBase? killer = null)
        {
            this.duration = duration > 0 ? duration : 10f;
            this.killer = killer;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "YorickReanimated",
            BuffTextureName = "YorickOmenOfDeath.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            lastTick = GetGameTime();
            SpellEffectCreate(out fx, out _, "yorick_revive_skin.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            if (IsDead(owner)) return;
            float now = GetGameTime();
            if (now - lastTick >= 0.5f)
            {
                lastTick = now;
                IncHealth(owner, -GetMaxHealth(owner) * (0.5f / duration), owner);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
            if (expired && !IsDead(owner))
            {
                ApplyDamage(killer ?? attacker, owner, GetMaxHealth(owner) + 9999f, DamageType.DAMAGE_TYPE_TRUE,
                    DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true, killer ?? attacker);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptYorick : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [1, 2, 0];    // W -> E -> Q (R revenant handled defensively)
        public override int[]? BotSkillOrder => [2, 1, 0];      // Max E -> W -> Q
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.30f;

        public override void OnActivate()
        {
            Buffs.YorickUnholySymbiosis.Reset(owner.NetId);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.YorickUnholySymbiosis(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1,
                true, false, false, false, false, false);
        }
    }
}
