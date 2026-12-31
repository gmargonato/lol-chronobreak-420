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
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target == owner) return false;
            float dist = Vector2.Distance(owner.Position, target.Position);
            if (target is Champion) return dist <= 450f;
            if (target is NeutralMinion || target is BaseTurret) return dist <= 350f;
            return false;
        }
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

    // E — Blood Scent. Custom: a passive (see Buffs.BloodScent), its slot stays sealed.
    public class BloodScent : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };
    }

    // R — Infinite Duress (blink + ExtraSpell1 InfiniteDuressChannel for 1.8s suppression channel,
    // 5 on-hit strikes, 30% lifesteal, and the Spell4 -> Spell4_Loop -> Spell4_Winddown animation sequence)
    public class InfiniteDuress : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose;
        public override float BotRange => owner.Spells.R.CastRangeOverride ?? 700f;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            float range = owner.Spells.R.CastRangeOverride ?? 700f;
            if (Vector2.Distance(owner.Position, c.Position) > range) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.25f && targetHp > 0.35f) return false;
            foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.55f || targetHp > 0.30f) return false;
                }
            }
            return null;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            // Effectively instant: the client's InfiniteDuress.inibin is flagged Instacast and the
            // teleport has to happen before InfiniteDuressChannel starts its animation sequence.
            CastTime = 0.01f,
            OverrideFlags = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || IsDead(target))
            {
                return;
            }

            // Blink directly in front of the target champion before casting InfiniteDuressChannel
            Vector3 ownerPos = GetUnitPosition(owner);
            Vector3 victimPos = GetUnitPosition(target);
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

            // Brief safety suppression during the channel spell's windup; ChannelingStart refreshes it
            // for the full duration (and auto-expires cleanly if Warwick is interrupted before then).
            AddBuff(owner, target, new Buffs.InfiniteDuressSuppression(),
                1, 1, 0.5f, BuffAddType.REPLACE_EXISTING, BuffType.SUPPRESSION, 0, true, false, false);

            // ExtraSpell1 (slot 0) = InfiniteDuressChannel: no Instacast flag in its client .inibin,
            // carries Spell4 -> Spell4_Loop -> Spell4_Winddown, and runs after the blink packet.
            int rank = Math.Clamp(GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            SpellCast(owner, target, victimPos, victimPos, 0, SpellSlotType.ExtraSlots, rank,
                overrideCoolDownCheck: true,
                fireWithoutCasting: false,
                useAutoAttackSpell: false,
                forceCastingOrChannelling: true,
                updateAutoAttackTimer: false,
                overrideCastPosition: false);
        }
    }

    // ExtraSpell1 — InfiniteDuressChannel (drives Spell4 -> Spell4_Loop -> Spell4_Winddown and the 1.8s channel)
    public class InfiniteDuressChannel : SpellScript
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
            CastingBreaksStealth = false,
            ChannelDuration = ChannelSeconds,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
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

            FaceDirection(owner, GetUnitPosition(victim));

            // Refresh suppression for the full channel & grant 30% lifesteal to Warwick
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

        public override void ChannelingSuccessStop()
        {
            // The channel is only updated every half second, which leaves strikes over at its end.
            while (strikesDone < totalStrikes && victim != null && !IsDead(victim))
            {
                ExecuteStrike();
            }
            Finish();
        }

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
            // Lethal damage can end the channel synchronously inside Finish(), clearing victim.
            if (victim == null || IsDead(victim))
            {
                return;
            }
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
            if (target == null || IsDead(target) || target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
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

    // E — Blood Scent. Custom: always on. Enemy champions at half health or less are revealed to his team anywhere on
    // the map (stealth still hides them), and he is faster while he heads towards one of them.
    public class BloodScent : BuffScript
    {
        private const float HealthThreshold = 0.5f;
        private const float TowardsCos = 0.35f; // about 70 degrees to each side, as Soraka's passive
        private float lastScan;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BloodScent",
            BuffTextureName = "Wolfman_Bloodscent.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnDeactivate(bool expired) => SpellBuffRemove(owner, nameof(BloodScentSpeed), (ObjAIBase)owner, 0);

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.1f, ref lastScan, true))
            {
                return;
            }
            var warwick = (ObjAIBase)owner;
            int rank = warwick.Spells.E.Level;
            Vector3 facing = warwick.Direction with { Y = 0 };
            bool hunting = false;
            if (rank > 0 && !IsDead(warwick))
            {
                foreach (var enemy in GetUnitsInArea(warwick, GetUnitPosition(warwick), 25000f,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
                {
                    if (IsDead(enemy) || GetHealthPercent(enemy) > HealthThreshold)
                    {
                        continue;
                    }
                    AddBuff(warwick, enemy, new BloodScentTarget(),
                        1, 1, 0.5f, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                    Vector3 way = (GetUnitPosition(enemy) - GetUnitPosition(warwick)) with { Y = 0 };
                    hunting |= way.LengthSquared() < 1f || facing.LengthSquared() > 0.001f
                        && Vector3.Dot(Vector3.Normalize(facing), Vector3.Normalize(way)) >= TowardsCos;
                }
            }

            bool fast = HasBuff(warwick, nameof(BloodScentSpeed));
            if (hunting && !fast)
            {
                AddBuff(warwick, warwick, new BloodScentSpeed(),
                    1, 1, 25000f, BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
            else if (!hunting && fast)
            {
                SpellBuffRemove(warwick, nameof(BloodScentSpeed), warwick, 0);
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
            // For as long as the scent lasts: the buff is renewed, not added again.
            visionBubble = AddUnitPerceptionBubble(casterTeam, 400f, owner, 25000f, null, owner, false);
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
        private EffectEmitter? speedFx;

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
            var e = ((ObjAIBase)owner).Spells.E;
            IncPercentMovementSpeedMod(owner, e.Data.Effect2Amount[Math.Clamp(e.Level, 1, 5)] / 100f);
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
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [3, 0, 1];    // R -> Q -> W (E is passive)
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.EternalThirst(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.BloodScent(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }

        // Custom: Infinite Duress reaches further the faster he is.
        private const float RangeBase = 700f, RangeMax = 1400f, RangePerSpeed = 2f, SpeedBase = 345f;
        private float shownRange, lastShown;

        private float DuressRange() =>
            Math.Clamp(RangeBase + RangePerSpeed * (GetMovementSpeed(owner) - SpeedBase), RangeBase, RangeMax);

        public override void OnUpdateActions()
        {
            // Blood Scent is a passive. Learning a rank opens the slot, so close it again.
            if (!owner.Spells.E.Sealed)
            {
                SealSpellSlot(2, SpellSlotType.SpellSlots, owner, true, SpellbookType.SPELLBOOK_CHAMPION);
            }
            float range = DuressRange();
            owner.Spells.R.CastRangeOverride = range;
            // The client is told when it has changed enough to matter, at most five times a second.
            if (Math.Abs(range - shownRange) >= 5f && GetGameTime() >= 1f && GetGameTime() - lastShown >= 0.2f)
            {
                shownRange = range;
                lastShown = GetGameTime();
                ShowRange(range);
            }
        }

        public override void OnLevelUpSpell(int slot)
        {
            if (slot == 3) shownRange = 0;
        }

        public override void OnReconnect() => shownRange = 0;

        public override void OnDeactivate()
        {
            SealSpellSlot(2, SpellSlotType.SpellSlots, owner, false, SpellbookType.SPELLBOOK_CHAMPION);
            owner.Spells.R.CastRangeOverride = null;
        }

        private void ShowRange(float range)
        {
            if (owner is Champion champion && ApiHandlers.PlayerManager.GetClientInfoByChampion(champion) is { ClientId: >= 0 })
            {
                ApiFunctionManager.SetClientCastRange(champion, 3, range);
            }
        }
    }
}
