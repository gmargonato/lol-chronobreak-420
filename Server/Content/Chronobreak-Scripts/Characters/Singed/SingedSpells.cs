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
    // Patch 4.20 Singed — Empowered Bulwark, Poison Trail, Mega Adhesive, Fling (4.19+ Goo-Fling root), Insanity Potion.

    // Q — Poison Trail (Toggle)
    public class PoisonTrail : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override BotToggle BotToggle => new(HasBuff(owner, nameof(Buffs.PoisonTrail)), 300f, Waves: true);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (HasBuff(owner, nameof(Buffs.PoisonTrail)))
            {
                SpellBuffRemove(owner, nameof(Buffs.PoisonTrail), owner, 0);
                float cd = spell.Data.Effect2Amount[Math.Clamp(level, 1, 5)] > 0
                    ? spell.Data.Effect2Amount[Math.Clamp(level, 1, 5)]
                    : 1.0f;
                SetSlotSpellCooldownTime(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, cd);
            }
            else
            {
                AddBuff(owner, owner, new Buffs.PoisonTrail(),
                    1, 1, 25000f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                SetSlotSpellCooldownTime(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0.5f);
            }
        }
    }

    // W — Mega Adhesive
    public class MegaAdhesive : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        private const float ZoneRadius = 265f;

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
            Vector3 targetPos = GetSpellTargetPos(spell);
            TeamId team = GetTeamID_CS(owner);

            float slowPct = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (25f + 10f * rank)) / 100f;
            float duration = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 5.0f;
            float linger = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 1.0f;

            SpellEffectCreate(out _, out _, "MegaAdhesive_cas.troy", default, team, 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            Minion pool = SpawnMinion("MegaAdhesive", "TestCubeRender", "idle.lua", targetPos, team, true, true, false, true, true, true, 0, false, true);
            SetNoRender(pool, true);
            SetForceRenderParticles(pool, true);
            SetGhosted(pool, true);
            SetTargetable(pool, false);
            SetInvulnerable(pool, true);

            AddBuff(owner, pool, new Buffs.MegaAdhesiveZone(ZoneRadius, slowPct, linger),
                1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // E — Fling (4.19+: flinging target into Singed's Mega Adhesive roots them for 1s)
    public class Fling : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        private const float FlingDistance = 550f;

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
            float damage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (35f + 45f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.75f);
            float rootDuration = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 1.0f;

            Vector3 ownerPos = GetUnitPosition(owner);
            Vector3 targetPos = GetUnitPosition(target);
            Vector3 dir = ownerPos - targetPos;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f)
            {
                dir = Vector3.UnitZ;
            }
            dir = Vector3.Normalize(dir);

            // Throw target behind Singed
            Vector3 landPos = targetPos + dir * FlingDistance;
            landPos.Y = ownerPos.Y;

            SpellEffectCreate(out _, out _, "Fling_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default,
                true, false, false, false, false);

            // Break a spell shield first: it then refuses the throw and blocks the damage.
            BreakSpellShields(target);

            float airTime = Vector3.Distance(targetPos, landPos) / 1000f;
            AddBuff(owner, target, new Buffs.Fling(landPos, rootDuration),
                1, 1, airTime + 0.1f, BuffAddType.REPLACE_EXISTING, BuffType.KNOCKBACK, 0, true, false, false);

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);

            SpellEffectCreate(out _, out _, "Fling_land.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, landPos, default, default, landPos,
                true, false, false, false, false);
        }
    }

    // R — Insanity Potion
    public class InsanityPotion : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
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
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            // Patch 4.19+: 35 / 50 / 80 AP, Armor, MR, MS, HP5, MP5 for 25s
            float statBonus = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (rank == 1 ? 35f : rank == 2 ? 50f : 80f);
            float duration = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 25.0f;

            AddBuff(owner, owner, new Buffs.InsanityPotion(statBonus),
                1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    // E — the thrown unit. Roots where it actually lands if that is in the thrower's Mega Adhesive.
    public class Fling : BuffScript
    {
        private readonly Vector3 landPos;
        private readonly float rootDuration;

        public Fling(Vector3 landPos = default, float rootDuration = 1f)
        {
            this.landPos = landPos;
            this.rootDuration = rootDuration;
        }


        public override void OnActivate()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
            Move(owner, landPos, 1000f, 60f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, 0f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
        }

        public override void OnMoveEnd()
        {
            // Patch 4.19+ Goo-Fling interaction.
            if (!IsDead(owner) && MegaAdhesiveZone.IsInsideSingedAdhesive(attacker.NetId, GetUnitPosition(owner)))
            {
                ApplyRoot(attacker, owner, rootDuration);
                SpellEffectCreate(out _, out _, "Singed_Base_W_Root.troy", default, GetTeamID_CS(attacker), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, attacker, false, owner, default, default, owner, default, default,
                    true, false, false, false, false);
                SpellEffectCreate(out _, out _, "Singed_Base_W_Root_Feet.troy", default, GetTeamID_CS(attacker), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, attacker, false, owner, default, default, owner, default, default,
                    true, false, false, false, false);
            }
            SpellBuffRemoveCurrent(owner);
        }
    }

    // Passive — Empowered Bulwark (+25% max Mana as bonus Health)
    public class EmpoweredBulwark : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "EmpoweredBulwark",
            BuffTextureName = "Singed_Passive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            float maxMana = GetMaxPAR(owner, PrimaryAbilityResourceType.MANA);
            IncFlatHPPoolMod(owner, maxMana * 0.25f);
        }
    }

    // Q — Poison Trail active toggle buff
    public class PoisonTrail : BuffScript
    {
        private const float CloudDuration = 3.25f;
        private const float CloudSpacing = 60f;
        private float lastTick;
        private float lastCloudTime;
        private Vector3 lastCloudPos;
        private EffectEmitter? gasFx;
        private EffectEmitter? gasFxRed;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PoisonTrail",
            BuffTextureName = "ChemicalMan_AcidSpray.dds",
            NonDispellable = true,
            SpellToggleSlot = 1,
        };

        public override void OnActivate()
        {
            lastTick = GetGameTime();
            lastCloudTime = GetGameTime() - 1f;
            lastCloudPos = GetUnitPosition(owner);
            // One stream out of the tank on his back: the gas it leaves stays in the air behind him.
            TeamId team = GetTeamID_CS(owner);
            SpellEffectCreate(out gasFx, out gasFxRed, "Acidtrail_buf.troy", "Acidtrail_buf_red.troy",
                team, 100, 0, team, default, owner, false, owner, "bag_b", default, owner, default, default,
                false, false, false, false, false);
            SpawnCloud();
        }

        public override void OnDeactivate(bool expired)
        {
            gasFx?.SetToRemove();
            gasFxRed?.SetToRemove();
        }

        public override void OnUpdateActions()
        {
            if (IsDead(owner))
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }

            if (ExecutePeriodicallySeconds(0.25f, ref lastTick, false))
            {
                var singed = (ObjAIBase)owner;
                int rank = Math.Clamp(GetSlotSpellLevel(singed, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
                float manaPerSec = singed.Spells.Q.Data.ManaCost[rank] > 0 ? singed.Spells.Q.Data.ManaCost[rank] : 13f;
                float cost = manaPerSec * 0.25f;
                if (GetPAR(owner, PrimaryAbilityResourceType.MANA) < cost)
                {
                    SpellBuffRemoveCurrent(owner);
                    return;
                }
                IncPAR(owner, -cost, PrimaryAbilityResourceType.MANA);

                Vector3 curPos = GetUnitPosition(owner);
                if (Vector3.Distance(curPos, lastCloudPos) >= CloudSpacing || (GetGameTime() - lastCloudTime) >= 0.5f)
                {
                    SpawnCloud();
                }
            }
        }

        private void SpawnCloud()
        {
            var singed = (ObjAIBase)owner;
            Vector3 pos = GetUnitPosition(singed);
            lastCloudPos = pos;
            lastCloudTime = GetGameTime();

            int rank = Math.Clamp(GetSlotSpellLevel(singed, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var qData = singed.Spells.Q.Data;
            float dps = (qData.Effect1Amount[rank] > 0 ? qData.Effect1Amount[rank] : (10f + 12f * rank))
                + GetFlatMagicDamageMod(singed) * (qData.Coefficient > 0 ? qData.Coefficient : 0.3f);

            TeamId team = GetTeamID_CS(singed);
            Minion cloud = SpawnMinion("PoisonCloud", "TestCubeRender", "idle.lua", pos, team, true, true, false, true, true, true, 0, false, true);
            SetNoRender(cloud, true);
            SetForceRenderParticles(cloud, true);
            SetGhosted(cloud, true);
            SetTargetable(cloud, false);
            SetInvulnerable(cloud, true);

            AddBuff(singed, cloud, new PoisonTrailCloud(dps),
                1, 1, CloudDuration, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    public class PoisonTrailCloud : BuffScript
    {
        private const float CloudRadius = 180f;
        private readonly float dps;
        private float lastScan;

        public PoisonTrailCloud(float dps = 22f)
        {
            this.dps = dps;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            lastScan = GetGameTime() - 0.25f;
            ScanEnemies();
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodicallySeconds(0.25f, ref lastScan, false))
            {
                ScanEnemies();
            }
        }

        private void ScanEnemies()
        {
            Vector3 pos = GetUnitPosition(owner);
            foreach (var unit in GetUnitsInArea(attacker, pos, CloudRadius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit))
                {
                    continue;
                }
                AddBuff(attacker, unit, new PoisonTrailTarget(dps),
                    1, 1, 2.0f, BuffAddType.RENEW_EXISTING, BuffType.POISON, 0, true, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is ObjAIBase marker && !IsDead(marker))
            {
                ApplyDamage(marker, marker, 99999f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, marker);
            }
        }
    }

    public class PoisonTrailTarget : BuffScript
    {
        private readonly float dps;
        private float lastTick;

        public PoisonTrailTarget(float dps = 22f)
        {
            this.dps = dps;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PoisonTrailTarget",
            BuffTextureName = "ChemicalMan_AcidSpray.dds",
        };

        public override void OnActivate()
        {
            lastTick = GetGameTime();
            ApplyDamage(attacker, owner, dps * 0.5f, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST,
                1, 0, 0, false, false, attacker);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodicallySeconds(0.5f, ref lastTick, false))
            {
                ApplyDamage(attacker, owner, dps * 0.5f, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST,
                    1, 0, 0, false, false, attacker);
            }
        }
    }

    // W — Mega Adhesive active ground zone (tracks active pools for E Goo-Fling root)
    public class MegaAdhesiveZone : BuffScript
    {
        private static readonly List<(uint PoolNetId, uint CasterNetId, Vector3 Pos, float Radius, float ExpireTime)> ActivePools = new();

        private readonly float radius;
        private readonly float slowPct;
        private readonly float linger;
        private EffectEmitter? poolFx;
        private EffectEmitter? poolFxRed;
        private float lastScan;
        private Vector3 zonePos;
        private uint casterNetId;

        public MegaAdhesiveZone(float radius = 265f, float slowPct = 0.35f, float linger = 1.0f)
        {
            this.radius = radius;
            this.slowPct = slowPct;
            this.linger = linger;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
        };

        public static bool IsInsideSingedAdhesive(uint singedNetId, Vector3 pos)
        {
            float now = GetGameTime();
            ActivePools.RemoveAll(p => p.ExpireTime <= now);
            foreach (var pool in ActivePools)
            {
                if (pool.CasterNetId != singedNetId)
                {
                    continue;
                }
                Vector3 d = pos - pool.Pos;
                d.Y = 0;
                if (d.Length() <= pool.Radius)
                {
                    return true;
                }
            }
            return false;
        }

        public override void OnActivate()
        {
            zonePos = GetUnitPosition(owner);
            casterNetId = attacker.NetId;
            ActivePools.Add((owner.NetId, casterNetId, zonePos, radius, GetGameTime() + 5.1f));

            TeamId team = GetTeamID_CS(attacker);
            // Placed by position: tied to the hidden unit, the pool slides over from Singed's feet.
            SpellEffectCreate(out poolFx, out poolFxRed, "MegaAdhesive_green_pool.troy", "MegaAdhesive_red_pool.troy",
                team, 265, 0, team, default, attacker, false, default, default, zonePos, default, default, zonePos,
                false, false, false, false, false);

            lastScan = GetGameTime() - 0.25f;
            ScanEnemies();
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodicallySeconds(0.25f, ref lastScan, false))
            {
                ScanEnemies();
            }
        }

        private void ScanEnemies()
        {
            foreach (var unit in GetUnitsInArea(attacker, zonePos, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit))
                {
                    continue;
                }
                AddBuff(attacker, unit, new MegaAdhesiveSlow(slowPct),
                    1, 1, linger, BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            ActivePools.RemoveAll(p => p.PoolNetId == owner.NetId);
            poolFx?.SetToRemove();
            poolFx = null;
            poolFxRed?.SetToRemove();
            poolFxRed = null;
            if (owner is ObjAIBase marker && !IsDead(marker))
            {
                ApplyDamage(marker, marker, 99999f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, marker);
            }
        }
    }

    public class MegaAdhesiveSlow : BuffScript
    {
        private readonly float slowPct;

        public MegaAdhesiveSlow(float slowPct = 0.35f)
        {
            this.slowPct = slowPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MegaAdhesive",
            BuffTextureName = "ChemicalMan_MegaAdhesive.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -slowPct);
        }
    }

    // R — Insanity Potion
    public class InsanityPotion : BuffScript
    {
        private readonly float statBonus;
        private EffectEmitter? bufFx;
        private EffectEmitter? steamFx;

        public InsanityPotion(float statBonus = 35f)
        {
            this.statBonus = statBonus;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "InsanityPotion",
            BuffTextureName = "ChemicalMan_ChemicalRage.dds",
        };

        public override void OnActivate()
        {
            TeamId team = GetTeamID_CS(owner);
            SpellEffectCreate(out bufFx, out _, "insanitypotion_buf.troy", default, team, 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
            SpellEffectCreate(out steamFx, out _, "insanitypotion_steam.troy", default, team, 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, "head", default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            bufFx?.SetToRemove();
            steamFx?.SetToRemove();
            bufFx = null;
            steamFx = null;
        }

        public override void OnUpdateStats()
        {
            IncFlatMagicDamageMod(owner, statBonus);
            IncFlatArmorMod(owner, statBonus);
            IncFlatSpellBlockMod(owner, statBonus);
            IncFlatMovementSpeedMod(owner, statBonus);
            // HP5 and MP5 converted to per-second regen
            IncFlatHPRegenMod(owner, statBonus / 5f);
            IncFlatPARRegenMod(owner, statBonus / 5f, PrimaryAbilityResourceType.MANA);
        }
    }
}

namespace CharScripts
{
    public class CharScriptSinged : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [0, 2, 1, 3]; // Q -> E -> W -> R
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.25f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.EmpoweredBulwark(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }
    }
}
