// Patch 4.20 Gold Standard implementation for Nocturne.
// Numbers come from 4.20 spell data (Nocturne.ini, NocturneDuskbringer.ini,
// NocturneShroudofDarkness.ini, NocturneUnspeakableHorror.ini, NocturneParanoia.ini,
// NocturneParanoia2.ini). EffectNAmount is 1-indexed ([1..5]).
using System;
using System.Collections.Generic;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class NocturneKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public const SpellDataFlags EnemyChampions =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

        public struct TrailNode
        {
            public Vector3 Pos;
            public float ExpireAt;
        }

        public static readonly Dictionary<uint, List<TrailNode>> DuskTrails = new();

        static NocturneKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => DuskTrails.Remove(c.NetId);
        }

        public static bool IsStructureOrWard(AttackableUnit unit) =>
            ApiFunctionManager.IsStructure(unit) || ApiFunctionManager.IsWard(unit);

        public static float GetBonusAD(ObjAIBase unit) =>
            Math.Max(0f, GetTotalAttackDamage(unit) - GetBaseAttackDamage(unit));

        public static float GetUmbraHealPerTarget(ObjAIBase nocturne)
        {
            int lvl = Math.Clamp(GetLevel(nocturne), 1, 18);
            return lvl >= 13 ? 26f : (lvl >= 7 ? 18f : 10f);
        }

        public static void AddTrailNode(ObjAIBase nocturne, Vector3 pos, float duration)
        {
            if (!DuskTrails.TryGetValue(nocturne.NetId, out var list))
            {
                list = DuskTrails[nocturne.NetId] = new List<TrailNode>();
            }
            list.Add(new TrailNode { Pos = pos, ExpireAt = GetTime() + duration });
            SpellEffectCreate(out _, out _, "NocturneDuskbringer_path.troy", default, GetTeamID_CS(nocturne),
                10, 0, TeamId.TEAM_UNKNOWN, default, nocturne, false, default, default, pos, default, default, pos, true);
        }

        public static bool IsOnDuskTrail(ObjAIBase nocturne)
        {
            if (!DuskTrails.TryGetValue(nocturne.NetId, out var list) || list.Count == 0)
            {
                return false;
            }
            float now = GetTime();
            Vector3 pos = GetUnitPosition(nocturne);
            bool onTrail = false;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].ExpireAt <= now)
                {
                    list.RemoveAt(i);
                    continue;
                }
                if (DistanceBetweenPoints(pos, list[i].Pos) <= 185f)
                {
                    onTrail = true;
                }
            }
            return onTrail;
        }

        public static void StartParanoiaDash(ObjAIBase nocturne, AttackableUnit target)
        {
            var rData = nocturne.Spells.R.Data;
            int rank = Math.Clamp(nocturne.Spells.R.Level, 1, 3);
            float maxRange = rData.Effect2Amount[rank] > 0 ? rData.Effect2Amount[rank] : (1250f + 750f * rank);
            if (DistanceBetweenObjects(nocturne, target) > maxRange + 150f)
            {
                return;
            }

            float damage = rData.Effect3Amount[rank] + GetBonusAD(nocturne) * 1.2f;
            SpellBuffRemove(nocturne, nameof(Buffs.NocturneParanoia), nocturne, 0);
            AddBuff(nocturne, nocturne, new Buffs.NocturneParanoiaDash(target, damage), 1, 1, 4.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // Passive spell slot placeholder (Umbra Blades handled in CharScriptNocturne).
    public class NocturneUmbraBladesTooltip : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ExtraSpell1 — Umbra Blades Attack (clean local implementation).
    public class NocturneUmbraBladesAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || NocturneKit.IsStructureOrWard(target))
            {
                return;
            }
            float dmg = GetTotalAttackDamage(owner) * 1.2f;
            float heal = NocturneKit.GetUmbraHealPerTarget(owner);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, GetUnitPosition(owner), 360f, NocturneKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || NocturneKit.IsStructureOrWard(unit))
                {
                    continue;
                }
                ApplyDamage(owner, unit, dmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_PROC,
                    1, 0, 0, false, true, owner);
                IncHealth(owner, heal, owner);
                SpellEffectCreate(out _, out _, "NocturneUmbraBlades_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true);
            }
        }
    }

    // Q — Duskbringer: Line missile dealing physical damage and leaving a 5s Dusk Trail (also on hit enemy champions).
    public class NocturneDuskbringer : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Range: 1200f, Radius: 60f, Speed: 1600f, Delay: 0.25f);
        private Vector3 lastTrailPos;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            // The data flags carry AlwaysSelf, which left the bolt unable to hit anyone but Nocturne.
            OverrideFlags = NocturneKit.Enemies,
        };

        public override void SelfExecute()
        {
            lastTrailPos = GetUnitPosition(owner);
            NocturneKit.AddTrailNode(owner, lastTrailPos, 5f);
        }

        public override void OnMissileUpdate(SpellMissile missile)
        {
            Vector3 cur = missile.Position3D;
            if (DistanceBetweenPoints(cur, lastTrailPos) >= 110f)
            {
                lastTrailPos = cur;
                NocturneKit.AddTrailNode(owner, cur, 5f);
            }
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || NocturneKit.IsStructureOrWard(target))
            {
                return;
            }
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect2Amount[rank] + NocturneKit.GetBonusAD(owner) * data.Coefficient;
            float trailDur = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 5f;

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, owner);
            SpellEffectCreate(out _, out _, "NocturneDuskbringer_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true);

            if (target is Champion)
            {
                AddBuff(owner, target, new Buffs.NocturneDuskbringerTrail(), 1, 1, trailDur,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }
    }

    // W — Shroud of Darkness: Passive AS in CharScriptNocturne; Active 1.5s spell shield that doubles passive AS for 5s on block.
    public class NocturneShroudofDarkness : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (HasBuff(owner, nameof(Buffs.NocturneShroudofDarkness))) return false;
            if (target == owner) return true;
            if (target is not Champion c) return false;
            for (int slot = 0; slot < 4; slot++)
            {
                if (c.Spells[slot]?.State is SpellState.CASTING or SpellState.CHANNELING) return true;
            }
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            return Vector2.Distance(owner.Position, c.Position) <= 450f && myHp < 0.70f;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            AddBuff(owner, owner, new Buffs.NocturneShroudofDarkness(), 1, 1, 1.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.SPELL_SHIELD, 0, true, false, false);
        }
    }

    // E — Unspeakable Horror: 2s tether dealing magic damage; fears target if tether holds full duration.
    public class NocturneUnspeakableHorror : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float totalDamage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float fearDur = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 1f;
            float tetherDur = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 2f;

            AddBuff(owner, target, new Buffs.NocturneUnspeakableHorror(totalDamage / 4f, fearDur), 1, 1, tetherDur,
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
        }
    }

    // R1 — Paranoia: Nearsights all enemy champions for 4s and unlocks recast dash (NocturneParanoia2).
    public class NocturneParanoia : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose;

        internal static bool IsSafeDive(ObjAIBase nocturne, Champion c, int rLevel)
        {
            int rank = Math.Clamp(rLevel, 1, 3);
            var rData = nocturne.Spells.R.Data;
            float maxRange = rData.Effect2Amount[rank] > 0 ? rData.Effect2Amount[rank] : (1250f + 750f * rank);
            if (Vector2.Distance(nocturne.Position, c.Position) > maxRange) return false;

            float myHp = nocturne.Stats.HealthPoints.Total > 0 ? nocturne.Stats.CurrentHealth / nocturne.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.40f) return false;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;

            int nearbyAlliesOfTarget = 0;
            foreach (var u in GetUnitsInArea(nocturne, c.Position3D, 700f, NocturneKit.EnemyChampions, default, true))
            {
                if (u != c && !u.Stats.IsDead) nearbyAlliesOfTarget++;
            }
            if (nearbyAlliesOfTarget >= 2 && targetHp > 0.35f) return false;

            foreach (var obj in GetUnitsInArea(nocturne, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.65f || targetHp > 0.35f) return false;
                }
            }
            return true;
        }

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            return IsSafeDive(owner, c, level) ? null : false;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float cooldown = data.Cooldown[rank] * (1f + GetPercentCooldownMod(owner));

            foreach (AttackableUnit unit in GetUnitsInArea(owner, GetUnitPosition(owner), 25000f, NocturneKit.EnemyChampions, default, true))
            {
                if (!unit.Stats.IsDead)
                {
                    AddBuff(owner, unit, new Buffs.NocturneParanoiaTarget(), 1, 1, 4f,
                        BuffAddType.REPLACE_EXISTING, BuffType.NEAR_SIGHT, 0, true, false, false);
                }
            }

            AddBuff(owner, owner, new Buffs.NocturneParanoia(cooldown), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.NocturneParanoiaParticle(), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // ExtraSpell2 — Paranoia recast dash (slot 3 swapped here while Paranoia is active).
    public class NocturneParanoia2 : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose;
        public override bool BotUsesRecast => false;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c || c.Stats.IsDead) return false;
            return NocturneParanoia.IsSafeDive(owner, c, owner.Spells.R.Level);
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            // The strike lands, and breaks the shield, when the dash arrives.
            DoesntBreakShields = true,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target is Champion && !target.Stats.IsDead)
            {
                NocturneKit.StartParanoiaDash(owner, target);
            }
        }
    }

    // Legacy alias if NocturneParanoiaDash is ever referenced as a spell.
    public class NocturneParanoiaDash : NocturneParanoia2
    {
    }
}

namespace Buffs
{
    public class NocturneUmbraBlades : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "NocturnePassiveReady.troy" },
            BuffName = "NocturneUmbraBlades",
            BuffTextureName = "Nocturne_UmbraBlades.dds",
            NonDispellable = true,
        };
    }

    public class NocturneDuskbringerTrail : BuffScript
    {
        private Vector3 lastPos;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NocturneDuskbringerTrail",
            BuffTextureName = "Nocturne_Duskbringer.dds",
        };

        public override void OnActivate()
        {
            lastPos = GetUnitPosition(owner);
            if (attacker != null)
            {
                Spells.NocturneKit.AddTrailNode(attacker, lastPos, 5f);
            }
        }

        public override void OnUpdateActions()
        {
            if (attacker == null || owner.Stats.IsDead)
            {
                return;
            }
            Vector3 cur = GetUnitPosition(owner);
            if (DistanceBetweenPoints(cur, lastPos) >= 95f)
            {
                lastPos = cur;
                Spells.NocturneKit.AddTrailNode(attacker, cur, 5f);
            }
        }
    }

    public class NocturneDuskbringerHaste : BuffScript
    {
        private readonly float msBonus;
        private readonly float adBonus;

        public NocturneDuskbringerHaste(float msBonus = 0.15f, float adBonus = 15f)
        {
            this.msBonus = msBonus;
            this.adBonus = adBonus;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "NocturneDuskbringer_buf.troy" },
            BuffName = "NocturneDuskbringerHaste",
            BuffTextureName = "Nocturne_Duskbringer.dds",
        };

        public override void OnActivate() => SetGhosted(owner, true);

        public override void OnUpdateStats()
        {
            SetGhosted(owner, true);
            IncPercentMovementSpeedMod(owner, msBonus);
            IncFlatPhysicalDamageMod(owner, adBonus);
        }

        public override void OnDeactivate(bool expired) => SetGhosted(owner, false);
    }

    public class NocturneShroudofDarkness : BuffScript
    {
        private bool willRemove;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Nocturne_Cyber_ShroudofDarkness_Shield_cas.troy" },
            BuffName = "NocturneShroudofDarkness",
            BuffTextureName = "Nocturne_ShroudofDarkness.dds",
        };

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            if (willRemove)
            {
                return owner.Team == attacker.Team;
            }
            if (duration == 37037)
            {
                willRemove = true;
                return false;
            }
            return true;
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            // As Sivir's Spell Shield: attacks go through; the attack damage of a spell (Parrrley) does not.
            if (willRemove && (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || Spell.Landing != null))
            {
                damageAmount = 0f;
            }
        }

        public override void OnBeingSpellHit(ObjAIBase attacker, Spell spell, SpellScriptMetadata spellVars)
        {
            SetTriggerUnit(attacker);
            ObjAIBase shieldOwner = GetBuffCasterUnit();
            if (shieldOwner == null || shieldOwner.Team == attacker.Team)
            {
                return;
            }
            if (GetIsAttackOverride(spell) || spellVars.DoesntBreakShields)
            {
                return;
            }
            willRemove = true;
        }

        // Every tick (not with the slower stat update), so the shield is gone right after the blocked spell.
        public override void OnUpdateActions()
        {
            if (willRemove)
            {
                var noc = (ObjAIBase)owner;
                SpellEffectCreate(out _, out _, "nocturne_shroudofDarkness_shield.troy", default, GetTeamID_CS(noc), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, noc, false, noc, default, default, noc, default, default, true);
                int rank = Math.Clamp(noc.Spells.W.Level, 1, 5);
                float bonusAs = noc.Spells.W.Data.Effect1Amount[rank] / 100f;
                AddBuff(noc, noc, new NocturneShroudofDarknessBuff(bonusAs), 1, 1, 5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class NocturneShroudofDarknessBuff : BuffScript
    {
        private readonly float bonusAs;

        public NocturneShroudofDarknessBuff(float bonusAs = 0.2f) => this.bonusAs = bonusAs;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NocturneShroudofDarknessBuff",
            BuffTextureName = "Nocturne_ShroudofDarkness.dds",
        };

        public override void OnUpdateStats() => IncPercentAttackSpeedMod(owner, bonusAs);
    }

    public class NocturneUnspeakableHorror : BuffScript
    {
        private readonly float tickDamage;
        private readonly float fearDuration;
        private float lastTick;
        private float leash;
        private bool broken;
        // Everything the tether shows: a beam from each hand, and the marks on the victim.
        private readonly List<EffectEmitter> effects = new();

        public NocturneUnspeakableHorror(float tickDamage = 12.5f, float fearDuration = 1f)
        {
            this.tickDamage = tickDamage;
            this.fearDuration = fearDuration;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NocturneUnspeakableHorror",
            BuffTextureName = "Nocturne_UnspeakableHorror.dds",
        };

        public override void OnActivate()
        {
            lastTick = GetTime();
            // 465 range leash, or a little past where the tether was taken when cast from the edge of its range.
            leash = Math.Max(465f, DistanceBetweenObjects(attacker, owner) + 40f);
            Show("NocturneUnspeakableHorror_beam.troy", attacker, "L_hand", "spine");
            Show("NocturneUnspeakableHorror_beam.troy", attacker, "R_hand", "spine");
            Show("NocturneUnspeakableHorror_tar.troy", owner, "head", "");
            Show("NocturneUnspeakableHorror_counter.troy", owner, "", "");
            ApplyDamage(attacker, owner, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PERIODIC,
                1, 0, 0, false, false, attacker);
        }

        private void Show(string effect, AttackableUnit from, string fromBone, string toBone)
        {
            SpellEffectCreate(out var shown, out _, effect, default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, from, fromBone, default, owner, toBone, default, false);
            effects.Add(shown);
        }

        public override void OnUpdateActions()
        {
            if (attacker == null || attacker.Stats.IsDead || owner.Stats.IsDead || DistanceBetweenObjects(attacker, owner) > leash)
            {
                broken = true;
                SpellEffectCreate(out _, out _, "NocturneUnspeakableHorror_break.troy", default, GetTeamID_CS(owner),
                    10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);
                SpellBuffRemoveCurrent(owner);
                return;
            }
            if (GetTime() - lastTick >= 0.5f)
            {
                lastTick = GetTime();
                ApplyDamage(attacker, owner, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PERIODIC,
                    1, 0, 0, false, false, attacker);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            effects.ForEach(SpellEffectRemove);
            if (expired && !broken && attacker != null && !attacker.Stats.IsDead && !owner.Stats.IsDead)
            {
                BreakSpellShields(owner);
                AddBuff(attacker, owner, new NocturneUnspeakableHorrorFear(), 1, 1, fearDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.FEAR, 0, true, false, false);
            }
        }
    }

    public class NocturneUnspeakableHorrorFear : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "NocturneUnspeakableHorror_fear.troy", "Global_Fear.troy" },
            AutoBuffActivateAttachBoneName = new[] { "root", "head" },
            BuffName = "NocturneUnspeakableHorrorFear",
            BuffTextureName = "Nocturne_UnspeakableHorror.dds",
            PopupMessage = new[] { "game_floatingtext_Feared" },
        };

        public override void OnActivate()
        {
            SetFeared(owner, true);
            ApplyAssistMarker(attacker, owner, 10f);
        }

        public override void OnUpdateStats()
        {
            SetFeared(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            SetFeared(owner, false);
        }
    }

    public class NocturneParanoiaTarget : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NocturneParanoiaTarget",
            BuffTextureName = "Nocturne_Paranoia.dds",
        };

        public override void OnActivate() => SetNearSight(owner, true);
        public override void OnUpdateStats() => SetNearSight(owner, true);
        public override void OnDeactivate(bool expired) => SetNearSight(owner, false);
    }

    /// <summary>
    /// What everybody sees and hears of Paranoia for its 4 seconds, also after the dash: the dark screen, the
    /// sounds of each side, and for Nocturne the blades over the enemies in reach.
    /// </summary>
    public class NocturneParanoiaParticle : BuffScript
    {
        private readonly List<EffectEmitter> loops = new();
        private readonly Dictionary<Champion, EffectEmitter> blades = new();

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            TeamId team = GetTeamID_CS(owner);
            string side = team == TeamId.TEAM_ORDER ? "Order" : "Chaos";
            FadeInColorFadeEffect(0, 0, 75, 1, 0.3f, team);
            FadeInColorFadeEffect(75, 0, 0, 1, 0.3f, GetEnemyTeam(team));
            foreach (Champion champion in GetChampions(TeamId.TEAM_UNKNOWN, default, true))
            {
                string who = GetTeamID_CS(champion) == team ? "Friend" : "Foe";
                Hear(champion, $"NocturneParanoiaStart{side}{who}.troy");
                loops.Add(Hear(champion, $"NocturneParanoia{who}.troy"));
            }
            ShowBlades();
        }

        /// <summary>A sound only this champion's player hears.</summary>
        private EffectEmitter Hear(Champion champion, string effect)
        {
            SpellEffectCreate(out var sound, out _, effect, default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, champion, true, champion, "root", default, champion, default, default, false, default, default, false);
            return sound;
        }

        private void ShowBlades()
        {
            var r = ((ObjAIBase)owner).Spells.R;
            float reach = r.Data.Effect2Amount[Math.Clamp(r.Level, 1, 3)];
            foreach (Champion enemy in GetChampions(GetEnemyTeam(GetTeamID_CS(owner)), default, true))
            {
                bool inReach = !enemy.Stats.IsDead && DistanceBetweenObjects(owner, enemy) <= reach;
                if (inReach && !blades.ContainsKey(enemy))
                {
                    SpellEffectCreate(out var blade, out _, "NocturneParanoiaTargeting.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                        TeamId.TEAM_UNKNOWN, default, owner, true, enemy, default, default, enemy, default, default,
                        false, default, default, false);
                    blades[enemy] = blade;
                }
                else if (!inReach && blades.Remove(enemy, out var blade))
                {
                    SpellEffectRemove(blade);
                }
            }
        }

        public override void OnUpdateActions() => ShowBlades();

        public override void OnDeactivate(bool expired)
        {
            FadeOutColorFadeEffect(1, TeamId.TEAM_UNKNOWN);
            loops.ForEach(SpellEffectRemove);
            foreach (var blade in blades.Values)
            {
                SpellEffectRemove(blade);
            }
            // Another Nocturne may still hold the dark.
            foreach (Champion other in GetChampions(TeamId.TEAM_UNKNOWN, nameof(NocturneParanoiaParticle), true))
            {
                if (other != owner)
                {
                    FadeInColorFadeEffect(75, 0, 0, 1, 0.3f, GetEnemyTeam(GetTeamID_CS(other)));
                }
            }
        }
    }

    public class NocturneParanoia : BuffScript
    {
        private readonly float cooldown;
        private float startTime;

        public NocturneParanoia(float cooldown = 180f) => this.cooldown = cooldown;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NocturneParanoia",
            BuffTextureName = "Nocturne_Paranoia.dds",
        };

        public override void OnActivate()
        {
            startTime = GetTime();
            SetSpell((ObjAIBase)owner, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.NocturneParanoia2));
            SetSlotSpellCooldownTimeVer2(0.1f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, (ObjAIBase)owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            var noc = (ObjAIBase)owner;
            float elapsed = GetTime() - startTime;
            float rem = Math.Max(1f, cooldown - elapsed);
            SetSpell(noc, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.NocturneParanoia));
            SetSlotSpellCooldownTimeVer2(rem, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, noc, false);
        }
    }

    // Paranoia unstoppable tracking dash to target champion.
    public class NocturneParanoiaDash : BuffScript
    {
        private readonly AttackableUnit victim;
        private readonly float damage;
        private bool impacted;
        private float lastStep;

        public NocturneParanoiaDash(AttackableUnit victim = null, float damage = 150f)
        {
            this.victim = victim;
            this.damage = damage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "NocturneParanoiaDash_trail.troy" },
            BuffName = "NocturneParanoiaDash",
            BuffTextureName = "Nocturne_Paranoia.dds",
            NonDispellable = true,
        };

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            return type is not (BuffType.KNOCKUP or BuffType.KNOCKBACK or BuffType.FLEE or BuffType.POLYMORPH or BuffType.SNARE or BuffType.CHARM or BuffType.SLOW or BuffType.FEAR
                or BuffType.SLEEP or BuffType.STUN or BuffType.TAUNT or BuffType.SUPPRESSION or BuffType.SILENCE);
        }

        public override void OnActivate()
        {
            lastStep = 0f;
            if (victim != null && !victim.Stats.IsDead)
            {
                ((ObjAIBase)owner).DashToLocation(GetUnitPosition(victim).ToVector2(), 1800f, 0, false, false);
            }
        }

        public override void OnUpdateActions()
        {
            if (impacted || victim == null || victim.Stats.IsDead || owner.Stats.IsDead)
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            float dist = DistanceBetweenObjects(owner, victim);
            // A target that recalls or teleports out of Paranoia's reach ends the flight.
            var rSpell = ((ObjAIBase)owner).Spells.R;
            if (dist > rSpell.Data.Effect2Amount[Math.Clamp(rSpell.Level, 1, 3)] + 1000f)
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            if (dist <= 150f)
            {
                impacted = true;
                var noc = (ObjAIBase)owner;
                BreakSpellShields(victim);
                ApplyDamage(noc, victim, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                    1, 0, 0, false, false, noc);
                SpellEffectCreate(out _, out _, "NocturneParanoiaDash_tar.troy", default, GetTeamID_CS(noc), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, noc, false, victim, default, default, victim, default, default, true);
                SpellBuffRemoveCurrent(owner);
                return;
            }
            if (GetTime() - lastStep >= 0.1f)
            {
                lastStep = GetTime();
                ((ObjAIBase)owner).DashToLocation(GetUnitPosition(victim).ToVector2(), 1800f, 0, false, false);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptNocturne : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [3, 0, 2];    // R -> Q -> E; exclude W
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.15f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.32f;

        private float umbraReadyAt;
        private float lastTrailCheck;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            umbraReadyAt = 0f;
            AddBuff(owner, owner, new Buffs.NocturneUmbraBlades(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public override void OnUpdateStats()
        {
            // W — Shroud of Darkness passive Attack Speed (20/25/30/35/40%).
            if (owner.Spells.W.Level > 0)
            {
                int rank = Math.Clamp(owner.Spells.W.Level, 1, 5);
                IncPercentAttackSpeedMod(owner, owner.Spells.W.Data.Effect1Amount[rank] / 100f);
            }
        }

        public override void OnUpdateActions()
        {
            if (owner.Stats.IsDead)
            {
                return;
            }
            float now = GetTime();
            if (now >= umbraReadyAt && GetBuffCountFromCaster(owner, owner, nameof(Buffs.NocturneUmbraBlades)) == 0)
            {
                AddBuff(owner, owner, new Buffs.NocturneUmbraBlades(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }

            if (now - lastTrailCheck >= 0.2f)
            {
                lastTrailCheck = now;
                if (owner.Spells.Q.Level > 0 && Spells.NocturneKit.IsOnDuskTrail(owner))
                {
                    int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
                    var qData = owner.Spells.Q.Data;
                    float ms = qData.Effect1Amount[rank] / 100f;
                    float ad = qData.Effect4Amount[rank];
                    AddBuff(owner, owner, new Buffs.NocturneDuskbringerHaste(ms, ad), 1, 1, 0.5f,
                        BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
                }
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                return;
            }
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }

            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.NocturneUmbraBlades)) > 0 && !Spells.NocturneKit.IsStructureOrWard(target))
            {
                SpellBuffRemove(owner, nameof(Buffs.NocturneUmbraBlades), owner, 0);
                umbraReadyAt = GetTime() + 10f;

                damageAmount *= 1.2f;
                float heal = Spells.NocturneKit.GetUmbraHealPerTarget(owner);
                IncHealth(owner, heal, owner);

                float cleaveDmg = GetTotalAttackDamage(owner) * 1.2f;
                foreach (AttackableUnit unit in GetUnitsInArea(owner, GetUnitPosition(owner), 360f, Spells.NocturneKit.Enemies, default, true))
                {
                    if (unit == target || unit.Stats.IsDead || Spells.NocturneKit.IsStructureOrWard(unit))
                    {
                        continue;
                    }
                    ApplyDamage(owner, unit, cleaveDmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_PROC,
                        1, 0, 0, false, true, owner);
                    IncHealth(owner, heal, owner);
                    SpellEffectCreate(out _, out _, "NocturneUmbraBlades_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true);
                }
            }
            else
            {
                // Basic attacks reduce Umbra Blades cooldown by 1 second.
                umbraReadyAt = Math.Max(GetTime(), umbraReadyAt - 1f);
            }
        }
    }
}
