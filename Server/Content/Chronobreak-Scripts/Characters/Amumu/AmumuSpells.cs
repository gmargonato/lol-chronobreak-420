// Patch 4.20 Gold Standard — Amumu
// Verified against Amumu.ini, BandageToss.ini, AuraofDespair.ini, Tantrum.ini, CurseoftheSadMummy.ini, and 4.20 tooltips.
using System;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // [CUSTOM] Two Q charges. The engine's spell ammo does not work, so buffs carry them.
    internal static class AmumuKit
    {
        public static void GainCharge(ObjAIBase amumu)
        {
            AddBuff(amumu, amumu, new Buffs.BandageToss(), BandageToss.Charges, 1, 25000f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            ShowCharges(amumu);
        }

        public static void ShowCharges(ObjAIBase amumu)
        {
            int charges = GetBuffCountFromAll(amumu, nameof(Buffs.BandageToss));
            bool recharging = charges < BandageToss.Charges && GetBuffCountFromAll(amumu, nameof(Buffs.BandageTossRecharge)) > 0;
            ShowSpellCharges(amumu, 0, SpellSlotType.SpellSlots, charges, BandageToss.Charges,
                recharging ? GetBuffRemainingDuration(amumu, nameof(Buffs.BandageTossRecharge)) : 0f,
                recharging ? BandageToss.RechargeSeconds(amumu) : 0f);
        }

        // One charge recharges at a time.
        public static void StartRecharge(ObjAIBase amumu)
        {
            if (GetBuffCountFromAll(amumu, nameof(Buffs.BandageToss)) < BandageToss.Charges
                && GetBuffCountFromAll(amumu, nameof(Buffs.BandageTossRecharge)) == 0)
            {
                AddBuff(amumu, amumu, new Buffs.BandageTossRecharge(), 1, 1, BandageToss.RechargeSeconds(amumu),
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
                ShowCharges(amumu);
            }
        }
    }

    // Q — Bandage Toss (fires ExtraSpell1: SadMummyBandageToss)
    public class BandageToss : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "SadMummyBandageToss", Range: 1100, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
            // A press without a charge must not fire later.
            DropRefusedCast = true,
        };

        public const int Charges = 2;
        private const float BetweenCasts = 0.5f;

        public static float RechargeSeconds(ObjAIBase amumu)
        {
            int rank = Math.Clamp(amumu.Spells.Q.Level, 1, 5);
            return amumu.Spells.Q.Data.Cooldown[rank] * (1f + GetPercentCooldownMod(amumu));
        }

        public override bool CanCast()
        {
            return GetCanMove(owner) && GetBuffCountFromAll(owner, nameof(Buffs.BandageToss)) > 0;
        }

        // Runs before SelfExecute spends the charge. With one left after this cast the button only locks briefly;
        // otherwise it shows the time to the next charge.
        public override float AdjustCooldown()
        {
            if (GetBuffCountFromAll(owner, nameof(Buffs.BandageToss)) > 1)
            {
                return BetweenCasts;
            }
            float next = GetBuffCountFromAll(owner, nameof(Buffs.BandageTossRecharge)) > 0
                ? GetBuffRemainingDuration(owner, nameof(Buffs.BandageTossRecharge))
                : RechargeSeconds(owner);
            return Math.Max(BetweenCasts, next);
        }

        public override void SelfExecute()
        {
            SpellBuffRemove(owner, nameof(Buffs.BandageToss), owner, 0);
            AmumuKit.StartRecharge(owner);
            AmumuKit.ShowCharges(owner);
            // When a cast ends, the client starts the full cooldown of the spell data itself, over the one it was just
            // sent. Send ours again after that, or the second charge stays locked.
            Spell toss = spell;
            CreateTimer(0.15f, () =>
            {
                if (toss.State is SpellState.READY or SpellState.COOLDOWN)
                {
                    toss.SetCooldown(toss.CurrentCooldown);
                }
            }, false, false);

            Vector3 targetPos = GetSpellTargetPos(spell);
            FaceDirection(owner, targetPos);
            targetPos = GetPointByUnitFacingOffset(owner, 1100f, 0f);
            SpellCast(owner, default, targetPos, targetPos, 0, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false);
        }
    }

    // ExtraSpell1 — Bandage Toss missile
    public class SadMummyBandageToss : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override bool CanCast()
        {
            return GetCanMove(owner);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            // Skillshots fly past wards.
            if (ApiFunctionManager.IsWard(target) || (GetStealthed(target) && target is not Champion && !CanSeeTarget(owner, target)))
            {
                return;
            }

            TeamId teamID = GetTeamID_CS(attacker);
            var qData = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float damage = qData.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * qData.Coefficient;

            Vector3 landPos = GetUnitPosition(target);

            SpellEffectCreate(out EffectEmitter beam, out _, "Bandage_beam.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, attacker, "spine", default, target, "R_hand", default, true, false, false, false, false);
            AddBuff(attacker, attacker, new Buffs.SadMummyBandageToss(beam, target, landPos), 1, 1, 1f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            ApplyStun(attacker, target, 1f);
            SpellEffectCreate(out _, out _, "BandageToss_tar.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, "spine", default, target, default, default, true, false, false, false, false);

            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // W — Despair (Toggle)
    public class AuraofDespair : SpellScript
    {
        public override BotToggle BotToggle => new(HasBuff(owner, nameof(Buffs.AuraofDespair)), 300f, Waves: true);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.AuraofDespair)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.AuraofDespair), owner, 0);
            }
            else
            {
                AddBuff(owner, owner, new Buffs.AuraofDespair(), 1, 1, 25000f, BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }
    }

    // E — Tantrum (Active AoE magic damage; passive DR + AA CD reduction handled by Buffs.Tantrum)
    public class Tantrum : SpellScript
    {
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
            int rank = Math.Clamp(level, 1, 5);
            float damage = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 350f;

            SpellEffectCreate(out _, out _, "Tantrum_cas.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
            }
        }
    }

    // R — Curse of the Sad Mummy (550-radius 2s entangle: root + disarm + magic damage)
    public class CurseoftheSadMummy : SpellScript
    {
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
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 550f;

            // CurseBandages_cas1.troy's [glyphs] emitter has e-rate=1 (no e-life), so removing before 1.0s
            // prevents it from spawning a second outer rune ring.
            AddBuff(owner, owner, new Buffs.CurseoftheSadMummyCast(), 1, 1, 0.9f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                AddBuff(attacker, unit, new Buffs.CurseoftheSadMummy(), 1, 1, 2f, BuffAddType.REPLACE_EXISTING, BuffType.SNARE, 0, true, false, false);
            }
        }
    }
}

namespace Buffs
{
    // Q charges: the stack count on the icon.
    public class BandageToss : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BandageToss",
            BuffTextureName = "SadMummy_BandageFlinger.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    // One charge at a time.
    public class BandageTossRecharge : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnDeactivate(bool expired)
        {
            if (expired)
            {
                Spells.AmumuKit.GainCharge((ObjAIBase)owner);
            }
        }
    }

    public class CurseoftheSadMummyCast : BuffScript
    {
        private EffectEmitter fx;

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "CurseBandages_cas1.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => SpellEffectRemove(fx);
    }

    public class CursedTouchMarker : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CursedTouchMarker",
            BuffTextureName = "SadMummy_CorpseExplosion.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions()
        {
            int lvl = GetLevel(owner);
            float reduction = lvl >= 13 ? 25f : (lvl >= 7 ? 20f : 15f);
            SetBuffToolTipVar(1, reduction);
        }
    }

    public class CursedTouch : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CursedTouch",
            BuffTextureName = "SadMummy_CorpseExplosion.dds",
        };

        private readonly float magicResistReduction;

        public CursedTouch(float magicResistReduction = -15f)
        {
            this.magicResistReduction = magicResistReduction;
        }

        public override void OnUpdateStats()
        {
            IncFlatSpellBlockMod(owner, magicResistReduction);
        }
    }

    public class SadMummyBandageToss : BuffScript
    {
        private readonly EffectEmitter particleID;
        private readonly AttackableUnit bandaged;
        private readonly Vector3 landPos;
        private OwnDash dash;

        public SadMummyBandageToss(EffectEmitter particleID = default, AttackableUnit bandaged = null, Vector3 landPos = default)
        {
            this.particleID = particleID;
            this.bandaged = bandaged;
            this.landPos = landPos;
        }

        public override void OnActivate()
        {
            dash = new OwnDash((ObjAIBase)owner, landPos, 1350f, 5f);
            owner.PlayAnimation("Spell2", 0, speedScale: 1, flags: GameServerCore.Enums.AnimationFlags.Lock);
        }

        public override void OnDeactivate(bool expired)
        {
            UnlockAnimation(owner, true);
            if (particleID != null)
            {
                SpellEffectRemove(particleID);
            }
        }

        public override void OnUpdateActions()
        {
            if (!dash.Flying())
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnMoveSuccess()
        {
            if (!dash.Arrived)
            {
                return;
            }
            if (bandaged is Champion)
            {
                dash.Attack(bandaged);
            }
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class AuraofDespair : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "head", "" },
            AutoBuffActivateEffect = new[] { "Despair_buf.troy", "Despairpool_tar.troy" },
            BuffName = "AuraofDespair",
            BuffTextureName = "SadMummy_AuraofDespair.dds",
            SpellToggleSlot = 2,
        };

        private float lastTimeExecuted;

        public override void OnActivate()
        {
            // Switching it off is free.
            SetPARCostInc((ObjAIBase)owner, 1, SpellSlotType.SpellSlots, -1000f, PrimaryAbilityResourceType.MANA);
            DealDespairTick();
        }

        public override void OnDeactivate(bool expired)
        {
            SetPARCostInc((ObjAIBase)owner, 1, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1f, ref lastTimeExecuted, false))
            {
                var ai = (ObjAIBase)owner;
                int rank = Math.Clamp(GetSlotSpellLevel(ai, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
                float manaCost = ai.Spells.W.Data.ManaCost[rank];
                if (GetPAR(owner, PrimaryAbilityResourceType.MANA) < manaCost)
                {
                    SpellBuffRemoveCurrent(owner);
                    return;
                }
                IncPAR(owner, -manaCost, PrimaryAbilityResourceType.MANA);
                DealDespairTick();
            }
        }

        private void DealDespairTick()
        {
            var ai = (ObjAIBase)owner;
            int rank = Math.Clamp(GetSlotSpellLevel(ai, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = ai.Spells.W.Data;
            float flatDamage = data.Effect2Amount[rank];
            float pctMaxHp = (data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient) / 100f;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 300f;

            foreach (AttackableUnit unit in GetUnitsInArea(ai, owner.Position3D, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                float maxHp = GetMaxHealth(unit, PrimaryAbilityResourceType.MANA);
                float totalDamage = flatDamage + maxHp * pctMaxHp;
                ApplyDamage(ai, unit, totalDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, ai);
            }
        }
    }

    public class Tantrum : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Tantrum",
            BuffTextureName = "SadMummy_Tantrum.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            var ai = (ObjAIBase)owner;
            int rank = GetSlotSpellLevel(ai, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank >= 1)
            {
                float reduction = ai.Spells.E.Data.Effect1Amount[Math.Clamp(rank, 1, 5)];
                IncFlatPhysicalReduction(owner, reduction);
            }
        }

        public override void OnBeingHit(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, HitResult hitResult)
        {
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            var ai = (ObjAIBase)owner;
            float cooldown = GetSlotSpellCooldownTime(ai, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (cooldown > 0f)
            {
                SetSlotSpellCooldownTime(ai, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, Math.Max(0f, cooldown - 0.5f));
            }
        }
    }

    public class CurseoftheSadMummy : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "CurseBandages.troy" },
            BuffName = "CurseoftheSadMummy",
            BuffTextureName = "SadMummy_BandAidThingy.dds",
            PopupMessage = new[] { "game_floatingtext_Snared" },
        };

        public override void OnActivate()
        {
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
            SetCanAttack(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
        }
    }
}

namespace CharScripts
{
    public class CharScriptAmumu : CharScript
    {
        private bool qLearned;

        public override void OnResurrect() => Spells.AmumuKit.ShowCharges(owner);

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.CursedTouchMarker(), 1, 1, 25000f, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
        }

        public override void OnUpdateActions()
        {
            if (GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) >= 1)
            {
                if (!qLearned)
                {
                    qLearned = true;
                    Spells.AmumuKit.GainCharge(owner);
                    Spells.AmumuKit.GainCharge(owner);
                }
                // Also restarts after the charge gained above leaves one missing.
                Spells.AmumuKit.StartRecharge(owner);
            }

            int eLevel = GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (eLevel >= 1 && GetBuffCountFromCaster(owner, owner, nameof(Buffs.Tantrum)) == 0)
            {
                AddBuff(owner, owner, new Buffs.Tantrum(), 1, 1, 25000f, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (hitResult != HitResult.HIT_Dodge && hitResult != HitResult.HIT_Miss
                && target is ObjAIBase && target is not BaseTurret && target is not ObjBuilding)
            {
                int lvl = GetLevel(owner);
                float reduction = lvl >= 13 ? -25f : (lvl >= 7 ? -20f : -15f);
                AddBuff(owner, target, new Buffs.CursedTouch(reduction), 1, 1, 3f, BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
            }
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
