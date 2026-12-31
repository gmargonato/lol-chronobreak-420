// Patch 4.20 Gold Standard implementation for Graves.
// Numbers come from 4.20 spell data (Graves.ini, GravesClusterShot.ini, GravesSmokeGrenade.ini,
// GravesMove.ini, GravesChargeShot.ini). EffectNAmount is 1-indexed ([1..5]).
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
    internal static class GravesKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static readonly Dictionary<uint, Dictionary<uint, int>> BuckshotHits = new();
        public static readonly Dictionary<uint, Vector3> ChargeDir = new();
        public static readonly Dictionary<uint, bool> ChargeExploded = new();

        public static bool IsBuilding(AttackableUnit unit) =>
            unit is BaseTurret || unit is ObjBuilding;

        public static float GetBonusAD(ObjAIBase unit) =>
            Math.Max(0f, GetTotalAttackDamage(unit) - GetBaseAttackDamage(unit));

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

        public static void ExplodeCollateralDamage(ObjAIBase graves, Vector3 origin, Vector3 forward, AttackableUnit excludePrimary)
        {
            var rData = graves.Spells.R.Data;
            int rank = Math.Clamp(graves.Spells.R.Level, 1, 3);
            float coneDmg = rData.Effect2Amount[rank] + GetBonusAD(graves) * 1.2f;

            Vector3 dir = forward;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f)
            {
                dir = new Vector3(1, 0, 0);
            }
            else
            {
                dir = Vector3.Normalize(dir);
            }

            Vector3 coneEnd = origin + dir * 800f;
            SpellEffectCreate(out _, out _, "Graves_ChargedShotXplode_Shockwave.troy", default, GetTeamID_CS(graves),
                10, 0, TeamId.TEAM_UNKNOWN, default, graves, false, default, default, origin, default, default, coneEnd, true);

            const float cosHalfAngle = 0.866f; // ~30 deg half-angle (60 deg cone)
            foreach (AttackableUnit unit in GetUnitsInArea(graves, origin, 800f, Enemies, default, true))
            {
                if (unit == excludePrimary || unit.Stats.IsDead || IsBuilding(unit))
                {
                    continue;
                }
                Vector3 toUnit = GetUnitPosition(unit) - origin;
                toUnit.Y = 0;
                float dist = toUnit.Length();
                if (dist > 1f && Vector3.Dot(toUnit / dist, dir) < cosHalfAngle)
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(graves, unit, coneDmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, graves);
                SpellEffectCreate(out _, out _, "Graves_ChargedShotXplode_tar.troy", default, GetTeamID_CS(graves),
                    10, 0, TeamId.TEAM_UNKNOWN, default, graves, false, unit, default, default, unit, default, default, true);
            }
        }
    }

    // Passive spell slot placeholder (True Grit handled in CharScriptGraves).
    public class GravesPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Buckshot: Fires 3 bullets in a cone (ExtraSpell5, slot 4). Additional bullets deal 40% damage.
    public class GravesClusterShot : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "GravesClusterShotAttack", Range: 700, Fan: 17);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // The bullets break spell shields, not the cast.
            DoesntBreakShields = true,
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            GravesKit.BuckshotHits[owner.NetId] = new Dictionary<uint, int>();

            Vector3 start = GetUnitPosition(owner);
            Vector3 target = GetCastSpellTargetPos(spell);
            Vector3 dir = target - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 1f)
            {
                dir = new Vector3(1, 0, 0);
            }
            else
            {
                dir = Vector3.Normalize(dir);
            }

            FaceDirection(owner, start + dir * 700f);
            SpellEffectCreate(out _, out _, "Graves_ClusterShot_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);

            float[] anglesDeg = { -17f, 0f, 17f };
            foreach (float deg in anglesDeg)
            {
                float rad = deg * (MathF.PI / 180f);
                float cos = MathF.Cos(rad);
                float sin = MathF.Sin(rad);
                Vector3 rot = new(dir.X * cos - dir.Z * sin, 0f, dir.X * sin + dir.Z * cos);
                Vector3 end = start + rot * 700f;
                end.Y = start.Y;
                SpellCast(owner, default, end, end, 4, SpellSlotType.ExtraSlots, level,
                    true, true, false, false, false, false, default);
            }
        }
    }

    // ExtraSpell5 — Buckshot individual bullet missile.
    public class GravesClusterShotAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || GravesKit.IsBuilding(target))
            {
                return;
            }
            var qData = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float baseDmg = qData.Effect1Amount[rank] + GravesKit.GetBonusAD(owner) * 0.8f;
            float multiPct = qData.Effect4Amount[rank] > 0 ? qData.Effect4Amount[rank] / 100f : 0.4f;

            if (!GravesKit.BuckshotHits.TryGetValue(owner.NetId, out var map))
            {
                map = GravesKit.BuckshotHits[owner.NetId] = new Dictionary<uint, int>();
            }
            int prevHits = map.TryGetValue(target.NetId, out int c) ? c : 0;
            map[target.NetId] = prevHits + 1;

            float mult = prevHits == 0 ? 1f : multiPct;
            BreakSpellShields(target);
            ApplyDamage(owner, target, baseDmg * mult, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, owner);
            SpellEffectCreate(out _, out _, "Graves_ClusterShot_Tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true);
        }
    }

    // ExtraSpell8 — Buckshot sound missile placeholder.
    public class GravesClusterShotSoundMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // W — Smoke Screen: Lobs a canister (ExtraSpell4) that explodes for magic damage and leaves a 4s nearsight/slow cloud.
    public class GravesSmokeGrenade : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: 1500, Range: 950, Radius: 250);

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
            Vector3 start = GetUnitPosition(owner);
            Vector3 dest = GravesKit.ClampPoint(start, GetCastSpellTargetPos(spell), spell.Data.CastRange[rank]);

            FaceDirection(owner, dest);
            SpellEffectCreate(out _, out _, "Graves_SmokeGrenade_Cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);

            // A hidden marker is what the canister flies to and what holds the cloud, one per cast.
            Minion marker = SpawnMinion("SmokeScreen", "TestCubeRender", "idle.lua", dest, GetTeamID_CS(owner),
                true, true, false, true, true, true, 0, false, true);
            SetNoRender(marker, true);
            SetForceRenderParticles(marker, true);
            SetGhosted(marker, true);
            SetInvulnerable(marker, true);
            SpellCast(owner, marker, dest, dest, 3, SpellSlotType.ExtraSlots, rank,
                true, true, false, false, false, false, default);
            SetTargetable(marker, false);
        }
    }

    // ExtraSpell4 — the Smoke Screen canister. Numbers come from the W spell it belongs to.
    public class GravesSmokeGrenadeBoom : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        // The marker is an ally, which the spell's flags never hit: explode when the canister arrives.
        public override void OnMissileEnd(SpellMissile missile)
        {
            AttackableUnit target = missile.CastInfo.Targets[0].Unit;
            var data = owner.Spells.W.Data;
            int rank = Math.Clamp(owner.Spells.W.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slow = -data.Effect2Amount[rank] / 100f;
            float duration = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 4f;
            float radius = data.CastRadius[rank] > 0 ? data.CastRadius[rank] : 250f;
            Vector3 center = GetUnitPosition(target);

            SpellEffectCreate(out _, out _, "Graves_SmokeGrenade_Boom.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, center, default, default, center, true);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, center, radius, GravesKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || GravesKit.IsBuilding(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
            }

            AddBuff(owner, target, new Buffs.GravesSmokeGrenadeBoom(center, radius, slow), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // E — Quickdraw: 425-unit dash + Attack Speed buff for 4s (basic attacks reduce CD by 1s in CharScriptGraves).
    public class GravesMove : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 start = GetUnitPosition(owner);
            Vector3 dest = GravesKit.ClampPoint(start, GetCastSpellTargetPos(spell), 425f);

            FaceDirection(owner, dest);
            owner.DashToLocation(dest.ToVector2(), 1200f, 0, false, false);

            float asBonus = data.Effect1Amount[rank] / 100f;
            float duration = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 4f;
            AddBuff(owner, owner, new Buffs.GravesMoveSteroid(asBonus), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // R — Collateral Damage: Fires ExtraSpell1 (slot 0) GravesChargeShotShot.
    public class GravesChargeShot : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "GravesChargeShotShot", Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 target = GetCastSpellTargetPos(spell);
            Vector3 dir = target - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 1f)
            {
                dir = new Vector3(1, 0, 0);
            }
            else
            {
                dir = Vector3.Normalize(dir);
            }

            Vector3 end = start + dir * 1000f;
            end.Y = start.Y;
            GravesKit.ChargeDir[owner.NetId] = dir;
            GravesKit.ChargeExploded[owner.NetId] = false;

            FaceDirection(owner, end);
            SpellEffectCreate(out _, out _, "Graves_ChargedShot_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);
            SpellCast(owner, default, end, end, 0, SpellSlotType.ExtraSlots, level,
                true, true, false, false, false, false, default);
        }
    }

    // ExtraSpell1 — Collateral Damage primary shell missile.
    public class GravesChargeShotShot : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || GravesKit.IsBuilding(target))
            {
                return;
            }
            if (GravesKit.ChargeExploded.TryGetValue(owner.NetId, out bool done) && done)
            {
                return;
            }

            var rData = owner.Spells.R.Data;
            int rank = Math.Clamp(owner.Spells.R.Level, 1, 3);
            float primaryDmg = rData.Effect1Amount[rank] + GravesKit.GetBonusAD(owner) * 1.5f;

            BreakSpellShields(target);
            ApplyDamage(owner, target, primaryDmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);

            if (target is Champion)
            {
                GravesKit.ChargeExploded[owner.NetId] = true;
                Vector3 dir = GravesKit.ChargeDir.TryGetValue(owner.NetId, out Vector3 d) ? d : new Vector3(1, 0, 0);
                GravesKit.ExplodeCollateralDamage(owner, GetUnitPosition(target), dir, target);
                if (missileNetworkID != null)
                {
                    DestroyMissile(missileNetworkID);
                }
            }
        }

        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition)
        {
            if (GravesKit.ChargeExploded.TryGetValue(owner.NetId, out bool done) && done)
            {
                return;
            }
            GravesKit.ChargeExploded[owner.NetId] = true;
            Vector3 dir = GravesKit.ChargeDir.TryGetValue(owner.NetId, out Vector3 d) ? d : new Vector3(1, 0, 0);
            GravesKit.ExplodeCollateralDamage(owner, missileEndPosition, dir, null);
        }
    }

    // Remaining ExtraSpells in Graves.ini — local clean stubs to eliminate CBProject-Converted fallbacks.
    public class GravesPassiveShotAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class GravesChargeShotXplode : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false, IsDamagingSpell = true, NotSingleTargetSpell = true };
    }

    public class GravesChargeShotFxMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class GravesChargeShotFxMissile2 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }
}

namespace Buffs
{
    public class GravesPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GravesPassive",
            BuffTextureName = "GravesTrueGrit.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class GravesPassiveGrit : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "GravesTrueGrit.troy" },
            BuffName = "GravesPassiveGrit",
            BuffTextureName = "GravesTrueGrit.dds",
        };

        // Runs once for every stack, so each adds only its own share.
        public override void OnUpdateStats()
        {
            int stacks = Math.Clamp(GetBuffCountFromAll(owner, nameof(GravesPassiveGrit)), 1, 10);
            int lvl = Math.Clamp(GetLevel(owner), 1, 18);
            float perStack = lvl >= 13 ? 3f : (lvl >= 7 ? 2f : 1f);
            IncFlatArmorMod(owner, perStack);
            IncFlatSpellBlockMod(owner, perStack);
            SetBuffToolTipVar(1, stacks * perStack);
        }
    }

    public class GravesSmokeGrenadeBoom : BuffScript
    {
        private readonly Vector3 center;
        private readonly float radius;
        private readonly float slow;
        private EffectEmitter cloudGreen;
        private EffectEmitter cloudRed;
        private float lastTick;

        public GravesSmokeGrenadeBoom(Vector3 center = default, float radius = 250f, float slow = -0.15f)
        {
            this.center = center;
            this.radius = radius;
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GravesSmokeGrenadeBoom",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            TeamId team = GetTeamID_CS(attacker);
            SpellEffectCreate(out cloudGreen, out cloudRed, "Graves_SmokeGrenade_Cloud_Team_Green.troy",
                "Graves_SmokeGrenade_Cloud_Team_Red.troy", team, 10, 0, TeamId.TEAM_UNKNOWN, default,
                owner, false, default, default, center, default, default, center, false);
            lastTick = 0f;
        }

        public override void OnUpdateActions()
        {
            if (GetTime() - lastTick < 0.25f)
            {
                return;
            }
            lastTick = GetTime();
            foreach (AttackableUnit unit in GetUnitsInArea(attacker, center, radius, Spells.GravesKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || Spells.GravesKit.IsBuilding(unit))
                {
                    continue;
                }
                AddBuff(attacker, unit, new GravesSmokeGrenadeSlow(slow), 1, 1, 0.5f,
                    BuffAddType.RENEW_EXISTING, BuffType.NEAR_SIGHT, 0, true, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (cloudGreen != null) SpellEffectRemove(cloudGreen);
            if (cloudRed != null) SpellEffectRemove(cloudRed);
            if (owner is ObjAIBase marker && !IsDead(marker))
            {
                ApplyDamage(marker, marker, 99999f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, marker);
            }
        }
    }

    public class GravesSmokeGrenadeSlow : BuffScript
    {
        private readonly float slow;

        public GravesSmokeGrenadeSlow(float slow = -0.15f) => this.slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "GravesSmokeGrenadeSlow",
            BuffTextureName = "GravesSmokeGrenade.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnActivate()
        {
            SetNearSight(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetNearSight(owner, true);
            IncPercentMultiplicativeMovementSpeedMod(owner, slow);
        }

        public override void OnDeactivate(bool expired)
        {
            SetNearSight(owner, false);
        }
    }

    public class GravesMoveSteroid : BuffScript
    {
        private readonly float asBonus;

        public GravesMoveSteroid(float asBonus = 0.3f) => this.asBonus = asBonus;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Graves_Move_OnBuffActivate.troy", "Graves_Move_WeaponsFX.troy" },
            BuffName = "GravesMoveSteroid",
            BuffTextureName = "GravesMove.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, asBonus);
        }
    }
}

namespace CharScripts
{
    public class CharScriptGraves : CharScript
    {
        public override string? BotCombatStyle => "Marksman";
        public override int[]? BotOffenseOrder => [0, 1, 2, 3];
        public override int[]? BotSkillOrder => [0, 2, 1];
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.36f;

        private float lastStackTime;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.GravesPassive(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        private void GrantTrueGritStack()
        {
            float now = GetTime();
            if (now - lastStackTime >= 1f)
            {
                lastStackTime = now;
                AddBuff(owner, owner, new Buffs.GravesPassiveGrit(), 10, 1, 3f,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            else if (GetBuffCountFromAll(owner, nameof(Buffs.GravesPassiveGrit)) > 0)
            {
                AddBuff(owner, owner, new Buffs.GravesPassiveGrit(), 10, 0, 3f,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            GrantTrueGritStack();

            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || Spells.GravesKit.IsBuilding(target))
            {
                return;
            }
            // Quickdraw (E, slot 2) cooldown reduced by 1s per basic attack.
            if (owner.Spells.E.Level > 0)
            {
                float cd = GetSlotSpellCooldownTime(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (cd > 0f)
                {
                    SetSlotSpellCooldownTimeVer2(Math.Max(0f, cd - 1f), 2, SpellSlotType.SpellSlots,
                        SpellbookType.SPELLBOOK_CHAMPION, owner, false);
                }
            }
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            if (damageAmount > 0f)
            {
                GrantTrueGritStack();
            }
        }
    }
}
