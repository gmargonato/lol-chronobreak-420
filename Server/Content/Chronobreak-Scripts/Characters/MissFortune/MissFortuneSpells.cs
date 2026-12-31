// Patch 4.20 Gold Standard implementation for Miss Fortune.
// Numbers come from 4.20 spell data (MissFortune.ini, MissFortuneRicochetShot.ini,
// MissFortuneViciousStrikes.ini, MissFortuneScattershot.ini, MissFortuneBulletTime.ini).
// EffectNAmount is 1-indexed ([1..5]).
using System;
using System.Collections.Generic;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class MissFortuneKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static bool IsBuilding(AttackableUnit unit) =>
            unit is BaseTurret || unit is ObjBuilding;

        public static int GetMaxImpureStacks(ObjAIBase mf)
        {
            int baseMax = 5;
            if (mf.Spells.R.Level > 0)
            {
                int rRank = Math.Clamp(mf.Spells.R.Level, 1, 3);
                int bonus = (int)mf.Spells.R.Data.Effect2Amount[rRank];
                baseMax += bonus > 0 ? bonus : rRank;
            }
            return baseMax;
        }

        // Applies 1 stack of Impure Shots (up to max) and deals 6% Total AD magic damage per stack.
        public static void ApplyImpureShots(ObjAIBase mf, AttackableUnit target)
        {
            if (mf.Spells.W.Level <= 0 || target.Stats.IsDead || IsBuilding(target))
            {
                return;
            }
            int maxStacks = GetMaxImpureStacks(mf);
            AddBuff(mf, target, new Buffs.MissFortunePassiveStack(), maxStacks, 1, 5f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_DEHANCER, 0, true, false, false);

            int stacks = Math.Clamp(GetBuffCountFromCaster(target, mf, nameof(Buffs.MissFortunePassiveStack)), 1, maxStacks);
            float bonusMagic = GetTotalAttackDamage(mf) * 0.06f * stacks;
            ApplyDamage(mf, target, bonusMagic, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                1, 0, 0, false, true, mf);
        }

        public static Vector3 ClampPoint(Vector3 start, Vector3 end, float maxDist)
        {
            Vector3 delta = end - start;
            delta.Y = 0;
            float len = delta.Length();
            if (len > maxDist && len > 1f)
            {
                end = start + (delta / len) * maxDist;
            }
            end.Y = start.Y;
            return end;
        }
    }

    // Passive spell slot placeholder (Strut handled in CharScriptMissFortune).
    public class MissFortuneStrut : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // Q — Double Up: Hits primary target (on-hit) and bounces ExtraSpell1 (slot 0) to a unit behind them.
    public class MissFortuneRicochetShot : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect2Amount[System.Math.Clamp(level, 1, 5)] + GetTotalAttackDamage(owner) * spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float adRatio = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : 0.85f;
            float dmg1 = data.Effect2Amount[rank] + GetTotalAttackDamage(owner) * adRatio + GetFlatMagicDamageMod(owner) * data.Coefficient;

            ApplyDamage(owner, target, dmg1, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK,
                1, 0, 0, false, true, owner);
            SpellEffectCreate(out _, out _, "MissFortune_Base_Q_Tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true);

            // Find best bounce target in rear cone behind primary target.
            Vector3 fromPos = GetUnitPosition(owner);
            Vector3 tPos = GetUnitPosition(target);
            Vector3 forward = tPos - fromPos;
            forward.Y = 0;
            if (forward.LengthSquared() < 1f)
            {
                forward = new Vector3(1, 0, 0);
            }
            else
            {
                forward = Vector3.Normalize(forward);
            }

            AttackableUnit best = null;
            float bestScore = float.MaxValue;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, tPos, 500f, MissFortuneKit.Enemies, default, true))
            {
                if (unit == target || unit.Stats.IsDead || MissFortuneKit.IsBuilding(unit))
                {
                    continue;
                }
                Vector3 toUnit = GetUnitPosition(unit) - tPos;
                toUnit.Y = 0;
                float dist = toUnit.Length();
                if (dist < 1f)
                {
                    continue;
                }
                float dot = Vector3.Dot(toUnit / dist, forward);
                if (dot < 0.34f) // ~70 deg half-angle rear cone
                {
                    continue;
                }
                // Prioritize champions, then closest.
                float score = dist - (unit is Champion ? 1000f : 0f);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = unit;
                }
            }

            if (best != null)
            {
                SpellCast(owner, best, best.Position3D, best.Position3D, 0, SpellSlotType.ExtraSlots, level,
                    true, true, false, false, false, true, tPos);
            }
        }
    }

    // ExtraSpell1 — Double Up bounce missile.
    public class MissFortuneRShotExtra : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            var qData = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float adRatio2 = qData.Effect3Amount[rank] > 0 ? qData.Effect3Amount[rank] : 1.0f;
            float dmg2 = qData.Effect4Amount[rank] + GetTotalAttackDamage(owner) * adRatio2 + GetFlatMagicDamageMod(owner) * qData.Coefficient2;

            ApplyDamage(owner, target, dmg2, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK,
                1, 0, 0, false, true, owner);
            SpellEffectCreate(out _, out _, "MissFortune_Base_Q_second_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true);
        }
    }

    // W — Impure Shots: Passive handled in CharScriptMissFortune; Active grants AS + Grievous Wounds on-hit for 6s.
    public class MissFortuneViciousStrikes : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float asBonus = data.Effect1Amount[rank] / 100f;
            float duration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 6f;

            AddBuff(owner, owner, new Buffs.MissFortuneViciousStrikes(asBonus), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // E — Make It Rain: After 0.5s delay, deals magic damage over 3s in 350 radius and slows enemies.
    public class MissFortuneScattershot : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => (spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient) * 0.6f;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 start = GetUnitPosition(owner);
            Vector3 dest = MissFortuneKit.ClampPoint(start, GetCastSpellTargetPos(spell), 800f);

            float totalDmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slow = -data.Effect2Amount[rank] / 100f;
            float radius = data.CastRadius[rank] > 0 ? data.CastRadius[rank] : 350f;

            FaceDirection(owner, dest);
            SpellEffectCreate(out _, out _, "MissFortune_Base_E_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);

            // The rain starts falling now and the damage half a second later; both end with the zone.
            SpellEffectCreate(out var floorFx, out var enemyFloorFx, "missFortune_makeItRain_tar_green.troy", "missFortune_makeItRain_tar_red.troy",
                GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, dest,
                default, default, dest, false);
            SpellEffectCreate(out var rainFx, out _, "missFortune_makeItRain_incoming.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, dest, default, default, dest, false);

            ObjAIBase mf = owner;
            CreateTimer(0.5f, () =>
            {
                AddBuff(mf, mf, new Buffs.MissFortuneScattershot(dest, radius, totalDmg / 12f, slow, floorFx, enemyFloorFx, rainFx), 1, 1, 3.0f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }, false, false);
        }
    }

    // R — Bullet Time: Channels 2.0s firing 8 cone waves of physical damage + Impure Shots stacks!
    public class MissFortuneBulletTime : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => (spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 3)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient) * 5f;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        private Vector3 coneDir;
        private int wavesFired;
        private float nextWaveTime;
        private float waveDamage;
        private float channelStart;
        private Buffs.MissFortuneBulletTime hold;

        // Bots never press R again: they would only cut their own channel short.
        public override bool? BotWantsCast(AttackableUnit target) => owner.ChannelSpell == spell ? false : null;

        // A second press during the channel ends it. The engine has no such hook and would restart R without
        // cooldown, so the press is caught here. CanCast also runs once a tick; the channel buff marks that call.
        public override bool CanCast()
        {
            if (owner.ChannelSpell != spell || hold == null || hold.ConsumeTick())
            {
                return true;
            }
            // A double tap must not cancel it.
            if (GetTime() - channelStart >= 0.25f)
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Casting);
            }
            return false;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            ChannelDuration = 2.0f,
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            // A refused press must not be queued and walk her somewhere later.
            DropRefusedCast = true,
        };

        public override void ChannelingStop() => SpellBuffRemove(owner, nameof(Buffs.MissFortuneBulletTime), owner, 0);

        public override void ChannelingStart()
        {
            channelStart = GetTime();
            hold = new Buffs.MissFortuneBulletTime();
            AddBuff(owner, owner, hold, 1, 1, 2.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            waveDamage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            wavesFired = 0;
            nextWaveTime = 0f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 dir = targetPos - start;
            dir.Y = 0;
            coneDir = dir.LengthSquared() > 1f ? Vector3.Normalize(dir) : new Vector3(1, 0, 0);

            FaceDirection(owner, start + coneDir * 1400f);
            CancelAutoAttack(owner, true);
            FireWave();
        }

        public override void ChannelingUpdateActions()
        {
            if (wavesFired >= 8 || owner.Stats.IsDead)
            {
                return;
            }
            if (GetTime() >= nextWaveTime)
            {
                FireWave();
            }
        }

        private void FireWave()
        {
            wavesFired++;
            nextWaveTime = GetTime() + 0.25f;

            Vector3 origin = GetUnitPosition(owner);
            SpellEffectCreate(out _, out _, "MissFortune_Base_R_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);

            // Visual bullet fan across cone (ExtraSpell3, slot 2).
            float[] visualAngles = { -15f, -7.5f, 0f, 7.5f, 15f };
            foreach (float deg in visualAngles)
            {
                float rad = deg * (MathF.PI / 180f);
                float cos = MathF.Cos(rad);
                float sin = MathF.Sin(rad);
                Vector3 rot = new(coneDir.X * cos - coneDir.Z * sin, 0f, coneDir.X * sin + coneDir.Z * cos);
                Vector3 end = origin + rot * 1400f;
                end.Y = origin.Y;
                SpellCast(owner, default, end, end, 2, SpellSlotType.ExtraSlots, level,
                    true, true, false, false, false, false, default);
            }

            // Authoritative cone hit resolution: 1400 range, ~35 deg full cone (cos 17.5° ≈ 0.953).
            const float cosHalfCone = 0.953f;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, origin, 1400f, MissFortuneKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || MissFortuneKit.IsBuilding(unit))
                {
                    continue;
                }
                Vector3 toUnit = GetUnitPosition(unit) - origin;
                toUnit.Y = 0;
                float dist = toUnit.Length();
                if (dist > 1f && Vector3.Dot(toUnit / dist, coneDir) < cosHalfCone)
                {
                    continue;
                }
                ApplyDamage(owner, unit, waveDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
                MissFortuneKit.ApplyImpureShots(owner, unit);
                SpellEffectCreate(out _, out _, "MissFortune_Base_R_Tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true);
            }
        }
    }

    // ExtraSpell2, ExtraSpell3, ExtraSpell4 — visual bullet missiles (damage resolved per-wave in MissFortuneBulletTime).
    public class MissFortuneBulletsClone : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class MissFortuneBullets : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class MissFortuneBulletEMPTY : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }
}

namespace Buffs
{
    public class MissFortuneStrut : BuffScript
    {
        private float startTime;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "MissFortune_Base_P_Buff.troy" },
            BuffName = "MissFortuneStrut",
            BuffTextureName = "MissFortune_Strut.dds",
        };

        public override void OnActivate()
        {
            startTime = GetTime();
        }

        public override void OnUpdateStats()
        {
            float elapsed = Math.Max(0f, GetTime() - startTime);
            float bonusMs = Math.Min(70f, 25f + 8f * elapsed);
            IncFlatMovementSpeedMod(owner, bonusMs);
            SetBuffToolTipVar(1, bonusMs);
        }
    }

    // Holds her in place while Bullet Time runs, so move and attack clicks do not cancel it.
    public class MissFortuneBulletTime : BuffScript
    {
        private bool tick = true;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MissFortuneBulletTime",
            NonDispellable = true,
        };

        // Buffs update before spells: true once for each tick's own CanCast call, false for a key press.
        public bool ConsumeTick()
        {
            bool was = tick;
            tick = false;
            return was;
        }

        public override void OnActivate() => Hold();
        public override void OnUpdateStats() => Hold();
        public override void OnUpdateActions() => tick = true;

        // These flags end with the buff.
        private void Hold()
        {
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
        }
    }

    public class MissFortuneViciousStrikes : BuffScript
    {
        private readonly float asBonus;

        public MissFortuneViciousStrikes(float asBonus = 0.2f) => this.asBonus = asBonus;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "MissFortune_Base_W_buf.troy" },
            BuffName = "MissFortuneViciousStrikes",
            BuffTextureName = "MissFortune_ImpureShots.dds",
        };

        public override void OnUpdateStats() => IncPercentAttackSpeedMod(owner, asBonus);
    }

    public class MissFortunePassiveStack : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MissFortunePassiveStack",
            BuffTextureName = "MissFortune_ImpureShots.dds",
        };
    }

    public class MissFortuneGrievousWounds : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MissFortuneGrievousWounds",
            BuffTextureName = "MissFortune_ImpureShots.dds",
            PopupMessage = new[] { "game_floatingtext_GrievousWounds" },
        };

        public override float OnHeal(float health) => health > 0 ? health * 0.5f : health;
    }

    public class MissFortuneScattershot : BuffScript
    {
        private readonly Vector3 center;
        private readonly float radius;
        private readonly float tickDamage;
        private readonly float slow;
        private readonly EffectEmitter[] zoneFx;
        private float lastTick;

        public MissFortuneScattershot(Vector3 center = default, float radius = 350f, float tickDamage = 7.5f, float slow = -0.25f,
            params EffectEmitter[] zoneFx)
        {
            this.zoneFx = zoneFx;
            this.center = center;
            this.radius = radius;
            this.tickDamage = tickDamage;
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MissFortuneScattershot",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            lastTick = 0f;
        }

        public override void OnUpdateActions()
        {
            if (GetTime() - lastTick < 0.25f)
            {
                return;
            }
            lastTick = GetTime();
            foreach (AttackableUnit unit in GetUnitsInArea((ObjAIBase)owner, center, radius, Spells.MissFortuneKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || Spells.MissFortuneKit.IsBuilding(unit))
                {
                    continue;
                }
                ApplyDamage((ObjAIBase)owner, unit, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, (ObjAIBase)owner);
                AddBuff((ObjAIBase)owner, unit, new MissFortuneScattershotSlow(slow), 1, 1, 0.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            foreach (EffectEmitter fx in zoneFx)
            {
                if (fx != null) SpellEffectRemove(fx);
            }
        }
    }

    public class MissFortuneScattershotSlow : BuffScript
    {
        private readonly float slow;

        public MissFortuneScattershotSlow(float slow = -0.25f) => this.slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "MissFortuneScattershotSlow",
            BuffTextureName = "MissFortune_MakeItRain.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }
}

namespace CharScripts
{
    public class CharScriptMissFortune : CharScript
    {
        public override string? BotCombatStyle => "Marksman";
        public override int[]? BotOffenseOrder => [2, 0, 1, 3];
        public override int[]? BotSkillOrder => [0, 1, 2];
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        private float lastDamagedTime;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            lastDamagedTime = -10f;
        }

        public override void OnUpdateActions()
        {
            if (owner.Stats.IsDead)
            {
                return;
            }
            if (GetTime() - lastDamagedTime >= 5f && GetBuffCountFromCaster(owner, owner, nameof(Buffs.MissFortuneStrut)) == 0)
            {
                AddBuff(owner, owner, new Buffs.MissFortuneStrut(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            if (damageAmount > 0f)
            {
                lastDamagedTime = GetTime();
                SpellBuffRemove(owner, nameof(Buffs.MissFortuneStrut), owner, 0);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || Spells.MissFortuneKit.IsBuilding(target))
            {
                return;
            }
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }

            Spells.MissFortuneKit.ApplyImpureShots(owner, target);

            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.MissFortuneViciousStrikes)) > 0)
            {
                AddBuff(owner, target, new Buffs.MissFortuneGrievousWounds(), 1, 1, 2f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }
    }
}
