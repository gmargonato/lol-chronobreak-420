#nullable enable
// Patch 4.20 Gold Standard implementation for Lux.
// Numbers come from 4.20 spell data (LuxLightBinding, LuxPrismaticWave,
// LuxLightStrikeKugel, LuxMaliceCannon) and fontconfig_en_US.txt.
// EffectNAmount is 1-based (index 0 is Level0).
using System;
using System.Collections.Generic;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class LuxKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public const float IlluminationDuration = 6.0f;

        // Per-cast Q hit tracking (up to 2 targets).
        public sealed class BindingContext
        {
            public int Hits;
            public readonly HashSet<uint> HitTargets = new();
        }

        // Per-cast W boomerang tracking (outgoing vs returning pass).
        public sealed class ShieldContext
        {
            public bool Returning;
            public float ShieldAmount;
            public readonly HashSet<uint> OutHit = new();
            public readonly HashSet<uint> ReturnHit = new();
        }

        public static readonly Dictionary<uint, BindingContext> BindingContexts = new();
        public static readonly Dictionary<uint, ShieldContext> ShieldContexts = new();
        // Where each Lux's Lucent Singularity lies, for the bot's second press.
        public static readonly Dictionary<uint, Vector3> Zones = new();

        static LuxKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                BindingContexts.Remove(c.NetId);
                ShieldContexts.Remove(c.NetId);
                Zones.Remove(c.NetId);
            };
        }

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        // Patch 4.20 Illumination bonus magic damage: 10 + 8 * level + 0.2 AP.
        public static float GetIlluminationDamage(ObjAIBase lux) =>
            10f + 8f * GetLevel(lux) + GetFlatMagicDamageMod(lux) * 0.2f;

        public static Vector3 ClampPoint(Vector3 start, Vector3 target, float maxRange)
        {
            Vector3 delta = target - start;
            delta.Y = 0;
            float len = delta.Length();
            if (len < 1f)
            {
                return start + Vector3.UnitX * maxRange;
            }
            if (len > maxRange)
            {
                Vector3 clamped = start + delta / len * maxRange;
                clamped.Y = start.Y;
                return clamped;
            }
            return target;
        }

        public static Vector3 ExtendPoint(Vector3 start, Vector3 target, float exactRange)
        {
            Vector3 delta = target - start;
            delta.Y = 0;
            float len = delta.Length();
            Vector3 dir = len < 1f ? Vector3.UnitX : delta / len;
            return new Vector3(start.X + dir.X * exactRange, start.Y, start.Z + dir.Z * exactRange);
        }

        public static float PointToSegmentDistanceXZ(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector2 pv = new(p.X, p.Z);
            Vector2 av = new(a.X, a.Z);
            Vector2 bv = new(b.X, b.Z);
            Vector2 ab = bv - av;
            float lenSq = ab.LengthSquared();
            if (lenSq < 0.001f)
            {
                return Vector2.Distance(pv, av);
            }
            float t = Math.Clamp(Vector2.Dot(pv - av, ab) / lenSq, 0f, 1f);
            Vector2 proj = av + ab * t;
            return Vector2.Distance(pv, proj);
        }
    }

    // Passive slot — Illumination logic lives in Buffs.LuxIlluminatingFraulein and CharScriptLux.
    public class LuxIlluminationPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Light Binding.
    // Hits up to 2 targets: 1st takes 60/110/160/210/260 (+0.7 AP) magic dmg + 2s root; 2nd takes 50% dmg & 50% root.
    public class LuxLightBinding : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units, Pierces: 1);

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
            Vector3 targetPos = LuxKit.ExtendPoint(start, GetCastSpellTargetPos(spell), 1175f);
            FaceDirection(owner, targetPos);

            LuxKit.BindingContexts[owner.NetId] = new LuxKit.BindingContext();

            SpellEffectCreate(out _, out _, "LuxLightBinding_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            // ExtraSpell2 (slot 1) = LuxLightBindingMis
            SpellCast(owner, default, targetPos, targetPos, 1, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
        }
    }

    // ExtraSpell2 — LuxLightBindingMis.
    public class LuxLightBindingMis : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || LuxKit.IsBuilding(target))
            {
                return;
            }

            if (!LuxKit.BindingContexts.TryGetValue(owner.NetId, out var ctx))
            {
                ctx = LuxKit.BindingContexts[owner.NetId] = new LuxKit.BindingContext();
            }
            if (ctx.Hits >= 2 || !ctx.HitTargets.Add(target.NetId))
            {
                return;
            }

            ctx.Hits++;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            var data = owner.Spells.Q.Data;
            float scale = ctx.Hits == 1 ? 1.0f : (data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] / 100f : 0.5f);
            float damage = (data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient) * scale;
            float rootDuration = (data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 2.0f) * scale;

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            ApplyRoot(owner, target, rootDuration);
            AddBuff(owner, target, new Buffs.LuxIlluminatingFraulein(), 1, 1, LuxKit.IlluminationDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);

            SpellEffectCreate(out _, out _, "LuxLightBinding_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            if (ctx.Hits >= 2)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // ExtraSpell5 — LuxLightBindingDummy.
    public class LuxLightBindingDummy : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // W — Prismatic Barrier.
    // Boomerang wand shielding Lux and allied champions out & back for 80/105/130/155/180 (+0.35 AP) for 3s.
    public class LuxPrismaticWave : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override bool? BotHelpsAllies => true;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float shieldAmount = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = LuxKit.ExtendPoint(start, GetCastSpellTargetPos(spell), 1075f);
            FaceDirection(owner, targetPos);

            var ctx = new LuxKit.ShieldContext
            {
                Returning = false,
                ShieldAmount = shieldAmount,
            };
            ctx.OutHit.Add(owner.NetId);
            LuxKit.ShieldContexts[owner.NetId] = ctx;

            // Immediately shield Lux on cast.
            AddBuff(owner, owner, new Buffs.LuxPrismaticWaveShield(shieldAmount), 1, 1, 3.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            // ExtraSpell4 (slot 3) = LuxPrismaticWaveMissile
            SpellCast(owner, default, targetPos, targetPos, 3, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false, default);
        }
    }

    // ExtraSpell4 — LuxPrismaticWaveMissile (outgoing + returning boomerang).
    public class LuxPrismaticWaveMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || target is not Champion || GetTeamID_CS(target) != GetTeamID_CS(owner))
            {
                return;
            }
            if (!LuxKit.ShieldContexts.TryGetValue(owner.NetId, out var ctx))
            {
                return;
            }

            var set = ctx.Returning ? ctx.ReturnHit : ctx.OutHit;
            if (!set.Add(target.NetId))
            {
                return;
            }

            AddBuff(owner, target, new Buffs.LuxPrismaticWaveShield(ctx.ShieldAmount), 1, 1, 3.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            ApplyAssistMarker(owner, target, 10f);

            SpellEffectCreate(out _, out _, "LuxPrismaticWave_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
        }

        // The engine flies the wand back to Lux (LineMissileBounces); the way back shields everyone again.
        public override void OnMissileUpdate(SpellMissile missile)
        {
            if (missile is SpellLineMissile { Bounced: true } line
                && LuxKit.ShieldContexts.TryGetValue(owner.NetId, out var ctx) && !ctx.Returning)
            {
                ctx.Returning = true;
                line.ResetHitHistory();
            }
        }

        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition)
        {
            // Re-shield Lux upon wand return if alive.
            if (LuxKit.ShieldContexts.TryGetValue(owner.NetId, out var ctx)
                && ctx.Returning && !owner.Stats.IsDead && ctx.ReturnHit.Add(owner.NetId))
            {
                AddBuff(owner, owner, new Buffs.LuxPrismaticWaveShield(ctx.ShieldAmount), 1, 1, 3.0f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    // E — Lucent Singularity.
    // Lobs a sphere that leaves a 5s slow zone (20/24/28/32/36% slow, 350 radius). Pressed again it detonates for
    // 60/105/150/195/240 (+0.6 AP) magic dmg + Illumination.
    public class LuxLightStrikeKugel : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect2Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        // Bots: the sphere flies at the missile's speed before the zone is there.
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: 1300, Range: 1100);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        // The sphere lands: the data's own missile carries it to the cast point.
        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition)
        {
            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            var data = owner.Spells.E.Data;
            float slowPct = data.Effect1Amount[rank] / 100f;
            float damage = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float duration = data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 5.0f;

            AddBuff(owner, owner, new Buffs.LuxLightStrikeKugelZone(missileEndPosition, rank, damage, slowPct), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // E pressed again (the slot holds this while the zone is down).
    public class LuxLightstrikeToggle : SpellScript
    {
        // With the zone down, detonate as soon as an enemy champion is inside the 350u blast radius.
        public override bool? BotWantsRecast(AttackableUnit? target)
        {
            if (!LuxKit.Zones.TryGetValue(owner.NetId, out var zone))
            {
                return false;
            }
            foreach (var unit in GetUnitsInArea(owner, zone, 345f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (!unit.Stats.IsDead)
                {
                    return true;
                }
            }
            return target is not null and not Champion && !target.Stats.IsDead
                && Vector2.Distance(target.Position, zone.ToVector2()) <= 345f;
        }

        public override bool? BotWantsCast(AttackableUnit target) => BotWantsRecast(target);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            SpellBuffRemove(owner, nameof(Buffs.LuxLightStrikeKugelZone), owner, 0);
        }
    }

    // R — Final Spark.
    // 0.5s delay 3340-range beam dealing 300/400/500 (+0.75 AP) magic damage. Triggers & refreshes Illumination.
    public class LuxMaliceCannon : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 3)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 0.5f, Range: 2500, Radius: 95);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            Vector3 start = GetUnitPosition(owner);
            Vector3 end = LuxKit.ExtendPoint(start, GetCastSpellTargetPos(spell), 3340f);
            FaceDirection(owner, end);
            owner.PlayAnimation("Spell4", 0, speedScale: 1);

            SpellEffectCreate(out _, out _, "LuxMaliceCannon_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            AddBuff(owner, owner, new Buffs.LuxMaliceCannonDelay(start, end, damage), 1, 1, 0.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // ExtraSpell3 — LuxMaliceCannonMis.
    public class LuxMaliceCannonMis : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };
    }
}

namespace Buffs
{
    public class LuxIlluminatingFraulein : BuffScript
    {
        private EffectEmitter? fx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LuxIlluminatingFraulein",
            BuffTextureName = "LuxIlluminatingFraulein.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "LuxDebuff.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }
    }

    public class LuxPrismaticWaveShield : BuffScript
    {
        private float shieldHealth;
        private EffectEmitter? fx;

        public LuxPrismaticWaveShield(float shieldHealth = 80f)
        {
            this.shieldHealth = shieldHealth;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LuxPrismaticWaveShield",
            BuffTextureName = "LuxPrismaWrap.dds",
        };

        public override void OnActivate()
        {
            IncreaseShield(owner, shieldHealth, true, true);
            string troy = (attacker != null && owner.NetId == attacker.NetId)
                ? "LuxPrismaticWave_shieldself.troy"
                : "LuxPrismaticWave_shield.troy";
            SpellEffectCreate(out fx, out _, troy, default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (shieldHealth > 0f)
            {
                RemoveShield(owner, shieldHealth, true, true);
                shieldHealth = 0f;
            }
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (shieldHealth <= 0f || damageAmount <= 0f)
            {
                return;
            }
            float absorbed = Math.Min(shieldHealth, damageAmount);
            shieldHealth -= absorbed;
            damageAmount -= absorbed;
            ReduceShield(owner, absorbed, true, true);
            if (shieldHealth <= 0f)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class LuxLightStrikeKugelZone : BuffScript
    {
        private readonly Vector3 targetPos;
        private readonly int rank;
        private readonly float damage;
        private readonly float slowPct;
        private float lastTickTime;
        private EffectEmitter? zoneFx;
        private EffectEmitter? enemyZoneFx;
        private EffectEmitter? orbFx;
        private Region? vision;

        public LuxLightStrikeKugelZone(Vector3 targetPos = default, int rank = 1, float damage = 60f, float slowPct = 0.2f)
        {
            this.targetPos = targetPos;
            this.rank = rank;
            this.damage = damage;
            this.slowPct = slowPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LuxLightStrikeKugel",
            BuffTextureName = "LuxLightStrikeKugel.dds",
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out zoneFx, out enemyZoneFx, "LuxLightstrike_tar_green.troy", "LuxLightstrike_tar_red.troy",
                GetTeamID_CS(owner), 350, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, targetPos,
                default, default, targetPos, false, false, false, false, false);
            // The orb stays in the middle of the zone until it bursts.
            SpellEffectCreate(out orbFx, out _, "LuxLightstrike_mis.troy", default,
                GetTeamID_CS(owner), 350, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, targetPos,
                default, default, targetPos, false, false, false, false, false);

            Spells.LuxKit.Zones[owner.NetId] = targetPos;
            vision = AddPosPerceptionBubble(GetTeamID_CS(owner), 650, targetPos, 6, default, false);

            if (owner is ObjAIBase ai)
            {
                SetSpell(ai, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.LuxLightstrikeToggle));
                float manaCost = ai.Spells.E.Data.ManaCost[Math.Clamp(rank, 1, 5)];
                SetPARCostInc(ai, 2, SpellSlotType.SpellSlots, -manaCost, PrimaryAbilityResourceType.MANA);
                SetSlotSpellCooldownTimeVer2(0.25f, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ai, false);
            }
        }

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.25f, ref lastTickTime, true))
            {
                return;
            }
            if (owner is not ObjAIBase lux)
            {
                return;
            }

            foreach (AttackableUnit unit in GetUnitsInArea(lux, targetPos, 350f, Spells.LuxKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || Spells.LuxKit.IsBuilding(unit))
                {
                    continue;
                }
                AddBuff(lux, unit, new LuxLightStrikeKugelSlow(slowPct), 1, 1, 0.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(zoneFx);
            SpellEffectRemove(enemyZoneFx);
            SpellEffectRemove(orbFx);
            if (vision != null)
            {
                RemovePerceptionBubble(vision);
            }
            Spells.LuxKit.Zones.Remove(owner.NetId);

            if (owner is not ObjAIBase lux)
            {
                return;
            }

            SpellEffectCreate(out _, out _, "LuxBlitz_nova.troy", default, GetTeamID_CS(lux), 350, 0,
                TeamId.TEAM_UNKNOWN, default, lux, false, default, default, targetPos, default, default, targetPos, true, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(lux, targetPos, 350f, Spells.LuxKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || Spells.LuxKit.IsBuilding(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(lux, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, lux);
                AddBuff(lux, unit, new LuxIlluminatingFraulein(), 1, 1, Spells.LuxKit.IlluminationDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }

            SetSpell(lux, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.LuxLightStrikeKugel));
            SetPARCostInc(lux, 2, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
            int eRank = Math.Clamp(lux.Spells.E.Level, 1, 5);
            float baseCd = lux.Spells.E.Data.Cooldown[eRank];
            float cd = baseCd * (1f + GetPercentCooldownMod(lux));
            SetSlotSpellCooldownTimeVer2(Math.Max(0.5f, cd), 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, lux, false);
        }
    }

    public class LuxLightStrikeKugelSlow : BuffScript
    {
        private readonly float slowPct;

        public LuxLightStrikeKugelSlow(float slowPct = 0.2f)
        {
            this.slowPct = slowPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LuxLightStrikeKugelSlow",
            BuffTextureName = "LuxLightStrikeKugel.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -slowPct);
        }
    }

    public class LuxMaliceCannonDelay : BuffScript
    {
        private readonly Vector3 startPos;
        private readonly Vector3 endPos;
        private readonly float damage;
        private EffectEmitter? beamFx;

        public LuxMaliceCannonDelay(Vector3 startPos = default, Vector3 endPos = default, float damage = 300f)
        {
            this.startPos = startPos;
            this.endPos = endPos;
            this.damage = damage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LuxMaliceCannonDelay",
            BuffTextureName = "LuxMaliceCannon.dds",
        };

        public override void OnActivate()
        {
            Lock();
            SpellEffectCreate(out beamFx, out _, "LuxMaliceCannon_beam.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, startPos, default, default, endPos, false, false, false, false, false);
        }

        public override void OnUpdateStats()
        {
            Lock();
        }

        // The wind-up: no walking, attacking or casting until the beam fires. The flags end with the buff.
        private void Lock()
        {
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is not ObjAIBase lux || lux.Stats.IsDead)
            {
                // Broken wind-up: no beam.
                SpellEffectRemove(beamFx);
                return;
            }

            // The effect shows its red warning for the first second; the beam follows and needs time to play.
            AddBuff(lux, lux, new LuxMaliceCannonBeamFade(beamFx), 1, 1, 2.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            Vector3 mid = (startPos + endPos) * 0.5f;
            float halfLen = 1750f;
            float halfWidth = 95f;

            foreach (AttackableUnit unit in GetUnitsInArea(lux, mid, halfLen, Spells.LuxKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || Spells.LuxKit.IsBuilding(unit))
                {
                    continue;
                }

                float dist = Spells.LuxKit.PointToSegmentDistanceXZ(unit.Position3D, startPos, endPos);
                if (dist > halfWidth + unit.CollisionRadius)
                {
                    continue;
                }

                BreakSpellShields(unit);

                // If target already has Illumination, trigger it before refreshing.
                if (GetBuffCountFromCaster(unit, lux, nameof(LuxIlluminatingFraulein)) > 0)
                {
                    float illumDmg = Spells.LuxKit.GetIlluminationDamage(lux);
                    ApplyDamage(lux, unit, illumDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, lux);
                    SpellEffectCreate(out _, out _, "LuxPassive_tar.troy", default, GetTeamID_CS(lux), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, lux, false, unit, default, default, unit, default, default, true, false, false, false, false);
                }

                ApplyDamage(lux, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, lux);
                AddBuff(lux, unit, new LuxIlluminatingFraulein(), 1, 1, Spells.LuxKit.IlluminationDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);

                SpellEffectCreate(out _, out _, "LuxMaliceCannon_tar.troy", default, GetTeamID_CS(lux), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, lux, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }
        }
    }

    public class LuxMaliceCannonBeamFade : BuffScript
    {
        private readonly EffectEmitter? beamFx;

        public LuxMaliceCannonBeamFade(EffectEmitter? beamFx = null)
        {
            this.beamFx = beamFx;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnDeactivate(bool expired) => SpellEffectRemove(beamFx);
    }
}

namespace CharScripts
{
    public class CharScriptLux : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [0, 2, 3]; // Q -> E -> R; W (Prismatic Barrier) omitted from offense
        public override int[]? BotSkillOrder => [2, 0, 1];
        public override float BotManaReserve => 0.22f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.40f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss || Spells.LuxKit.IsBuilding(target))
            {
                return;
            }
            if (GetBuffCountFromCaster(target, owner, nameof(Buffs.LuxIlluminatingFraulein)) <= 0)
            {
                return;
            }

            SpellBuffRemove(target, nameof(Buffs.LuxIlluminatingFraulein), owner, 0);
            float bonusDmg = Spells.LuxKit.GetIlluminationDamage(owner);
            ApplyDamage(owner, target, bonusDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, owner);

            SpellEffectCreate(out _, out _, "LuxPassive_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }
}
