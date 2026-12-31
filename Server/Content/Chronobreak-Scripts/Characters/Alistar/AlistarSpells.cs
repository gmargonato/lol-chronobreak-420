// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Alistar).
// Numbers come from Pulverize.ini, Headbutt.ini, TriumphantRoar.ini, FerociousHowl.ini.
// TestGrounds healed allies for a third of Triumphant Roar; the tooltip heals them for half.
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    public class Pulverize : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override float BotRange => 350f;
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
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 365f;
            SpellEffectCreate(out _, out _, "Pulverize_cas.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                if (ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                AddBuff(owner, unit, new Buffs.Pulverize(), 1, 1, 1, BuffAddType.RENEW_EXISTING, BuffType.STUN, 0, true, false, false);
            }
        }
    }

    public class Headbutt : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            int rank = System.Math.Clamp(level, 1, 5);
            float wDmg = spell.Data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
            bool lethal = c.Stats.CurrentHealth <= wDmg * 0.85f;
            bool alreadyKnockedUp = GetBuffCountFromCaster(c, owner, nameof(Buffs.Pulverize)) > 0;
            int qLevel = GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            float qCd = qLevel > 0 ? GetSlotSpellCooldownTime(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) : 99f;
            float comboMana = qLevel > 0
                ? owner.Spells.Q.Data.ManaCost[System.Math.Clamp(qLevel, 1, 5)] + spell.Data.ManaCost[rank]
                : float.MaxValue;
            bool qReady = qLevel > 0 && qCd <= 0.25f && owner.Stats.CurrentMana >= comboMana;

            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            if (targetHp < 0.45f && !lethal && !qReady && !alreadyKnockedUp)
            {
                return false;
            }

            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            bool ulted = GetBuffCountFromCaster(owner, owner, nameof(Buffs.FerociousHowl)) > 0;
            if (!lethal && !ulted)
            {
                foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
                {
                    if (obj is BaseTurret t && !t.Stats.IsDead
                        && System.Numerics.Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                    {
                        if (myHp < 0.60f) return false;
                    }
                }
            }
            return null;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            float damage = spell.Data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
            float distance = DistanceBetweenObjects(owner, target);
            float factor = System.Math.Clamp(distance / 650f, 0.25f, 0.9f);
            FaceDirection(owner, target.Position3D);
            PlayAnimation("Spell2", factor, owner, false, false, false);
            Vector3 origin = owner.Position3D;
            Move(owner, target.Position3D, 1500, 2, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, distance, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            AddBuff(owner, owner, new Buffs.Headbutt(target, damage, origin, target.Position3D), 1, 1, 2, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
        }
    }

    public class TriumphantRoar : SpellScript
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
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float heal = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 575f;
            IncHealth(owner, heal, owner);
            SpellEffectCreate(out _, out _, "Meditate_eff.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, radius,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes | SpellDataFlags.NotAffectSelf, default, true))
            {
                if (ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                IncHealth(unit, heal * 0.5f, owner);
                ApplyAssistMarker(attacker, unit, 10);
                SpellEffectCreate(out _, out _, "Meditate_eff.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
            }
        }
    }

    public class FerociousHowl : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.FerociousHowl)) > 0) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            bool ccd = !GetCanMove(owner) || !GetCanAttack(owner);
            int enemiesNear = 0;
            foreach (var u in GetUnitsInArea(owner, owner.Position3D, 750f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (!u.Stats.IsDead) enemiesNear++;
            }
            if (enemiesNear == 0) return false;
            if (target == owner)
            {
                return myHp < 0.55f || ccd || enemiesNear >= 2;
            }
            return myHp < 0.55f || ccd || (enemiesNear >= 2 && myHp < 0.75f);
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            SpellBuffRemoveType(owner, BuffType.STUN);
            SpellBuffRemoveType(owner, BuffType.SILENCE);
            SpellBuffRemoveType(owner, BuffType.TAUNT);
            SpellBuffRemoveType(owner, BuffType.POLYMORPH);
            SpellBuffRemoveType(owner, BuffType.SLOW);
            SpellBuffRemoveType(owner, BuffType.SNARE);
            SpellBuffRemoveType(owner, BuffType.SLEEP);
            SpellBuffRemoveType(owner, BuffType.FEAR);
            SpellBuffRemoveType(owner, BuffType.CHARM);
            SpellBuffRemoveType(owner, BuffType.SUPPRESSION);
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            AddBuff(owner, owner, new Buffs.FerociousHowl(data.Effect4Amount[rank] / 100f, data.Effect3Amount[rank]), 1, 1, data.Effect1Amount[rank],
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class Pulverize : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Pulverize",
            BuffTextureName = "Minotaur_Pulverize.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup" },
        };

        public override void OnActivate()
        {
            Vector3 bounce = GetRandomPointInAreaUnit(owner, 10, 10);
            Move(owner, bounce, 10, 20, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 10, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            SetCanMove(owner, true);
            // A cleansed or otherwise removed knockup does not leave the landing stun behind.
            if (expired)
            {
                ApplyStun(attacker, owner, 0.5f);
            }
        }

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
        }
    }

    public class Headbutt : BuffScript
    {
        private readonly AttackableUnit victim;
        private readonly float damage;
        private readonly Vector3 origin;
        private Vector3 aim;
        private bool resolved;
        private bool stopped;
        private bool reaiming;

        public Headbutt(AttackableUnit victim = null, float damage = 0, Vector3 origin = default, Vector3 aim = default)
        {
            this.victim = victim;
            this.damage = damage;
            this.origin = origin;
            this.aim = aim;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Charging",
            BuffTextureName = "Minotaur_Headbutt.dds",
        };

        // The engine reports a charge stopped by his own cast as a success too, so check that he arrived.
        public override void OnMoveSuccess()
        {
            if (victim != null && DistanceBetweenObjects(owner, victim) <= 60f)
            {
                Resolve();
            }
        }

        public override void OnMoveEnd()
        {
            if (!reaiming)
            {
                stopped = true;
            }
        }

        // The charge follows a target that moves or blinks. Casting stops it, but the Headbutt-Pulverize combo
        // needs it to carry on through the wind-up; anything else that stops it ends it where he is.
        public override void OnUpdateActions()
        {
            bool combo = stopped && owner is ObjAIBase { CastSpell.IsAutoAttack: false, MovementParameters: null };
            if (victim != null && !resolved && !IsDead(victim) &&
                (combo || (!stopped && Vector3.Distance(aim, victim.Position3D) > 150f && DistanceBetweenObjects(owner, victim) <= 1100f)))
            {
                stopped = false;
                aim = victim.Position3D;
                reaiming = true;
                Move(owner, aim, 1500, 2, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, DistanceBetweenObjects(owner, victim), ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
                reaiming = false;
            }
            if (stopped)
            {
                Resolve();
                SpellBuffRemoveCurrent(owner);
            }
        }

        private void Resolve()
        {
            if (resolved || victim == null || IsDead(victim) || owner is not ObjAIBase alistar)
            {
                return;
            }
            if (DistanceBetweenObjects(owner, victim) > 200f)
            {
                return;
            }
            resolved = true;
            BreakSpellShields(victim);
            ApplyDamage(alistar, victim, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, alistar);
            ApplyAssistMarker(alistar, victim, 10);
            SpellEffectCreate(out _, out _, "HeadButt_tar.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, victim, "C_Buffbone_Glb_Center_Loc", default, victim, default, default, true, false, false, false, false);
            // A target already knocked up by Pulverize stays where it is instead of being knocked back.
            if (GetBuffCountFromCaster(victim, alistar, nameof(Pulverize)) == 0)
            {
                AddBuff(alistar, victim, new Buffs.HeadbuttTarget(origin), 1, 1, 1, BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
            }
        }
    }

    public class HeadbuttTarget : BuffScript
    {
        private readonly Vector3 origin;

        public HeadbuttTarget(Vector3 origin = default)
        {
            this.origin = origin;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Headbutt",
            BuffTextureName = "Minotaur_Headbutt.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup" },
        };

        public override void OnActivate()
        {
            SetCanAttack(owner, false);
            SetCanMove(owner, false);
            SetCanCast(owner, false);
            Vector3 away = origin == default ? attacker.Position3D : origin;
            MoveAway(owner, away, 1200, 20, 650, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 0, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            SetCanMove(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            SetCanMove(owner, false);
            SetCanCast(owner, false);
        }
    }

    public class FerociousHowl : BuffScript
    {
        private readonly float reduction;
        private readonly float attackDamage;

        public FerociousHowl(float reduction = 0, float attackDamage = 0)
        {
            this.reduction = reduction;
            this.attackDamage = attackDamage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "", "pelvis" },
            AutoBuffActivateEffect = new[] { "minatuar_unbreakableWill_cas.troy", "feroscioushowl_cas2.troy" },
            BuffName = "Ferocious Howl",
            BuffTextureName = "Minotaur_FerociousHowl.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMagicReduction(owner, reduction);
            IncPercentPhysicalReduction(owner, reduction);
            IncFlatPhysicalDamageMod(owner, attackDamage);
        }
    }

    public class AlistarTrample : BuffScript
    {
        private EffectEmitter body;
        private EffectEmitter head;
        private EffectEmitter left;
        private EffectEmitter right;
        private float tickTimer;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Trample Buff",
            BuffTextureName = "Minotaur_ColossalStrength.dds",
            IsDeathRecapSource = true,
        };

        public override void OnActivate()
        {
            SetGhosted(owner, true);
            OverrideAnimation("Run", "Run2", owner);
            OverrideAnimation("Idle1", "Idle5", owner);
            SpellEffectCreate(out body, out _, "alistar_trample_01.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            SpellEffectCreate(out head, out _, "alistar_trample_head.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "head", default, owner, default, default, false, false, false, false, false);
            SpellEffectCreate(out left, out _, "alistar_trample_hand.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "L_hand", default, owner, default, default, false, false, false, false, false);
            SpellEffectCreate(out right, out _, "alistar_trample_hand.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "R_hand", default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetGhosted(owner, false);
            body?.SetToRemove();
            head?.SetToRemove();
            left?.SetToRemove();
            right?.SetToRemove();
            ClearOverrideAnimation("Run", owner);
            ClearOverrideAnimation("Idle1", owner);
        }

        public override void OnUpdateStats()
        {
            SetGhosted(owner, true);
        }

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(1, ref tickTimer, true) || owner is not ObjAIBase alistar)
            {
                return;
            }
            float damage = 7f + (GetLevel(owner) - 1) + GetFlatMagicDamageMod(owner) * 0.1f;
            foreach (AttackableUnit unit in GetUnitsInArea(alistar, owner.Position3D, 300,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectBuildings | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectTurrets, default, true))
            {
                if (ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                bool minion = unit is not Champion && unit is ObjAIBase && unit is not BaseTurret;
                ApplyDamage(alistar, unit, minion ? damage * 2f : damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, alistar);
            }
        }
    }

    public class ColossalStrength : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Colossal Strength",
            BuffTextureName = "Minotaur_ColossalStrength.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (!spellVars.TriggersSpellCasts || spell.Slot < 0 || spell.Slot > 3)
            {
                return;
            }
            AddBuff((ObjAIBase)owner, owner, new Buffs.AlistarTrample(), 1, 1, 3,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public override void OnUpdateActions()
        {
            float baseDamage = 7f + (GetLevel(owner) - 1);
            float fromAbilityPower = GetFlatMagicDamageMod(owner) * 0.1f;
            SetBuffToolTipVar(1, baseDamage + fromAbilityPower);
            SetBuffToolTipVar(2, baseDamage);
            SetBuffToolTipVar(3, fromAbilityPower);
        }
    }
}

namespace CharScripts
{
    public class CharScriptAlistar : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [1, 0];       // W -> Q; R held for defense
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.25f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.ColossalStrength(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        // Every enemy dying nearby counts, whoever killed it.
        public override void OnNearbyDeath(ObjAIBase attacker, AttackableUnit target)
        {
            if (target.Team != owner.Team && !ApiFunctionManager.IsWard(target) &&
                DistanceBetweenObjects(owner, target) <= owner.Spells.E.Data.CastRadius[0])
            {
                RefundTriumphantRoar();
            }
        }

        private void RefundTriumphantRoar()
        {
            if (GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) < 1)
            {
                return;
            }
            float cooldown = GetSlotSpellCooldownTime(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (cooldown <= 0)
            {
                return;
            }
            float refund = owner.Spells.E.Data.Effect1Amount[1];
            SetSlotSpellCooldownTime(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, System.Math.Max(0, cooldown - refund));
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
