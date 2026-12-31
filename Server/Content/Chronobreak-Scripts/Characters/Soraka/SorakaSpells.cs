#nullable enable
using System;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Patch 4.20 Soraka (4.17 rework) — Salvation, Starcall, Astral Infusion, Equinox, Wish.
    public class SorakaPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Starcall (travel-time-scaled AoE magic dmg + center 150% dmg & slow + W passive self-heal)
    public class SorakaQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 0.25f, Speed: 1750, Radius: 260);

        private const float MaxRange = 950f;
        private const float OuterRadius = 260f;
        private const float CenterRadius = 110f;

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
            float ap = GetFlatMagicDamageMod(owner);
            float baseDmg = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (30f + 40f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.35f);
            float slowPct = (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (25f + 5f * rank)) / 100f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            float dist = delta.Length();
            if (dist > MaxRange)
            {
                targetPos = start + Vector3.Normalize(delta) * MaxRange;
                dist = MaxRange;
            }
            targetPos.Y = start.Y;
            FaceDirection(owner, targetPos);

            float travelTime = 0.25f + dist / 1750f;
            SpellEffectCreate(out _, out _, "Soraka_Base_Q_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
            SpellEffectCreate(out var ring, out var ringRed, "soraka_base_q_indicator_green.troy", "soraka_base_q_indicator_red.troy", GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, targetPos, default, default, targetPos,
                false, false, false, false, false);
            // The star is a real missile, and its spell needs a unit to fly to.
            Minion mark = ApiFunctionManager.AddMinion(owner, "TestCubeRender10Vision", "k", new Vector2(targetPos.X, targetPos.Z), owner.Team,
                ignoreCollision: true, targetable: false);
            SetNoRender(mark, true);
            SpellCast(owner, mark, targetPos, targetPos, 5, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false);

            var caster = owner;
            CreateTimer(travelTime, () =>
            {
                ring?.SetToRemove();
                ringRed?.SetToRemove();
                mark.Die(CreateDeathData(false, 0, mark, mark, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 0));
                SpellEffectCreate(out _, out _, "Soraka_Base_Q_Tar.troy", default, GetTeamID_CS(caster), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, caster, false, default, default, targetPos, default, default, targetPos,
                    true, false, false, false, false);

                int champsHit = 0;
                foreach (var unit in GetUnitsInArea(caster, targetPos, OuterRadius,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                    default, true))
                {
                    if (IsDead(unit)) continue;
                    BreakSpellShields(unit);
                    bool inCenter = DistanceBetweenPoints(GetUnitPosition(unit), targetPos) <= CenterRadius + unit.CollisionRadius;
                    float dmg = inCenter ? baseDmg * 1.5f : baseDmg;
                    ApplyDamage(caster, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, caster);

                    // The star that falls on everyone hit.
                    SpellEffectCreate(out _, out _, "Soraka_Cleric_Starcall_tar.troy", default, GetTeamID_CS(caster), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, caster, false, unit, default, default, unit, default, default,
                        true, false, false, false, false);

                    if (inCenter)
                    {
                        AddBuff(caster, unit, new Buffs.SorakaQSlow(slowPct), 1, 1, 2f,
                            BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                        SpellEffectCreate(out _, out _, "Soraka_Base_Q_Tar_crit.troy", default, GetTeamID_CS(caster), 10, 0,
                            TeamId.TEAM_UNKNOWN, default, caster, false, unit, default, default, unit, default, default,
                            true, false, false, false, false);
                    }
                    if (unit is Champion) champsHit++;
                }

                // W passive: hitting enemy champions with Q heals Soraka based on missing HP
                if (champsHit > 0 && !IsDead(caster))
                {
                    int wRank = GetSlotSpellLevel(caster, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                    if (wRank > 0)
                    {
                        wRank = Math.Clamp(wRank, 1, 5);
                        var wData = caster.Spells.W.Data;
                        float casterAp = GetFlatMagicDamageMod(caster);
                        float minHeal = (wData.Effect3Amount[wRank] > 0 ? wData.Effect3Amount[wRank] : (15f + 10f * wRank))
                            + casterAp * 0.4f;
                        float maxHeal = (wData.Effect2Amount[wRank] > 0 ? wData.Effect2Amount[wRank] : (30f + 20f * wRank))
                            + casterAp * 0.8f;
                        float missingPct = 1f - Math.Clamp(GetHealthPercent(caster), 0f, 1f);
                        float healPerChamp = minHeal + (maxHeal - minHeal) * missingPct;
                        IncHealth(caster, healPerChamp * champsHit, caster);
                    }
                }
            }, false, false);
        }
    }

    // W — Astral Infusion (10% max HP cost + ally heal; cannot cast below 5% HP)
    public class SorakaW : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = false,
        };

        public override bool CanCast() => GetHealthPercent(owner) >= 0.05f;

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target == owner || IsDead(target)) return;
            if (GetHealthPercent(owner) < 0.05f) return;

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float heal = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (90f + 30f * rank))
                + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.6f);

            float hpCost = GetMaxHealth(owner) * 0.10f;
            float safeCost = Math.Min(hpCost, Math.Max(0f, GetHealth(owner) - 1f));
            if (safeCost > 0f)
            {
                IncHealth(owner, -safeCost, owner);
            }

            IncHealth(target, heal, owner);
            ApplyAssistMarker(owner, target, 10f);
            SpellEffectCreate(out _, out _, "Soraka_base_W_Beam.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, target, default, default,
                true, false, false, false, false);
        }
    }

    // E — Equinox (AoE magic dmg + 1.5s silence zone, detonates rooting enemies inside)
    public class SorakaE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Radius: 260);

        private const float MaxRange = 875f;
        private const float ZoneRadius = 260f;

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
            float damage = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (30f + 40f * rank))
                + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.4f);
            float rootDur = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (0.75f + 0.25f * rank);

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            if (delta.Length() > MaxRange)
            {
                targetPos = start + Vector3.Normalize(delta) * MaxRange;
            }
            targetPos.Y = start.Y;

            foreach (var unit in GetUnitsInArea(owner, targetPos, ZoneRadius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (IsDead(unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
                ApplySilence(owner, unit, 0.35f);
            }

            AddBuff(owner, owner, new Buffs.SorakaEZone(targetPos, ZoneRadius, damage, rootDur), 1, 1, 1.5f,
                BuffAddType.STACKS_AND_OVERLAPS, BuffType.INTERNAL, 0, true, false, true);
        }
    }

    // R — Wish (global ally heal, removes Grievous Wounds, +50% on targets below 40% HP)
    public class SorakaR : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;
        private static readonly string[] GrievousBuffs =
        {
            "Internal_50MS", "GrievousWound", "ExecutionersCalling", "Morellonomicon", "FizzSeastonePassive",
            "TristanaE", "MissFortuneImpureShots", "KatarinaR", "VarusE"
        };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float baseHeal = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (50f + 100f * rank))
                + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.55f);

            foreach (var ally in GetUnitsInArea(owner, GetUnitPosition(owner), 25000f,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes, default, true))
            {
                if (IsDead(ally)) continue;
                foreach (string gw in GrievousBuffs)
                {
                    if (SpellBuffCount(ally, gw, default) > 0)
                    {
                        SpellBuffRemove(ally, gw, default, 0);
                    }
                }
                float heal = GetHealthPercent(ally) < 0.40f ? baseHeal * 1.5f : baseHeal;
                IncHealth(ally, heal, owner);
                ApplyAssistMarker(owner, ally, 10f);
                SpellEffectCreate(out _, out _, "Soraka_Base_R_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, ally, default, default, ally, default, default,
                    true, false, false, false, false);
            }
        }
    }

    // ExtraSpells
    public class SorakaRCastTime : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SorakaQReturnMissile : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SorakaWParticleMissile : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SorakaQMissile : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
}

namespace Buffs
{
    // Passive — Salvation: +70% MS while moving toward an allied champion below 40% HP within 2500 range.
    // This one only watches; what the player sees and feels is SorakaPassive, there only while she runs to someone.
    public class SorakaSalvation : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SorakaSalvation",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase soraka) return;
            bool helping = RunsToHelp(soraka);
            if (helping && !HasBuff(soraka, nameof(SorakaPassive)))
            {
                AddBuff(soraka, soraka, new SorakaPassive(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            }
            else if (!helping)
            {
                SpellBuffRemove(soraka, nameof(SorakaPassive), soraka, 0);
            }
        }

        private static bool RunsToHelp(ObjAIBase soraka)
        {
            if (IsDead(soraka) || soraka.IsPathEnded()) return false;
            Vector3 myPos = GetUnitPosition(soraka);
            Vector3 facing = soraka.Direction;
            facing.Y = 0;
            if (facing.LengthSquared() < 0.001f) return false;
            facing = Vector3.Normalize(facing);

            foreach (var ally in GetUnitsInArea(soraka, myPos, 2500f,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                if (IsDead(ally) || GetHealthPercent(ally) >= 0.40f) continue;
                Vector3 toAlly = GetUnitPosition(ally) - myPos;
                toAlly.Y = 0;
                if (toAlly.LengthSquared() < 1f) continue;
                if (Vector3.Dot(facing, Vector3.Normalize(toAlly)) >= 0.7f) return true; // within 45 degrees
            }
            return false;
        }
    }

    public class SorakaPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "soraka_base_passive_speed.troy" },
            BuffName = "SorakaPassive",
            BuffTextureName = "Soraka_Passive.dds",
            NonDispellable = true,
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, 0.70f);
    }

    public class SorakaQSlow : BuffScript
    {
        private readonly float slow;

        public SorakaQSlow(float slow = 0.30f) => this.slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SorakaQSlow",
            BuffTextureName = "Soraka_Q.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, -slow);
    }

    public class SorakaEZone : BuffScript
    {
        private readonly Vector3 center;
        private readonly float radius;
        private readonly float detonateDamage;
        private readonly float rootDur;
        private EffectEmitter? greenFx;
        private EffectEmitter? redFx;
        private EffectEmitter? rune;
        private EffectEmitter? runeRed;

        public SorakaEZone(Vector3 center = default, float radius = 260f, float detonateDamage = 70f, float rootDur = 1f)
        {
            this.center = center;
            this.radius = radius;
            this.detonateDamage = detonateDamage;
            this.rootDur = rootDur;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SorakaEZone",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out greenFx, out redFx, "Soraka_base_E_Ring_Green.troy", "Soraka_Base_E_Ring_Red.troy",
                GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, center,
                default, default, center, false, false, false, false, false);
            SpellEffectCreate(out rune, out runeRed, "Soraka_Base_E_rune.troy", "Soraka_Base_E_rune_RED.troy",
                GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, center,
                default, default, center, false, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase soraka) return;
            foreach (var unit in GetUnitsInArea(soraka, center, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (IsDead(unit)) continue;
                ApplySilence(soraka, unit, 0.35f);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            greenFx?.SetToRemove();
            redFx?.SetToRemove();
            rune?.SetToRemove();
            runeRed?.SetToRemove();
            if (!expired || owner is not ObjAIBase soraka) return;
            SpellEffectCreate(out _, out _, "soraka_base_e_resolution.troy", default, GetTeamID_CS(soraka), 10, 0,
                TeamId.TEAM_UNKNOWN, default, soraka, false, default, default, center, default, default, center,
                true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(soraka, center, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (IsDead(unit)) continue;
                ApplyDamage(soraka, unit, detonateDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, soraka);
                ApplyRoot(soraka, unit, rootDur);
                SpellEffectCreate(out _, out _, "Soraka_Base_E_tar.troy", default, GetTeamID_CS(soraka), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, soraka, false, unit, default, default, unit, default, default,
                    true, false, false, false, false);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptSoraka : CharScript
    {
        public override string? BotCombatStyle => "Enchanter";
        public override int[]? BotOffenseOrder => [0, 2];       // Q -> E; exclude W/R
        public override int[]? BotSkillOrder => [1, 0, 2];      // Max W -> Q -> E
        public override float BotManaReserve => 0.30f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.45f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.SorakaSalvation(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1,
                true, false, false, false, false, false);
        }
    }
}
