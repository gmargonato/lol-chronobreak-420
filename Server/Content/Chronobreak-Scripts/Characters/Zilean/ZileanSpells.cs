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
    // Patch 4.20 Zilean — Heightened Learning, Time Bomb, Rewind, Time Warp, Chronoshift.

    // Q — Time Bomb
    public class TimeBomb : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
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
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : rank switch
            {
                1 => 90f,
                2 => 145f,
                3 => 200f,
                4 => 260f,
                _ => 320f,
            };
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.9f);
            float fuseDur = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 4f;

            if (GetTeamID_CS(target) != GetTeamID_CS(owner))
            {
                BreakSpellShields(target);
            }

            // Placing a second Time Bomb on a unit immediately detonates the existing one
            if (GetBuffCountFromAll(target, nameof(Buffs.TimeBombBuff)) > 0)
            {
                SpellBuffRemove(target, nameof(Buffs.TimeBombBuff), owner);
            }

            AddBuff(owner, target, new Buffs.TimeBombBuff(damage), 1, 1, fuseDur,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }
    }

    // W — Rewind
    public class Rewind : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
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
            float reduction = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 10f;

            // Reduce cooldowns of Q (0), E (2), and R (3) by 10 seconds
            int[] slots = { 0, 2, 3 };
            foreach (int slot in slots)
            {
                if (GetSlotSpellLevel(owner, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) <= 0)
                {
                    continue;
                }
                float cd = GetSlotSpellCooldownTime(owner, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (cd > 0f)
                {
                    SetSlotSpellCooldownTimeVer2(Math.Max(0f, cd - reduction), slot, SpellSlotType.SpellSlots,
                        SpellbookType.SPELLBOOK_CHAMPION, owner, false);
                }
            }

            SpellEffectCreate(out _, out _, "ChronoRefresh_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
        }
    }

    // E — Time Warp
    public class TimeWarp : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override bool? BotHelpsAllies => true;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || IsDead(target)) return;

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float dur = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (1.75f + 0.75f * rank); // 2.5/3.25/4/4.75/5.5s
            float msPct = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 55f) / 100f;

            if (GetTeamID_CS(target) == GetTeamID_CS(owner))
            {
                AddBuff(owner, target, new Buffs.TimeWarpHaste(msPct), 1, 1, dur,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
                ApplyAssistMarker(owner, target, 10f);
            }
            else
            {
                BreakSpellShields(target);
                AddBuff(owner, target, new Buffs.TimeWarpSlow(msPct), 1, 1, dur,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }

    // R — Chronoshift
    public class ChronoShift : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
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
            if (target == null || IsDead(target)) return;

            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float baseHeal = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (350f + 250f * rank); // 600/850/1100
            float reviveHp = baseHeal + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 2.0f);
            float dur = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 7f;

            AddBuff(owner, target, new Buffs.ChronoShiftMark(reviveHp), 1, 1, dur,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            ApplyAssistMarker(owner, target, 10f);
        }
    }
}

namespace Buffs
{
    // Passive — Heightened Learning (+8% bonus XP to Zilean & nearby allies within 1500 range)
    public class HeightenedLearning : BuffScript
    {
        private const float AuraRadius = 1500f;
        private float lastTick;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HeightenedLearning",
            BuffTextureName = "Chronokeeper_Slow.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnActivate() => lastTick = GetGameTime() - 1f;
        public override void OnUpdateStats() => IncPercentEXPBonus(owner, 0.08f);

        public override void OnUpdateActions()
        {
            if (IsDead(owner) || owner is not ObjAIBase zilean) return;
            float now = GetGameTime();
            if (now - lastTick < 1.0f) return;
            lastTick = now;

            foreach (var ally in GetUnitsInArea(zilean, GetUnitPosition(zilean), AuraRadius,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                if (IsDead(ally)) continue;
                AddBuff(zilean, ally, new HeightenedLearningAlly(), 1, 1, 1.5f,
                    BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }
    }

    public class HeightenedLearningAlly : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HeightenedLearningAlly",
            BuffTextureName = "Chronokeeper_Slow.dds",
        };

        public override void OnUpdateStats() => IncPercentEXPBonus(owner, 0.08f);
    }

    public class TimeBombBuff : BuffScript
    {
        private const float ExplosionRadius = 330f;
        private readonly float damage;
        private EffectEmitter? fx;
        private bool detonated;

        public TimeBombBuff(float damage = 90f) => this.damage = damage;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TimeBomb",
            BuffTextureName = "Chronokeeper_Chronoblast.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "TimeBomb.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
            Detonate();
        }

        public override void OnDeath(ObjAIBase killer, ref bool becomeZombie)
        {
            Detonate();
        }

        private void Detonate()
        {
            if (detonated) return;
            detonated = true;

            Vector3 pos = GetUnitPosition(owner);
            SpellEffectCreate(out _, out _, "TimeBombExplo.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos, default, default, pos,
                true, false, false, false, false);

            foreach (var enemy in GetUnitsInArea(attacker, pos, ExplosionRadius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(enemy)) continue;
                BreakSpellShields(enemy);
                ApplyDamage(attacker, enemy, damage, DamageType.DAMAGE_TYPE_MAGICAL,
                    DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
            }
        }
    }

    public class TimeWarpHaste : BuffScript
    {
        private readonly float msPct;
        private EffectEmitter? fx;

        public TimeWarpHaste(float msPct = 0.55f) => this.msPct = msPct;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TimeWarp",
            BuffTextureName = "Chronokeeper_Haste.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "ChronoClockFast_tar.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => fx?.SetToRemove();
        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, msPct);
    }

    public class TimeWarpSlow : BuffScript
    {
        private readonly float slowPct;
        private EffectEmitter? fx;

        public TimeWarpSlow(float slowPct = 0.55f) => this.slowPct = slowPct;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TimeWarp",
            BuffTextureName = "Chronokeeper_Haste.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "ChronoClockSlow_tar.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => fx?.SetToRemove();
        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, -slowPct);
    }

    public class ChronoShiftMark : BuffScript
    {
        private readonly float reviveHp;
        private EffectEmitter? fx;
        private bool triggered;

        public ChronoShiftMark(float reviveHp = 600f) => this.reviveHp = reviveHp;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ChronoShift",
            BuffTextureName = "Chronokeeper_Timetwister.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "ChronoGear.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => fx?.SetToRemove();

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (triggered) return;
            float hp = GetHealth(owner);
            if (hp - damageAmount > 0f) return;

            // Fatal damage intercepted: enter 2s stasis, then revive with 600/850/1100 + 2.0 AP HP
            triggered = true;
            damageAmount = Math.Max(0f, hp - 1f);

            AddBuff(attacker, owner, new ChronoReviveStasis(reviveHp), 1, 1, 2.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.INVULNERABILITY, 0, true, false, false);
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class ChronoReviveStasis : BuffScript
    {
        private readonly float reviveHp;
        private EffectEmitter? fx;

        public ChronoReviveStasis(float reviveHp = 600f) => this.reviveHp = reviveHp;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ChronoRevive",
            BuffTextureName = "Chronokeeper_Timetwister.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            SetTargetable(owner, false);
            SetInvulnerable(owner, true);
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
            SetCanCast(owner, false);

            SpellEffectCreate(out fx, out _, "ChronoRefresh_tar.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
            SetTargetable(owner, true);
            SetInvulnerable(owner, false);
            SetCanMove(owner, true);
            SetCanAttack(owner, true);
            SetCanCast(owner, true);

            if (!IsDead(owner))
            {
                float targetHp = Math.Min(GetMaxHealth(owner), reviveHp);
                float healDelta = Math.Max(0f, targetHp - GetHealth(owner));
                IncHealth(owner, healDelta, attacker);

                SpellEffectCreate(out _, out _, "ChronoRefresh_tar.troy", default, GetTeamID_CS(attacker), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                    true, false, false, false, false);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptZilean : CharScript
    {
        public override string? BotCombatStyle => "Enchanter";
        public override int[]? BotOffenseOrder => [0, 1];       // Q -> W; exclude E/R
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.30f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.42f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.HeightenedLearning(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1,
                true, false, false, false, false, false);
        }
    }
}
