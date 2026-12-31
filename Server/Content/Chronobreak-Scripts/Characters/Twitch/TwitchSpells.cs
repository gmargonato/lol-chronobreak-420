#nullable enable
// Patch 4.20 Gold Standard implementation for Twitch.
// Numbers come from 4.20 spell data (TwitchHideInShadows, TwitchVenomCask, TwitchExpunge, TwitchFullAutomatic).
// EffectNAmount is 1-based (index 0 is Level0).
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class TwitchKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        // Patch 4.20 Deadly Venom: 2/3/4/5/6 true damage per stack per second at levels 1/5/9/13/17.
        public static float DeadlyVenomDamagePerStack(ObjAIBase twitch)
        {
            int lvl = GetLevel(twitch);
            if (lvl >= 17) return 6f;
            if (lvl >= 13) return 5f;
            if (lvl >= 9) return 4f;
            if (lvl >= 5) return 3f;
            return 2f;
        }

        public static void ApplyDeadlyVenom(ObjAIBase twitch, AttackableUnit target, int stacks = 1)
        {
            if (target.Stats.IsDead || IsBuilding(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            AddBuff(twitch, target, new Buffs.DeadlyVenom(), 6, stacks, 6.1f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.POISON, 0, true, false, false);
        }

        public static Vector3 ClampPoint(Vector3 start, Vector3 target, float maxRange)
        {
            Vector3 delta = target - start;
            delta.Y = 0;
            float len = delta.Length();
            if (len > maxRange && len > 1f)
            {
                Vector3 clamped = start + delta / len * maxRange;
                clamped.Y = start.Y;
                return clamped;
            }
            return target;
        }
    }

    // Passive slot — Deadly Venom lives in CharScriptTwitch and Buffs.DeadlyVenom.
    public class TwitchDeadlyVenomMarker : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Ambush (TwitchHideInShadows).
    // 1.5s fade delay (up to 6s if taking damage), 4/5/6/7/8s stealth with +20% MS, +30/40/50/60/70% AS for 5s on exit.
    public class TwitchHideInShadows : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            TriggersSpellCasts = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float attackSpeedBonus = data.Effect1Amount[rank] / 100f;
            float stealthDuration = data.Effect2Amount[rank];
            float moveSpeedBonus = data.Effect3Amount[rank] / 100f;
            float fadeDelay = data.Effect4Amount[rank];
            float maxFadeDelay = data.Effect5Amount[rank];

            SpellEffectCreate(out _, out _, "Twitch_Base_Q_Cas_Invisible.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            AddBuff(owner, owner, new Buffs.TwitchHideInShadowsDelay(fadeDelay, maxFadeDelay, stealthDuration, moveSpeedBonus, attackSpeedBonus),
                1, 1, maxFadeDelay + 0.25f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // W — Venom Cask (TwitchVenomCask).
    // Throws a cask (900 range, 275 radius) that applies 2 stacks of Deadly Venom and slows by 25/30/35/40/45% for 3s.
    public class TwitchVenomCask : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: 1400, Range: 900, Radius: 275);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            int stacks = Math.Max(1, (int)data.Effect1Amount[rank]);
            float slowPercent = data.Effect2Amount[rank] / 100f;
            float slowDuration = data.Effect3Amount[rank];
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 275f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = TwitchKit.ClampPoint(start, GetCastSpellTargetPos(spell), 900f);
            FaceDirection(owner, targetPos);

            SpellEffectCreate(out _, out _, "Twitch_Base_W_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            // Launch visual missile (ExtraSpell2, slot 1: CastType=1, TargettingType=1) toward a hidden target marker.
            Minion caskTarget = SpawnMinion("HiddenMinion", "TestCube", "", targetPos, owner.Team,
                true, true, true, true, true, true, 0f);
            SpellCast(owner, caskTarget, targetPos, targetPos, 1, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false, default);

            float travelTime = Math.Max(0.15f, DistanceBetweenPoints(start, targetPos) / 1400f);
            CreateTimer(travelTime, () =>
            {
                caskTarget.SetToRemove();
                SpellEffectCreate(out _, out _, "Twitch_Base_W_Tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, default, false, default, default, targetPos, default, default, targetPos, true, false, false, false, false);

                foreach (AttackableUnit unit in GetUnitsInArea(owner, targetPos, radius, TwitchKit.Enemies, default, true))
                {
                    if (unit.Stats.IsDead || TwitchKit.IsBuilding(unit))
                    {
                        continue;
                    }
                    BreakSpellShields(unit);
                    TwitchKit.ApplyDeadlyVenom(owner, unit, stacks);
                    AddBuff(owner, unit, new Buffs.TwitchVenomCaskDebuff(slowPercent), 1, 1, slowDuration,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }, false, false);
        }
    }

    // ExtraSpell2 — Venom Cask projectile slot.
    public class TwitchVenomCaskMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target is Minion)
            {
                target.SetToRemove();
            }
        }
    }

    // E — Contaminate (TwitchExpunge).
    // 1200 range: deals 20/35/50/65/80 + stacks * (15/20/25/30/35 + 0.25 bonus AD + 0.2 AP) physical damage to all enemies with Deadly Venom.
    public class TwitchExpunge : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        private float Damage(int rank, int stacks)
        {
            float bonusAd = Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
            float perStack = spell.Data.Effect1Amount[rank] + bonusAd * 0.25f + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
            return spell.Data.Effect2Amount[rank] + stacks * perStack;
        }

        // Bots: at 5 stacks or more, for the kill, or before a poisoned champion gets away.
        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not (Champion or NeutralMinion)) return false;
            int stacks = GetBuffCountFromCaster(target, owner, nameof(Buffs.DeadlyVenom));
            if (stacks <= 0) return false;
            float armor = Math.Max(0f, target.Stats.Armor.Total);
            bool kills = Damage(Math.Clamp(spell.Level, 1, 5), stacks) * 100f / (100f + armor) >= target.Stats.CurrentHealth;
            bool leaving = stacks >= 3 && Vector2.Distance(owner.Position, target.Position) > 850f;
            return stacks >= 5 || kills || leaving ? null : false;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast()
        {
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 1200f, TwitchKit.Enemies, default, true))
            {
                if (!unit.Stats.IsDead && GetBuffCountFromCaster(unit, owner, nameof(Buffs.DeadlyVenom)) > 0)
                {
                    return true;
                }
            }
            return false;
        }

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);

            SpellEffectCreate(out _, out _, "Twitch_Base_E_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 1200f, TwitchKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || TwitchKit.IsBuilding(unit))
                {
                    continue;
                }
                int stacks = GetBuffCountFromCaster(unit, owner, nameof(Buffs.DeadlyVenom));
                if (stacks <= 0)
                {
                    continue;
                }
                float damage = Damage(rank, stacks);
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);

                Vector3 uPos = GetUnitPosition(unit);
                // ExtraSpell3 (slot 2) = TwitchEParticle
                SpellCast(owner, unit, uPos, uPos, 2, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false, default);
                SpellEffectCreate(out _, out _, "Twitch_Base_E_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, unit, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }
        }
    }

    // ExtraSpell3 — Contaminate visual particle missile.
    public class TwitchEParticle : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // Only a visual: Contaminate has already hit when it arrives.
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
        };
    }

    // R — Rat-Ta-Tat-Tat (TwitchFullAutomatic).
    // For 7s: +300 attack range, +20/28/36 bonus AD, basic attacks become piercing bolts (-20% per target, min 40%).
    public class TwitchFullAutomatic : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            TriggersSpellCasts = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float bonusAd = data.Effect1Amount[rank];
            float duration = data.Effect2Amount[rank];
            float bonusRange = data.Effect5Amount[rank];

            AddBuff(owner, owner, new Buffs.TwitchFullAutomatic(bonusAd, bonusRange, rank), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell1 — Rat-Ta-Tat-Tat piercing basic attack bolt (exact INI name: TwitchSprayandPrayAttack).
    public class TwitchSprayandPrayAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        // Enemies already pierced, counted per bolt: several can be in the air at once.
        private readonly ConditionalWeakTable<SpellMissile, StrongBox<int>> pierced = new();

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            // Attack overrides collide with everything, Twitch and his allies included.
            // Structures and wards are only hit when they are what he attacked.
            bool attacked = missileNetworkID.CastInfo.Targets.Count > 0 && missileNetworkID.CastInfo.Targets[0].Unit == target;
            if (!ApiFunctionManager.IsValidEnemyTarget(owner, target, attacked, attacked))
            {
                return;
            }

            // -20% damage per subsequent target hit, down to a minimum of 40%.
            float multiplier = Math.Max(0.4f, 1f - 0.2f * pierced.GetOrCreateValue(missileNetworkID).Value++);

            // Deadly Venom comes from CharScriptTwitch.OnHitUnit, like any other attack.
            ApplyDamage(attacker, target, GetBaseAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK,
                multiplier, 0, 1, false, false, attacker);

            SpellEffectCreate(out _, out _, "Twitch_Base_R_Tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }
}

namespace Buffs
{
    public class TwitchDeadlyVenomMarker : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TwitchDeadlyVenomMarker",
            BuffTextureName = "Twitch_Passive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    // Deadly Venom DoT (up to 6 stacks, 6s duration, 2/3/4/5/6 true damage per stack per second).
    public class DeadlyVenom : BuffScript
    {
        // Each stack is a buff of its own: it shows the counter for its number until a newer stack replaces it.
        private int shownStacks;
        private EffectEmitter? counter;
        private float lastTick;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DeadlyVenom",
            BuffTextureName = "Twitch_Passive.dds",
        };

        public override void OnActivate()
        {
            shownStacks = Math.Clamp(GetBuffCountFromCaster(owner, attacker, nameof(DeadlyVenom)), 1, 6);
            string kind = owner is Champion ? "" : "minion_";
            SpellEffectCreate(out counter, out _, $"twitch_poison_counter_{kind}0{shownStacks}.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, attacker, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => HideCounter();

        private void HideCounter()
        {
            if (counter != null)
            {
                SpellEffectRemove(counter);
                counter = null;
            }
        }

        public override void OnUpdateActions()
        {
            if (counter != null && GetBuffCountFromCaster(owner, attacker, nameof(DeadlyVenom)) > shownStacks)
            {
                HideCounter();
            }
            if (!ExecutePeriodically(1f, ref lastTick, false))
            {
                return;
            }
            ObjAIBase caster = GetBuffCasterUnit();
            if (caster == null || owner.Stats.IsDead)
            {
                return;
            }
            // Every stack is a buff of its own with its own ticks, so each deals one stack's damage.
            float dmg = Spells.TwitchKit.DeadlyVenomDamagePerStack(caster);
            ApplyDamage(caster, owner, dmg, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_PERIODIC, 1, 0, 0, false, false, caster);
        }
    }

    // Ambush fade delay: 1.5s without taking damage, or 6s max if taking damage.
    public class TwitchHideInShadowsDelay : BuffScript
    {
        private readonly float fadeDelay;
        private readonly float maxFadeDelay;
        private readonly float stealthDuration;
        private readonly float moveSpeedBonus;
        private readonly float attackSpeedBonus;
        private float castTime;
        private float fadeReadyTime;
        private bool enteredStealth;

        public TwitchHideInShadowsDelay(
            float fadeDelay = 1.5f,
            float maxFadeDelay = 6f,
            float stealthDuration = 4f,
            float moveSpeedBonus = 0.2f,
            float attackSpeedBonus = 0.3f)
        {
            this.fadeDelay = fadeDelay;
            this.maxFadeDelay = maxFadeDelay;
            this.stealthDuration = stealthDuration;
            this.moveSpeedBonus = moveSpeedBonus;
            this.attackSpeedBonus = attackSpeedBonus;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TwitchHideInShadowsDelay",
            BuffTextureName = "Twitch_Q.dds",
        };

        public override void OnActivate()
        {
            castTime = GetTime();
            fadeReadyTime = castTime + fadeDelay;
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageAmount > 0f && !enteredStealth)
            {
                // Taking damage delays stealth fade up to maxFadeDelay (6s) from cast.
                fadeReadyTime = Math.Min(castTime + maxFadeDelay, GetTime() + fadeDelay);
            }
        }

        public override void OnUpdateActions()
        {
            if (enteredStealth)
            {
                return;
            }
            float now = GetTime();
            if (now >= fadeReadyTime || now >= castTime + maxFadeDelay)
            {
                enteredStealth = true;
                if (owner is ObjAIBase ai && !IsDead(ai))
                {
                    AddBuff(ai, ai, new TwitchHideInShadows(moveSpeedBonus, attackSpeedBonus), 1, 1, stealthDuration,
                        BuffAddType.REPLACE_EXISTING, BuffType.INVISIBILITY, 0, true, false, false);
                }
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    // Ambush active stealth (+20% MS, breaks on attack/cast, grants 5s AS burst on exit).
    public class TwitchHideInShadows : BuffScript
    {
        private readonly float moveSpeedBonus;
        private readonly float attackSpeedBonus;
        private EffectEmitter? fx;
        private Fade? fade;

        public TwitchHideInShadows(float moveSpeedBonus = 0.2f, float attackSpeedBonus = 0.3f)
        {
            this.moveSpeedBonus = moveSpeedBonus;
            this.attackSpeedBonus = attackSpeedBonus;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TwitchHideInShadows",
            BuffTextureName = "Twitch_Q.dds",
        };

        public override void OnActivate()
        {
            SetStealthed(owner, true);
            fade = PushCharacterFade(owner, 0.2f, 0);
            SpellEffectCreate(out fx, out _, "Twitch_Base_Q_Invisible.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetStealthed(owner, false);
            if (fade != null)
            {
                PopCharacterFade(owner, fade);
            }
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
            SpellEffectCreate(out _, out _, "Twitch_Base_Q_Invisiible_Outro.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            if (owner is ObjAIBase ai && !IsDead(ai))
            {
                AddBuff(ai, ai, new TwitchAmbushBuff(attackSpeedBonus), 1, 1, 5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, moveSpeedBonus);
        }

        public override void OnLaunchAttack(AttackableUnit target)
        {
            SpellBuffRemoveCurrent(owner);
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellVars.CastingBreaksStealth)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    // Ambush exit Attack Speed buff (+30/40/50/60/70% AS for 5s).
    public class TwitchAmbushBuff : BuffScript
    {
        private readonly float attackSpeedBonus;

        public TwitchAmbushBuff(float attackSpeedBonus = 0.3f)
        {
            this.attackSpeedBonus = attackSpeedBonus;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "R_Hand", "L_Hand" },
            AutoBuffActivateEffect = new[] { "Twitch_Base_Q_Buff_Hands.troy", "Twitch_Base_Q_Buff_Hands.troy" },
            BuffName = "TwitchAmbushBuff",
            BuffTextureName = "Twitch_Q.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, attackSpeedBonus);
        }
    }

    public class TwitchVenomCaskDebuff : BuffScript
    {
        private readonly float slowPercent;

        public TwitchVenomCaskDebuff(float slowPercent = 0.25f)
        {
            this.slowPercent = slowPercent;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "TwitchVenomCaskDebuff",
            BuffTextureName = "Twitch_W.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -slowPercent);
        }
    }

    // Rat-Ta-Tat-Tat active buff (+300 range, +20/28/36 AD, overrides AA with piercing bolt).
    public class TwitchFullAutomatic : BuffScript
    {
        private readonly float bonusAd;
        private readonly float bonusRange;
        private readonly int rank;
        private EffectEmitter? fx;

        public TwitchFullAutomatic(float bonusAd = 20f, float bonusRange = 300f, int rank = 1)
        {
            this.bonusAd = bonusAd;
            this.bonusRange = bonusRange;
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TwitchFullAutomatic",
            BuffTextureName = "Twitch_R.dds",
        };

        public override void OnActivate()
        {
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, rank, false);
            SpellEffectCreate(out fx, out _, "Twitch_Base_R_Buff.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, false);
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }

        public override void OnUpdateStats()
        {
            IncFlatAttackRangeMod(owner, bonusRange);
            IncFlatPhysicalDamageMod(owner, bonusAd);
        }
    }
}

namespace CharScripts
{
    public class CharScriptTwitch : CharScript
    {
        public override string? BotCombatStyle => "Marksman";
        public override int[]? BotOffenseOrder => [3, 1, 2, 0];
        public override int[]? BotSkillOrder => [2, 0, 1];
        public override float BotManaReserve => 0.16f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        private float lastTooltipUpdate;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.TwitchDeadlyVenomMarker(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            Spells.TwitchKit.ApplyDeadlyVenom(owner, target, 1);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1f, ref lastTooltipUpdate, true))
            {
                float bonusAd = Math.Max(0f, GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner));
                SetSpellToolTipVar(bonusAd * 0.25f, 1, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            }
        }
    }
}
