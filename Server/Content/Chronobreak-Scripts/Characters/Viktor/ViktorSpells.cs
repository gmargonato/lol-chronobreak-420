// Patch 4.20 Viktor (4.17 rework): Glorious Evolution (Hex Core augments), Siphon Power Q (+ empowered AA + Turbocharge MS),
// Gravity Field W (stacking slow -> stun + Implosion pull), Death Ray E (drag-cast laser + Aftershock explosion),
// Chaos Storm R (initial burst + 0.5s interrupt + controllable storm DoT + Velocity speed) + all ExtraSpells.
// Numbers verified from 4.20 Viktor .ini spell data and fontconfig_en_US.txt.
using System;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    static class ViktorKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
        public const SpellDataFlags EnemyChamps =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

        // Hex Core item IDs (4.20 fontconfig): 3200 Prototype, 3196 mk-1, 3197 mk-2, 3198 Perfect Hex Core
        public const int ItemHexCoreProto = 3200;
        public const int ItemHexCoreMk1 = 3196;
        public const int ItemHexCoreMk2 = 3197;
        public const int ItemHexCorePerfect = 3198;

        // Patch 4.17/4.20 Siphon Power empowered AA bonus base magic damage by Viktor's level (1..18)
        public static readonly float[] QBonusByLevel =
        {
            0f,
            20f, 25f, 30f, 35f, 40f, 45f, 50f, 55f, 60f,
            70f, 80f, 90f, 110f, 130f, 150f, 170f, 190f, 210f
        };

        public static readonly Dictionary<uint, HashSet<uint>> DeathRayHits = new();
        public static readonly Dictionary<uint, HashSet<uint>> AftershockHits = new();
        public static readonly Dictionary<uint, Vector3> StormTargetPos = new();
        public static readonly Dictionary<uint, Minion> ActiveStorm = new();

        static ViktorKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                DeathRayHits.Remove(c.NetId);
                AftershockHits.Remove(c.NetId);
                StormTargetPos.Remove(c.NetId);
                ActiveStorm.Remove(c.NetId);
            };
        }

        public static void Fx(ObjAIBase caster, string fx, AttackableUnit target) =>
            SpellEffectCreate(out _, out _, fx, default, bindObject: target, caster: caster);

        public static void FxPos(ObjAIBase caster, string fx, Vector3 pos) =>
            SpellEffectCreate(out _, out _, fx, default, pos: pos, caster: caster);

        static bool HasAnyExplicitAugBuff(ObjAIBase viktor) =>
            GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQAug)) > 0 ||
            GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorWAug)) > 0 ||
            GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorEAug)) > 0 ||
            GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQWAug)) > 0 ||
            GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQEAug)) > 0 ||
            GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorWEAug)) > 0 ||
            GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQWEAug)) > 0;

        public static bool HasAugmentQ(ObjAIBase viktor)
        {
            if (viktor.ItemInventory.HasItem(ItemHexCorePerfect)) return true;
            if (GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQAug)) > 0 ||
                GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQWAug)) > 0 ||
                GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQEAug)) > 0 ||
                GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQWEAug)) > 0)
            {
                return true;
            }
            return !HasAnyExplicitAugBuff(viktor) && viktor.ItemInventory.HasItem(ItemHexCoreMk2);
        }

        public static bool HasAugmentW(ObjAIBase viktor)
        {
            if (viktor.ItemInventory.HasItem(ItemHexCorePerfect)) return true;
            return GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorWAug)) > 0 ||
                   GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQWAug)) > 0 ||
                   GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorWEAug)) > 0 ||
                   GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQWEAug)) > 0;
        }

        public static bool HasAugmentE(ObjAIBase viktor)
        {
            if (viktor.ItemInventory.HasItem(ItemHexCorePerfect)) return true;
            if (GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorEAug)) > 0 ||
                GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQEAug)) > 0 ||
                GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorWEAug)) > 0 ||
                GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQWEAug)) > 0)
            {
                return true;
            }
            return !HasAnyExplicitAugBuff(viktor) &&
                   (viktor.ItemInventory.HasItem(ItemHexCoreMk1) || viktor.ItemInventory.HasItem(ItemHexCoreMk2));
        }

        public static bool HasAugmentR(ObjAIBase viktor) =>
            viktor.ItemInventory.HasItem(ItemHexCorePerfect) ||
            GetBuffCountFromCaster(viktor, viktor, nameof(Buffs.ViktorQWEAug)) > 0;
    }

    // Q — Siphon Power. Targeted magic dmg + immediate shield + empowered next AA (ExtraSpell5 ViktorQBuff).
    // Augment (Turbocharge): +30% MS for 2.5s.
    public class ViktorPowerTransfer : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseShield = data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : (10f + 20f * rank);
            float shieldAmt = baseShield + GetFlatMagicDamageMod(owner) * 0.2f;
            float duration = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : 2.5f;
            float augMs = ViktorKit.HasAugmentQ(owner) ? 0.30f : 0f;

            AddBuff(owner, owner, new Buffs.ViktorShield(shieldAmt, augMs), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.ViktorPowerTransferReturn(), 1, 1, 3.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead)
            {
                return;
            }
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDmg = data.Effect1Amount[rank] > 0f ? data.Effect1Amount[rank] : (20f + 20f * rank);
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * 0.2f;

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            ViktorKit.Fx(owner, "Viktor_Reverb_tar.troy", target);

            // Visual return missile (ExtraSpell3 = ViktorPowerTransferReturn, slot index 2)
            SpellCast(owner, owner, target.Position3D, owner.Position3D, 2, SpellSlotType.ExtraSlots, level, true, true, false, false, false, true, target.Position3D);
        }
    }

    // ExtraSpell3 — Return missile visual for Siphon Power
    public class ViktorPowerTransferReturn : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // ExtraSpell5 — ViktorQBuff (Discharge empowered basic attack converting entire AA to magic dmg + level-scaling bonus + 0.5 AP).
    public class ViktorQBuff : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead)
            {
                return;
            }
            int lvl = Math.Clamp(GetLevel(owner), 1, 18);
            float bonusBase = ViktorKit.QBonusByLevel[lvl];
            float totalMagic = GetTotalAttackDamage(owner) + bonusBase + GetFlatMagicDamageMod(owner) * 0.5f;

            if (target is BaseTurret || target is ObjBuilding)
            {
                ApplyDamage(owner, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, owner);
            }
            else
            {
                ApplyDamage(owner, target, totalMagic, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
                ViktorKit.Fx(owner, "Viktor_Base_Q_Aug_Hit.troy", target);
            }
            SpellBuffRemove(owner, nameof(Buffs.ViktorPowerTransferReturn), owner, 0);
        }
    }

    // W — Gravity Field. 4s zone slowing enemies and adding stacks every 0.5s; at 3 stacks stuns for 1.5s.
    // Augment (Implosion): pulls stunned enemies to center.
    public class ViktorGravitonField : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 650f, Radius: 260f, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 0.5f);

        public override bool? BotWantsCast(AttackableUnit target) => target is Champion ? null : false;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 center = GetCastSpellTargetPos(spell);
            float slowAmt = -(data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : (24f + 4f * rank)) / 100f;
            float duration = data.Effect5Amount[rank] > 0f ? data.Effect5Amount[rank] : 4f;
            bool augmented = ViktorKit.HasAugmentW(owner);

            AddBuff(owner, owner, new Buffs.ViktorGravitonFieldZone(center, slowAmt, augmented), 1, 1, duration,
                BuffAddType.STACKS_AND_OVERLAPS, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // E — Death Ray. Drag-cast laser (range 550 start, 700 drag length). Fires ExtraSpell1 ViktorDeathRayMissile.
    // Augment (Aftershock): triggers a delayed explosion along the same wake (ExtraSpell6 ViktorEAugMissile).
    public class ViktorDeathRay : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override float BotRange => 1150f;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Missile: "ViktorDeathRayMissile", Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Range: 1150f, Radius: 90f);
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 ownerPos = GetUnitPosition(owner);
            Vector3 start = GetCastSpellTargetPos(spell);
            Vector3 dragEnd = GetSpellDragEndPos(spell);

            // Clamp start within 550 range of Viktor
            Vector3 toStart = start - ownerPos;
            toStart.Y = 0;
            if (toStart.Length() > 550f && toStart.Length() > 1f)
            {
                start = ownerPos + Vector3.Normalize(toStart) * 550f;
                start.Y = ownerPos.Y;
            }

            Vector3 rayDelta = dragEnd - start;
            rayDelta.Y = 0;
            Vector3 dir = rayDelta.LengthSquared() > 1f
                ? Vector3.Normalize(rayDelta)
                : (toStart.LengthSquared() > 1f ? Vector3.Normalize(toStart) : owner.Direction);

            Vector3 end = start + dir * 700f;
            end.Y = start.Y;

            ViktorKit.DeathRayHits[owner.NetId] = new HashSet<uint>();
            ViktorKit.AftershockHits[owner.NetId] = new HashSet<uint>();

            // ExtraSpell1 = ViktorDeathRayMissile (slot index 0)
            SpellCast(owner, default, end, end, 0, SpellSlotType.ExtraSlots, level, true, true, false, false, false, true, start);

            if (ViktorKit.HasAugmentE(owner))
            {
                // ExtraSpell7 = ViktorEAugParticle buildup visual (slot index 6)
                SpellCast(owner, default, end, end, 6, SpellSlotType.ExtraSlots, level, true, true, false, false, false, true, start);
                // Schedule Aftershock explosion wave 0.6s later
                AddBuff(owner, owner, new Buffs.ViktorAftershockTimer(start, end, level), 1, 1, 0.6f,
                    BuffAddType.STACKS_AND_OVERLAPS, BuffType.INTERNAL, 0, true, false, false);
            }
        }
    }

    // ExtraSpell1 — Primary Death Ray laser missile
    public class ViktorDeathRayMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead || target is BaseTurret || target is ObjBuilding)
            {
                return;
            }
            if (!ViktorKit.DeathRayHits.TryGetValue(owner.NetId, out HashSet<uint> hits))
            {
                hits = ViktorKit.DeathRayHits[owner.NetId] = new HashSet<uint>();
            }
            if (!hits.Add(target.NetId))
            {
                return;
            }
            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            var eData = owner.Spells.E.Data;
            float baseDmg = eData.Effect1Amount[rank] > 0f ? eData.Effect1Amount[rank] : (25f + 45f * rank);
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * 0.7f;

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            ViktorKit.Fx(owner, "Viktor_Laserhit.troy", target);
        }
    }

    // ExtraSpell4 — Secondary Death Ray missile stub
    public class ViktorDeathRayMissile2 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };
    }

    // ExtraSpell6 — Augmented Death Ray Aftershock explosion missile (40% damage to targets already hit by initial beam)
    public class ViktorEAugMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead || target is BaseTurret || target is ObjBuilding)
            {
                return;
            }
            if (!ViktorKit.AftershockHits.TryGetValue(owner.NetId, out HashSet<uint> augHits))
            {
                augHits = ViktorKit.AftershockHits[owner.NetId] = new HashSet<uint>();
            }
            if (!augHits.Add(target.NetId))
            {
                return;
            }
            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            var eData = owner.Spells.E.Data;
            float baseDmg = eData.Effect1Amount[rank] > 0f ? eData.Effect1Amount[rank] : (25f + 45f * rank);
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * 0.7f;

            bool alreadyHit = ViktorKit.DeathRayHits.TryGetValue(owner.NetId, out HashSet<uint> firstHits) && firstHits.Contains(target.NetId);
            if (alreadyHit)
            {
                float mult = (eData.Effect2Amount[rank] > 0f ? eData.Effect2Amount[rank] : 40f) / 100f;
                damage *= mult;
            }

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            ViktorKit.Fx(owner, "Viktor_Laserhit.troy", target);
        }
    }

    // ExtraSpell7 — Augmented Death Ray buildup particle missile
    public class ViktorEAugParticle : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // R — Chaos Storm. Initial AoE burst + 0.5s channel interrupt + 7s controllable storm dealing periodic magic DoT.
    // Augment (Velocity): moves 20% faster.
    public class ViktorChaosStorm : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 700f, Radius: 300f, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 0.25f);

        public override bool? BotWantsCast(AttackableUnit target) => target is Champion ? null : false;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            Vector3 pos = GetCastSpellTargetPos(spell);

            // Initial impact: 150/250/350 (+0.55 AP) + 0.5s silence/interrupt
            float initBase = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : (50f + 100f * rank);
            float initDmg = initBase + GetFlatMagicDamageMod(owner) * 0.55f;
            float duration = data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 7f;
            float interruptDur = data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : 0.5f;

            ViktorKit.FxPos(owner, "Viktor_ChaosStorm_cas.troy", pos);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, pos, 325f, ViktorKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || unit is BaseTurret || unit is ObjBuilding)
                {
                    continue;
                }
                ApplyDamage(owner, unit, initDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                ApplySilence(owner, unit, interruptDur);
                ViktorKit.Fx(owner, "Viktor_ChaosStorm_hit.troy", unit);
            }

            Minion storm = SpawnMinion("ViktorSingularity", "ViktorSingularity", null, pos, owner.Team,
                false, true, false, true, true, true, 0, false, false, null);
            if (storm != null)
            {
                ViktorKit.ActiveStorm[owner.NetId] = storm;
                ViktorKit.StormTargetPos[owner.NetId] = pos;
                bool augmented = ViktorKit.HasAugmentR(owner);
                AddBuff(owner, storm, new Buffs.ViktorChaosStormAOE(rank, augmented), 1, 1, duration,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                AddBuff(owner, owner, new Buffs.ViktorChaosStormTimer(rank), 1, 1, duration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    // ExtraSpell8 — ViktorChaosStormGuide. Redirects the active Chaos Storm singularity.
    public class ViktorChaosStormGuide : SpellScript
    {
        // Bots: an order deals no damage of its own.
        public override float? BotDamage(AttackableUnit target) => 0f;
        public override float BotRange => 1200f;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c || c == owner) return false;
            return ViktorKit.ActiveStorm.TryGetValue(owner.NetId, out Minion storm)
                && storm != null && !storm.Stats.IsDead
                && System.Numerics.Vector2.Distance(storm.Position, c.Position) > 220f;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            ViktorKit.StormTargetPos[owner.NetId] = targetPos;
        }
    }
}

namespace Buffs
{
    public class ViktorQAug : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorQAug",
            BuffTextureName = "Viktor_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class ViktorWAug : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorWAug",
            BuffTextureName = "Viktor_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class ViktorEAug : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorEAug",
            BuffTextureName = "Viktor_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class ViktorQWAug : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorQWAug",
            BuffTextureName = "Viktor_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class ViktorQEAug : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorQEAug",
            BuffTextureName = "Viktor_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class ViktorWEAug : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorWEAug",
            BuffTextureName = "Viktor_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class ViktorQWEAug : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorQWEAug",
            BuffTextureName = "Viktor_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class ViktorShield : BuffScript
    {
        readonly float amount;
        readonly float bonusMs;
        Shield shield;

        public ViktorShield(float amount = 30f, float bonusMs = 0f)
        {
            this.amount = amount;
            this.bonusMs = bonusMs;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Viktor_Reverb_shield.troy" },
            BuffName = "ViktorShield",
            BuffTextureName = "Viktor_Q1.dds",
        };

        public override void OnActivate() => shield = AddShield((ObjAIBase)owner, owner, amount, true, true);

        public override void OnUpdateStats()
        {
            if (bonusMs > 0f)
            {
                IncPercentMovementSpeedMod(owner, bonusMs);
            }
        }

        public override void OnUpdateActions()
        {
            if (shield != null && shield.Amount <= 0f && bonusMs <= 0f)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (shield != null)
            {
                RemoveShield(owner, shield);
            }
        }
    }

    public class ViktorPowerTransferReturn : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Viktor_Base_Q_Aug_Buff.troy" },
            BuffName = "ViktorPowerTransferReturn",
            BuffTextureName = "Viktor_Q2.dds",
        };

        public override void OnActivate()
        {
            // ExtraSpell5 = ViktorQBuff (slot index 4)
            OverrideAutoAttack(4, SpellSlotType.ExtraSlots, owner, 1, false);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, false);
        }
    }

    public class ViktorGravitonFieldZone : BuffScript
    {
        readonly Vector3 center;
        readonly float slowAmt;
        readonly bool augmented;
        float lastTick;

        public ViktorGravitonFieldZone(Vector3 center = default, float slowAmt = -0.28f, bool augmented = false)
        {
            this.center = center;
            this.slowAmt = slowAmt;
            this.augmented = augmented;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorGravitonField",
            BuffTextureName = "Viktor_W1.dds",
        };

        public override void OnActivate()
        {
            lastTick = GetTime();
            Spells.ViktorKit.FxPos(attacker, "Viktor_Catalyst_green.troy", center);
        }

        public override void OnUpdateActions()
        {
            float now = GetTime();
            if (now - lastTick < 0.5f)
            {
                return;
            }
            lastTick = now;

            foreach (AttackableUnit unit in GetUnitsInArea(attacker, center, 300f, Spells.ViktorKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || unit is BaseTurret || unit is ObjBuilding)
                {
                    continue;
                }
                if (GetBuffCountFromCaster(unit, attacker, nameof(ViktorGravitonFieldNoStun)) > 0)
                {
                    continue;
                }
                AddBuff(attacker, unit, new ViktorGravitonSlow(slowAmt), 3, 1, 1.5f,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.SLOW, 0, true, false, false);

                if (GetBuffCountFromCaster(unit, attacker, nameof(ViktorGravitonSlow)) >= 3)
                {
                    SpellBuffRemoveStacks(unit, attacker, nameof(ViktorGravitonSlow), 0);
                    ApplyStun(attacker, unit, 1.5f);
                    AddBuff(attacker, unit, new ViktorGravitonStun(), 1, 1, 1.5f,
                        BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
                    AddBuff(attacker, unit, new ViktorGravitonFieldNoStun(), 1, 1, 4.5f,
                        BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

                    if (augmented)
                    {
                        Spells.ViktorKit.FxPos(attacker, "Viktor_Base_W_Aug.troy", center);
                        Move(unit, center, 600f, 0, 0);
                    }
                }
            }
        }
    }

    public class ViktorGravitonSlow : BuffScript
    {
        readonly float slow;

        public ViktorGravitonSlow(float slow = -0.28f)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorGravitonSlow",
            BuffTextureName = "Viktor_W1.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }

    public class ViktorGravitonStun : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorGravitonStun",
            BuffTextureName = "Viktor_W1.dds",
            PopupMessage = new[] { "game_floatingtext_Stunned" },
        };
    }

    public class ViktorGravitonFieldNoStun : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorGravitonFieldNoStun",
            BuffTextureName = "Viktor_W1.dds",
        };
    }

    public class ViktorAftershockTimer : BuffScript
    {
        readonly Vector3 start;
        readonly Vector3 end;
        readonly int spellLevel;

        public ViktorAftershockTimer(Vector3 start = default, Vector3 end = default, int spellLevel = 1)
        {
            this.start = start;
            this.end = end;
            this.spellLevel = spellLevel;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorAftershockTimer",
            BuffTextureName = "Viktor_E2.dds",
        };

        public override void OnDeactivate(bool expired)
        {
            ObjAIBase ai = (ObjAIBase)owner;
            // ExtraSpell6 = ViktorEAugMissile (slot index 5)
            SpellCast(ai, default, end, end, 5, SpellSlotType.ExtraSlots, spellLevel, true, true, false, false, false, true, start);
        }
    }

    public class ViktorChaosStormTimer : BuffScript
    {
        readonly int rank;

        public ViktorChaosStormTimer(int rank = 1)
        {
            this.rank = Math.Clamp(rank, 1, 3);
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorChaosStormTimer",
            BuffTextureName = "Viktor_R_Guide.dds",
        };

        public override void OnActivate()
        {
            ObjAIBase ai = (ObjAIBase)owner;
            SetSpell(ai, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.ViktorChaosStormGuide));
            SetSlotSpellCooldownTimeVer2(0.25f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ai, false);
        }

        public override void OnDeactivate(bool expired)
        {
            ObjAIBase ai = (ObjAIBase)owner;
            SetSpell(ai, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.ViktorChaosStorm));
            float baseCd = 130f - 10f * rank; // 120 / 110 / 100
            float cdr = 1f + GetPercentCooldownMod(ai);
            SetSlotSpellCooldownTimeVer2(Math.Max(0f, baseCd * cdr - 7f), 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ai, false);
        }
    }

    public class ViktorChaosStormAOE : BuffScript
    {
        readonly int rank;
        readonly bool augmented;
        float lastTick;
        float lastMove;

        public ViktorChaosStormAOE(int rank = 1, bool augmented = false)
        {
            this.rank = Math.Clamp(rank, 1, 3);
            this.augmented = augmented;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ViktorChaosStormAOE",
            BuffTextureName = "Viktor_R1.dds",
        };

        public override void OnActivate()
        {
            lastTick = GetTime();
            lastMove = lastTick;
            SetTargetable(owner, false);
            SetGhosted(owner, true);
            SetCanAttack(owner, false);
            Spells.ViktorKit.Fx(attacker, "Viktor_ChaosStorm_green.troy", owner);
        }

        public override void OnUpdateActions()
        {
            if (owner.Stats.IsDead)
            {
                return;
            }
            float now = GetTime();

            // Move storm toward guided target (or nearest enemy champion if idle)
            float dt = now - lastMove;
            if (dt >= 0.1f)
            {
                lastMove = now;
                Vector3 pos = GetUnitPosition(owner);
                Vector3 targetPos = Spells.ViktorKit.StormTargetPos.TryGetValue(attacker.NetId, out Vector3 guided) ? guided : pos;
                Vector3 delta = targetPos - pos;
                delta.Y = 0;

                if (delta.Length() < 25f)
                {
                    // Auto-chase nearest enemy champion within 600 units
                    float best = 600f;
                    foreach (AttackableUnit champ in GetUnitsInArea(attacker, pos, 600f, Spells.ViktorKit.EnemyChamps, default, true))
                    {
                        if (!champ.Stats.IsDead)
                        {
                            float d = Vector3.Distance(pos, champ.Position3D);
                            if (d < best)
                            {
                                best = d;
                                targetPos = champ.Position3D;
                                delta = targetPos - pos;
                                delta.Y = 0;
                            }
                        }
                    }
                }

                if (delta.Length() > 15f)
                {
                    // Speed scales from 450 near Viktor down to 170 far away; +20% when Augmented (Velocity)
                    float distFromViktor = Vector3.Distance(pos, GetUnitPosition(attacker));
                    float speed = Math.Clamp(450f - (distFromViktor - 350f) * 0.25f, 170f, 450f);
                    if (augmented)
                    {
                        speed *= 1.2f;
                    }
                    float step = Math.Min(delta.Length(), speed * dt);
                    Vector3 nextPos = pos + Vector3.Normalize(delta) * step;
                    nextPos.Y = pos.Y;
                    TeleportToPosition(owner, nextPos);
                }
            }

            // Periodic damage every 0.5s: half of (30/60/90 + 0.2 AP) per second
            if (now - lastTick >= 0.5f)
            {
                lastTick = now;
                float dps = (30f * rank) + GetFlatMagicDamageMod(attacker) * 0.2f;
                float tickDmg = dps * 0.5f;
                foreach (AttackableUnit unit in GetUnitsInArea(attacker, GetUnitPosition(owner), 325f, Spells.ViktorKit.Enemies, default, true))
                {
                    if (unit.Stats.IsDead || unit is BaseTurret || unit is ObjBuilding)
                    {
                        continue;
                    }
                    ApplyDamage(attacker, unit, tickDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                    Spells.ViktorKit.Fx(attacker, "Viktor_ChaosStorm_hit.troy", unit);
                }
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (!owner.Stats.IsDead)
            {
                ApplyDamage((ObjAIBase)owner, owner, 9999f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, (ObjAIBase)owner);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptViktor : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [1, 2, 0, 3];
        public override int[]? BotSkillOrder => [2, 0, 1];
        public override float BotManaReserve => 0.22f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }
    }
}
