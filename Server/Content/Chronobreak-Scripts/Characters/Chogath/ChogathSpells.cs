#nullable enable
// Patch 4.20 Gold Standard implementation for Cho'Gath.
// Numbers come from 4.20 spell data (Rupture, FeralScream, VorpalSpikes, Feast).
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
    internal static class ChogathKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        public static float FeastHealthPerStack(ObjAIBase chogath)
        {
            int rank = Math.Clamp(GetSlotSpellLevel(chogath, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            return chogath.Spells.R.Data.Effect3Amount[rank];
        }

        public static float FeastChampionDamage(ObjAIBase chogath)
        {
            int rank = Math.Clamp(GetSlotSpellLevel(chogath, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            var data = chogath.Spells.R.Data;
            return data.Effect2Amount[rank] + GetFlatMagicDamageMod(chogath) * data.Coefficient;
        }
    }

    // Passive slot — Carnivore lives in CharScriptChogath.
    public class Carnivore : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Rupture.
    // 0.625s delay, 80/135/190/245/305 + 1.0 AP magic dmg, 1.0s knockup, 60% slow for 1.5s.
    public class Rupture : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            return spell.Data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 0.625f);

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
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 250f;
            Vector3 targetPos = GetCastSpellTargetPos(spell);

            SpellEffectCreate(out var greenFx, out var redFx,
                "rupture_cas_01_green_team.troy", "rupture_cas_01_red_team.troy",
                GetTeamID_CS(owner), 250f, 0, TeamId.TEAM_UNKNOWN, default, default, false,
                default, default, targetPos, default, default, targetPos, false, false, false, false, false);

            CreateTimer(0.625f, () =>
            {
                if (greenFx != null) SpellEffectRemove(greenFx);
                if (redFx != null) SpellEffectRemove(redFx);

                SpellEffectCreate(out _, out _, "rupture_cas_02.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, default, false, default, default, targetPos, default, default, targetPos, true, false, false, false, false);

                foreach (AttackableUnit unit in GetUnitsInArea(owner, targetPos, radius, ChogathKit.Enemies, default, true))
                {
                    if (unit.Stats.IsDead || ChogathKit.IsBuilding(unit))
                    {
                        continue;
                    }
                    ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                    if (!unit.Stats.IsDead)
                    {
                        AddBuff(owner, unit, new Buffs.RuptureLaunch(), 1, 1, 1.0f,
                            BuffAddType.REPLACE_EXISTING, BuffType.KNOCKUP, 0, true, false, false);
                        // 1.5s slow begins after the 1.0s knockup (applied for 2.5s total so it persists 1.5s after landing).
                        AddBuff(owner, unit, new Buffs.RuptureSlow(), 1, 1, 2.5f,
                            BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                    }
                }
            }, false, false);
        }
    }

    // W — Feral Scream.
    // Cone magic damage (75/125/175/225/275 + 0.7 AP) and silence (1.5/1.75/2/2.25/2.5s).
    public class FeralScream : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            return spell.Data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            FaceDirection(owner, targetPos);
            SpellEffectCreate(out _, out _, "FeralScream_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || ChogathKit.IsBuilding(target))
            {
                return;
            }
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float silenceDuration = data.Effect2Amount[rank];

            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
            if (!target.Stats.IsDead)
            {
                ApplySilence(attacker, target, silenceDuration);
            }
        }
    }

    // E — Vorpal Spikes (Toggle).
    // Launches VorpalSpikesMissle..VorpalSpikesMissle6 on basic attacks (width scales with Feast stacks).
    public class VorpalSpikes : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            TriggersSpellCasts = false,
        };

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.VorpalSpikes)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.VorpalSpikes), owner, 0);
            }
            else
            {
                AddBuff(owner, owner, new Buffs.VorpalSpikes(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }
    }

    public abstract class VorpalSpikesMissleBase : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || ChogathKit.IsBuilding(target))
            {
                return;
            }
            var data = owner.Spells.E.Data;
            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
        }
    }

    // ExtraSpell1..6 (slots 0..5) — Vorpal Spikes missiles scaling width with Feast stacks (0..5+).
    public class VorpalSpikesMissle : VorpalSpikesMissleBase { }
    public class VorpalSpikesMissle2 : VorpalSpikesMissleBase { }
    public class VorpalSpikesMissle3 : VorpalSpikesMissleBase { }
    public class VorpalSpikesMissle4 : VorpalSpikesMissleBase { }
    public class VorpalSpikesMissle5 : VorpalSpikesMissleBase { }
    public class VorpalSpikesMissle6 : VorpalSpikesMissleBase { }

    // R — Feast.
    // 300/475/650 + 0.7 AP true dmg to Champions, 1000 + 0.7 AP true dmg to minions/monsters.
    // Up to 6 stacks (+90/120/150 HP + size), half stacks lost on death.
    // Patch 4.20: Killing a minion/monster refunds 50% of cooldown and 50% of mana cost.
    public class Feast : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_TRUE;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float baseDamage = target == null || target is Champion ? data.Effect2Amount[rank] : 1000f;
            return baseDamage + GetFlatMagicDamageMod(owner) * data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || ChogathKit.IsBuilding(target))
            {
                return;
            }
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            bool isChampion = target is Champion;
            float baseDamage = isChampion ? data.Effect2Amount[rank] : 1000f;
            float damage = baseDamage + GetFlatMagicDamageMod(owner) * data.Coefficient;

            SpellEffectCreate(out _, out _, "feast_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default, true, false, false, false, false);

            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);

            if (!target.Stats.IsDead)
            {
                return;
            }

            // Grant Feast stack (max 6) and immediately heal for the newly gained HP.
            int currentStacks = GetBuffCountFromCaster(owner, owner, nameof(Buffs.Feast));
            float hpGain = data.Effect3Amount[rank];
            if (currentStacks < 6)
            {
                AddBuff(owner, owner, new Buffs.Feast(), 6, 1, 25000f,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.AURA, 0, true, false, false);
                IncHealth(owner, hpGain, owner);
            }
            else
            {
                // At 6 stacks, killing a unit still heals Cho'Gath for the stack HP value.
                IncHealth(owner, hpGain, owner);
            }

            // Patch 4.20: 50% cooldown & 50% mana refund on minion/monster kill.
            if (!isChampion)
            {
                float manaRefund = data.ManaCost[rank] * 0.5f;
                IncPAR(owner, manaRefund, PrimaryAbilityResourceType.MANA);
                float fullCd = data.Cooldown[rank] * (1f + GetPercentCooldownMod(owner));
                SetSlotSpellCooldownTimeVer2(fullCd * 0.5f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            }
        }
    }
}

namespace Buffs
{
    public class Carnivore : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Carnivore",
            BuffTextureName = "GreenTerror_TailSpike.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class RuptureLaunch : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RuptureLaunch",
            BuffTextureName = "GreenTerror_SpikeSlam.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup" },
        };

        public override void OnActivate()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
            // A short hop timed to the knock-up: with no distance to cover the movement, and the lift, would end at once.
            Vector3 pos = GetRandomPointInAreaUnit(owner, 10, 10);
            Move(owner, pos, 10f / Buff.Duration, 30f, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 10f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            SetCanMove(owner, true);
        }
    }

    public class RuptureSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "RuptureSlow",
            BuffTextureName = "GreenTerror_SpikeSlam.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -0.6f);
        }
    }

    public class VorpalSpikes : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VorpalSpikes",
            BuffTextureName = "GreenTerror_ChitinousExoplates.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            if (owner is not ObjAIBase ai || Spells.ChogathKit.IsBuilding(target))
            {
                return;
            }
            int eRank = GetSlotSpellLevel(ai, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (eRank < 1)
            {
                return;
            }
            int feastStacks = Math.Clamp(GetBuffCountFromCaster(ai, ai, nameof(Feast)), 0, 5);
            Vector3 targetPos = GetUnitPosition(target);
            // ExtraSlots 0..5 correspond to VorpalSpikesMissle..VorpalSpikesMissle6.
            SpellCast(ai, default, targetPos, targetPos, feastStacks, SpellSlotType.ExtraSlots, eRank, true, true, false, false, false, false, default);
        }
    }

    public class Feast : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Feast",
            BuffTextureName = "GreenTerror_Feast.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase ai)
            {
                return;
            }
            // Runs once for every stack, so each adds only its own share.
            IncFlatHPPoolMod(ai, Spells.ChogathKit.FeastHealthPerStack(ai));
            IncScaleSkinCoef(0.08f, ai);
        }
    }

    public class FeastMarker : BuffScript
    {
        private EffectEmitter? fx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FeastMarker",
            BuffTextureName = "GreenTerror_Feast.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "feast_tar_indicator.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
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
}

namespace CharScripts
{
    public class CharScriptChogath : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [0, 1, 3, 2]; // Q -> W -> R -> E
        public override int[]? BotSkillOrder => [1, 0, 2];      // Max W -> Q -> E
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        private float lastMarkerCheck;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.Carnivore(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnLevelUpSpell(int slot)
        {
            // Auto-enable Vorpal Spikes toggle when first leveled.
            if (slot == 2 && GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) == 1)
            {
                if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.VorpalSpikes)) == 0)
                {
                    AddBuff(owner, owner, new Buffs.VorpalSpikes(), 1, 1, 25000f,
                        BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
                }
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            // Patch 4.20 Carnivore: 17 + 3*lvl HP (20..71) and 3.25 + 0.25*lvl Mana (3.5..7.75).
            int lvl = Math.Clamp(GetLevel(owner), 1, 18);
            float healHp = 17f + 3f * lvl;
            float healMana = 3.25f + 0.25f * lvl;
            IncHealth(owner, healHp, owner);
            IncPAR(owner, healMana, PrimaryAbilityResourceType.MANA);
        }

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie)
        {
            // Lose half of Feast stacks on death (rounded up lost: 6->3, 5->2, 4->2, 3->1, 2->1, 1->0).
            int stacks = GetBuffCountFromCaster(owner, owner, nameof(Buffs.Feast));
            if (stacks > 0)
            {
                int toRemove = (stacks + 1) / 2;
                SpellBuffRemoveStacks(owner, owner, nameof(Buffs.Feast), toRemove);
            }
        }

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.5f, ref lastMarkerCheck, false) || IsDead(owner))
            {
                return;
            }
            int rRank = GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rRank < 1)
            {
                return;
            }
            float cd = GetSlotSpellCooldownTime(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (cd > 0f)
            {
                return;
            }
            float threshold = Spells.ChogathKit.FeastChampionDamage(owner);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 1500f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (!unit.Stats.IsDead && GetHealth(unit) <= threshold)
                {
                    AddBuff(owner, unit, new Buffs.FeastMarker(), 1, 1, 0.75f,
                        BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                }
            }
        }
    }
}
