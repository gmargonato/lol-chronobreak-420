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
    // Patch 4.20 Warwick — Eternal Thirst, Hungering Strike, Hunter's Call, Blood Scent, Infinite Duress.

    // Q — Hungering Strike
    public class HungeringStrike : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float flatDamage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (25f + 50f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 1.0f);
            float pctDamage = ((data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (6f + 2f * rank)) / 100f) * GetMaxHealth(target)
                + ap * (data.Coefficient > 0 ? data.Coefficient : 1.0f);
            float healPct = (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 80f) / 100f;

            // Against champions: greater of flat or % max HP; against non-champions/monsters: flat damage only
            float damage = target is Champion ? Math.Max(flatDamage, pctDamage) : flatDamage;

            SpellEffectCreate(out _, out _, "HungeringStrike_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default,
                true, false, false, false, false);

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);
            IncHealth(owner, damage * healPct, owner);
        }
    }

    // W — Hunter's Call
    public class HuntersCall : SpellScript
    {
        private const float AuraRadius = 1200f;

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
            float selfAs = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (30f + 10f * rank)) / 100f;
            float allyAs = selfAs * 0.5f;
            float duration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 10.0f;

            AddBuff(owner, owner, new Buffs.HuntersCall(selfAs),
                1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            foreach (var ally in GetUnitsInArea(owner, GetUnitPosition(owner), AuraRadius,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                if (IsDead(ally))
                {
                    continue;
                }
                AddBuff(owner, ally, new Buffs.HuntersCall(allyAs),
                    1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                ApplyAssistMarker(owner, ally, duration);
            }
        }
    }

    // E — Blood Scent (Toggle)
    public class BloodScent : SpellScript
    {
        public override BotToggle BotToggle => new(HasBuff(owner, nameof(Buffs.BloodScent)), 1600f, Free: true);
        public override bool BotKeepUp => !HasBuff(owner, nameof(Buffs.BloodScent));

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (HasBuff(owner, nameof(Buffs.BloodScent)))
            {
                SpellBuffRemove(owner, nameof(Buffs.BloodScent), owner, 0);
                SpellBuffRemove(owner, nameof(Buffs.BloodScentSpeed), owner, 0);
            }
            else
            {
                AddBuff(owner, owner, new Buffs.BloodScent(),
                    1, 1, 25000f, BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
                SpellEffectCreate(out _, out _, "Bloodscent_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                    true, false, false, false, false);
            }
            SetSlotSpellCooldownTime(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0.5f);
        }
    }

    // R — Infinite Duress (blink + 1.8s suppression channel + 5 on-hit strikes + 30% lifesteal)
    public class InfiniteDuress : SpellScript
    {
        private const float ChannelSeconds = 1.8f;
        private const int DefaultStrikes = 5;

        private AttackableUnit? victim;
        private EffectEmitter? bufFx;
        private int totalStrikes;
        private int strikesDone;
        private float strikeInterval;
        private float nextStrikeTime;
        private float damagePerStrike;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            ChannelDuration = ChannelSeconds,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void ChannelingStart()
        {
            victim = target;
            if (victim == null || IsDead(victim))
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.LostTarget);
                return;
            }

            int rank = Math.Clamp(GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            var data = owner.Spells.R.Data;
            float duration = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : ChannelSeconds;
            float lifestealPct = (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 30f) / 100f;
            totalStrikes = data.Effect4Amount[rank] > 0 ? (int)data.Effect4Amount[rank] : DefaultStrikes;
            float bonusAd = GetFlatPhysicalDamageMod(owner);
            float totalDamage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (165f + 85f * rank))
                + bonusAd * (data.Coefficient > 0 ? data.Coefficient : 1.67f);
            damagePerStrike = totalDamage / Math.Max(1, totalStrikes);
            strikeInterval = duration / Math.Max(1, totalStrikes);

            // Blink directly in front of the target champion
            Vector3 ownerPos = GetUnitPosition(owner);
            Vector3 victimPos = GetUnitPosition(victim);
            Vector3 dir = victimPos - ownerPos;
            dir.Y = 0;
            dir = dir.LengthSquared() > 0.001f ? Vector3.Normalize(dir) : Vector3.UnitZ;
            Vector3 blinkPos = victimPos - dir * 100f;
            blinkPos.Y = victimPos.Y;
            if (!IsPathable(blinkPos))
            {
                blinkPos = victimPos;
            }
            TeleportToPosition(owner, blinkPos);
            FaceDirection(owner, victimPos);

            // Apply suppression to victim & 30% lifesteal to Warwick
            AddBuff(owner, victim, new Buffs.InfiniteDuressSuppression(),
                1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.SUPPRESSION, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.InfiniteDuressLifesteal(lifestealPct),
                1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            SpellEffectCreate(out bufFx, out _, "InfiniteDuress_buf.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);

            strikesDone = 0;
            nextStrikeTime = GetGameTime();
            ExecuteStrike();
        }

        public override void ChannelingUpdateActions()
        {
            if (victim == null || IsDead(victim) || IsDead(owner))
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.LostTarget);
                return;
            }

            if (strikesDone < totalStrikes && GetGameTime() >= nextStrikeTime)
            {
                ExecuteStrike();
            }
        }

        public override void ChannelingSuccessStop() => Finish();

        public override void ChannelingCancelStop() => Finish();

        private void ExecuteStrike()
        {
            if (victim == null || IsDead(victim))
            {
                return;
            }
            strikesDone++;
            nextStrikeTime = GetGameTime() + strikeInterval;

            SpellEffectCreate(out _, out _, "InfiniteDuress_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, victim, default, default, victim, default, default,
                true, false, false, false, false);

            // Apply magic damage and trigger Eternal Thirst on-hit stack + heal
            ApplyDamage(owner, victim, damagePerStrike, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_ATTACK,
                1, 0, 0, false, false, owner);
            Buffs.EternalThirst.ApplyOnHit(owner, victim);
        }

        private void Finish()
        {
            bufFx?.SetToRemove();
            bufFx = null;
            if (victim != null)
            {
                SpellBuffRemove(victim, nameof(Buffs.InfiniteDuressSuppression), owner, 0);
            }
            SpellBuffRemove(owner, nameof(Buffs.InfiniteDuressLifesteal), owner, 0);
            victim = null;
        }
    }

    // ExtraSpell1 — InfiniteDuressChannel (cleanly stubbed so zero CBProject-Converted fallback is needed)
    public class InfiniteDuressChannel : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };
    }
}

namespace Buffs
{
    // Passive — Eternal Thirst (3-stack on-hit magic damage + heal)
    public class EternalThirst : BuffScript
    {
        private static readonly Dictionary<uint, EternalThirst> Instances = new();

        static EternalThirst()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Instances.Remove(c.NetId);
        }
        private static readonly float[] PerStackByLevel =
        {
            3.0f, 3.5f, 4.0f, 4.5f, 5.0f, 5.5f, 6.0f, 6.5f, 7.0f,
            8.0f, 9.0f, 10.0f, 11.0f, 12.0f, 13.0f, 14.0f, 15.0f, 16.0f
        };

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EternalThirst",
            BuffTextureName = "Warwick_InnerHunger.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            Instances[owner.NetId] = this;
        }

        public override void OnDeactivate(bool expired)
        {
            Instances.Remove(owner.NetId);
        }

        public static void ApplyOnHit(ObjAIBase warwick, AttackableUnit target)
        {
            if (IsDead(target) || target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }

            if (Instances.TryGetValue(warwick.NetId, out var script))
            {
                script.TriggerOnTarget(warwick, target);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (IsDead(target) || target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }
            TriggerOnTarget((ObjAIBase)owner, target);
        }

        private void TriggerOnTarget(ObjAIBase warwick, AttackableUnit target)
        {
            AddBuff(warwick, target, new EternalThirstStack(),
                3, 1, 4.0f, BuffAddType.STACKS_AND_RENEWS, BuffType.INTERNAL, 0, true, false, false);

            int stacks = Math.Clamp(GetBuffCountFromCaster(target, warwick, nameof(EternalThirstStack)), 1, 3);
            int lvl = Math.Clamp(GetLevel(warwick), 1, 18);
            float amount = PerStackByLevel[lvl - 1] * stacks;

            ApplyDamage(warwick, target, amount, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                1, 0, 0, false, false, warwick);
            IncHealth(warwick, amount, warwick);
        }
    }

    public class EternalThirstStack : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EternalThirstStack",
            BuffTextureName = "Warwick_InnerHunger.dds",
        };
    }

    // W — Hunter's Call Attack Speed buff
    public class HuntersCall : BuffScript
    {
        private readonly float attackSpeedBonus;
        private EffectEmitter? fx;

        public HuntersCall(float attackSpeedBonus = 0.4f)
        {
            this.attackSpeedBonus = attackSpeedBonus;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HuntersCall",
            BuffTextureName = "Wolfman_FuryStance.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "HuntersCall_eff.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
            fx = null;
        }

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, attackSpeedBonus);
        }
    }

    // E — Blood Scent active toggle scanner
    public class BloodScent : BuffScript
    {
        private float lastScan;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BloodScent",
            BuffTextureName = "Wolfman_Bloodscent.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
            SpellToggleSlot = 3,
        };

        public override void OnActivate()
        {
            lastScan = GetGameTime() - 0.5f;
            ScanTargets();
        }

        public override void OnUpdateActions()
        {
            if (IsDead(owner))
            {
                return;
            }
            if (ExecutePeriodically(0.5f, ref lastScan, false))
            {
                ScanTargets();
            }
        }

        private void ScanTargets()
        {
            var warwick = (ObjAIBase)owner;
            int rank = GetSlotSpellLevel(warwick, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank <= 0)
            {
                return;
            }
            int clamped = Math.Clamp(rank, 1, 5);
            var eData = warwick.Spells.E.Data;
            float range = eData.Effect1Amount[clamped] > 0 ? eData.Effect1Amount[clamped] : (700f + 800f * clamped);
            float msPct = (eData.Effect2Amount[clamped] > 0 ? eData.Effect2Amount[clamped] : (15f + 5f * clamped)) / 100f;

            bool detectedAny = false;
            foreach (var enemy in GetUnitsInArea(warwick, GetUnitPosition(warwick), range,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (IsDead(enemy) || GetHealthPercent(enemy) >= 0.5f)
                {
                    continue;
                }
                detectedAny = true;
                AddBuff(warwick, enemy, new BloodScentTarget(),
                    1, 1, 1.0f, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }

            if (detectedAny)
            {
                AddBuff(warwick, warwick, new BloodScentSpeed(msPct),
                    1, 1, 1.0f, BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
        }
    }

    public class BloodScentTarget : BuffScript
    {
        private Region? visionBubble;
        private EffectEmitter? scentFx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BloodScentTarget",
            BuffTextureName = "Wolfman_Bloodscent.dds",
        };

        public override void OnActivate()
        {
            TeamId casterTeam = GetTeamID_CS(attacker);
            visionBubble = AddUnitPerceptionBubble(casterTeam, 400f, owner, 1.2f, null, null, false);
            SpellEffectCreate(out scentFx, out _, "Bloodscent_buf.troy", default, casterTeam, 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (visionBubble != null)
            {
                RemovePerceptionBubble(visionBubble);
                visionBubble = null;
            }
            scentFx?.SetToRemove();
            scentFx = null;
        }
    }

    public class BloodScentSpeed : BuffScript
    {
        private readonly float msPct;
        private EffectEmitter? speedFx;

        public BloodScentSpeed(float msPct = 0.2f)
        {
            this.msPct = msPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BloodScentSpeed",
            BuffTextureName = "Wolfman_Bloodscent.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out speedFx, out _, "wolfman_bloodscent_activate_speed.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            speedFx?.SetToRemove();
            speedFx = null;
        }

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, msPct);
        }
    }

    // R — Infinite Duress Suppression on victim
    public class InfiniteDuressSuppression : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "InfiniteDuress",
            BuffTextureName = "Wolfman_InfiniteDuress.dds",
            PopupMessage = new[] { "game_floatingtext_Suppressed" },
        };

        public override void OnActivate()
        {
            SetSuppressed(owner, true);
            SetCanAttack(owner, false);
            SetCanMove(owner, false);
            SetCanCast(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetSuppressed(owner, false);
            SetCanAttack(owner, true);
            SetCanMove(owner, true);
            SetCanCast(owner, true);
        }
    }

    // R — Infinite Duress 30% Lifesteal buff on Warwick
    public class InfiniteDuressLifesteal : BuffScript
    {
        private readonly float lifestealPct;

        public InfiniteDuressLifesteal(float lifestealPct = 0.3f)
        {
            this.lifestealPct = lifestealPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "InfiniteDuressLifesteal",
            BuffTextureName = "Wolfman_InfiniteDuress.dds",
            NonDispellable = true,
        };

        public override void OnUpdateStats()
        {
            IncPercentLifeStealMod(owner, lifestealPct);
        }
    }
}

namespace CharScripts
{
    public class CharScriptWarwick : CharScript
    {
        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.EternalThirst(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }
    }
}
