// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Kayle). Numbers come from the 4.20 spell data:
// JudicatorReckoning.ini, JudicatorDivineBlessing.ini, JudicatorRighteousFury.ini,
// JudicatorIntervention.ini. EffectNAmount is 1-based (index 0 is EffectNLevel0Amount).
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Q — Reckoning. Missile comes from the spell data; this runs when it hits.
    public class JudicatorReckoning : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float ap = GetFlatMagicDamageMod(owner);
            // Coefficient is the AP ratio (0.6). Coefficient2 is the bonus-AD ratio (1.0).
            float damage = data.Effect1Amount[rank] + ap * data.Coefficient + bonusAd * data.Coefficient2;
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);

            float slow = -data.Effect2Amount[rank] / 100f;
            AddBuff(attacker, target, new Buffs.JudicatorReckoning(slow), 1, 1, data.Effect3Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);

            if (target is Champion)
            {
                AddBuff(attacker, target, new Buffs.JudicatorHolyFervorDebuff(), 5, 1, 5,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.SHRED, 0, true, false, false);
            }
        }
    }

    // W — Divine Blessing. Heal plus a short move-speed buff.
    public class JudicatorDivineBlessing : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;
        // Bots: it only ever lands on Kayle, whoever the generic rules picked.
        public override bool? BotWantsCast(AttackableUnit target) =>
            owner.Stats.CurrentHealth < owner.Stats.HealthPoints.Total * 0.85f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float heal = data.Effect1Amount[rank] + ap * data.Coefficient;
            // Effect2 is the percent (18-30). Coefficient2 (0.07) is extra percent per 1 AP.
            float moveSpeed = (data.Effect2Amount[rank] + ap * data.Coefficient2) / 100f;
            IncHealth(target, heal, owner);
            AddBuff(attacker, target, new Buffs.JudicatorDivineBlessing(moveSpeed), 1, 1, data.Effect3Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            if (target != owner)
            {
                ApplyAssistMarker(attacker, target, 10);
            }
        }
    }

    // E — Righteous Fury. The splash lives on the overridden attack spell.
    public class JudicatorRighteousFury : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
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
            AddBuff(attacker, owner, new Buffs.JudicatorRighteousFury(400f), 1, 1, 10,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class JudicatorRighteousFuryAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss)
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = owner.Spells.E.Data;
            float magic = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float cleave = GetTotalAttackDamage(owner) * data.Effect3Amount[rank];

            // physicalDamageRatio adds the bonus AD on top of the base AD.
            ApplyDamage(owner, target, GetBaseAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, attacker);

            if (ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            foreach (var unit in GetUnitsInArea(owner, target.Position3D, 300,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (ApiFunctionManager.IsStructure(unit) || ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                float splash = unit == target ? magic : magic + cleave;
                ApplyDamage(owner, unit, splash, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 1, false, false, attacker);
            }
        }
    }

    public class JudicatorRighteousFuryAttack2 : JudicatorRighteousFuryAttack
    {
    }

    // R — Intervention. Effect1 is the invulnerability duration (2 / 2.5 / 3).
    public class JudicatorIntervention : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        // Bots: a save for Kayle herself, so only when low with an enemy champion near.
        public override bool? BotWantsCast(AttackableUnit target) =>
            owner.Stats.CurrentHealth < owner.Stats.HealthPoints.Total * 0.35f
            && GetUnitsInArea(owner, owner.Position3D, 900, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true).Any();

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 3);
            AddBuff(attacker, target, new Buffs.JudicatorIntervention(), 1, 1, spell.Data.Effect1Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.INVULNERABILITY, 0, true, false, false);
            if (target != owner)
            {
                ApplyAssistMarker(attacker, target, 10);
            }
        }
    }
}

namespace Buffs
{
    public class JudicatorReckoning : BuffScript
    {
        private readonly float moveSpeedMod;

        public JudicatorReckoning(float moveSpeedMod = 0)
        {
            this.moveSpeedMod = moveSpeedMod;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "head" },
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "JudicatorReckoning",
            BuffTextureName = "Judicator_Reckoning.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnActivate()
        {
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeedMod);
        }
    }

    public class JudicatorDivineBlessing : BuffScript
    {
        private readonly float moveSpeedMod;

        public JudicatorDivineBlessing(float moveSpeedMod = 0)
        {
            this.moveSpeedMod = moveSpeedMod;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { null, "root" },
            AutoBuffActivateEffect = new[] { "InterventionHeal_buf.troy", "Interventionspeed_buf.troy" },
            BuffName = "JudicatorDivineBlessing",
            BuffTextureName = "Judicator_AngelicEmbrace.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, moveSpeedMod);
        }
    }

    public class JudicatorRighteousFury : BuffScript
    {
        private readonly float attackRangeIncrease;

        public JudicatorRighteousFury(float attackRangeIncrease = 400f)
        {
            this.attackRangeIncrease = attackRangeIncrease;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "weapon", "head" },
            AutoBuffActivateEffect = new[] { "Flamesword.troy", "RighteousFuryHalo_buf.troy" },
            BuffName = "JudicatorRighteousFury",
            BuffTextureName = "Judicator_RighteousFury.dds",
        };

        public override void OnActivate()
        {
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, 1, false);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, true);
            CancelAutoAttack(owner, false);
        }

        public override void OnUpdateStats()
        {
            IncFlatAttackRangeMod(owner, attackRangeIncrease);
        }
    }

    public class JudicatorIntervention : BuffScript
    {
        private EffectEmitter? self;
        private EffectEmitter? castFx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JudicatorIntervention",
            BuffTextureName = "Judicator_EyeforanEye.dds",
        };

        public override void OnActivate()
        {
            SetInvulnerable(owner, true);
            if (attacker == owner)
            {
                SpellEffectCreate(out var created, out _, "eyeforaneye_self.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "C_BUFFBONE_GLB_CENTER_LOC", default, target, "C_BUFFBONE_GLB_CENTER_LOC", default, false, default, default, false, false);
                self = created;
            }
            else
            {
                SpellEffectCreate(out var created, out _, "eyeforaneye_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "C_BUFFBONE_GLB_CENTER_LOC", default, target, "C_BUFFBONE_GLB_CENTER_LOC", default, false, default, default, false, false);
                castFx = created;
            }
        }

        public override void OnDeactivate(bool expired)
        {
            SetInvulnerable(owner, false);
            self?.SetToRemove();
            castFx?.SetToRemove();
        }

        public override void OnUpdateStats()
        {
            SetInvulnerable(owner, true);
        }
    }

    // Passive marker. Attacks apply the shred; Reckoning applies it for the spell hit.
    public class JudicatorHolyFervor : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JudicatorHolyFervor",
            BuffTextureName = "Judicator_DivineBlessing.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (target is Champion && hitResult != HitResult.HIT_Dodge && hitResult != HitResult.HIT_Miss)
            {
                AddBuff(attacker, target, new Buffs.JudicatorHolyFervorDebuff(), 5, 1, 5,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.SHRED, 0, true, false, false);
            }
        }
    }

    public class JudicatorHolyFervorDebuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JudicatorHolyFervorDebuff",
            BuffTextureName = "Judicator_DivineBlessing.dds",
        };

        public override void OnUpdateStats()
        {
            // Runs once for each stack, so this is the share of one stack.
            IncPercentArmorMod(owner, -0.03f);
            IncPercentSpellBlockMod(owner, -0.03f);
        }
    }
}

namespace CharScripts
{
    public class CharScriptKayle : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [0, 2];       // Q -> E; exclude W/R
        public override int[]? BotSkillOrder => [2, 0, 1];      // Max E -> Q -> W
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.32f;

        private static readonly int[] SelfOnlySlots = { 1, 3 };

        // W and R only ever target Kayle: the key casts at once. Checked every update so it holds from the first rank.
        public override void OnUpdateActions()
        {
            foreach (int slot in SelfOnlySlots)
            {
                if (owner.Spells[slot].Level > 0)
                {
                    SetTargetingType(slot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, TargetingType.Self, owner);
                }
            }
        }

        // A reconnecting client reloads the spell data's targeting; only a change is sent, so change it twice.
        public override void OnReconnect()
        {
            foreach (int slot in SelfOnlySlots)
            {
                owner.Spells[slot].TargetingType = TargetingType.Target;
            }
            OnUpdateActions();
        }

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.JudicatorHolyFervor(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
