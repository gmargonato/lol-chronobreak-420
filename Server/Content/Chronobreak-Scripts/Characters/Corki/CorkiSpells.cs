// Patch 4.20 Gold Standard implementation for Corki.
// Verified against 4.20 INI data (PhosphorusBomb.ini, CarpetBomb.ini, GGun.ini,
// MissileBarrage.ini + ExtraSpells) and fontconfig_en_US.txt.
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public static class CorkiKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral;

        public static void DetonatePhosphorusBomb(ObjAIBase corki, Vector3 pos, int rank)
        {
            rank = System.Math.Clamp(rank, 1, 5);
            var data = corki.Spells.Q.Data;
            float bonusAd = GetTotalAttackDamage(corki) - GetBaseAttackDamage(corki);
            float damage = data.Effect1Amount[rank] + bonusAd * 0.5f + GetFlatMagicDamageMod(corki) * data.Coefficient;
            float radius = data.CastRadius[rank] > 0 ? data.CastRadius[rank] : 250f;

            SpellEffectCreate(out _, out _, "corki_phosphorous_bomb_tar.troy", default, corki.Team, 250, 0,
                TeamId.TEAM_UNKNOWN, default, corki, false, default, default, pos, default, default, default, true, false, false, false, false);

            AddPosPerceptionBubble(corki.Team, 275f, pos, 6f, default, false);

            foreach (var unit in GetUnitsInArea(corki, pos, radius, Enemies, default, true))
            {
                if (unit == corki || IsDead(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(corki, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, corki);
                if (unit is Champion && !IsDead(unit))
                {
                    AddBuff(corki, unit, new Buffs.PhosphorusBombReveal(), 1, 1, 6f,
                        BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                }
            }
        }

        public static void ExplodeMissileBarrage(ObjAIBase corki, Vector3 pos, int rank, bool isBigOne)
        {
            rank = System.Math.Clamp(rank, 1, 3);
            var data = corki.Spells.R.Data;
            float totalAd = GetTotalAttackDamage(corki);
            float adRatio = data.Effect5Amount[rank] > 0 ? data.Effect5Amount[rank] : (0.1f + 0.1f * rank);
            float baseDamage = data.Effect1Amount[rank] + totalAd * adRatio + GetFlatMagicDamageMod(corki) * data.Coefficient;
            float mult = isBigOne ? 1f + (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] / 100f : 0.5f) : 1f;
            float damage = baseDamage * mult;
            float radius = isBigOne ? 300f : 150f;
            string fx = isBigOne ? "corki_MissleBarrage_DD_tar.troy" : "corki_MissleBarrage_std_tar.troy";

            SpellEffectCreate(out _, out _, fx, default, corki.Team, radius, 0,
                TeamId.TEAM_UNKNOWN, default, corki, false, default, default, pos, default, default, default, true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(corki, pos, radius, Enemies, default, true))
            {
                if (unit == corki || IsDead(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(corki, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, corki);
            }
        }

        public static void KillDummy(AttackableUnit unit, ObjAIBase killer)
        {
            if (unit == null || IsDead(unit))
            {
                return;
            }
            SetInvulnerable(unit, false);
            SetTargetable(unit, true);
            unit.Die(new DeathData
            {
                Unit = unit,
                Killer = killer,
                DieType = DieType.MINION_DIE,
                DamageType = DamageType.DAMAGE_TYPE_TRUE,
                DamageSource = DamageSource.DAMAGE_SOURCE_INTERNALRAW,
                DeathDuration = 0.1f,
            });
        }
    }

    // Q — Phosphorus Bomb. Lobbed skillshot revealing area + champions for 6s (no blind).
    public class PhosphorusBomb : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: 1125, Range: 825);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            float range = data.CastRange[rank] > 0 ? data.CastRange[rank] : 825f;
            float dist = DistanceBetweenPoints(owner.Position3D, targetPos);
            if (dist > range)
            {
                Vector3 dir = Vector3.Normalize(targetPos - owner.Position3D);
                targetPos = owner.Position3D + dir * range;
                dist = range;
            }

            SpellEffectCreate(out _, out _, "corki_phosphorous_bomb_cas.troy", default, owner.Team, 200, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            Minion dummy = SpawnMinion(
                "HiddenMinion",
                "TestCube",
                "idle.lua",
                targetPos,
                owner.Team,
                false,
                true,
                false,
                true,
                true,
                true,
                0f,
                false,
                true,
                owner as Champion);
            SetTargetable(dummy, false);
            SetInvulnerable(dummy, true);
            SetNoRender(dummy, true);

            float travelTime = System.Math.Clamp(dist / 1125f, 0.25f, 0.75f);
            AddBuff(owner, dummy, new Buffs.PhosphorusBombLanding(rank), 1, 1, travelTime,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            // ExtraSpell4 = PhosphorusBombMissile (slot 3), ExtraSpell5 = PhosphorusBombMissileMin (slot 4).
            int extraSlot = dist < 350f ? 4 : 3;
            SpellCast(owner, dummy, targetPos, targetPos, extraSlot, SpellSlotType.ExtraSlots, rank, true, false, false, true, false, false);
        }
    }

    public class PhosphorusBombMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target != null && GetBuffCountFromCaster(target, owner, nameof(Buffs.PhosphorusBombLanding)) > 0)
            {
                SpellBuffRemove(target, nameof(Buffs.PhosphorusBombLanding), owner);
            }
        }
    }

    public class PhosphorusBombMissileMin : PhosphorusBombMissile
    {
    }

    // W — Valkyrie. Dash to target location leaving a burning trail.
    public class CarpetBomb : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            float maxRange = 800f;
            float dist = DistanceBetweenPoints(owner.Position3D, targetPos);
            if (dist > maxRange)
            {
                Vector3 dir = Vector3.Normalize(targetPos - owner.Position3D);
                targetPos = owner.Position3D + dir * maxRange;
                dist = maxRange;
            }
            if (dist < 10f)
            {
                targetPos = owner.Position3D + owner.Direction * 100f;
                dist = 100f;
            }

            float speed = 975f;
            float dashDuration = System.Math.Clamp(dist / speed + 0.1f, 0.2f, 1.2f);
            float dps = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            FaceDirection(owner, targetPos);
            AddBuff(owner, owner, new Buffs.CarpetBombDash(dps), 1, 1, dashDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            // Gravity gives the flight its arc: the same as the common knock-up, well under Tristana's jump (35).
            Move(owner, targetPos, speed, 20f, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, maxRange, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
        }
    }

    // E — Gatling Gun. 4s cone physical DoT + stacking armor shred.
    public class GGun : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float duration = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : 4f;
            AddBuff(owner, owner, new Buffs.GGun(rank), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell1 — GGSpray (visual / override fallback).
    public class GGSpray : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };
    }

    // R — Missile Barrage. 7-charge ammo system; every 3rd missile is a Big One (+50% dmg & 300 radius).
    public class MissileBarrage : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "MissileBarrageMissile", Delay: 0.17f, Range: 1225, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            if (!Buffs.MissileBarrageAmmo.TryConsumeCharge(owner.NetId, out bool isBigOne))
            {
                // Refund mana if somehow cast with 0 charges.
                IncPAR(owner, spell.Data.ManaCost[rank], PrimaryAbilityResourceType.MANA);
                return;
            }

            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 dir = targetPos - owner.Position3D;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.01f)
            {
                dir = owner.Direction;
            }
            dir = Vector3.Normalize(dir);
            Vector3 endPos = owner.Position3D + dir * 1225f;

            // ExtraSpell2 = MissileBarrageMissile (slot 1), ExtraSpell3 = MissileBarrageMissile2 (slot 2).
            int extraSlot = isBigOne ? 2 : 1;
            SpellCast(owner, default, endPos, endPos, extraSlot, SpellSlotType.ExtraSlots, rank, true, false, false, false, false, false);
        }
    }

    public class MissileBarrageMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Team == owner.Team || IsDead(target))
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            CorkiKit.ExplodeMissileBarrage(owner, target.Position3D, rank, false);
            DestroyMissile(missileNetworkID);
        }
    }

    public class MissileBarrageMissile2 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Team == owner.Team || IsDead(target))
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            CorkiKit.ExplodeMissileBarrage(owner, target.Position3D, rank, true);
            DestroyMissile(missileNetworkID);
        }
    }

    public class RapidReload : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    // Passive — Hextech Shrapnel Shells (+10% total AD bonus true damage on basic attacks vs non-buildings).
    public class RapidReload : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RapidReload",
            BuffTextureName = "Corki_RapidReload.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (target == null || IsDead(target) || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            if (target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }
            if (owner is not ObjAIBase corki)
            {
                return;
            }
            float bonusTrue = GetTotalAttackDamage(corki) * 0.10f;
            if (bonusTrue > 0)
            {
                ApplyDamage(corki, target, bonusTrue, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_PROC,
                    1, 0, 0, false, false, corki);
            }
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase corki)
            {
                return;
            }
            int rRank = GetSlotSpellLevel(corki, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rRank > 0 && GetBuffCountFromCaster(corki, corki, nameof(MissileBarrageAmmo)) == 0)
            {
                AddBuff(corki, corki, new MissileBarrageAmmo(), 1, 1, 25000f,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    public class PhosphorusBombLanding : BuffScript
    {
        private readonly int rank;
        private EffectEmitter? greenFx;
        private EffectEmitter? redFx;

        public PhosphorusBombLanding(int rank = 1)
        {
            this.rank = rank;
        }

        public override void OnActivate()
        {
            SpellEffectCreate(out greenFx, out redFx, "Corki_Base_Q_Indicator_Green.troy", "Corki_Base_Q_Indicator_Red.troy",
                attacker.Team, 250, 0, TeamId.TEAM_UNKNOWN, default, default, false, default, default, owner.Position3D,
                target, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (greenFx != null) SpellEffectRemove(greenFx);
            if (redFx != null) SpellEffectRemove(redFx);
            Spells.CorkiKit.DetonatePhosphorusBomb(attacker, owner.Position3D, rank);
            Spells.CorkiKit.KillDummy(owner, attacker);
        }
    }

    public class PhosphorusBombReveal : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PhosphorusBomb",
            BuffTextureName = "Corki_PhosphorusBomb.dds",
        };

        private Region? bubble;

        public override void OnActivate()
        {
            bubble = AddUnitPerceptionBubble(attacker.Team, 100f, owner, 6f, default, attacker, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (bubble != null)
            {
                RemovePerceptionBubble(bubble);
            }
        }
    }

    public class CarpetBombDash : BuffScript
    {
        private readonly float dps;
        private Vector3 lastPatchPos;
        private EffectEmitter? speedFx;

        public CarpetBombDash(float dps = 60f)
        {
            this.dps = dps;
        }

        public override void OnActivate()
        {
            lastPatchPos = owner.Position3D;
            SpellEffectCreate(out speedFx, out _, "corki_valkrie_speed.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            DropPatch(owner.Position3D);
        }

        public override void OnUpdateActions()
        {
            if (DistanceBetweenPoints(lastPatchPos, owner.Position3D) >= 120f)
            {
                lastPatchPos = owner.Position3D;
                DropPatch(lastPatchPos);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (speedFx != null) SpellEffectRemove(speedFx);
            DropPatch(owner.Position3D);
        }

        private void DropPatch(Vector3 pos)
        {
            if (owner is not ObjAIBase corki)
            {
                return;
            }
            Minion patch = SpawnMinion(
                "HiddenMinion",
                "TestCube",
                "idle.lua",
                pos,
                corki.Team,
                false,
                true,
                false,
                true,
                true,
                true,
                0f,
                false,
                true,
                corki as Champion);
            SetTargetable(patch, false);
            SetInvulnerable(patch, true);
            SetNoRender(patch, true);
            AddBuff(corki, patch, new CarpetBombFireZone(dps), 1, 1, 2.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    public class CarpetBombFireZone : BuffScript
    {
        private readonly float dps;
        private float lastTick;
        private EffectEmitter? fireFx;

        public CarpetBombFireZone(float dps = 60f)
        {
            this.dps = dps;
        }

        public override void OnActivate()
        {
            lastTick = GetGameTime() - 0.5f;
            SpellEffectCreate(out fireFx, out _, "corki_valkrie_impact_cas.troy", default, attacker.Team, 150, 0,
                TeamId.TEAM_UNKNOWN, default, default, false, default, default, owner.Position3D,
                target, default, default, false, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            float now = GetGameTime();
            if (now - lastTick < 0.5f)
            {
                return;
            }
            lastTick = now;
            foreach (var unit in GetUnitsInArea(attacker, owner.Position3D, 150f, Spells.CorkiKit.Enemies, default, true))
            {
                if (unit == attacker || IsDead(unit))
                {
                    continue;
                }
                // Apply a 0.45s burn gate so overlapping fire patches don't stack damage.
                if (GetBuffCountFromCaster(unit, attacker, nameof(CarpetBombBurn)) == 0)
                {
                    AddBuff(attacker, unit, new CarpetBombBurn(dps * 0.5f), 1, 1, 0.45f,
                        BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
                }
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (fireFx != null) SpellEffectRemove(fireFx);
            Spells.CorkiKit.KillDummy(owner, attacker);
        }
    }

    public class CarpetBombBurn : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "corki_fire_buf.troy" },
            BuffName = "CarpetBomb",
            BuffTextureName = "Corki_Valkyrie.dds",
            IsDeathRecapSource = true,
        };

        private readonly float tickDamage;

        public CarpetBombBurn(float tickDamage = 30f)
        {
            this.tickDamage = tickDamage;
        }

        public override void OnActivate()
        {
            if (!IsDead(owner))
            {
                ApplyDamage(attacker, owner, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, attacker);
            }
        }
    }

    public class GGun : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GGun",
            BuffTextureName = "Corki_GatlingGun.dds",
        };

        private readonly int rank;
        private float lastTick;
        private EffectEmitter? gunFx;

        public GGun(int rank = 1)
        {
            this.rank = rank;
        }

        public override void OnActivate()
        {
            lastTick = GetGameTime() - 0.5f;
        }

        public override void OnDeactivate(bool expired)
        {
            if (gunFx != null) SpellEffectRemove(gunFx);
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase corki || IsDead(corki))
            {
                return;
            }
            float now = GetGameTime();
            if (now - lastTick < 0.5f)
            {
                return;
            }
            lastTick = now;

            // Each emitter in corki_gatlin_cas.troy has e-life=0.5s, so re-spawn every tick to keep tracers firing.
            SpellEffectCreate(out gunFx, out _, "corki_gatlin_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, FXFlags.BindDirection,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);

            int r = System.Math.Clamp(rank, 1, 5);
            var data = corki.Spells.E.Data;
            float bonusAd = GetTotalAttackDamage(corki) - GetBaseAttackDamage(corki);
            // Effect3Amount is DPS (20/32/44/56/68) + 0.40 bonus AD per second -> half per 0.5s tick.
            float tickDamage = (data.Effect3Amount[r] + bonusAd * 0.4f) * 0.5f;
            float shredPerTick = (data.Effect2Amount[r] > 0 ? data.Effect2Amount[r] : 2f * r) * 0.5f;

            // CastConeAngle is the angle to each side of his facing, as the engine's own cone targeting reads it.
            float halfAngle = data.CastConeAngle * System.MathF.PI / 180f;
            foreach (var unit in GetUnitsInArea(corki, corki.Position3D, data.CastConeDistance + 200f, Spells.CorkiKit.Enemies, default, true))
            {
                if (unit == corki || IsDead(unit) || !IsInCone(corki, unit, halfAngle, data.CastConeDistance))
                {
                    continue;
                }
                ApplyDamage(corki, unit, tickDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, corki);
                AddBuff(corki, unit, new GGunArmorShred(-shredPerTick), 8, 1, 2f,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.SHRED, 0, true, false, false);
            }
        }
    }

    public class GGunArmorShred : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "corki_gatlin_impact_buf.troy" },
            BuffName = "GGunArmorShred",
            BuffTextureName = "Corki_GatlingGun.dds",
        };

        private readonly float armorPerStack;

        public GGunArmorShred(float armorPerStack = -1f)
        {
            this.armorPerStack = armorPerStack;
        }

        public override void OnUpdateStats()
        {
            // Runs once for every stack, so each adds only its own share.
            IncFlatArmorMod(owner, armorPerStack);
        }
    }

    // 7-charge ammo manager for Missile Barrage + Big One counter.
    public class MissileBarrageAmmo : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MissileBarrage",
            BuffTextureName = "Corki_MissileBarrage.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private static readonly Dictionary<uint, MissileBarrageAmmo> Instances = new();

        static MissileBarrageAmmo()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Instances.Remove(c.NetId);
        }
        private int charges = 7;
        private int shotsFired;
        private float lastRecharge;

        public static bool TryConsumeCharge(uint netId, out bool isBigOne)
        {
            isBigOne = false;
            return Instances.TryGetValue(netId, out var inst) && inst.ConsumeCharge(out isBigOne);
        }

        public override void OnActivate()
        {
            Instances[owner.NetId] = this;
            charges = 7;
            shotsFired = 0;
            lastRecharge = GetGameTime();
            Show();
        }

        public override void OnResurrect() => Show();

        public override void OnDeactivate(bool expired)
        {
            Instances.Remove(owner.NetId);
        }

        public bool ConsumeCharge(out bool isBigOne)
        {
            isBigOne = false;
            if (charges <= 0)
            {
                return false;
            }
            if (charges == 7)
            {
                lastRecharge = GetGameTime();
            }
            charges--;
            shotsFired++;
            isBigOne = (shotsFired % 3) == 0;
            Show();
            return true;
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase corki)
            {
                return;
            }
            if (charges >= 7)
            {
                lastRecharge = GetGameTime();
                return;
            }
            float now = GetGameTime();
            if (now - lastRecharge >= RechargeTime(corki))
            {
                lastRecharge = now;
                charges = System.Math.Min(7, charges + 1);
                Show();
            }
        }

        private static float RechargeTime(ObjAIBase corki)
        {
            int rRank = System.Math.Clamp(GetSlotSpellLevel(corki, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            float baseRecharge = rRank == 1 ? 12f : rRank == 2 ? 10f : 8f;
            float cdr = System.Math.Clamp(-GetPercentCooldownMod(corki), 0f, 0.4f);
            return baseRecharge * (1f - cdr);
        }

        // The button: the count, the time to the next charge, and the big rocket's icon when the next shot is one.
        private void Show()
        {
            if (owner is ObjAIBase corki)
            {
                float total = charges < 7 ? RechargeTime(corki) : 0f;
                float left = charges < 7 ? System.Math.Max(0f, total - (GetGameTime() - lastRecharge)) : 0f;
                ShowSpellCharges(corki, 3, SpellSlotType.SpellSlots, charges, 7, left, total);
                // Index 1 is InventoryIcon2.
                SetSlotSpellIcon(3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, corki, (shotsFired + 1) % 3 == 0 ? 1 : 0);
                SealSpellSlot(3, SpellSlotType.SpellSlots, corki, charges <= 0, SpellbookType.SPELLBOOK_CHAMPION);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptCorki : CharScript
    {
        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.RapidReload(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
