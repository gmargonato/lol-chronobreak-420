#nullable enable
// Patch 4.20 Gold Standard implementation for Brand.
// Numbers come from 4.20 spell data (BrandBlaze, BrandFissure, BrandConflagration, BrandWildfire).
// EffectNAmount is 1-based (index 0 is Level0).
using System;
using System.Collections.Generic;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class BrandKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static readonly Dictionary<uint, int> WildfireBounces = new();

        public static bool IsAblaze(AttackableUnit target, ObjAIBase brand) =>
            GetBuffCountFromCaster(target, brand, nameof(Buffs.BrandAblaze)) > 0;

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        public static Vector3 ClampPoint(Vector3 start, Vector3 target, float maxRange)
        {
            Vector3 delta = target - start;
            delta.Y = 0f;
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

        public static void ResolveWildfireHit(ObjAIBase brand, AttackableUnit target)
        {
            int rank = Math.Clamp(brand.Spells.R.Level, 1, 3);
            var data = brand.Spells.R.Data;
            float dmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(brand) * data.Coefficient;

            bool wasAblaze = IsAblaze(target, brand);

            WildfireBounces.TryGetValue(brand.NetId, out int bounces);
            bounces++;
            WildfireBounces[brand.NetId] = bounces;

            if (bounces < 5)
            {
                AttackableUnit? nextTarget = FindNextWildfireTarget(brand, target, wasAblaze);
                if (nextTarget != null)
                {
                    Vector3 origin = GetUnitPosition(target);
                    // ExtraSpell2 (slot 1) = BrandWildfireMissile
                    SpellCast(brand, nextTarget, nextTarget.Position3D, nextTarget.Position3D,
                        1, SpellSlotType.ExtraSlots, rank, true, true, false, true, false, true, origin);
                }
            }

            BreakSpellShields(target);
            ApplyDamage(brand, target, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, brand);
        }

        private static AttackableUnit? FindNextWildfireTarget(ObjAIBase brand, AttackableUnit current, bool prioritizeChampions)
        {
            if (prioritizeChampions)
            {
                foreach (AttackableUnit unit in GetRandomUnitsInArea(brand, current.Position3D, 600f,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, 10, default, false))
                {
                    if (unit != current && !IsDead(unit) && !ApiFunctionManager.IsWard(unit) && (!GetStealthed(unit) || CanSeeTarget(brand, unit)))
                    {
                        return unit;
                    }
                }
            }

            foreach (AttackableUnit unit in GetRandomUnitsInArea(brand, current.Position3D, 600f, Enemies, 10, default, false))
            {
                if (unit != current && !IsDead(unit) && !ApiFunctionManager.IsWard(unit) && (!GetStealthed(unit) || CanSeeTarget(brand, unit)))
                {
                    return unit;
                }
            }
            return null;
        }
    }

    // Passive slot stub — Blaze DoT lives in Buffs.BrandAblaze.
    public class BrandPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Sear (BrandBlaze + BrandBlazeMissile).
    // 80/120/160/200/240 (+0.65 AP) magic damage. Stuns for 2s if target is Ablaze.
    public class BrandBlaze : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float dmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            if (target?.Stats != null)
            {
                float burnTick = target.Stats.HealthPoints.Total * 0.02f;
                if (target.Team == TeamId.TEAM_NEUTRAL) burnTick = Math.Min(burnTick, 80f);
                dmg += burnTick;
            }
            return dmg;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units, Delay: 0.25f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = BrandKit.ClampPoint(start, GetCastSpellTargetPos(spell), 1050f);
            FaceDirection(owner, targetPos);

            // ExtraSpell1 (slot 0) = BrandBlazeMissile
            SpellCast(owner, default, targetPos, targetPos, 0, SpellSlotType.ExtraSlots, rank, true, false, false, false, false, false, default);
        }
    }

    public class BrandBlazeMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            // Returning before DestroyMissile lets the fireball fly on past wards.
            if (BrandKit.IsBuilding(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            if (GetStealthed(target) && target is not Champion && !CanSeeTarget(owner, target))
            {
                return;
            }

            var data = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float dmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            bool wasAblaze = BrandKit.IsAblaze(target, owner);

            BreakSpellShields(target);
            ApplyDamage(owner, target, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            if (wasAblaze)
            {
                ApplyStun(owner, target, 2f);
            }
            AddBuff(owner, target, new Buffs.BrandAblaze(), 1, 1, 4f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);

            SpellEffectCreate(out _, out _, "BrandBlaze_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // W — Pillar of Flame (BrandFissure).
    // 0.625s delay, 240 radius: 75/120/165/210/255 (+0.60 AP) magic damage (+25% vs Ablaze targets).
    public class BrandFissure : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float dmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            if (target != null && BrandKit.IsAblaze(target, owner))
            {
                dmg *= 1.25f;
            }
            if (target?.Stats != null)
            {
                float burnTick = target.Stats.HealthPoints.Total * 0.02f;
                if (target.Team == TeamId.TEAM_NEUTRAL) burnTick = Math.Min(burnTick, 80f);
                dmg += burnTick;
            }
            return dmg;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 0.625f);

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
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = BrandKit.ClampPoint(start, GetCastSpellTargetPos(spell), 900f);
            FaceDirection(owner, targetPos);

            TeamId teamID = GetTeamID_CS(owner);
            Minion marker = SpawnMinion("HiddenMinion", "TestCube", "idle.lua", targetPos, teamID,
                false, true, false, true, true, true, 0, false, true, (Champion)owner);
            AddBuff(owner, marker, new Buffs.BrandFissure(rank), 1, 1, 0.625f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // E — Conflagration (BrandConflagration + BrandConflagrationMissile).
    // 70/105/140/175/210 (+0.55 AP) magic damage. Spreads within 300 radius if target is Ablaze.
    public class BrandConflagration : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float dmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            if (target?.Stats != null)
            {
                float burnTick = target.Stats.HealthPoints.Total * 0.02f;
                if (target.Team == TeamId.TEAM_NEUTRAL) burnTick = Math.Min(burnTick, 80f);
                dmg += burnTick;
            }
            return dmg;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float dmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            bool wasAblaze = BrandKit.IsAblaze(target, owner);

            SpellEffectCreate(out _, out _, "BrandConflagration_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            ApplyDamage(owner, target, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            AddBuff(owner, target, new Buffs.BrandAblaze(), 1, 1, 4f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);

            if (wasAblaze)
            {
                Vector3 origin = GetUnitPosition(target);
                foreach (AttackableUnit unit in GetUnitsInArea(owner, origin, 300f, BrandKit.Enemies, default, true))
                {
                    if (unit == target || BrandKit.IsBuilding(unit) || ApiFunctionManager.IsWard(unit))
                    {
                        continue;
                    }
                    // ExtraSpell3 (slot 2) = BrandConflagrationMissile
                    SpellCast(owner, unit, unit.Position3D, unit.Position3D, 2, SpellSlotType.ExtraSlots, rank,
                        true, true, false, true, false, true, origin);
                }
            }
        }
    }

    public class BrandConflagrationMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            var data = owner.Spells.E.Data;
            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            float dmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            SpellEffectCreate(out _, out _, "BrandConflagration_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            ApplyDamage(owner, target, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            AddBuff(owner, target, new Buffs.BrandAblaze(), 1, 1, 4f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }
    }

    // R — Pyroclasm (BrandWildfire + BrandWildfireMissile).
    // 150/250/350 (+0.50 AP) magic damage, bounces up to 5 hits. Prioritizes Champions if bouncing off Ablaze target.
    public class BrandWildfire : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float singleHit = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float hits = 1f;
            if (target != null)
            {
                foreach (var unit in GetUnitsInArea(owner, target.Position3D, 600f, BrandKit.Enemies, default, true))
                {
                    if (unit != target && !unit.Stats.IsDead && !ApiFunctionManager.IsWard(unit))
                    {
                        hits = 2f;
                        break;
                    }
                }
            }
            float dmg = singleHit * hits;
            if (target?.Stats != null)
            {
                float burnTick = target.Stats.HealthPoints.Total * 0.02f;
                if (target.Team == TeamId.TEAM_NEUTRAL) burnTick = Math.Min(burnTick, 80f);
                dmg += burnTick;
            }
            return dmg;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            BrandKit.WildfireBounces[owner.NetId] = 0;
            BrandKit.ResolveWildfireHit(owner, target);
            SpellEffectCreate(out _, out _, "BrandConflagration_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
            AddBuff(owner, target, new Buffs.BrandAblaze(), 1, 1, 4f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }
    }

    public class BrandWildfireMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            BrandKit.ResolveWildfireHit(owner, target);
            SpellEffectCreate(out _, out _, "BrandConflagration_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
            AddBuff(owner, target, new Buffs.BrandAblaze(), 1, 1, 4f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }
    }

    public class BrandScorchAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    public class BrandPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BrandPassive",
            BuffTextureName = "BrandBlaze.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    // Blaze: 2% max HP magic damage per second for 4 seconds (8% total), capped at 80 per tick on monsters.
    // Three periodic ticks and one as it expires, as in Riot's script.
    public class BrandAblaze : BuffScript
    {
        private EffectEmitter? fx;
        private float tickTimer;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BrandAblaze",
            BuffTextureName = "BrandBlaze.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "BrandFireMark.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
            if (expired)
            {
                Burn();
            }
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1.05f, ref tickTimer, false))
            {
                Burn();
            }
        }

        private void Burn()
        {
            if (attacker == null || IsDead(owner))
            {
                return;
            }
            float dmg = GetMaxHealth(owner) * 0.02f;
            if (GetTeamID_CS(owner) == TeamId.TEAM_NEUTRAL)
            {
                dmg = Math.Min(dmg, 80f);
            }
            ApplyDamage(attacker, owner, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST, 1, 0, 0, false, false, attacker);
        }
    }

    public class BrandFissure : BuffScript
    {
        private readonly int rank;
        private EffectEmitter? greenFx;
        private EffectEmitter? redFx;
        private EffectEmitter? chargeFx;

        public BrandFissure(int rank = 1)
        {
            this.rank = rank;
        }

        public override void OnActivate()
        {
            SetNoRender(owner, true);
            SetForceRenderParticles(owner, true);
            SetGhosted(owner, true);
            SetTargetable(owner, false);
            SetInvulnerable(owner, true);
            SetSuppressCallForHelp(owner, true);
            SetIgnoreCallForHelp(owner, true);
            SetCallForHelpSuppresser(owner, true);

            TeamId teamID = GetTeamID_CS(attacker);
            Vector3 pos = owner.Position3D;
            SpellEffectCreate(out greenFx, out redFx, "BrandPOF_tar_green.troy", "BrandPOF_tar_red.troy",
                teamID, 240, 0, TeamId.TEAM_UNKNOWN, default, default, false, default, default, pos, default, default, pos, true, false, false, false, false);
            SpellEffectCreate(out chargeFx, out _, "BrandPOF_charge.troy", default,
                teamID, 240, 0, TeamId.TEAM_UNKNOWN, default, default, false, default, default, pos, default, default, pos, true, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (greenFx != null) SpellEffectRemove(greenFx);
            if (redFx != null) SpellEffectRemove(redFx);
            if (chargeFx != null) SpellEffectRemove(chargeFx);

            if (attacker != null)
            {
                TeamId teamID = GetTeamID_CS(attacker);
                SpellEffectCreate(out _, out _, "BrandPOF_tar.troy", default, teamID, 240, 0, TeamId.TEAM_UNKNOWN,
                    default, attacker, false, default, default, owner.Position3D, owner, default, default, true, false, false, false, false);

                var data = attacker.Spells.W.Data;
                int r = Math.Clamp(rank, 1, 5);
                float baseDmg = data.Effect1Amount[r] + GetFlatMagicDamageMod(attacker) * data.Coefficient;

                foreach (AttackableUnit unit in GetUnitsInArea(attacker, owner.Position3D, 240f, Spells.BrandKit.Enemies, default, true))
                {
                    if (Spells.BrandKit.IsBuilding(unit))
                    {
                        continue;
                    }
                    bool wasAblaze = Spells.BrandKit.IsAblaze(unit, attacker);
                    float dmg = wasAblaze ? baseDmg * 1.25f : baseDmg;

                    BreakSpellShields(unit);
                    ApplyDamage(attacker, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                    AddBuff(attacker, unit, new BrandAblaze(), 1, 1, 4f,
                        BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                }
            }

            SetInvulnerable(owner, false);
            if (owner is ObjAIBase ai)
            {
                ApplyDamage(ai, owner, 10000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 1, 1, false, false, attacker ?? ai);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptBrand : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [2, 0, 1, 3];
        public override int[]? BotSkillOrder => [1, 2, 0];
        public override float BotManaReserve => 0.22f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.BrandPassive(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }
    }
}
