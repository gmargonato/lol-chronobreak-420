// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Rammus).
// TestGrounds used placeholder damage (current-health on Q, flat 50 on W, flat pulses on R).
// Numbers come from the 4.20 spell data: PowerBall.ini, DefensiveBallCurl.ini,
// PuncturingTaunt.ini, Tremors2.ini. EffectNAmount is 1-based (index 0 is Level0).
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Q — Powerball. Toggle: roll, or cancel the roll.
    public class PowerBall : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            // Never cancel Powerball early; it ends automatically on impact.
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.PowerBall)) > 0) return false;
            if (target == owner)
            {
                float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
                if (myHp >= 0.40f) return false;
                foreach (var enemy in GetUnitsInArea(owner, owner.Position3D, 900f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
                {
                    if (enemy is Champion && !enemy.Stats.IsDead) return true;
                }
                return false;
            }
            if (target is LaneMinion) return false;
            if (target is Champion c)
            {
                float dist = System.Numerics.Vector2.Distance(owner.Position, c.Position);
                bool curled = GetBuffCountFromCaster(owner, owner, nameof(Buffs.DefensiveBallCurl)) > 0;
                if (curled && dist < 280f) return false;
                if (dist >= 220f && dist <= 1100f) return true;
                return dist < 220f && !curled ? null : false;
            }
            return null;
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
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.PowerBall)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.PowerBall), owner);
                return;
            }

            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float damage = data.Effect1Amount[rank] + ap * data.Coefficient;
            float slow = -data.Effect2Amount[rank] / 100f;
            // Effect5 is the starting move-speed percent (3). The ramp (+5% per 0.25s) is script logic.
            float moveSpeed = data.Effect5Amount[rank] / 100f;
            float duration = data.Effect4Amount[rank];
            AddBuff(attacker, owner, new Buffs.PowerBall(damage, slow, moveSpeed, rank), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            SetSlotSpellCooldownTime(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 1);
        }
    }

    public class DefensiveBallCurl : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => 0f;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            // Don't cancel an active Powerball before colliding with an enemy.
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.PowerBall)) > 0)
            {
                bool inMelee = false;
                foreach (var enemy in GetUnitsInArea(owner, owner.Position3D, 260f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
                {
                    if (enemy is Champion && !enemy.Stats.IsDead) { inMelee = true; break; }
                }
                if (!inMelee) return false;
            }
            if (target == owner)
            {
                foreach (var enemy in GetUnitsInArea(owner, owner.Position3D, 650f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
                {
                    if (enemy is Champion && !enemy.Stats.IsDead) return true;
                }
                return false;
            }
            if (target is Champion c) return System.Numerics.Vector2.Distance(owner.Position, c.Position) <= 350f;
            if (target is NeutralMinion) return System.Numerics.Vector2.Distance(owner.Position, target.Position) <= 300f;
            return false;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float armor = data.Effect1Amount[rank];
            float returned = data.Effect2Amount[rank];
            float ratio = data.Effect4Amount[rank] / 100f;
            float duration = data.Effect3Amount[rank];
            AddBuff(attacker, owner, new Buffs.DefensiveBallCurl(armor, returned, ratio, rank), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class DefensiveBallCurlCancel : SpellScript
    {
        public override bool BotUsesRecast => false;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is Champion c && System.Numerics.Vector2.Distance(owner.Position, c.Position) > 550f)
            {
                return true;
            }
            return false;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            SpellBuffRemove(owner, nameof(Buffs.DefensiveBallCurl), owner);
        }
    }

    public class PuncturingTaunt : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => 0f;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float duration = data.Effect1Amount[rank];
            float armorShred = -data.Effect2Amount[rank];
            BreakSpellShields(target);
            AddBuff(attacker, target, new Buffs.PuncturingTauntArmorDebuff(armorShred), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
            ApplyTaunt(attacker, target, duration);
        }
    }

    public class Tremors2 : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => (spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 3)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient) * 4f;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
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
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 375f;
            AddBuff(attacker, owner, new Buffs.Tremors2(damage, radius), 1, 1, data.Effect3Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class PowerBall : BuffScript
    {
        private readonly float damage;
        private readonly float slow;
        private readonly int rank;
        private float moveSpeed;
        private int modelId;
        private bool hit;
        private float rampTimer;

        public PowerBall(float damage = 0, float slow = 0, float moveSpeed = 0.03f, int rank = 1)
        {
            this.damage = damage;
            this.slow = slow;
            this.moveSpeed = moveSpeed;
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "ArmordilloSpin.troy", "Powerball_buf.troy" },
            AutoBuffActivateEffectFlags = EffCreate.UPDATE_ORIENTATION,
            BuffName = "PowerBall",
            BuffTextureName = "Armordillo_Powerball.dds",
            SpellToggleSlot = 1,
        };

        public override void OnActivate()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.DefensiveBallCurl)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.DefensiveBallCurl), (ObjAIBase)owner);
            }
            SetCanAttack(owner, false);
            modelId = PushCharacterData("RammusPB", owner, false);
            SealSpellSlot(2, SpellSlotType.SpellSlots, (ObjAIBase)owner, true, SpellbookType.SPELLBOOK_CHAMPION);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            PopCharacterData(owner, modelId);
            SpellEffectCreate(out _, out _, "PowerBallStop.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            float cooldown = owner is ObjAIBase rammus
                ? rammus.Spells.Q.Data.Cooldown[System.Math.Clamp(rank, 1, 5)]
                : 10f;
            cooldown *= 1f + GetPercentCooldownMod(owner);
            SetSlotSpellCooldownTime((ObjAIBase)owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, cooldown);
            // Only E was sealed, and an unlearned E stays sealed.
            if (((ObjAIBase)owner).Spells.E.Level > 0)
            {
                SealSpellSlot(2, SpellSlotType.SpellSlots, (ObjAIBase)owner, false, SpellbookType.SPELLBOOK_CHAMPION);
            }
        }

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            if (ExecutePeriodically(0.25f, ref rampTimer, false))
            {
                moveSpeed += 0.05f;
            }
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeed);
        }

        public override void OnUpdateActions()
        {
            if (hit)
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }

            bool collide = false;
            foreach (AttackableUnit unit in GetUnitsInArea((ObjAIBase)owner, owner.Position3D, 200,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                if (ShouldCollide(unit))
                {
                    collide = true;
                    break;
                }
            }
            if (!collide)
            {
                return;
            }

            hit = true;
            foreach (AttackableUnit unit in GetUnitsInArea((ObjAIBase)owner, owner.Position3D, 325,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes, default, true))
            {
                if (ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                SpellEffectCreate(out _, out _, "PowerballHit.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, unit, default, default, false, false, false, false, false);
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                AddBuff(attacker, unit, new Buffs.PowerBallSlow(slow), 1, 1, 3,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                AddBuff(attacker, unit, new Buffs.PowerballStun(), 1, 1, 0.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
            }
        }

        private bool ShouldCollide(AttackableUnit unit)
        {
            if (ApiFunctionManager.IsWard(unit))
            {
                return false;
            }
            if (!GetStealthed(unit) || unit is Champion)
            {
                return true;
            }
            return CanSeeTarget(owner, unit);
        }
    }

    public class PowerBallSlow : BuffScript
    {
        private readonly float slow;

        public PowerBallSlow(float slow = 0)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "GLOBAL_SLOW.TROY" },
            BuffName = "PowerballSlow",
            BuffTextureName = "Armordillo_Powerball.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnActivate()
        {
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slow);
        }
    }

    public class PowerballStun : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PowerballStun",
            BuffTextureName = "Armordillo_Powerball.dds",
        };

        public override void OnActivate()
        {
            // 100 units at speed 200 ends with the 0.5 s stun; a longer push would hold the target for its whole length.
            MoveAway(owner, attacker.Position3D, 200, 10, 100, 0, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 100, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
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
            SetCanCast(owner, false);
            SetCanMove(owner, false);
        }
    }

    public class DefensiveBallCurl : BuffScript
    {
        private readonly float armor;
        private readonly float damageReturn;
        private readonly float armorRatio;
        private readonly int rank;
        private int modelId;
        private EffectEmitter particle;

        public DefensiveBallCurl(float armor = 0, float damageReturn = 0, float armorRatio = 0.1f, int rank = 1)
        {
            this.armor = armor;
            this.damageReturn = damageReturn;
            this.armorRatio = armorRatio;
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DefensiveBallCurl",
            BuffTextureName = "Armordillo_ShellBash.dds",
            SpellToggleSlot = 2,
        };

        public override void OnActivate()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.PowerBall)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.PowerBall), (ObjAIBase)owner);
            }
            var rammus = (ObjAIBase)owner;
            modelId = PushCharacterData("RammusDBC", owner, false);
            SetSpell(rammus, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.DefensiveBallCurlCancel));
            SpellEffectCreate(out particle, out _, "DefensiveBallCurl_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            SetSlotSpellCooldownTime(rammus, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 1);
        }

        public override void OnDeactivate(bool expired)
        {
            var rammus = (ObjAIBase)owner;
            PopCharacterData(owner, modelId);
            SpellEffectCreate(out _, out _, "DBC_out.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            particle?.SetToRemove();
            // Swap back first: the cancel spell in the slot has no cooldown of its own.
            SetSpell(rammus, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.DefensiveBallCurl));
            float baseCd = rammus.Spells.W.Data.Cooldown[System.Math.Clamp(rank, 1, 5)];
            float remaining = System.Math.Max(0, baseCd * (1f + GetPercentCooldownMod(owner)) - lifeTime);
            SetSlotSpellCooldownTime(rammus, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, remaining);
        }

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, armor);
            IncFlatSpellBlockMod(owner, armor);
        }

        public override void OnBeingHit(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss
                || !ApiFunctionManager.IsValidEnemyTarget((ObjAIBase)owner, attacker))
            {
                return;
            }
            float returned = damageReturn + GetArmor(owner) * armorRatio;
            ApplyDamage((ObjAIBase)owner, attacker, returned, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, (ObjAIBase)owner);
            SpellEffectCreate(out _, out _, "Thornmail_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, attacker, default, default, attacker, default, default, false, false, false, false, false);
        }
    }

    public class PuncturingTauntArmorDebuff : BuffScript
    {
        private readonly float armorDebuff;

        public PuncturingTauntArmorDebuff(float armorDebuff = 0)
        {
            this.armorDebuff = armorDebuff;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PuncturingTaunt",
            BuffTextureName = "Armordillo_ScaledPlating.dds",
            PopupMessage = new[] { "game_floatingtext_Taunted" },
        };

        public override void OnDeactivate(bool expired)
        {
            SpellBuffRemove(owner, "Taunt", attacker);
        }

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, armorDebuff);
        }
    }

    public class Tremors2 : BuffScript
    {
        private readonly float damage;
        private readonly float radius;
        private EffectEmitter tremorsFx;
        private float tickTimer;
        // Units already shaken: a spell shield stops one pulse, not the whole cast.
        private readonly System.Collections.Generic.HashSet<AttackableUnit> shaken = new();

        public Tremors2(float damage = 0, float radius = 375f)
        {
            this.damage = damage;
            this.radius = radius;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Tremors2",
            BuffTextureName = "Armordillo_RecklessCharge.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out tremorsFx, out _, "Tremors_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            Pulse();
        }

        public override void OnDeactivate(bool expired)
        {
            tremorsFx?.SetToRemove();
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1, ref tickTimer, false))
            {
                Pulse();
            }
        }

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie)
        {
            tremorsFx?.SetToRemove();
        }

        private void Pulse()
        {
            foreach (AttackableUnit unit in GetUnitsInArea((ObjAIBase)owner, owner.Position3D, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectBuildings | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectTurrets, default, true))
            {
                if (shaken.Add(unit)) BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
            }
        }
    }

    // Passive — Spiked Shell. Converts 25% of Armor into Attack Damage.
    public class SpikedShell : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Spiked Shell",
            BuffTextureName = "Armordillo_ScavengeArmor.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            float bonusAd = GetArmor(owner) * 0.25f;
            IncFlatPhysicalDamageMod(owner, bonusAd);
        }

        public override void OnUpdateActions()
        {
            SetBuffToolTipVar(1, GetArmor(owner) * 0.25f);
        }
    }
}

namespace CharScripts
{
    public class CharScriptRammus : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [0, 2, 3];    // Q -> E -> R (W defensive curl handled defensively)
        public override int[]? BotSkillOrder => [2, 1, 0];      // Max E -> W -> Q
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.25f;

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.SpikedShell(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnUpdateActions()
        {
            int wLevel = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            float ratio = wLevel > 0 ? owner.Spells.W.Data.Effect4Amount[System.Math.Clamp(wLevel, 1, 5)] / 100f : 0.1f;
            SetSpellToolTipVar(GetArmor(owner) * ratio, 1, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
