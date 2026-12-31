// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Morgana).
// Numbers come from the 4.20 spell data: DarkBindingMissile.ini, TormentedSoil.ini, BlackShield.ini, SoulShackles.ini.
// EffectNAmount is 1-based (index 0 is EffectNLevel0Amount).
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Q — Dark Binding. Spell1 on Morgana is DarkBindingMissile; the missile is the spell data.
    public class DarkBindingMissile : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (GetStealthed(target) && target is not Champion && !CanSeeTarget(owner, target))
            {
                return;
            }
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            DestroyMissile(missileNetworkID);
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            AddBuff(attacker, target, new Buffs.DarkBindingMissile(), 1, 1, data.Effect2Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.SNARE, 0, true, false, false);
        }
    }

    // ExtraSpell1. Same hit, in case this slot is the one that connects.
    public class DarkBinding : DarkBindingMissile
    {
    }

    // W — Tormented Soil. Damage per second, dealt in two halves, lerps from Effect5 to Effect6 by missing health.
    public class TormentedSoil : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 center = GetSpellTargetPos(spell);
            AddBuff(attacker, owner, new Buffs.TormentedSoil(center, data.Effect2Amount[rank], data.Effect5Amount[rank], data.Effect6Amount[rank], data.Coefficient, data.Coefficient2),
                5, 1, 5, BuffAddType.STACKS_AND_OVERLAPS, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // E — Black Shield.
    public class BlackShield : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float shield = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            AddBuff(attacker, target, new Buffs.BlackShield(shield), 1, 1, data.Effect2Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.SPELL_IMMUNITY, 0, true, false, false);
        }
    }

    // R — Soul Shackles. Only enemy champions. Chains break if they leave the radius.
    public class SoulShackles : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        private const float TetherRange = 625f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true, // done below, before the damage
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast()
        {
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, TetherRange,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (unit is Champion)
                {
                    return true;
                }
            }
            return false;
        }

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float stun = data.Effect2Amount[rank];
            AddBuff(owner, owner, new Buffs.SoulShacklesOwner(), 1, 1, 3, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, TetherRange,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (unit is not Champion)
                {
                    continue;
                }
                Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS.BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                AddBuff(attacker, unit, new Buffs.SoulShackles(damage, stun), 1, 1, 3,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }
    }
}

namespace Buffs
{
    public class DarkBindingMissile : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "DarkBinding_tar.troy" },
            BuffName = "Dark Binding",
            BuffTextureName = "FallenAngel_DarkBinding.dds",
            PopupMessage = new[] { "game_floatingtext_Snared" },
        };

        public override void OnActivate()
        {
            SetCanMove(owner, false);
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetCanMove(owner, false);
        }
    }

    public class TormentedSoil : BuffScript
    {
        private readonly Vector3 center;
        private readonly float tickInterval;
        private readonly float minDamage;
        private readonly float maxDamage;
        private readonly float minRatio;
        private readonly float maxRatio;
        private float nextTick;
        private int ticks;
        // Units this pool has already hurt: a spell shield stops one tick of it, not every one.
        private readonly HashSet<AttackableUnit> struck = new();
        private EffectEmitter? green;
        private EffectEmitter? red;

        public TormentedSoil(Vector3 center = default, float tickInterval = 0.5f, float minDamage = 0, float maxDamage = 0, float minRatio = 0, float maxRatio = 0)
        {
            this.center = center;
            this.tickInterval = tickInterval;
            this.minDamage = minDamage;
            this.maxDamage = maxDamage;
            this.minRatio = minRatio;
            this.maxRatio = maxRatio;
        }

        // The pool stays on the ground when Morgana dies.
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TormentedSoil",
            BuffTextureName = "FallenAngel_TormentedSoil.dds",
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            TeamId team = GetTeamID_CS(owner);
            SpellEffectCreate(out green, out red, "TormentedSoil_green_tar.troy", "TormentedSoil_red_tar.troy", team, 280, 0, TeamId.TEAM_UNKNOWN, default, default, false, default, default, center, owner, default, default, false, false, false, false, false);
            nextTick = GetGameTime();
            Pulse();
        }

        public override void OnDeactivate(bool expired)
        {
            green?.SetToRemove();
            red?.SetToRemove();
        }

        public override void OnUpdateActions()
        {
            if (ticks >= 5f / tickInterval || GetGameTime() < nextTick)
            {
                return;
            }
            Pulse();
        }

        private void Pulse()
        {
            ticks++;
            nextTick += tickInterval;
            float ap = GetFlatMagicDamageMod(attacker);
            foreach (var unit in GetUnitsInArea(attacker, center, 280,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                float missing = 0f;
                float maxHealth = GetMaxHealth(unit);
                if (maxHealth > 0)
                {
                    missing = System.Math.Clamp((maxHealth - unit.Stats.CurrentHealth) / maxHealth, 0f, 1f);
                }
                float damage = (minDamage + (maxDamage - minDamage) * missing + ap * (minRatio + (maxRatio - minRatio) * missing)) * tickInterval;
                if (struck.Add(unit)) Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS.BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
            }
        }
    }

    public class BlackShield : BuffScript
    {
        private float shieldHealth;

        public BlackShield(float shieldHealth = 0)
        {
            this.shieldHealth = shieldHealth;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Morgana_Base_E_Tar.troy" },
            BuffName = "Black Shield",
            BuffTextureName = "FallenAngel_BlackShield.dds",
            OnPreDamagePriority = 2,
            DoOnPreDamageInExpirationOrder = true,
        };

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            if (owner.Team == attacker.Team)
            {
                return true;
            }
            if (type is BuffType.FEAR or BuffType.CHARM or BuffType.SILENCE or BuffType.SLEEP or BuffType.SLOW
                or BuffType.SNARE or BuffType.STUN or BuffType.TAUNT or BuffType.BLIND or BuffType.SUPPRESSION
                or BuffType.KNOCKUP or BuffType.KNOCKBACK or BuffType.FLEE or BuffType.POLYMORPH)
            {
                return false;
            }
            return true;
        }

        public override void OnActivate()
        {
            ApplyAssistMarker(attacker, owner, 10);
            IncreaseShield(owner, shieldHealth, true, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (shieldHealth > 0)
            {
                RemoveShield(owner, shieldHealth, true, false);
            }
        }

        public override void OnUpdateActions()
        {
            if (shieldHealth <= 0)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType != DamageType.DAMAGE_TYPE_MAGICAL || shieldHealth <= 0 || damageAmount <= 0)
            {
                return;
            }
            float absorbed = System.Math.Min(shieldHealth, damageAmount);
            shieldHealth -= absorbed;
            damageAmount -= absorbed;
            ReduceShield(owner, absorbed, true, false);
        }
    }

    public class SoulShacklesOwner : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SoulShackles",
            BuffTextureName = "FallenAngel_Purgatory.dds",
        };
    }

    public class SoulShackles : BuffScript
    {
        private readonly float breakDamage;
        private readonly float breakStun;
        private bool broken;
        private float nextCheck;
        private EffectEmitter? beam;

        public SoulShackles(float breakDamage = 0, float breakStun = 1.5f)
        {
            this.breakDamage = breakDamage;
            this.breakStun = breakStun;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "SoulShackle_buf.troy", "Morgana_Base_R_Tar.troy" },
            BuffName = "Soul Shackles",
            BuffTextureName = "FallenAngel_Purgatory.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out beam, out _, "Morgana_Base_R_Beam.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, attacker, "spine", default, owner, "spine", default, false, default, default, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            beam?.SetToRemove();
            if (!broken && expired && !IsDead(owner) && !IsDead(attacker))
            {
                ApplyDamage(attacker, owner, breakDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                ApplyStun(attacker, owner, breakStun);
            }
        }

        public override void OnUpdateStats()
        {
            if (!broken)
            {
                IncPercentMultiplicativeMovementSpeedMod(owner, -0.2f);
            }
        }

        public override void OnUpdateActions()
        {
            if (broken || GetGameTime() < nextCheck)
            {
                return;
            }
            nextCheck = GetGameTime() + 0.25f;
            bool breakChain = IsDead(attacker) || IsDead(owner)
                || SpellBuffCount(attacker, nameof(SoulShacklesOwner), attacker) == 0
                || DistanceBetweenObjects(owner, attacker) > 625f;
            if (breakChain)
            {
                broken = true;
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class EmpathizeAura : BuffScript
    {
        private static readonly float[] VampByLevel =
        {
            0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f,
            0.15f, 0.15f, 0.15f, 0.15f, 0.15f, 0.15f,
            0.20f, 0.20f, 0.20f, 0.20f, 0.20f, 0.20f,
        };

        private float vamp = 0.10f;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Empathize",
            BuffTextureName = "FallenAngel_Empathize.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            Refresh();
        }

        public override void OnLevelUp()
        {
            Refresh();
        }

        public override void OnUpdateStats()
        {
            IncPercentSpellVampMod(owner, vamp);
        }

        private void Refresh()
        {
            int lvl = System.Math.Clamp(GetLevel(owner), 1, VampByLevel.Length);
            vamp = VampByLevel[lvl - 1];
            SetBuffToolTipVar(1, vamp * 100f);
        }
    }
}

namespace CharScripts
{
    public class CharScriptMorgana : CharScript
    {
        public override string? BotCombatStyle => "Enchanter";
        public override int[]? BotOffenseOrder => [0, 1, 3];    // Q -> W -> R; exclude E
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.25f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.40f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.EmpathizeAura(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
