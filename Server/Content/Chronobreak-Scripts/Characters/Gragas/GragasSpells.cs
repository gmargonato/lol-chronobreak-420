#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Patch 4.20 Gragas (4.5 rework) — Happy Hour, Barrel Roll, Drunken Rage, Body Slam, Explosive Cask.
    public class GragasPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Barrel Roll (cast rolls real GragasQMissile barrel, recast detonates early; ferments over 2s up to 150% dmg & slow)
    public class GragasQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: 1000, Range: 850);

        private const float MaxRange = 850f;

        internal sealed class PendingCast
        {
            public int Rank;
            public Vector3 TargetPos;
            public float Radius;
            public float Damage;
            public float SlowPct;
            public float SlowDur;
            public bool DetonateOnArrival;
        }

        internal static readonly Dictionary<uint, PendingCast> InFlight = new();

        static GragasQ()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => InFlight.Remove(c.NetId);
        }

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
            if (Buffs.GragasQBarrel.TryDetonate(owner))
            {
                return;
            }
            if (InFlight.TryGetValue(owner.NetId, out var pending))
            {
                pending.DetonateOnArrival = true;
                return;
            }

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (40f + 40f * rank);
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.6f);
            float slowPct = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (25f + 5f * rank)) / 100f;
            float slowDur = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 2f;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 250f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            float dist = delta.Length();
            if (dist > MaxRange && dist > 0.01f)
            {
                targetPos = start + (delta / dist) * MaxRange;
            }
            else if (dist < 1f)
            {
                Vector3 fwd = owner.Direction;
                fwd.Y = 0;
                targetPos = start + (fwd.LengthSquared() > 0.001f ? Vector3.Normalize(fwd) : new Vector3(1, 0, 0)) * 50f;
            }
            targetPos.Y = start.Y;
            FaceDirection(owner, targetPos);

            InFlight[owner.NetId] = new PendingCast
            {
                Rank = rank,
                TargetPos = targetPos,
                Radius = radius,
                Damage = damage,
                SlowPct = slowPct,
                SlowDur = slowDur,
            };

            // ExtraSpell1 (slot 0) = GragasQMissile: real SpellLineMissile rolling smoothly to targetPos
            SpellCast(owner, default, targetPos, targetPos, 0, SpellSlotType.ExtraSlots, level,
                true, true, false, false, false, false, default);

            // Swap Q slot to GragasQToggle (instant self-cast, 0 mana, 0 CD) after cast completes so player can detonate early.
            var caster = owner;
            CreateTimer(0.05f, () =>
            {
                if (IsDead(caster)) return;
                if (InFlight.ContainsKey(caster.NetId) || Buffs.GragasQBarrel.HasActive(caster))
                {
                    SetSpell(caster, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(GragasQToggle));
                    SetSlotSpellCooldownTimeVer2(0f, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, caster, false);
                    // Index 1 is the recast icon (GragasQCrit): the toggle lists only InventoryIcon1 and 2.
                    SetSlotSpellIcon(0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, caster, 1);
                    AddBuff(caster, caster, new Buffs.GragasQ(), 1, 1, 8f,
                        BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                }
            }, false, false);
        }
    }

    public class GragasQToggle : SpellScript
    {
        public override bool? BotWantsRecast(AttackableUnit? target)
        {
            if (!Buffs.GragasQBarrel.TryGetActiveInfo(owner, out var pos, out float radius, out float age))
            {
                return false;
            }
            Vector2 center = new(pos.X, pos.Z);
            bool anyChampInside = false;
            foreach (var unit in GetUnitsInArea(owner, pos, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (IsDead(unit)) continue;
                anyChampInside = true;
                if (age >= 1.9f || GetHealthPercent(unit) <= 0.35f || Vector2.Distance(unit.Position, center) >= radius * 0.65f)
                {
                    return true;
                }
            }
            if (anyChampInside)
            {
                return false; // centered & healthy: let the barrel ferment
            }
            if (target is not null and not Champion && !IsDead(target))
            {
                float dist = Vector2.Distance(target.Position, center);
                if (dist <= radius && (age >= 1.9f || dist >= radius * 0.70f))
                {
                    return true;
                }
            }
            return false;
        }

        public override bool? BotWantsCast(AttackableUnit target) => BotWantsRecast(target);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (!Buffs.GragasQBarrel.TryDetonate(owner) && GragasQ.InFlight.TryGetValue(owner.NetId, out var pending))
            {
                pending.DetonateOnArrival = true;
            }
        }
    }

    // ExtraSpell1 — Real sliding barrel missile
    public class GragasQMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void OnMissileEnd(SpellMissile missile)
        {
            if (!GragasQ.InFlight.Remove(owner.NetId, out var pending)) return;
            if (IsDead(owner))
            {
                SetSlotSpellIcon(0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, 0);
                SpellBuffClear(owner, nameof(Buffs.GragasQ));
                SetSpell(owner, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(GragasQ));
                return;
            }

            Vector3 landPos = missile != null ? missile.Position3D : pending.TargetPos;
            landPos.Y = pending.TargetPos.Y;

            var barrel = new Buffs.GragasQBarrel(pending.Rank, landPos, pending.Radius, pending.Damage, pending.SlowPct, pending.SlowDur);
            AddBuff(owner, owner, barrel, 1, 1, 4f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            if (pending.DetonateOnArrival)
            {
                Buffs.GragasQBarrel.TryDetonate(owner);
            }
        }
    }

    // W — Drunken Rage (1s channel, 2.5s damage reduction + empowered AA dealing % max HP magic dmg)
    public class GragasW : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            ChannelDuration = 1f,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void ChannelingStart()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float dr = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (8f + 2f * rank)) / 100f;
            AddBuff(owner, owner, new Buffs.GragasWSelf(dr), 1, 1, 2.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SpellEffectCreate(out _, out _, "Gragas_Base_W_Cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
        }

        public override void ChannelingSuccessStop()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDmg = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (-10f + 30f * rank);
            float pctMaxHp = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (7f + rank)) / 100f;
            float monsterCap = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 250f;
            float apRatio = data.Coefficient > 0 ? data.Coefficient : 0.3f;
            AddBuff(owner, owner, new Buffs.GragasWAttackBuff(baseDmg, pctMaxHp, apRatio, monsterCap), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell3 — Empowered Drunken Rage attack (AnimationName=Attack_Passive, CantCancelWhileWindingUp=1)
    public class GragasWAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || owner is not ObjAIBase gragas)
            {
                return;
            }
            ApplyDamage(gragas, target, GetBaseAttackDamage(gragas), DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, gragas);
        }
    }

    // E — Body Slam (dash, collides with first enemy, AoE magic dmg + knockback + 1s stun + 3s CD refund)
    public class GragasE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Speed: 900, Range: 600, Radius: 110, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        private const float DashRange = 600f;
        private const float DashSpeed = 900f;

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
            var data = spell.Data;
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (30f + 50f * rank);
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.6f);
            float hitRadius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 210f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 dir = targetPos - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f) dir = owner.Direction;
            dir = Vector3.Normalize(dir);
            Vector3 dest = start + dir * DashRange;
            dest.Y = start.Y;

            FaceDirection(owner, dest);
            PlayAnimation("Spell3", 0, owner, false, false, false);
            SpellEffectCreate(out _, out _, "Gragas_Base_E_Cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            AddBuff(owner, owner, new Buffs.GragasEDash(damage, hitRadius, dir), 1, 1, DashRange / DashSpeed + 0.15f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
            Move(owner, dest, DashSpeed, 0, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, DashRange, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
        }
    }

    // R — Explosive Cask (real arcing GragasRBoom missile; AoE magic dmg + knockback away from impact center)
    public class GragasR : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: 1800, Range: 1050);

        private const float MaxRange = 1050f;

        internal sealed class PendingUlt
        {
            public Vector3 TargetPos;
            public float Radius;
            public float Damage;
        }

        internal static readonly Dictionary<uint, PendingUlt> InFlight = new();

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
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (100f + 100f * rank);
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.7f);
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 375f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            float dist = delta.Length();
            if (dist > MaxRange && dist > 0.01f)
            {
                targetPos = start + (delta / dist) * MaxRange;
            }
            else if (dist < 1f)
            {
                Vector3 fwd = owner.Direction;
                fwd.Y = 0;
                targetPos = start + (fwd.LengthSquared() > 0.001f ? Vector3.Normalize(fwd) : new Vector3(1, 0, 0)) * 50f;
            }
            targetPos.Y = start.Y;
            FaceDirection(owner, targetPos);

            InFlight[owner.NetId] = new PendingUlt
            {
                TargetPos = targetPos,
                Radius = radius,
                Damage = damage,
            };

            // ExtraSpell2 (slot 1) = GragasRBoom: real arcing missile flying smoothly to targetPos
            SpellCast(owner, default, targetPos, targetPos, 1, SpellSlotType.ExtraSlots, level,
                true, true, false, false, false, false, default);
        }
    }

    // ExtraSpell2 — Real arcing Explosive Cask missile
    public class GragasRBoom : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void OnMissileEnd(SpellMissile missile)
        {
            if (!GragasR.InFlight.Remove(owner.NetId, out var pending)) return;

            Vector3 impactPos = missile != null ? missile.Position3D : pending.TargetPos;
            impactPos.Y = pending.TargetPos.Y;

            SpellEffectCreate(out _, out _, "Gragas_Base_R_End.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, impactPos, default, default, impactPos,
                true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(owner, impactPos, pending.Radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit) || unit is Minion { IsWard: true }) continue;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, pending.Damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
                SpellEffectCreate(out _, out _, "Gragas_Base_R_Tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default,
                    true, false, false, false, false);

                if (IsDead(unit)) continue;
                Vector3 unitPos = GetUnitPosition(unit);
                Vector3 pushDir = unitPos - impactPos;
                pushDir.Y = 0;
                if (pushDir.LengthSquared() < 0.001f) pushDir = new Vector3(1, 0, 0);
                pushDir = Vector3.Normalize(pushDir);
                Vector3 pushDest = unitPos + pushDir * 600f;
                pushDest.Y = unitPos.Y;

                Move(unit, pushDest, 1100f, 15f, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                    ForceMovementOrdersType.CANCEL_ORDER, 600f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
                ApplyStun(owner, unit, 0.55f);
            }
        }
    }
}

namespace Buffs
{
    // Passive — Happy Hour: 4% max HP heal on ability cast, 8s CD
    public class GragasPassive : BuffScript
    {
        private float nextReadyTime;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GragasPassive",
            BuffTextureName = "GragasPassiveHeal.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellVars == null || !spellVars.TriggersSpellCasts) return;
            float now = GetGameTime();
            if (now < nextReadyTime) return;
            nextReadyTime = now + 8f;

            IncHealth(owner, GetMaxHealth(owner) * 0.04f, owner);
            AddBuff((ObjAIBase)owner, owner, new GragasPassiveCooldown(), 1, 1, 8f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }
    }

    public class GragasPassiveCooldown : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GragasPassiveCooldown",
            BuffTextureName = "GragasPassiveHeal.dds",
        };
    }

    public class GragasQBarrel : BuffScript
    {
        private static readonly Dictionary<uint, GragasQBarrel> Active = new();

        static GragasQBarrel()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Active.Remove(c.NetId);
        }

        private readonly int rank;
        private readonly Vector3 pos;
        private readonly float radius;
        private readonly float baseDamage;
        private readonly float baseSlow;
        private readonly float slowDur;
        private float placedTime;
        private bool detonated;
        private EffectEmitter? allyFx;
        private EffectEmitter? enemyFx;

        public GragasQBarrel(int rank = 1, Vector3 pos = default, float radius = 250f,
            float baseDamage = 80f, float baseSlow = 0.3f, float slowDur = 2f)
        {
            this.rank = rank;
            this.pos = pos;
            this.radius = radius;
            this.baseDamage = baseDamage;
            this.baseSlow = baseSlow;
            this.slowDur = slowDur;
        }

        public static bool HasActive(ObjAIBase gragas) =>
            Active.TryGetValue(gragas.NetId, out var barrel) && !barrel.detonated;

        internal static bool TryGetActiveInfo(ObjAIBase gragas, out Vector3 position, out float barrelRadius, out float age)
        {
            if (Active.TryGetValue(gragas.NetId, out var barrel) && !barrel.detonated)
            {
                position = barrel.pos;
                barrelRadius = barrel.radius;
                age = Math.Max(0f, GetGameTime() - barrel.placedTime);
                return true;
            }
            position = default;
            barrelRadius = 0f;
            age = 0f;
            return false;
        }

        public static bool TryDetonate(ObjAIBase gragas)
        {
            if (Active.TryGetValue(gragas.NetId, out var barrel) && !barrel.detonated)
            {
                barrel.Detonate();
                SpellBuffRemove(gragas, nameof(GragasQBarrel), gragas);
                return true;
            }
            return false;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GragasQ",
            BuffTextureName = "GragasBarrelRoll.dds",
        };

        public override void OnActivate()
        {
            placedTime = GetGameTime();
            Active[owner.NetId] = this;
            SpellEffectCreate(out allyFx, out enemyFx, "Gragas_Base_Q_Ally.troy", "Gragas_Base_Q_Enemy.troy",
                GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos,
                default, default, pos, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (!detonated)
            {
                Detonate();
            }
            if (Active.TryGetValue(owner.NetId, out var cur) && cur == this)
            {
                Active.Remove(owner.NetId);
            }
            SpellEffectRemove(allyFx);
            SpellEffectRemove(enemyFx);
        }

        private void Detonate()
        {
            if (detonated || owner is not ObjAIBase gragas) return;
            detonated = true;

            float ferment = Math.Clamp((GetGameTime() - placedTime) / 2f, 0f, 1f);
            float mult = 1f + 0.5f * ferment;
            float dmg = baseDamage * mult;
            float slow = baseSlow * mult;

            SpellEffectCreate(out _, out _, "Gragas_Base_Q_End.troy", default, GetTeamID_CS(gragas), 10, 0,
                TeamId.TEAM_UNKNOWN, default, gragas, false, default, default, pos, default, default, pos,
                true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(gragas, pos, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit)) continue;
                BreakSpellShields(unit);
                float unitDmg = unit is Champion ? dmg : dmg * 0.7f;
                ApplyDamage(gragas, unit, unitDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, gragas);
                AddBuff(gragas, unit, new GragasQSlow(slow), 1, 1, slowDur,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }

            float baseCd = 12f - rank; // 11 / 10 / 9 / 8 / 7s from GragasQ.ini
            float cdr = GetPercentCooldownMod(gragas);
            float finalCd = baseCd * (1f + cdr);
            CreateTimer(0.05f, () =>
            {
                SetSlotSpellIcon(0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, gragas, 0);
                SpellBuffClear(gragas, nameof(Buffs.GragasQ));
                SetSpell(gragas, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.GragasQ));
                SetSlotSpellCooldownTimeVer2(finalCd, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, gragas, false);
            }, false, false);
        }
    }

    // Lights the Q button while it can be recast, as Ashe's Frost Shot does: the client looks up its own
    // script by the buff's name (the class name), and its GragasQ script marks slot 1 as toggled.
    public class GragasQ : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GragasQ",
            BuffTextureName = "GragasBarrelRoll.dds",
        };
    }

    public class GragasQSlow : BuffScript
    {
        private readonly float slow;

        public GragasQSlow(float slow = 0.3f) => this.slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GragasQSlow",
            BuffTextureName = "GragasBarrelRoll.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, -slow);
    }

    public class GragasWSelf : BuffScript
    {
        private readonly float reduction;
        private EffectEmitter? fx;

        public GragasWSelf(float reduction = 0.1f) => this.reduction = reduction;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GragasWSelf",
            BuffTextureName = "GragasDrunkenRage.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "Gragas_Base_W_Buf_Bubbles.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => SpellEffectRemove(fx);

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType != DamageType.DAMAGE_TYPE_TRUE)
            {
                damageAmount *= (1f - reduction);
            }
        }
    }

    public class GragasWAttackBuff : BuffScript
    {
        private readonly float baseDmg;
        private readonly float pctMaxHp;
        private readonly float apRatio;
        private readonly float monsterCap;
        private EffectEmitter? handsFx;
        private bool consumed;

        public GragasWAttackBuff(float baseDmg = 20f, float pctMaxHp = 0.08f, float apRatio = 0.3f, float monsterCap = 250f)
        {
            this.baseDmg = baseDmg;
            this.pctMaxHp = pctMaxHp;
            this.apRatio = apRatio;
            this.monsterCap = monsterCap;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GragasWAttackBuff",
            BuffTextureName = "GragasDrunkenRage.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out handsFx, out _, "Gragas_Base_W_Buf_Hands.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
            OverrideAutoAttack(2, SpellSlotType.ExtraSlots, owner, 1, false);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, false);
            SpellEffectRemove(handsFx);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (consumed || damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target == null || owner is not ObjAIBase gragas)
            {
                return;
            }
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            if (target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }
            consumed = true;

            float hpBonus = GetMaxHealth(target) * pctMaxHp;
            if (target is not Champion && target.Team == TeamId.TEAM_NEUTRAL)
            {
                hpBonus = Math.Min(monsterCap, hpBonus);
            }
            float bonusMagic = baseDmg + GetFlatMagicDamageMod(gragas) * apRatio + hpBonus;
            ApplyDamage(gragas, target, bonusMagic, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                1, 0, 0, false, false, gragas);
            SpellEffectCreate(out _, out _, "Gragas_Base_W_Tar.troy", default, GetTeamID_CS(gragas), 10, 0,
                TeamId.TEAM_UNKNOWN, default, gragas, false, target, default, default, target, default, default,
                true, false, false, false, false);
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class GragasEDash : BuffScript
    {
        private readonly float damage;
        private readonly float radius;
        private readonly Vector3 dir;
        private bool collided;

        public GragasEDash(float damage = 80f, float radius = 210f, Vector3 dir = default)
        {
            this.damage = damage;
            this.radius = radius;
            this.dir = dir;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GragasEDash",
        };

        public override void OnMoveEnd()
        {
            SpellBuffRemoveCurrent(owner);
        }

        public override void OnDeactivate(bool expired)
        {
            owner.StopAnimation("Spell3", fade: true);
        }

        public override void OnUpdateActions()
        {
            if (collided || owner is not ObjAIBase gragas || IsDead(gragas)) return;
            Vector3 pos = GetUnitPosition(gragas);
            AttackableUnit? firstHit = null;
            foreach (var unit in GetUnitsInArea(gragas, pos, 220f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit) || unit is Minion { IsWard: true } || !unit.Status.HasFlag(StatusFlags.Targetable)) continue;
                float hitDist = 110f + unit.CollisionRadius;
                if (Vector2.Distance(gragas.Position, unit.Position) <= hitDist)
                {
                    firstHit = unit;
                    break;
                }
            }

            if (firstHit == null) return;
            collided = true;
            CancelDash(gragas);
            StopMove(gragas);

            SpellEffectCreate(out _, out _, "Gragas_Base_E_Tar_Ground.troy", default, GetTeamID_CS(gragas), 10, 0,
                TeamId.TEAM_UNKNOWN, default, gragas, false, default, default, pos, default, default, pos,
                true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(gragas, pos, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit) || unit is Minion { IsWard: true } || !unit.Status.HasFlag(StatusFlags.Targetable)) continue;
                BreakSpellShields(unit);
                ApplyDamage(gragas, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, gragas);
                SpellEffectCreate(out _, out _, "Gragas_Base_E_Tar_Chest.troy", default, GetTeamID_CS(gragas), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, gragas, false, unit, default, default, unit, default, default,
                    true, false, false, false, false);

                if (IsDead(unit)) continue;
                Vector3 uPos = GetUnitPosition(unit);
                Vector3 bumpDir = uPos - pos;
                bumpDir.Y = 0;
                bumpDir = bumpDir.LengthSquared() > 0.01f ? Vector3.Normalize(bumpDir) : dir;
                Vector3 bumpDest = uPos + bumpDir * 150f;
                bumpDest.Y = uPos.Y;
                Move(unit, bumpDest, 600f, 10f, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                    ForceMovementOrdersType.CANCEL_ORDER, 150f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
                ApplyStun(gragas, unit, 1f);
            }

            // Refund 3 seconds of E cooldown on collision
            float rem = GetSlotSpellCooldownTime(gragas, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            SetSlotSpellCooldownTimeVer2(Math.Max(0f, rem - 3f), 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, gragas, false);
            SpellBuffRemoveCurrent(owner);
        }
    }
}

namespace CharScripts
{
    public class CharScriptGragas : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [2, 1, 0, 3]; // E -> W -> Q -> R
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.GragasPassive(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1,
                true, false, false, false, false, false);
        }
    }
}
