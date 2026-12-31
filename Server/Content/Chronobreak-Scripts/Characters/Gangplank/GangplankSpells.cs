// Patch 4.20 Gold Standard — Gangplank
// Verified against Gangplank.ini, Parley.ini, RemoveScurvy.ini, RaiseMorale.ini, CannonBarrage.ini, and 4.20 tooltips.
using System;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Q — Parrrley (physical dmg applying on-hit/crit + bonus gold & 50% mana refund on kill)
    public class Parley : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        // Bonus gold plundered over the game, shown in the tooltip.
        private float plundered;

        public void Plunder(float gold)
        {
            plundered += gold;
            SetSpellToolTipVar(plundered, 2, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            var data = spell.Data;
            int rank = Math.Clamp(level, 1, 5);

            float critChance = GetFlatCritChanceMod(attacker);
            // A blinded or dodged shot stays a miss.
            bool landed = hitResult is not (HitResult.HIT_Miss or HitResult.HIT_Dodge);
            bool isCrit = landed && RandomChance() < critChance;
            if (landed) hitResult = isCrit ? HitResult.HIT_Critical : HitResult.HIT_Normal;

            BreakSpellShields(target);

            float goldGain = data.Effect2Amount[rank];
            float manaRefund = data.ManaCost[rank] * 0.5f;
            AddBuff(attacker, target, new Buffs.Parley(this, goldGain, manaRefund), 1, 1, 0.05f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            float damage = data.Effect1Amount[rank] + GetTotalAttackDamage(owner);
            if (isCrit)
            {
                // The full critical multiplier (2, or 2.5 with Infinity Edge).
                damage *= GetFlatCritDamageMod(attacker);
            }

            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, true, attacker);
            SpellEffectCreate(out _, out _, "pirate_parley_tar.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    // W — Remove Scurvy (cleanse all CC + heal)
    public class RemoveScurvy : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            SpellBuffRemoveType(owner, BuffType.STUN);
            SpellBuffRemoveType(owner, BuffType.CHARM);
            SpellBuffRemoveType(owner, BuffType.FEAR);
            SpellBuffRemoveType(owner, BuffType.FLEE);
            SpellBuffRemoveType(owner, BuffType.SLEEP);
            SpellBuffRemoveType(owner, BuffType.SNARE);
            SpellBuffRemoveType(owner, BuffType.SLOW);
            SpellBuffRemoveType(owner, BuffType.TAUNT);
            SpellBuffRemoveType(owner, BuffType.POLYMORPH);
            SpellBuffRemoveType(owner, BuffType.SILENCE);
            SpellBuffRemoveType(owner, BuffType.SUPPRESSION);
            SpellBuffRemoveType(owner, BuffType.BLIND);

            var data = spell.Data;
            int rank = Math.Clamp(level, 1, 5);
            float healAmount = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            IncHealth(owner, healAmount, owner);

            SpellEffectCreate(out _, out _, "pirate_removeScurvy_heal.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            SpellEffectCreate(out _, out _, "pirate_removeScurvy_citrus.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }
    }

    // E — Raise Morale (passive AD/MS; active doubles for self & grants half to nearby allies for 7s)
    public class RaiseMorale : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            var data = spell.Data;
            int rank = Math.Clamp(level, 1, 5);
            float selfAd = data.Effect3Amount[rank];
            float selfMs = data.Effect4Amount[rank] / 100f;
            float radius = data.CastRadius[0] > 0f ? data.CastRadius[0] : 1300f;

            SpellBuffRemove(owner, nameof(Buffs.RaiseMorale), owner, 0);
            AddBuff(owner, owner, new Buffs.RaiseMoraleTeamBuff(selfMs, selfAd), 1, 1, 7f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SpellEffectCreate(out _, out _, "pirate_raiseMorale_cas.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            float allyAd = selfAd * 0.5f;
            float allyMs = selfMs * 0.5f;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, radius,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                AddBuff(owner, unit, new Buffs.RaiseMoraleTeamBuff(allyMs, allyAd), 1, 1, 7f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                SpellEffectCreate(out _, out _, "pirate_raiseMorale_tar.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }
        }
    }

    // R — Cannon Barrage (global 7s AoE magic waves + 25% slow)
    public class CannonBarrage : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 0.5f);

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
            var data = spell.Data;
            int rank = Math.Clamp(level, 1, 3);
            float waveDamage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slowMod = -data.Effect2Amount[rank] / 100f;
            float duration = data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 7f;
            float radius = data.CastRadius[0] > 0f ? data.CastRadius[0] : 525f;

            TeamId teamOfOwner = GetTeamID_CS(owner);
            Vector3 castPosition = GetSpellTargetPos(spell);

            Minion zone = SpawnMinion("HiddenMinion", "TestCube", "idle.lua", castPosition, teamOfOwner, false, true, true, true, true, true, 0, false, true);
            AddBuff(owner, zone, new Buffs.CannonBarrage(castPosition, waveDamage, slowMod, radius, rank), 1, 1, duration, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }
    }

    // ExtraSpell1 — Cannon Barrage visual cannonball drop
    public class CannonBarrageBall : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            TeamId teamOfOwner = GetTeamID_CS(owner);
            Vector3 targetPos = GetSpellTargetPos(spell);
            Minion marker = SpawnMinion("HiddenMinion", "TestCube", "idle.lua", targetPos, teamOfOwner, false, true, false, true, true, true, 0, false, true);
            // The client only draws the cannonball when its effect is sent as Gangplank's, not as the marker's:
            // the buff's source decides that, and the ball is cast by the marker zone.
            var gangplank = owner.GetBuffWithName(nameof(Buffs.CannonBarrage))?.SourceUnit ?? attacker;
            AddBuff(gangplank, marker, new Buffs.CannonBarrageBall(), 1, 1, 0.5f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // ExtraSpell2 — Passive helper spell slot
    public class ScurvyStrike : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };
    }
}

namespace Buffs
{
    // Passive — Grog Soaked Blade (AA & Parrrley apply 3-stack poison DoT + 7% slow/stack for 3s)
    public class Scurvy : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Scurvy",
            BuffTextureName = "Pirate_GrogSoakedBlade.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private float lastTimeExecuted;

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(2f, ref lastTimeExecuted, true))
            {
                SetBuffToolTipVar(1, 3 + GetLevel(owner));
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (hitResult != HitResult.HIT_Dodge && hitResult != HitResult.HIT_Miss
                && target is ObjAIBase && !ApiFunctionManager.IsStructure(target) && !ApiFunctionManager.IsWard(target))
            {
                var ai = (ObjAIBase)owner;
                float dotPerStack = 3f + GetLevel(owner);
                AddBuff(ai, target, new Buffs.ScurvyStrikeParticle(), 3, 1, 3f, BuffAddType.STACKS_AND_RENEWS, BuffType.POISON, 0, true, false, false);
                AddBuff(ai, target, new Buffs.ScurvyStrike(dotPerStack, -0.07f), 1, 1, 3f, BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }
    }

    public class ScurvyStrikeParticle : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "ScurvyStrike",
            BuffTextureName = "Pirate_GrogSoakedBlade.dds",
        };
    }

    public class ScurvyStrike : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ScurvyStrike",
            IsDeathRecapSource = true,
        };

        private readonly float dotDamage;
        private readonly float slowPerStack;
        private float lastTimeExecuted;

        public ScurvyStrike(float dotDamage = 4f, float slowPerStack = -0.07f)
        {
            this.dotDamage = dotDamage;
            this.slowPerStack = slowPerStack;
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1f, ref lastTimeExecuted, true))
            {
                int stacks = GetBuffCountFromCaster(owner, attacker, nameof(Buffs.ScurvyStrikeParticle));
                if (stacks > 0)
                {
                    ApplyDamage(attacker, owner, dotDamage * stacks, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PERIODIC, 1, 0, 0, false, false, attacker);
                }
            }
        }

        public override void OnUpdateStats()
        {
            int stacks = GetBuffCountFromCaster(owner, attacker, nameof(Buffs.ScurvyStrikeParticle));
            if (stacks > 0)
            {
                IncPercentMultiplicativeMovementSpeedMod(owner, slowPerStack * stacks);
            }
        }
    }

    public class Parley : BuffScript
    {
        private readonly Spells.Parley parley;
        private readonly float goldGain;
        private readonly float manaRefund;

        public Parley(Spells.Parley parley = null, float goldGain = 4f, float manaRefund = 25f)
        {
            this.parley = parley;
            this.goldGain = goldGain;
            this.manaRefund = manaRefund;
        }

        public override void OnUpdateActions()
        {
            SpellBuffRemoveCurrent(owner);
        }

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie)
        {
            ObjAIBase caster = GetBuffCasterUnit();
            if (caster != null && !IsDead(caster) && attacker == caster)
            {
                IncGold(caster, goldGain);
                parley?.Plunder(goldGain);
                IncPAR(caster, manaRefund, PrimaryAbilityResourceType.MANA);
            }
        }
    }

    public class RaiseMorale : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RaiseMorale",
            BuffTextureName = "Pirate_RaiseMorale.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            var ai = (ObjAIBase)owner;
            int rank = GetSlotSpellLevel(ai, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank >= 1)
            {
                var data = ai.Spells.E.Data;
                int clamped = Math.Clamp(rank, 1, 5);
                IncFlatPhysicalDamageMod(owner, data.Effect1Amount[clamped]);
                IncPercentMovementSpeedMod(owner, data.Effect2Amount[clamped] / 100f);
            }
        }
    }

    public class RaiseMoraleTeamBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "L_Hand", "R_Hand" },
            AutoBuffActivateEffect = new[] { "pirate_attack_buf_01.troy", "pirate_attack_buf_01.troy" },
            BuffName = "RaiseMoraleTeamBuff",
            BuffTextureName = "Pirate_RaiseMorale.dds",
        };

        private readonly float moveSpeedMod;
        private readonly float attackDmgMod;

        public RaiseMoraleTeamBuff(float moveSpeedMod = 0.08f, float attackDmgMod = 12f)
        {
            this.moveSpeedMod = moveSpeedMod;
            this.attackDmgMod = attackDmgMod;
        }

        public override void OnActivate()
        {
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, moveSpeedMod);
            IncFlatPhysicalDamageMod(owner, attackDmgMod);
        }

        public override void OnDeactivate(bool expired)
        {
            if (attacker == owner)
            {
                AddBuff(attacker, attacker, new Buffs.RaiseMorale(), 1, 1, 25000f, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    public class CannonBarrage : BuffScript
    {
        private readonly Vector3 castPosition;
        private readonly float waveDamage;
        private readonly float slowMod;
        private readonly float radius;
        private readonly int spellRank;
        private EffectEmitter allyIndicator;
        private EffectEmitter enemyIndicator;
        private Region visionBubble;
        private float lastWaveTime;
        private float lastBallTime;
        // Units already struck: a spell shield stops the first wave that hits its owner, not the whole barrage.
        private readonly System.Collections.Generic.HashSet<AttackableUnit> struck = new();

        public CannonBarrage(Vector3 castPosition = default, float waveDamage = 75f, float slowMod = -0.25f, float radius = 525f, int spellRank = 1)
        {
            this.castPosition = castPosition;
            this.waveDamage = waveDamage;
            this.slowMod = slowMod;
            this.radius = radius;
            this.spellRank = spellRank;
        }

        public override void OnActivate()
        {
            TeamId teamOfOwner = GetTeamID_CS(attacker);
            SpellEffectCreate(out allyIndicator, out enemyIndicator, "pirate_cannonBarrage_aoe_indicator_green.troy", "pirate_cannonBarrage_aoe_indicator_red.troy", teamOfOwner, 500, 0, TeamId.TEAM_UNKNOWN, default, default, false, default, default, castPosition, owner, default, default, false, false, false, false, false);
            visionBubble = AddPosPerceptionBubble(teamOfOwner, radius + 125f, castPosition, 7f, default, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (allyIndicator != null) SpellEffectRemove(allyIndicator);
            if (enemyIndicator != null) SpellEffectRemove(enemyIndicator);
            if (visionBubble != null) RemovePerceptionBubble(visionBubble);
            SetInvulnerable(owner, false);
            ApplyDamage((ObjAIBase)owner, owner, 5000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, attacker);
        }

        public override void OnUpdateActions()
        {
            ObjAIBase gp = GetBuffCasterUnit();
            if (gp == null)
            {
                return;
            }

            if (ExecutePeriodically(0.35f, ref lastBallTime, true))
            {
                Vector3 dropPos = GetRandomPointInAreaPosition(castPosition, radius - 45f, 50f);
                var zoneAi = (ObjAIBase)owner;
                SetSpell(zoneAi, 0, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.CannonBarrageBall));
                SpellCast(zoneAi, default, dropPos, dropPos, 0, SpellSlotType.ExtraSlots, spellRank, true, true, false, false, false, false);
            }

            if (ExecutePeriodically(1f, ref lastWaveTime, true))
            {
                foreach (AttackableUnit unit in GetUnitsInArea(gp, castPosition, radius,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
                {
                    if (ApiFunctionManager.IsWard(unit))
                    {
                        continue;
                    }
                    if (struck.Add(unit)) BreakSpellShields(unit);
                    ApplyDamage(gp, unit, waveDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, gp);
                    AddBuff(gp, unit, new Buffs.CannonBarrageSlow(slowMod), 1, 1, 1.25f, BuffAddType.RENEW_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }
    }

    public class CannonBarrageBall : BuffScript
    {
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
            IncPercentBubbleRadiusMod(owner, -0.9f);

            Vector3 pos = GetUnitPosition(owner);
            TeamId teamID = GetTeamID_CS(owner);
            SpellEffectCreate(out _, out _, "pirate_cannonBarrage_point.troy", default, teamID, 225, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos, owner, default, default, true, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            Vector3 pos = GetUnitPosition(owner);
            TeamId teamID = GetTeamID_CS(owner);
            SpellEffectCreate(out _, out _, "pirate_cannonBarrage_tar.troy", default, teamID, 225, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos, owner, default, default, true, false, false, false, false);
            SetTargetable(owner, true);
            ApplyDamage((ObjAIBase)owner, owner, 1000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, attacker);
        }

        public override void OnUpdateStats()
        {
            IncPercentBubbleRadiusMod(owner, -0.9f);
        }
    }

    public class CannonBarrageSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "CannonBarrageSlow",
            BuffTextureName = "Pirate_CannonBarrage.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        private readonly float moveSpeedMod;

        public CannonBarrageSlow(float moveSpeedMod = -0.25f)
        {
            this.moveSpeedMod = moveSpeedMod;
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeedMod);
        }
    }
}

namespace CharScripts
{
    public class CharScriptGangplank : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [0, 2, 3];    // Q -> E -> R (W scurvy handled defensively)
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.32f;

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.Scurvy(), 1, 1, 25000f, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            if (GetSkinID(owner) == 4)
            {
                PlayAnimation("gangplank_key", 0, owner, true, false, false);
            }
        }

        public override void OnUpdateActions()
        {
            int eLevel = GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (eLevel > 0
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.RaiseMoraleTeamBuff)) == 0
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.RaiseMorale)) == 0)
            {
                AddBuff(owner, owner, new Buffs.RaiseMorale(), 1, 1, 25000f, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }

            SetSpellToolTipVar(GetTotalAttackDamage(owner), 1, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }

        public override void OnResurrect()
        {
            if (GetSkinID(owner) == 4)
            {
                PlayAnimation("gangplank_key", 0, owner, true, false, false);
            }
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
