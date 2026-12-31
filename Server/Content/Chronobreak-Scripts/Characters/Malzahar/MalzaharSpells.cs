#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Patch 4.20 Malzahar — Summon Voidling, Call of the Void, Null Zone, Malefic Visions, Nether Grasp.

    // Q — Call of the Void
    public class AlZaharCalloftheVoid : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 900f, Radius: 150f, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 0.75f);
        private const float PortalHalfSpread = 200f;
        private const float PortalDelay = 0.5f;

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
            Vector3 castPos = GetSpellTargetPos(spell);
            Vector3 ownerPos = GetUnitPosition(owner);

            Vector3 dir = castPos - ownerPos;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f)
            {
                dir = Vector3.UnitZ;
            }
            dir = Vector3.Normalize(dir);

            // Perpendicular vector for the two closing Void portals
            Vector3 perp = new(-dir.Z, 0f, dir.X);
            Vector3 leftPos = castPos + perp * PortalHalfSpread;
            Vector3 rightPos = castPos - perp * PortalHalfSpread;
            leftPos.Y = castPos.Y;
            rightPos.Y = castPos.Y;

            TeamId team = GetTeamID_CS(owner);
            TeamId enemyTeam = team == TeamId.TEAM_ORDER ? TeamId.TEAM_CHAOS : TeamId.TEAM_ORDER;

            // Spawn a hidden marker at castPos to run the 0.5s portal delay and fire the closing missiles
            Minion marker = SpawnMinion("VoidPortal", "TestCubeRender", "idle.lua", castPos, team, true, true, false, true, true, true, 0, false, true);
            SetNoRender(marker, true);
            SetForceRenderParticles(marker, true);
            SetGhosted(marker, true);
            SetTargetable(marker, false);
            SetInvulnerable(marker, true);

            // The two portals the missiles leave from, green to allies and red to enemies; they end on their own.
            // (The flat "AlzaharVoidPortal" effects are Null Zone's floor.)
            SpellEffectCreate(out _, out _, "voidportal_green.troy", "voidportal_red.troy",
                team, 200, 0, TeamId.TEAM_UNKNOWN, default, default, false, default, default, leftPos, default, default, leftPos,
                false, false, false, false, false);
            SpellEffectCreate(out _, out _, "voidportal_green.troy", "voidportal_red.troy",
                team, 200, 0, TeamId.TEAM_UNKNOWN, default, default, false, default, default, rightPos, default, default, rightPos,
                false, false, false, false, false);

            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float damage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (25f + 55f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.8f);
            float silenceDuration = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (1.0f + 0.4f * rank);

            AddBuff(owner, marker, new Buffs.AlZaharCalloftheVoidDelay(leftPos, rightPos, rank, damage, silenceDuration),
                1, 1, PortalDelay, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // ExtraSpell1 — Call of the Void closing missile
    public class AlZaharCalloftheVoidMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (IsDead(target) || HasBuff(target, nameof(Buffs.AlZaharCalloftheVoidHit)))
            {
                return;
            }

            int rank = Math.Clamp(GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var qData = owner.Spells.Q.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float damage = (qData.Effect1Amount[rank] > 0 ? qData.Effect1Amount[rank] : (25f + 55f * rank))
                + ap * (qData.Coefficient > 0 ? qData.Coefficient : 0.8f);
            float silenceDuration = qData.Effect2Amount[rank] > 0 ? qData.Effect2Amount[rank] : (1.0f + 0.4f * rank);

            // Brief per-cast hit-immunity buff so a target struck by both closing portals only takes damage once
            AddBuff(owner, target, new Buffs.AlZaharCalloftheVoidHit(), 1, 1, 0.35f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, owner);
            ApplySilence(owner, target, silenceDuration);
        }
    }

    // W — Null Zone
    public class AlZaharNullZone : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 800f, Radius: ZoneRadius, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 0.25f);
        private const float ZoneRadius = 240f;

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
            Vector3 targetPos = GetSpellTargetPos(spell);
            TeamId team = GetTeamID_CS(owner);

            float ap = GetFlatMagicDamageMod(owner);
            // 4/5/6/7/8% (+1% per 100 AP) max HP per second
            float pctPerSec = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (3f + rank)) / 100f
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.01f) / 100f;
            float duration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 5f;
            float monsterCap = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 120f;

            Minion zone = SpawnMinion("NullZone", "TestCubeRender", "idle.lua", targetPos, team, true, true, false, true, true, true, 0, false, true);
            SetNoRender(zone, true);
            SetForceRenderParticles(zone, true);
            SetGhosted(zone, true);
            SetTargetable(zone, false);
            SetInvulnerable(zone, true);

            AddBuff(owner, zone, new Buffs.AlZaharNullZoneZone(ZoneRadius, pctPerSec, monsterCap),
                1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // E — Malefic Visions
    public class AlZaharMaleficVisions : SpellScript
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

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float totalDamage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (20f + 60f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.8f);
            float manaRestore = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (6f + 4f * rank);

            BreakSpellShields(target);
            AddBuff(owner, target, new Buffs.AlZaharMaleficVisions(totalDamage, manaRestore),
                1, 1, 4.0f, BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
        }
    }

    // R — Nether Grasp
    public class AlZaharNetherGrasp : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override float BotRange => 700f;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            foreach (var obj in GetUnitsInArea(owner, owner.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && Vector2.Distance(t.Position, owner.Position) <= t.GetTotalAttackRange() + 60f)
                {
                    if (myHp < 0.65f || targetHp > 0.30f) return false;
                }
            }
            if (myHp < 0.30f && targetHp > 0.25f)
            {
                int otherEnemies = 0;
                foreach (var u in GetUnitsInArea(owner, owner.Position3D, 700f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
                {
                    if (u != c && !u.Stats.IsDead) otherEnemies++;
                }
                if (otherEnemies > 0) return false;
            }
            return null;
        }

        private const float ChannelSeconds = 2.5f;
        private const int TotalTicks = 5;
        private const float TickInterval = 0.5f;

        private EffectEmitter? beam;
        private AttackableUnit? graspedTarget;
        private float nextTick;
        private int ticksDone;
        private float damagePerTick;
        private bool suppressed;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            ChannelDuration = ChannelSeconds,
            DoesntBreakShields = true, // broken in ChannelingStart, which has to know whether one blocked it
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void ChannelingStart()
        {
            graspedTarget = target;
            if (graspedTarget == null || IsDead(graspedTarget))
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.LostTarget);
                return;
            }

            int rank = Math.Clamp(GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            var data = owner.Spells.R.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float totalDamage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (100f + 150f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 1.3f);
            damagePerTick = totalDamage / TotalTicks;

            BreakSpellShields(graspedTarget);
            if (!HasBuff(graspedTarget, "SpellShieldMarker"))
            {
                // A spell shield refused the marker and blocks the whole grasp: the next update ends the channel.
                graspedTarget = null;
                return;
            }
            AddBuff(owner, graspedTarget, new Buffs.AlZaharNetherGrasp(),
                1, 1, ChannelSeconds, BuffAddType.REPLACE_EXISTING, BuffType.SUPPRESSION, 0, true, false, false);
            suppressed = HasBuff(graspedTarget, nameof(Buffs.AlZaharNetherGrasp));

            SpellEffectCreate(out beam, out _, "AlzaharNetherGrasp_beam.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, "head", default, graspedTarget, "spine", default,
                false, false, false, false, false);

            ticksDone = 0;
            nextTick = GetGameTime();
            DealTick();
        }

        public override void ChannelingUpdateActions()
        {
            // Freeing the target (cleanse, Quicksilver Sash) ends the grasp.
            if (graspedTarget == null || IsDead(graspedTarget) || IsDead(owner)
                || (suppressed && ticksDone < TotalTicks && !HasBuff(graspedTarget, nameof(Buffs.AlZaharNetherGrasp))))
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.LostTarget);
                return;
            }

            if (ticksDone < TotalTicks && GetGameTime() >= nextTick)
            {
                DealTick();
            }
        }

        public override void ChannelingSuccessStop() => Finish();

        public override void ChannelingCancelStop() => Finish();

        private void DealTick()
        {
            if (graspedTarget == null || IsDead(graspedTarget))
            {
                return;
            }
            ticksDone++;
            nextTick = GetGameTime() + TickInterval;
            ApplyDamage(owner, graspedTarget, damagePerTick, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST,
                1, 0, 0, false, false, owner);
        }

        private void Finish()
        {
            beam?.SetToRemove();
            beam = null;
            if (graspedTarget != null)
            {
                SpellBuffRemove(graspedTarget, nameof(Buffs.AlZaharNetherGrasp), owner, 0);
            }
            graspedTarget = null;
        }
    }
}

namespace Buffs
{
    public class AlZaharSummonVoidling : BuffScript
    {
        private static readonly Dictionary<uint, AlZaharSummonVoidling> Instances = new();

        static AlZaharSummonVoidling()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Instances.Remove(c.NetId);
        }
        private EffectEmitter? readyFx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AlZaharSummonVoidling",
            BuffTextureName = "AlZahar_SummonVoidling.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            Instances[owner.NetId] = this;
            UpdateReadyEffect();
        }

        public override void OnDeactivate(bool expired)
        {
            Instances.Remove(owner.NetId);
            readyFx?.SetToRemove();
            readyFx = null;
        }

        public static void RefreshReadyEffect(uint netId)
        {
            if (Instances.TryGetValue(netId, out var script))
            {
                script.UpdateReadyEffect();
            }
        }

        public void UpdateReadyEffect()
        {
            int stacks = GetBuffCountFromAll(owner, nameof(AlZaharSummonVoidling));
            if (stacks >= 3 && readyFx == null)
            {
                SpellEffectCreate(out readyFx, out _, "Voidling_ready.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                    false, false, false, false, false);
            }
            else if (stacks < 3 && readyFx != null)
            {
                readyFx.SetToRemove();
                readyFx = null;
            }
        }
    }

    public class AlZaharVoidling : BuffScript
    {
        private const float GrowTime = 7.0f;
        private const float FrenzyTime = 14.0f;

        private float spawnTime;
        private bool grown;
        private bool frenzied;
        private float lastRetarget;
        private EffectEmitter? speedFx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AlZaharVoidling",
            BuffTextureName = "AlZahar_SummonVoidling.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            spawnTime = GetGameTime();
            grown = false;
            frenzied = false;
            SpellEffectCreate(out _, out _, "VoidlingFlash.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            speedFx?.SetToRemove();
            speedFx = null;
        }

        public override void OnUpdateStats()
        {
            if (grown)
            {
                // +50% total Attack Damage and +50% of its 30 Armor
                IncPercentTotalAttackDamage(owner, 0.5f);
                IncFlatArmorMod(owner, 15f);
            }
            if (frenzied)
            {
                // +100% Attack Speed
                IncPercentAttackSpeedMod(owner, 1.0f);
            }
        }

        public override void OnUpdateActions()
        {
            float elapsed = GetGameTime() - spawnTime;
            if (!grown && elapsed >= GrowTime)
            {
                grown = true;
                IncScaleSkinCoef(0.35f, owner);
                SpellEffectCreate(out _, out _, "voidlingtransform.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                    true, false, false, false, false);
            }
            if (!frenzied && elapsed >= FrenzyTime)
            {
                frenzied = true;
                SpellEffectCreate(out speedFx, out _, "AlzaharVoidling_speed.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                    false, false, false, false, false);
            }

            // Voidlings prioritize Nether Grasp / Malefic Visions targets. PetAI ignores attack orders from scripts
            // but keeps attacking its current target, so set that directly.
            if (ExecutePeriodically(0.5f, ref lastRetarget, true) && owner is ObjAIBase voidling && !IsDead(voidling))
            {
                var enemies = GetUnitsInArea(attacker, GetUnitPosition(voidling), 1000f,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                    default, true)
                    .Where(u => ApiFunctionManager.IsValidEnemyTarget(voidling, u))
                    .ToList();

                AttackableUnit? priority = enemies.FirstOrDefault(u => HasBuff(u, nameof(AlZaharNetherGrasp)))
                    ?? enemies.FirstOrDefault(u => HasBuff(u, nameof(AlZaharMaleficVisions)));

                // Don't waste its short life on a ward while other enemies are near.
                if (priority == null && voidling.TargetUnit != null && ApiFunctionManager.IsWard(voidling.TargetUnit))
                {
                    priority = enemies.OrderBy(u => DistanceBetweenObjects(voidling, u)).FirstOrDefault();
                }

                if (priority != null && voidling.TargetUnit != priority)
                {
                    voidling.SetTargetUnit(priority);
                }
            }
        }
    }

    public class AlZaharCalloftheVoidDelay : BuffScript
    {
        private readonly Vector3 leftPos;
        private readonly Vector3 rightPos;
        private readonly int rank;
        private readonly float damage;
        private readonly float silenceDuration;

        public AlZaharCalloftheVoidDelay(Vector3 leftPos = default, Vector3 rightPos = default, int rank = 1, float damage = 80f, float silenceDuration = 1.4f)
        {
            this.leftPos = leftPos;
            this.rightPos = rightPos;
            this.rank = rank;
            this.damage = damage;
            this.silenceDuration = silenceDuration;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
        };

        public override void OnDeactivate(bool expired)
        {
            if (expired && attacker != null)
            {
                // Fire closing ExtraSpell1 missiles from both portals toward each other
                SpellCast(attacker, default, rightPos, rightPos, 0, SpellSlotType.ExtraSlots,
                    rank, true, true, false, false, false, true, leftPos);
                SpellCast(attacker, default, leftPos, leftPos, 0, SpellSlotType.ExtraSlots,
                    rank, true, true, false, false, false, true, rightPos);

                // Sweep the perpendicular line segment immediately as a deterministic fallback for targets standing between portals
                Vector3 center = (leftPos + rightPos) * 0.5f;
                Vector3 seg = rightPos - leftPos;
                seg.Y = 0;
                float segLenSq = seg.LengthSquared();

                foreach (var unit in GetUnitsInArea(attacker, center, 260f,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                    default, true))
                {
                    if (IsDead(unit) || HasBuff(unit, nameof(AlZaharCalloftheVoidHit)))
                    {
                        continue;
                    }
                    Vector3 up = GetUnitPosition(unit) - leftPos;
                    up.Y = 0;
                    float t = segLenSq > 0.001f ? Math.Clamp(Vector3.Dot(up, seg) / segLenSq, 0f, 1f) : 0.5f;
                    Vector3 closest = leftPos + seg * t;
                    Vector3 delta = GetUnitPosition(unit) - closest;
                    delta.Y = 0;
                    if (delta.Length() <= 105f)
                    {
                        AddBuff(attacker, unit, new AlZaharCalloftheVoidHit(), 1, 1, 0.35f,
                            BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                        BreakSpellShields(unit);
                        ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                            1, 0, 0, false, false, attacker);
                        ApplySilence(attacker, unit, silenceDuration);
                    }
                }
            }

            if (owner is ObjAIBase marker && !IsDead(marker))
            {
                ApplyDamage(marker, marker, 99999f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, marker);
            }
        }
    }

    public class AlZaharCalloftheVoidHit : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
        };
    }

    public class AlZaharNullZoneZone : BuffScript
    {
        private readonly float radius;
        private readonly float pctPerSec;
        private readonly float monsterCap;
        private EffectEmitter? flashFx;
        private EffectEmitter? zoneFx;
        private float lastTick;
        private int ticks;
        // Units this zone has already hit: a spell shield stops one tick of it, not every one.
        private readonly HashSet<AttackableUnit> struck = new();

        public AlZaharNullZoneZone(float radius = 240f, float pctPerSec = 0.04f, float monsterCap = 120f)
        {
            this.radius = radius;
            this.pctPerSec = pctPerSec;
            this.monsterCap = monsterCap;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            TeamId team = GetTeamID_CS(attacker);
            Vector3 pos = GetUnitPosition(owner);
            SpellEffectCreate(out flashFx, out _, "AlzaharNullZoneFlash.troy", default, team, 200, 0,
                TeamId.TEAM_UNKNOWN, default, default, false, default, default, pos, default, default, pos,
                true, false, false, false, false);
            SpellEffectCreate(out zoneFx, out _, "AlzaharVoidPortal_flat.troy", default, team, 200, 0,
                TeamId.TEAM_UNKNOWN, default, default, false, default, default, pos, default, default, pos,
                false, false, false, false, false);
            lastTick = GetGameTime();
            TickZone();
        }

        public override void OnUpdateActions()
        {
            // 5 ticks over 5s: the one at cast, then one a second.
            if (ticks < 5 && ExecutePeriodicallySeconds(1.0f, ref lastTick))
            {
                TickZone();
            }
        }

        private void TickZone()
        {
            ticks++;
            Vector3 pos = GetUnitPosition(owner);
            foreach (var unit in GetUnitsInArea(attacker, pos, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit))
                {
                    continue;
                }
                float dmg = GetMaxHealth(unit) * pctPerSec;
                if (unit.Team == TeamId.TEAM_NEUTRAL)
                {
                    dmg = Math.Min(dmg, monsterCap);
                }
                if (struck.Add(unit)) BreakSpellShields(unit);
                ApplyDamage(attacker, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, attacker);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            flashFx?.SetToRemove();
            zoneFx?.SetToRemove();
            if (owner is ObjAIBase marker && !IsDead(marker))
            {
                ApplyDamage(marker, marker, 99999f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, marker);
            }
        }
    }

    public class AlZaharMaleficVisions : BuffScript
    {
        private const float SpreadRadius = 500f;
        private readonly float totalDamage;
        private readonly float manaRestore;
        private float lastTick;
        private int ticks = 1;
        private EffectEmitter? fx;
        private bool spreadDone;

        public AlZaharMaleficVisions(float totalDamage = 80f, float manaRestore = 10f)
        {
            this.totalDamage = totalDamage;
            this.manaRestore = manaRestore;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AlZaharMaleficVisions",
            BuffTextureName = "AlZahar_MaleficVisions.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "AlzaharMaleficVisions_tar.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, "head", default, owner, default, default,
                false, false, false, false, false);
            lastTick = GetGameTime();
            // Deal initial tick (8 ticks over 4.0s = every 0.5s)
            ApplyDamage(attacker, owner, totalDamage / 8f, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST,
                1, 0, 0, false, false, attacker);
        }

        public override void OnUpdateActions()
        {
            if (ticks < 8 && ExecutePeriodicallySeconds(0.5f, ref lastTick))
            {
                ticks++;
                ApplyDamage(attacker, owner, totalDamage / 8f, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST,
                    1, 0, 0, false, false, attacker);
            }
        }

        public override void OnDeath(ObjAIBase killer, ref bool becomeZombie)
        {
            if (spreadDone || attacker == null)
            {
                return;
            }
            spreadDone = true;

            // Restore mana to Malzahar
            IncPAR(attacker, manaRestore, PrimaryAbilityResourceType.MANA);

            // Spread to nearest living enemy unit within 500 units
            var nextTarget = GetUnitsInArea(attacker, GetUnitPosition(owner), SpreadRadius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true)
                .Where(u => u != owner && !IsDead(u) && !ApiFunctionManager.IsWard(u))
                .OrderBy(u => DistanceBetweenObjects(owner, u))
                .FirstOrDefault();

            if (nextTarget != null)
            {
                BreakSpellShields(nextTarget);
                AddBuff(attacker, nextTarget, new AlZaharMaleficVisions(totalDamage, manaRestore),
                    1, 1, 4.0f, BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
            fx = null;
        }
    }

    public class AlZaharNetherGrasp : BuffScript
    {
        private EffectEmitter? tarFx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AlZaharNetherGrasp",
            BuffTextureName = "AlZahar_NetherGrasp.dds",
            PopupMessage = new[] { "game_floatingtext_Suppressed" },
        };

        public override void OnActivate()
        {
            SetSuppressed(owner, true);
            SetCanAttack(owner, false);
            SetCanMove(owner, false);
            SetCanCast(owner, false);
            SpellEffectCreate(out tarFx, out _, "AlzaharNetherGrasp_tar.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetSuppressed(owner, false);
            SetCanAttack(owner, true);
            SetCanMove(owner, true);
            SetCanCast(owner, true);
            tarFx?.SetToRemove();
            tarFx = null;
        }
    }
}

namespace CharScripts
{
    public class CharScriptMalzahar : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [2, 1, 0, 3];
        public override int[]? BotSkillOrder => [2, 0, 1];
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        private const float VoidlingDuration = 21.0f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.AlZaharSummonVoidling(), 4, 0, 25000f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.AURA, 0, true, false, false);
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellVars == null || !spellVars.TriggersSpellCasts)
            {
                return;
            }

            int stacks = GetBuffCountFromAll(owner, nameof(Buffs.AlZaharSummonVoidling));
            if (stacks >= 3)
            {
                // 4th spell cast: consume stacks and summon a 21s MalzaharVoidling
                SpellBuffRemoveStacks(owner, owner, nameof(Buffs.AlZaharSummonVoidling), 0);
                int malzLevel = Math.Clamp(GetLevel(owner), 1, 18);
                // Base MalzaharVoidling.ini has 200 HP and 20 AD; add +50*lvl HP and +5*lvl AD
                float bonusHp = 50f * malzLevel;
                float bonusAd = 5f * malzLevel;
                Vector3 spawnPos = GetPointByUnitFacingOffset(owner, 125f, 0f);
                Pet voidling = SpawnPet("Voidling", "MalzaharVoidling", nameof(Buffs.AlZaharVoidling), default,
                    VoidlingDuration, spawnPos, bonusHp, bonusAd);
                if (voidling != null)
                {
                    // SpawnPet only passes these on to the client.
                    IncPermanentFlatHPPoolMod(voidling, bonusHp);
                    IncPermanentFlatPhysicalDamageMod(voidling, bonusAd);
                    IncHealth(voidling, bonusHp, voidling);
                }
            }
            else
            {
                AddBuff(owner, owner, new Buffs.AlZaharSummonVoidling(), 4, 1, 25000f,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.AURA, 0, true, false, false);
                Buffs.AlZaharSummonVoidling.RefreshReadyEffect(owner.NetId);
            }
        }
    }
}
