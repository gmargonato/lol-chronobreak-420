// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Udyr).
// Stance hit logic follows the converted extra-slot wiring (Udyr.ini ExtraSpell1..7).
// Numbers come from the Patch 4.20 character spell data.
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    static class UdyrStance
    {
        public static void LockOthers(ObjAIBase owner, int exceptSlot)
        {
            float floor = (1f + GetPercentCooldownMod(owner)) * 1.5f;
            for (int slot = 0; slot < 4; slot++)
            {
                if (slot == exceptSlot)
                {
                    continue;
                }
                float cd = GetSlotSpellCooldownTime(owner, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (cd <= floor)
                {
                    SetSlotSpellCooldownTime(owner, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, floor);
                }
            }
        }

        // The previous stance buff is deactivated after the next one has set its attack, so
        // it may only take back its own.
        public static void ClearAttack(ObjAIBase owner, string attackName)
        {
            if (owner.AutoAttackSpell?.Name == attackName)
            {
                RemoveOverrideAutoAttack(owner, true);
            }
        }

        public static bool Connected(HitResult hitResult)
        {
            return hitResult is not (HitResult.HIT_Miss or HitResult.HIT_Dodge);
        }

        public static int Rank(ObjAIBase owner, int slot, int max = 5)
        {
            return System.Math.Clamp(GetSlotSpellLevel(owner, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, max);
        }
    }

    public class UdyrTigerStance : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target == owner) return false;
            if (target is Champion c)
            {
                if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.UdyrBearStance)) > 0
                    && GetBuffCountFromCaster(c, owner, nameof(Buffs.UdyrBearStunCheck)) == 0)
                {
                    return false; // land Bear stun before switching to DPS
                }
                return System.Numerics.Vector2.Distance(owner.Position, c.Position) <= 325f;
            }
            if (target is NeutralMinion) return System.Numerics.Vector2.Distance(owner.Position, target.Position) <= 300f;
            float manaRatio = owner.Stats.ManaPoints.Total > 0 ? owner.Stats.CurrentMana / owner.Stats.ManaPoints.Total : 1f;
            return manaRatio > 0.65f && System.Numerics.Vector2.Distance(owner.Position, target.Position) <= 275f;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            SpellBuffRemove(owner, nameof(Buffs.UdyrBearStance), owner);
            SpellBuffRemove(owner, nameof(Buffs.UdyrPhoenixStance), owner);
            SpellBuffRemove(owner, nameof(Buffs.UdyrTurtleStance), owner);
            UdyrStance.LockOthers(owner, 0);
            int rank = System.Math.Clamp(level, 1, 5);
            float attackSpeed = spell.Data.Effect2Amount[rank] / 100f;
            AddBuff(owner, owner, new Buffs.UdyrTigerStance(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.UdyrTigerPunch(attackSpeed), 1, 1, 5, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.UdyrTigerShred(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, true);
            SpellEffectCreate(out _, out _, "TigerStance.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }
    }

    public class UdyrTigerAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            float totalAd = GetTotalAttackDamage(owner);
            float damage = totalAd;
            if (target is not BaseTurret && UdyrStance.Connected(hitResult))
            {
                int rank = UdyrStance.Rank(owner, 0);
                var data = owner.Spells.Q.Data;
                damage += totalAd * data.Effect3Amount[rank];
                SpellEffectCreate(out _, out _, "udyr_tiger_claw_tar.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
                SpellEffectCreate(out _, out _, "udyr_tiger_tar.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
            }
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
        }
    }

    public class UdyrTurtleStance : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.UdyrTurtleActivation)) > 0) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (target == owner) return myHp < 0.65f;
            if (target is Champion c) return myHp < 0.55f && System.Numerics.Vector2.Distance(owner.Position, c.Position) <= 500f;
            if (target is NeutralMinion) return myHp < 0.60f && System.Numerics.Vector2.Distance(owner.Position, target.Position) <= 350f;
            return false;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            SpellBuffRemove(owner, nameof(Buffs.UdyrBearStance), owner);
            SpellBuffRemove(owner, nameof(Buffs.UdyrTigerStance), owner);
            SpellBuffRemove(owner, nameof(Buffs.UdyrPhoenixStance), owner);
            SpellBuffRemove(owner, nameof(Buffs.UdyrTurtleActivation), owner);
            UdyrStance.LockOthers(owner, 1);
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float shield = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            AddBuff(owner, owner, new Buffs.UdyrTurtleStance(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.UdyrTurtleActivation(shield), 1, 1, 5, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class UdyrTurtleAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (target is ObjAIBase && target is not BaseTurret && UdyrStance.Connected(hitResult))
            {
                SpellEffectCreate(out _, out _, "globalhit_physical.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, false, false, false, false, false);
            }
            ApplyDamage(attacker, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
        }
    }

    public class UdyrBearStance : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target == owner)
            {
                float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
                return myHp < 0.35f && GetBuffCountFromCaster(owner, owner, nameof(Buffs.UdyrBearActivation)) == 0;
            }
            if (target is not Champion c) return false;
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.UdyrBearStance)) > 0) return false;
            float dist = System.Numerics.Vector2.Distance(owner.Position, c.Position);
            bool canStun = GetBuffCountFromCaster(c, owner, nameof(Buffs.UdyrBearStunCheck)) == 0;
            if (canStun && dist <= 750f) return true;
            if (!canStun && dist > 350f && dist <= 850f
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.UdyrBearActivation)) == 0)
            {
                return true;
            }
            return false;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            SpellBuffRemove(owner, nameof(Buffs.UdyrPhoenixStance), owner);
            SpellBuffRemove(owner, nameof(Buffs.UdyrTurtleStance), owner);
            SpellBuffRemove(owner, nameof(Buffs.UdyrTigerStance), owner);
            UdyrStance.LockOthers(owner, 2);
            int rank = System.Math.Clamp(level, 1, 5);
            AddBuff(owner, owner, new Buffs.UdyrBearStance(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.UdyrBearActivation(), 1, 1, spell.Data.Effect2Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class UdyrBearAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            ApplyDamage(attacker, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
            if (target is not ObjAIBase || target is BaseTurret || !UdyrStance.Connected(hitResult))
            {
                return;
            }
            if (GetBuffCountFromCaster(target, attacker, nameof(Buffs.UdyrBearStunCheck)) > 0)
            {
                return;
            }
            AddBuff(attacker, target, new Buffs.UdyrBearStunCheck(), 1, 1, 5, BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            BreakSpellShields(target);
            ApplyStun(attacker, target, 1);
            SpellEffectCreate(out _, out _, "udyr_bear_slam.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, false, false, false, false, false);
        }
    }

    public class UdyrSpiritBearAttack : UdyrBearAttack
    {
    }

    public class UdyrPhoenixStance : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target == owner) return false;
            if (target is Champion c)
            {
                if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.UdyrBearStance)) > 0
                    && GetBuffCountFromCaster(c, owner, nameof(Buffs.UdyrBearStunCheck)) == 0)
                {
                    return false; // land Bear stun before switching to DPS
                }
                return System.Numerics.Vector2.Distance(owner.Position, c.Position) <= 340f;
            }
            return System.Numerics.Vector2.Distance(owner.Position, target.Position) <= 325f;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            SpellBuffRemove(owner, nameof(Buffs.UdyrBearStance), owner);
            SpellBuffRemove(owner, nameof(Buffs.UdyrTigerStance), owner);
            SpellBuffRemove(owner, nameof(Buffs.UdyrTurtleStance), owner);
            UdyrStance.LockOthers(owner, 3);
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float pulse = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient2;
            AddBuff(owner, owner, new Buffs.UdyrPhoenixStance(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            SpellEffectCreate(out _, out _, "PhoenixStance.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            AddBuff(owner, owner, new Buffs.UdyrPhoenixActivation(pulse), 1, 1, 5,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // Extra slot 4. Every first hit and every third hit after casts Phoenix Breath (extra slot 0).
    public class UdyrPhoenixAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            ApplyDamage(attacker, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
            if (target is not ObjAIBase || target is BaseTurret || !UdyrStance.Connected(hitResult))
            {
                return;
            }
            bool breathe = charVars.Count % 3f == 0f;
            charVars.Count += 1f;
            if (!breathe)
            {
                return;
            }
            SpellEffectCreate(out _, out _, "Udyr_PhoenixBreath_cas.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "goatee", default, target, default, default, true, false, false, false, false);
            Vector3 targetPos = GetPointByUnitFacingOffset(owner, 400, 0);
            SpellCast(owner, default, targetPos, targetPos, 0, SpellSlotType.ExtraSlots, 1, true, true, false, false, false, false);
        }
    }

    public class UdyrSpiritPhoenixAttack : UdyrPhoenixAttack
    {
    }

    // Extra slot 0. Cone damage is Phoenix Stance Effect2 + Coefficient (0.45) AP.
    public class UdyrPhoenixBreath : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            int rank = UdyrStance.Rank(owner, 3);
            var data = owner.Spells.R.Data;
            float damage = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
        }
    }
}

namespace Buffs
{
    public class UdyrTigerStance : BuffScript
    {
        private int modelId;
        private EffectEmitter pelt;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "UdyrTigerStance",
            BuffTextureName = "Udyr_TigerStance.dds",
            PersistsThroughDeath = true,
            SpellToggleSlot = 1,
        };

        public override void OnActivate()
        {
            modelId = PushCharacterData("UdyrTiger", owner, false);
            SpellEffectCreate(out pelt, out _, "tigerpelt.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "head", default, owner, default, default, true, false, false, false, false);
            OverrideAutoAttack(1, SpellSlotType.ExtraSlots, owner, 1, true);
        }

        public override void OnDeactivate(bool expired)
        {
            pelt?.SetToRemove();
            if (modelId != 0)
            {
                PopCharacterData(owner, modelId);
            }
            Spells.UdyrStance.ClearAttack((ObjAIBase)owner, nameof(Spells.UdyrTigerAttack));
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.UdyrTigerPunch)) == 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.UdyrTigerShred), (ObjAIBase)owner);
            }
        }
    }

    public class UdyrTigerPunch : BuffScript
    {
        private readonly float attackSpeed;

        public UdyrTigerPunch(float attackSpeed = 0)
        {
            this.attackSpeed = attackSpeed;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "UdyrTigerPunch",
            BuffTextureName = "Udyr_TigerStance.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, attackSpeed);
        }

        public override void OnDeactivate(bool expired)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.UdyrTigerStance)) == 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.UdyrTigerShred), (ObjAIBase)owner);
            }
        }
    }

    public class UdyrTigerShred : BuffScript
    {
        private EffectEmitter left;
        private EffectEmitter right;

        public override void OnActivate()
        {
            TeamId team = GetTeamID_CS(owner);
            SpellEffectCreate(out left, out _, "Udyr_Tiger_buf.troy", default, team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "L_Finger", default, owner, default, default, true, false, false, false, false);
            SpellEffectCreate(out right, out _, "Udyr_Tiger_buf_R.troy", default, team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "R_Finger", default, owner, default, default, true, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            left?.SetToRemove();
            right?.SetToRemove();
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target is not ObjAIBase || target is BaseTurret
                || !Spells.UdyrStance.Connected(hitResult))
            {
                return;
            }
            var udyr = (ObjAIBase)owner;
            int rank = Spells.UdyrStance.Rank(udyr, 0);
            var data = udyr.Spells.Q.Data;
            float total = data.Effect1Amount[rank] + GetTotalAttackDamage(udyr) * (data.Effect4Amount[rank] / 100f);
            AddBuff(attacker, target, new Buffs.UdyrTigerPunchBleed(total * 0.25f), 1, 1, 2,
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
            SpellBuffRemove(owner, nameof(Buffs.UdyrTigerShred), udyr);
        }
    }

    public class UdyrTigerPunchBleed : BuffScript
    {
        private readonly float tickDamage;
        private float tickTimer;

        public UdyrTigerPunchBleed(float tickDamage = 0)
        {
            this.tickDamage = tickDamage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "UdyrTigerPunchBleed",
            BuffTextureName = "Udyr_TigerStance.dds",
            IsDeathRecapSource = true,
        };

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(0.5f, ref tickTimer, true))
            {
                ApplyDamage(attacker, owner, tickDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST, 1, 0, 0, false, false, attacker);
            }
        }
    }

    public class UdyrTurtleStance : BuffScript
    {
        private int modelId;
        private EffectEmitter pelt;
        private EffectEmitter particle;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "UdyrTurtleStance",
            BuffTextureName = "Udyr_TurtleStance.dds",
            PersistsThroughDeath = true,
            SpellToggleSlot = 2,
        };

        public override void OnActivate()
        {
            modelId = PushCharacterData("UdyrTurtle", owner, false);
            SpellEffectCreate(out pelt, out _, "turtlepelt.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "head", default, owner, default, default, false, false, false, false, false);
            SpellEffectCreate(out particle, out _, "TurtleStance.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            OverrideAutoAttack(2, SpellSlotType.ExtraSlots, owner, 1, true);
        }

        public override void OnDeactivate(bool expired)
        {
            pelt?.SetToRemove();
            particle?.SetToRemove();
            if (modelId != 0)
            {
                PopCharacterData(owner, modelId);
            }
            Spells.UdyrStance.ClearAttack((ObjAIBase)owner, nameof(Spells.UdyrTurtleAttack));
        }

        // Attacks restore Health (Effect2) and Mana (Effect3) as a share of the damage dealt.
        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || owner is not ObjAIBase udyr
                || target is not ObjAIBase || target is BaseTurret || damageAmount <= 0)
            {
                return;
            }
            int rank = Spells.UdyrStance.Rank(udyr, 1);
            var data = udyr.Spells.W.Data;
            IncHealth(owner, damageAmount * data.Effect2Amount[rank] / 100f, udyr);
            IncPAR(owner, damageAmount * data.Effect3Amount[rank] / 100f, PrimaryAbilityResourceType.MANA);
            SpellEffectCreate(out _, out _, "ItemLifesteal.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }
    }

    public class UdyrTurtleActivation : BuffScript
    {
        private float shield;
        private EffectEmitter particle;
        private EffectEmitter shieldFx;

        public UdyrTurtleActivation(float shield = 0)
        {
            this.shield = shield;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "UdyrTurtleActivation",
            BuffTextureName = "Udyr_TurtleStance.dds",
            OnPreDamagePriority = 3,
            DoOnPreDamageInExpirationOrder = true,
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out particle, out _, "TurtleStance.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            SpellEffectCreate(out shieldFx, out _, "TurtleStance_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            IncreaseShield(owner, shield, true, true);
        }

        public override void OnDeactivate(bool expired)
        {
            shieldFx?.SetToRemove();
            particle?.SetToRemove();
            if (shield > 0)
            {
                RemoveShield(owner, shield, true, true);
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            float absorbed = shield;
            if (shield >= damageAmount)
            {
                shield -= damageAmount;
                damageAmount = 0;
                ReduceShield(owner, absorbed - shield, true, true);
            }
            else
            {
                damageAmount -= shield;
                shield = 0;
                ReduceShield(owner, absorbed, true, true);
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class UdyrBearStance : BuffScript
    {
        private int modelId;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "R_hand", "L_hand" },
            AutoBuffActivateEffect = new[] { "Global_DmgHands_buf.troy", "Global_DmgHands_buf.troy" },
            BuffName = "UdyrBearStance",
            BuffTextureName = "Udyr_BearStance.dds",
            PersistsThroughDeath = true,
            SpellToggleSlot = 3,
        };

        public override void OnActivate()
        {
            modelId = PushCharacterData("Udyr", owner, false);
            OverrideAutoAttack(3, SpellSlotType.ExtraSlots, owner, 1, true);
            OverrideAnimation("Run", "Run2", owner);
            OverrideAnimation("Idle1", "Idle2", owner);
        }

        public override void OnDeactivate(bool expired)
        {
            if (modelId != 0)
            {
                PopCharacterData(owner, modelId);
            }
            Spells.UdyrStance.ClearAttack((ObjAIBase)owner, nameof(Spells.UdyrBearAttack));
            ClearOverrideAnimation("Run", owner);
            ClearOverrideAnimation("Idle1", owner);
        }
    }

    public class UdyrBearActivation : BuffScript
    {
        private float moveSpeed;
        private EffectEmitter particle;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "BearStance.troy" },
            BuffName = "UdyrBearActivation",
            BuffTextureName = "Udyr_BearStance.dds",
        };

        public override void OnActivate()
        {
            var udyr = (ObjAIBase)owner;
            int rank = Spells.UdyrStance.Rank(udyr, 2);
            moveSpeed = udyr.Spells.E.Data.Effect1Amount[rank] / 100f;
            SpellEffectCreate(out particle, out _, "PrimalCharge.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            SetGhosted(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            particle?.SetToRemove();
            SetGhosted(owner, false);
        }

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, moveSpeed);
            SetGhosted(owner, true);
        }
    }

    public class UdyrBearStunCheck : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "UdyrBearStunCheck",
            BuffTextureName = "Udyr_BearStance.dds",
        };
    }

    public class UdyrPhoenixStance : BuffScript
    {
        private int modelId;
        private EffectEmitter pelt;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "UdyrPhoenixStance",
            BuffTextureName = "Udyr_PhoenixStance.dds",
            PersistsThroughDeath = true,
            SpellToggleSlot = 4,
        };

        public override void OnActivate()
        {
            modelId = PushCharacterData("UdyrPhoenix", owner, false);
            SpellEffectCreate(out pelt, out _, "phoenixpelt.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "head", default, owner, default, default, false, false, false, false, false);
            charVars.Count = 0;
            OverrideAutoAttack(4, SpellSlotType.ExtraSlots, owner, 1, true);
        }

        public override void OnDeactivate(bool expired)
        {
            pelt?.SetToRemove();
            if (modelId != 0)
            {
                PopCharacterData(owner, modelId);
            }
            Spells.UdyrStance.ClearAttack((ObjAIBase)owner, nameof(Spells.UdyrPhoenixAttack));
        }
    }

    public class UdyrPhoenixActivation : BuffScript
    {
        private readonly float pulseDamage;
        // Units already pulsed: a spell shield stops one pulse of this cast, not every one.
        private readonly HashSet<AttackableUnit> struck = new();
        private float tickTimer;

        public UdyrPhoenixActivation(float pulseDamage = 0)
        {
            this.pulseDamage = pulseDamage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "UdyrPhoenixActivation",
            BuffTextureName = "Udyr_PhoenixStance.dds",
            IsDeathRecapSource = true,
        };

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(1, ref tickTimer, true))
            {
                return;
            }
            SpellEffectCreate(out _, out _, "Udyr_Phoenix_nova.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            foreach (AttackableUnit unit in GetUnitsInArea((ObjAIBase)owner, owner.Position3D, 325,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                if (struck.Add(unit)) BreakSpellShields(unit);
                ApplyDamage(attacker, unit, pulseDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
            }
        }
    }

    public class UdyrMonkeyAgilityBuff : BuffScript
    {
        private EffectEmitter particle;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "UdyrMonkeyAgilityBuff",
            BuffTextureName = "Udyr_MonkeysAgility.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out particle, out _, "UdyrBuff.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            particle?.SetToRemove();
        }

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, 0.1f);
            IncFlatMovementSpeedMod(owner, 5f);
            int stacks = GetBuffCountFromAll(owner, nameof(Buffs.UdyrMonkeyAgilityBuff));
            SetBuffToolTipVar(1, 10 * stacks);
        }
    }

    // Passive listener. Entering a stance grants a stack of Monkey's Agility.
    public class UdyrPassiveBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "UdyrPassiveBuff",
            BuffTextureName = "Udyr_MonkeysAgility.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (!spellVars.TriggersSpellCasts || spell.Slot < 0 || spell.Slot > 3)
            {
                return;
            }
            AddBuff((ObjAIBase)owner, owner, new Buffs.UdyrMonkeyAgilityBuff(), 3, 1, 5,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace CharScripts
{
    public class CharScriptUdyr : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [2, 0, 3, 1]; // E -> Q -> R -> W
        public override int[]? BotSkillOrder => [0, 3, 2, 1];   // Max Q/R -> E -> W
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 3;
        public override float BotEscapeHealth => 0.30f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.UdyrPassiveBuff(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
