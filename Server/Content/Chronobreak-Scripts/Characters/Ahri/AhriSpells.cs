#nullable enable
// Patch 4.20 Gold Standard implementation for Ahri.
// Numbers come from 4.20 spell data (AhriOrbofDeception, AhriFoxFire, AhriSeduce, AhriTumble).
// EffectNAmount is 1-based (index 0 is Level0).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class AhriKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        // Per-cast tracking for Essence Theft (max 3 stacks per spell cast, or empowered heal on all hits).
        public sealed class CastContext
        {
            public bool Empowered;
            public int StacksAwarded;
            public readonly HashSet<uint> HitTargets = new();
            public readonly Dictionary<uint, int> TargetHitCounts = new();
        }

        public static readonly Dictionary<uint, CastContext> OrbOutContext = new();
        public static readonly Dictionary<uint, CastContext> OrbReturnContext = new();
        public static readonly Dictionary<uint, CastContext> FoxFireContext = new();
        public static readonly Dictionary<uint, CastContext> SeduceContext = new();
        public static readonly Dictionary<uint, CastContext> TumbleContext = new();

        // Game time each Ahri's orb was last seen away from her hand.
        public static readonly Dictionary<uint, float> OrbAway = new();

        static AhriKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                OrbOutContext.Remove(c.NetId);
                OrbReturnContext.Remove(c.NetId);
                FoxFireContext.Remove(c.NetId);
                SeduceContext.Remove(c.NetId);
                TumbleContext.Remove(c.NetId);
                OrbAway.Remove(c.NetId);
            };
        }
        public static void MarkOrbAway(ObjAIBase ahri) => OrbAway[ahri.NetId] = GetGameTime();

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        public static void OnSpellHitTarget(ObjAIBase ahri, AttackableUnit target, CastContext ctx)
        {
            if (IsBuilding(target) || IsWard(target))
            {
                return;
            }
            // The empowered heal is spent by the next spell that hits an enemy, not by one that whiffs.
            if (!ctx.Empowered && ctx.StacksAwarded == 0
                && GetBuffCountFromCaster(ahri, ahri, nameof(Buffs.AhriSoulCrusher)) > 0)
            {
                ctx.Empowered = true;
                SpellBuffRemove(ahri, nameof(Buffs.AhriSoulCrusher), ahri, 0);
            }
            if (ctx.Empowered)
            {
                // Patch 4.20 Essence Theft heal: 2 + level + 0.09 AP per enemy hit.
                float heal = 2f + GetLevel(ahri) + GetFlatMagicDamageMod(ahri) * 0.09f;
                IncHealth(ahri, heal, ahri);
                SpellEffectCreate(out _, out _, "Ahri_PassiveHeal.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, ahri, false, ahri, default, default, ahri, default, default, true, false, false, false, false);
                return;
            }
            if (ctx.StacksAwarded >= 3)
            {
                return;
            }
            ctx.StacksAwarded++;
            int current = GetBuffCountFromCaster(ahri, ahri, nameof(Buffs.AhriSoulCrusherCounter));
            if (current + 1 >= 9)
            {
                SpellBuffRemoveStacks(ahri, ahri, nameof(Buffs.AhriSoulCrusherCounter), 0);
                AddBuff(ahri, ahri, new Buffs.AhriSoulCrusher(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            else
            {
                AddBuff(ahri, ahri, new Buffs.AhriSoulCrusherCounter(), 9, 1, 25000f,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.AURA, 0, true, false, false);
            }
        }

        /// <summary>
        /// Applies Ahri's spell damage, including Patch 4.20 Charm (+20% damage amplification for 6s,
        /// which also amplifies Orb of Deception's return true damage).
        /// </summary>
        public static void ApplyAhriDamage(
            ObjAIBase ahri,
            AttackableUnit target,
            float baseDamage,
            DamageType damageType,
            DamageSource damageSource,
            bool allowCharmAmp = true)
        {
            float dmg = baseDamage;
            if (allowCharmAmp && GetBuffCountFromCaster(target, ahri, nameof(Buffs.AhriSeduceDoom)) > 0)
            {
                dmg *= 1.2f;
            }
            ApplyDamage(ahri, target, dmg, damageType, damageSource, 1, 0, 0, false, false, ahri);
        }

        public static void HitAlongReturn(ObjAIBase ahri, SpellMissile missile)
        {
            var data = ahri.Spells.Q.Data;
            int rank = Math.Clamp(ahri.Spells.Q.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(ahri) * data.Coefficient;

            if (!OrbReturnContext.TryGetValue(ahri.NetId, out var ctx))
            {
                ctx = OrbReturnContext[ahri.NetId] = new CastContext();
            }

            foreach (AttackableUnit unit in GetUnitsInArea(ahri, missile.Position3D, 110f, Enemies, default, true))
            {
                if (unit.Stats.IsDead || IsBuilding(unit) || !ctx.HitTargets.Add(unit.NetId))
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyAhriDamage(ahri, unit, damage, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELLAOE);
                if (!IsDead(ahri))
                {
                    OnSpellHitTarget(ahri, unit, ctx);
                }
                SpellEffectCreate(out _, out _, "Ahri_Orb_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, unit, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }
        }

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
    }

    // Passive slot — Essence Theft logic lives in CharScriptAhri and AhriKit.
    public class AhriPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Orb of Deception.
    // Magic damage out (40/65/90/115/140 + 0.35 AP), True damage back (40/65/90/115/140 + 0.35 AP).
    public class AhriOrbofDeception : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float pass = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float amp = target != null && GetBuffCountFromCaster(target, owner, nameof(Buffs.AhriSeduceDoom)) > 0 ? 1.2f : 1f;
            // Outgoing magic pass + returning true-damage pass.
            return pass * 2f * amp;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "AhriOrbMissile", Range: 880);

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
            Vector3 targetPos = AhriKit.ClampPoint(start, GetCastSpellTargetPos(spell), 880f);
            FaceDirection(owner, targetPos);

            AhriKit.OrbOutContext[owner.NetId] = new AhriKit.CastContext();
            AhriKit.OrbReturnContext[owner.NetId] = new AhriKit.CastContext();
            AhriKit.MarkOrbAway(owner);

            SpellEffectCreate(out _, out _, "Ahri_Orb_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            // ExtraSpell1 (slot 0) = AhriOrbMissile
            SpellCast(owner, default, targetPos, targetPos, 0, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
        }
    }

    // ExtraSpell1 — Outgoing Orb of Deception missile.
    public class AhriOrbMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || AhriKit.IsBuilding(target))
            {
                return;
            }
            if (!AhriKit.OrbOutContext.TryGetValue(owner.NetId, out var ctx))
            {
                ctx = AhriKit.OrbOutContext[owner.NetId] = new AhriKit.CastContext();
            }
            if (!ctx.HitTargets.Add(target.NetId))
            {
                return;
            }

            var data = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            AhriKit.ApplyAhriDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE);
            AhriKit.OnSpellHitTarget(owner, target, ctx);

            SpellEffectCreate(out _, out _, "Ahri_Orb_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default, true, false, false, false, false);
        }

        public override void OnMissileUpdate(SpellMissile missile) => AhriKit.MarkOrbAway(owner);

        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition)
        {
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            // Share stack counter with outgoing cast so total Q stacks <= 3.
            if (AhriKit.OrbOutContext.TryGetValue(owner.NetId, out var outCtx) &&
                AhriKit.OrbReturnContext.TryGetValue(owner.NetId, out var retCtx))
            {
                retCtx.StacksAwarded = outCtx.StacksAwarded;
                retCtx.Empowered = outCtx.Empowered;
            }

            if (IsDead(owner))
            {
                // ExtraSpell7 (slot 6) = AhriOrbReturnDead
                Vector3 corpsePos = GetUnitPosition(owner);
                SpellCast(owner, default, corpsePos, corpsePos, 6, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, true, missileEndPosition);
            }
            else
            {
                // ExtraSpell2 (slot 1) = AhriOrbReturn
                Vector3 ahriPos = GetUnitPosition(owner);
                SpellCast(owner, owner, ahriPos, ahriPos, 1, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, true, missileEndPosition);
            }
        }
    }

    // ExtraSpell2 — Returning Orb of Deception missile (True Damage, amplified by Charm).
    public class AhriOrbReturn : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void OnMissileUpdate(SpellMissile missile)
        {
            if (IsDead(owner))
            {
                // Ahri died mid-return: the orb flies on to her corpse.
                int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
                Vector3 corpsePos = GetUnitPosition(owner);
                SpellCast(owner, default, corpsePos, corpsePos, 6, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, true, missile.Position3D);
                DestroyMissile(missile);
                return;
            }
            AhriKit.MarkOrbAway(owner);
            AhriKit.HitAlongReturn(owner, missile);

            if (DistanceBetweenPoints(missile.Position3D, GetUnitPosition(owner)) <= 90f)
            {
                DestroyMissile(missile);
            }
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == owner || target.Stats.IsDead || AhriKit.IsBuilding(target))
            {
                return;
            }
            if (!AhriKit.OrbReturnContext.TryGetValue(owner.NetId, out var ctx))
            {
                ctx = AhriKit.OrbReturnContext[owner.NetId] = new AhriKit.CastContext();
            }
            if (!ctx.HitTargets.Add(target.NetId))
            {
                return;
            }
            var data = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            AhriKit.ApplyAhriDamage(owner, target, damage, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELLAOE);
            AhriKit.OnSpellHitTarget(owner, target, ctx);
            SpellEffectCreate(out _, out _, "Ahri_Orb_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    // ExtraSpell7 — Returning Orb of Deception when Ahri died mid-flight.
    public class AhriOrbReturnDead : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void OnMissileUpdate(SpellMissile missile)
        {
            AhriKit.MarkOrbAway(owner);
            AhriKit.HitAlongReturn(owner, missile);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || AhriKit.IsBuilding(target))
            {
                return;
            }
            if (!AhriKit.OrbReturnContext.TryGetValue(owner.NetId, out var ctx))
            {
                ctx = AhriKit.OrbReturnContext[owner.NetId] = new AhriKit.CastContext();
            }
            if (!ctx.HitTargets.Add(target.NetId))
            {
                return;
            }
            var data = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            AhriKit.ApplyAhriDamage(owner, target, damage, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELLAOE);
            SpellEffectCreate(out _, out _, "Ahri_Orb_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    // W — Fox-Fire.
    // 3 orbiting fox-fires (40/65/90/115/140 + 0.4 AP); repeat hits on same target deal 30% damage.
    public class AhriFoxFire : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float fullDamage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float amp = target != null && GetBuffCountFromCaster(target, owner, nameof(Buffs.AhriSeduceDoom)) > 0 ? 1.2f : 1f;
            // 3 flames on one target: 100% + 30% + 30% = 160%.
            return fullDamage * 1.6f * amp;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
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
            AhriKit.FoxFireContext[owner.NetId] = new AhriKit.CastContext();

            SpellEffectCreate(out _, out _, "Ahri_FoxFire_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            AddBuff(owner, owner, new Buffs.AhriFoxFire(rank), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell3 — Fox-Fire orbiting visual/missile slot.
    public class AhriFoxFireMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };
    }

    // ExtraSpell4 — Fox-Fire homing missile (prioritizes Champions, 30% repeat hit damage).
    public class AhriFoxFireMissileTwo : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || AhriKit.IsBuilding(target))
            {
                return;
            }
            if (!AhriKit.FoxFireContext.TryGetValue(owner.NetId, out var ctx))
            {
                ctx = AhriKit.FoxFireContext[owner.NetId] = new AhriKit.CastContext();
            }
            int prevHits = ctx.TargetHitCounts.TryGetValue(target.NetId, out int c) ? c : 0;
            ctx.TargetHitCounts[target.NetId] = prevHits + 1;

            var data = owner.Spells.W.Data;
            int rank = Math.Clamp(owner.Spells.W.Level, 1, 5);
            float fullDamage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float damage = prevHits == 0 ? fullDamage : fullDamage * 0.3f;

            AhriKit.ApplyAhriDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL);
            AhriKit.OnSpellHitTarget(owner, target, ctx);

            SpellEffectCreate(out _, out _, "Ahri_FoxFire_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    // E — Charm (AhriSeduce).
    // 60/90/120/150/180 + 0.35 AP magic dmg, 1/1.25/1.5/1.75/2s Charm, +20% Ahri magic/Q-true damage amp for 6s (Patch 4.20).
    public class AhriSeduce : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            return data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = AhriKit.ClampPoint(start, GetCastSpellTargetPos(spell), 975f);
            FaceDirection(owner, targetPos);

            AhriKit.SeduceContext[owner.NetId] = new AhriKit.CastContext();

            SpellEffectCreate(out _, out _, "Ahri_Charm_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            // ExtraSpell5 (slot 4) = AhriSeduceMissile
            SpellCast(owner, default, targetPos, targetPos, 4, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
        }
    }

    // ExtraSpell5 — Charm line missile (stops on first enemy hit).
    public class AhriSeduceMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || AhriKit.IsBuilding(target) || IsWard(target))
            {
                return;
            }
            if (!AhriKit.SeduceContext.TryGetValue(owner.NetId, out var ctx))
            {
                ctx = AhriKit.SeduceContext[owner.NetId] = new AhriKit.CastContext();
            }
            if (ctx.HitTargets.Count > 0)
            {
                return;
            }
            ctx.HitTargets.Add(target.NetId);
            DestroyMissile(missileNetworkID);

            var data = owner.Spells.E.Data;
            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float charmDuration = data.Effect2Amount[rank];

            // Charm itself does not amplify its own damage; apply debuff right after dealing Charm damage.
            AhriKit.ApplyAhriDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, allowCharmAmp: false);
            AhriKit.OnSpellHitTarget(owner, target, ctx);

            if (!target.Stats.IsDead)
            {
                AddBuff(owner, target, new Buffs.AhriSeduce(), 1, 1, charmDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.CHARM, 0, true, false, false);
                AddBuff(owner, target, new Buffs.AhriSeduceDoom(), 1, 1, 6f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }

            SpellEffectCreate(out _, out _, "Ahri_Charm_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    // R — Spirit Rush (AhriTumble).
    // Up to 3 dashes within 10s, each firing up to 3 bolts (70/110/150 + 0.3 AP, prioritizing Champions).
    public class AhriTumble : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float bolt = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            int charges = GetBuffCountFromCaster(owner, owner, nameof(Buffs.AhriTumble));
            int casts = charges > 0 ? charges : 3;
            float amp = target != null && GetBuffCountFromCaster(target, owner, nameof(Buffs.AhriSeduceDoom)) > 0 ? 1.2f : 1f;
            return bolt * casts * amp;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            AhriKit.TumbleContext[owner.NetId] = new AhriKit.CastContext();

            int charges = GetBuffCountFromCaster(owner, owner, nameof(Buffs.AhriTumble));
            if (charges == 0)
            {
                // First cast: grant 2 remaining charges for 10s, 1s internal recast cooldown, 0 mana on recasts.
                AddBuff(owner, owner, new Buffs.AhriTumble(rank), 3, 2, 10f,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                SetSlotSpellCooldownTimeVer2(1f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            }
            else if (charges > 1)
            {
                SpellBuffRemove(owner, nameof(Buffs.AhriTumble), owner, 0);
                SetSlotSpellCooldownTimeVer2(1f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            }
            else
            {
                // Final (3rd) cast: remove buff (OnDeactivate restores mana cost and sets full cooldown).
                SpellBuffRemoveStacks(owner, owner, nameof(Buffs.AhriTumble), 0);
            }

            Vector3 start = GetUnitPosition(owner);
            Vector3 destination = AhriKit.ClampPoint(start, GetCastSpellTargetPos(spell), 450f);
            FaceDirection(owner, destination);

            SpellEffectCreate(out _, out _, "Ahri_SpiritRush_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            Vector3 delta = destination - start;
            delta.Y = 0;
            float distance = delta.Length();
            float speed = GetMovementSpeed(owner) + 1200f;
            if (distance > 1f)
            {
                owner.DashToLocation(destination.ToVector2(), speed, 0, true, false);
            }

            float arriveTime = Math.Max(0.05f, distance / speed);
            CreateTimer(arriveTime, () => FireBolts(rank), false, false);
        }

        private void FireBolts(int rank)
        {
            if (IsDead(owner))
            {
                return;
            }
            Vector3 pos = GetUnitPosition(owner);
            var candidates = GetUnitsInArea(owner, pos, 800f, AhriKit.Enemies, default, true)
                .Where(u => IsValidEnemyTarget(owner, u) && (!GetStealthed(u) || CanSeeTarget(owner, u)))
                .OrderByDescending(u => u is Champion)
                .ThenBy(u => DistanceBetweenObjects(owner, u))
                .Take(3)
                .ToList();

            foreach (AttackableUnit enemy in candidates)
            {
                Vector3 ePos = GetUnitPosition(enemy);
                // ExtraSpell6 (slot 5) = AhriTumbleMissile
                SpellCast(owner, enemy, ePos, ePos, 5, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false, default);
            }
        }
    }

    // ExtraSpell6 — Spirit Rush homing essence bolt.
    public class AhriTumbleMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || AhriKit.IsBuilding(target))
            {
                return;
            }
            if (!AhriKit.TumbleContext.TryGetValue(owner.NetId, out var ctx))
            {
                ctx = AhriKit.TumbleContext[owner.NetId] = new AhriKit.CastContext();
            }
            var data = owner.Spells.R.Data;
            int rank = Math.Clamp(owner.Spells.R.Level, 1, 3);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            AhriKit.ApplyAhriDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL);
            AhriKit.OnSpellHitTarget(owner, target, ctx);

            SpellEffectCreate(out _, out _, "Ahri_SpiritRush_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }
}

namespace Buffs
{
    public class AhriSoulCrusherCounter : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AhriSoulCrusherCounter",
            BuffTextureName = "Ahri_SoulEater.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class AhriSoulCrusher : BuffScript
    {
        private EffectEmitter? fx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AhriSoulCrusher",
            BuffTextureName = "Ahri_SoulEater.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "Ahri_Passive.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, "root", default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }
    }

    public class AhriFoxFire : BuffScript
    {
        private readonly int rank;
        private int remainingFlames = 3;
        private float activatedAt;
        private float lastScan;

        public AhriFoxFire(int rank = 1)
        {
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AhriFoxFire",
            BuffTextureName = "Ahri_FoxFire.dds",
        };

        public override void OnActivate()
        {
            activatedAt = GetTime();
            lastScan = activatedAt;
        }

        public override void OnUpdateActions()
        {
            if (remainingFlames <= 0)
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            float now = GetTime();
            if (now - activatedAt < 0.25f)
            {
                return;
            }
            if (!ExecutePeriodically(0.15f, ref lastScan, true))
            {
                return;
            }
            if (owner is not ObjAIBase ai || IsDead(ai))
            {
                return;
            }

            Vector3 pos = GetUnitPosition(ai);
            AttackableUnit? chosen = GetUnitsInArea(ai, pos, 725f, Spells.AhriKit.Enemies, default, true)
                .Where(u => IsValidEnemyTarget(ai, u) && (!GetStealthed(u) || CanSeeTarget(ai, u)))
                .OrderByDescending(u => u is Champion)
                .ThenBy(u => DistanceBetweenObjects(ai, u))
                .FirstOrDefault();

            if (chosen == null)
            {
                return;
            }

            remainingFlames--;
            Vector3 targetPos = GetUnitPosition(chosen);
            // ExtraSpell4 (slot 3) = AhriFoxFireMissileTwo
            SpellCast(ai, chosen, targetPos, targetPos, 3, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false, default);

            if (remainingFlames <= 0)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    // Charm CC buff — enemy walks harmlessly toward Ahri at 50% reduced speed.
    public class AhriSeduce : BuffScript
    {
        private EffectEmitter? fx;
        private float lastMoveTime;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AhriSeduce",
            BuffTextureName = "Ahri_Charm.dds",
            PopupMessage = new[] { "game_floatingtext_Charmed" },
        };

        public override void OnActivate()
        {
            SetCharmed(owner, true);
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SpellEffectCreate(out fx, out _, "Ahri_Charm_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            // The slow is not in the movement speed yet, so the first step applies it itself.
            WalkTowardCaster(0.5f);
        }

        public override void OnDeactivate(bool expired)
        {
            // The last step would carry the target on towards her after the charm. A knock-up is left alone.
            if (GetCanMove(owner))
            {
                StopMove(owner);
            }
            SetCharmed(owner, false);
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -0.5f);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(0.25f, ref lastMoveTime, false))
            {
                WalkTowardCaster(1f);
            }
        }

        private void WalkTowardCaster(float speedRatio)
        {
            ObjAIBase caster = GetBuffCasterUnit();
            if (caster == null || IsDead(caster) || IsDead(owner) || !GetCanMove(owner))
            {
                return;
            }
            Vector3 casterPos = GetUnitPosition(caster);
            if (DistanceBetweenObjects(owner, caster) > 80f)
            {
                float speed = Math.Max(60f, GetMovementSpeed(owner) * speedRatio);
                Move(owner, casterPos, speed, 0, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 0, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            }
        }
    }

    // Patch 4.20 Charm damage amplification debuff (+20% magic damage and Q true damage from Ahri for 6s).
    public class AhriSeduceDoom : BuffScript
    {
        private EffectEmitter? fx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AhriSeduceDoom",
            BuffTextureName = "Ahri_Charm.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "Ahri_Doom_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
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

    // The orb in her hand: gone while it flies as Q and while she is dead.
    public class AhriIdleParticle : BuffScript
    {
        private EffectEmitter? orb;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AhriIdleParticle",
            PersistsThroughDeath = true,
        };

        public override void OnUpdate()
        {
            // The grace covers the tick between the outgoing missile and the returning one.
            bool held = !owner.Stats.IsDead && (!Spells.AhriKit.OrbAway.TryGetValue(owner.NetId, out float away)
                || GetGameTime() - away > 0.1f);
            if (held && orb == null)
            {
                SpellEffectCreate(out orb, out _, "Ahri_Orb.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, "BUFFBONE_GLB_WEAPON_1", default, owner, default, default, false, false, false, false, false);
            }
            else if (!held && orb != null)
            {
                SpellEffectRemove(orb);
                orb = null;
            }
        }

        public override void OnDeactivate(bool expired) => SpellEffectRemove(orb);
    }

    // Spirit Rush multi-cast window (10s, up to 3 casts total, free mana on 2nd/3rd cast).
    public class AhriTumble : BuffScript
    {
        private readonly int rank;

        public AhriTumble(int rank = 1)
        {
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AhriTumble",
            BuffTextureName = "Ahri_SpiritRush.dds",
        };

        public override void OnActivate()
        {
            if (owner is ObjAIBase ai)
            {
                float manaCost = ai.Spells.R.Data.ManaCost[Math.Clamp(rank, 1, 3)];
                SetPARCostInc(ai, 3, SpellSlotType.SpellSlots, -manaCost, PrimaryAbilityResourceType.MANA);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            // Runs for every stack, itself still counted: a spent charge must not end the window while another is left.
            if (owner is ObjAIBase ai && GetBuffCountFromCaster(ai, ai, nameof(AhriTumble)) <= 1)
            {
                SetPARCostInc(ai, 3, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
                int rRank = Math.Clamp(ai.Spells.R.Level, 1, 3);
                float baseCd = ai.Spells.R.Data.Cooldown[rRank];
                float cd = baseCd * (1f + GetPercentCooldownMod(ai));
                SetSlotSpellCooldownTimeVer2(Math.Max(1f, cd), 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ai, false);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptAhri : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [2, 0, 1, 3]; // E -> Q -> W -> R
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.AhriIdleParticle(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }
}
