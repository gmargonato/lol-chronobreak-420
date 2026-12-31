// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Fiora).
// Numbers come from the 4.20 spell data: FioraQ.ini, FioraRiposte.ini, FioraFlurry.ini, FioraDance.ini.
// EffectNAmount is 1-based (index 0 is EffectNLevel0Amount). Cooldown[rank] is CooldownN.
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public static class FioraKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral;

        public const SpellDataFlags EnemyChamps = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

        public static Vector2 StopShort(AttackableUnit from, AttackableUnit to)
        {
            Vector2 delta = to.Position - from.Position;
            float dist = delta.Length();
            if (dist < 1f)
            {
                return to.Position;
            }
            float travel = System.MathF.Max(0f, dist - from.CollisionRadius - to.CollisionRadius);
            return from.Position + delta / dist * travel;
        }

        public static void Lunge(ObjAIBase caster, AttackableUnit victim, int rank, float speed)
        {
            var data = caster.Spells.Q.Data;
            bool second = GetBuffCountFromCaster(caster, caster, nameof(Buffs.FioraQCD)) > 0;
            float bonusAd = GetTotalAttackDamage(caster) - GetBaseAttackDamage(caster);
            float damage = data.Effect1Amount[rank] + bonusAd * data.Coefficient;
            if (second)
            {
                SpellBuffRemove(caster, nameof(Buffs.FioraQCD), caster);
                float manaCost = data.ManaCost[rank];
                if (manaCost > 0f)
                {
                    IncPAR(caster, manaCost, PrimaryAbilityResourceType.MANA);
                }
            }
            else
            {
                AddBuff(caster, caster, new Buffs.FioraQCD(), 1, 1, data.Effect2Amount[rank],
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                CreateTimer(0.05f, () =>
                {
                    if (GetBuffCountFromCaster(caster, caster, nameof(Buffs.FioraQCD)) > 0)
                    {
                        SetSlotSpellCooldownTime(caster, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0.5f);
                    }
                }, false);
            }

            Vector2 dest = StopShort(caster, victim);
            if (Vector2.Distance(caster.Position, dest) < 15f)
            {
                BreakSpellShields(victim);
                ApplyDamage(caster, victim, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, caster);
                return;
            }

            AddBuff(caster, caster, new Buffs.FioraQDash(victim, damage), 1, 1, 2f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            FaceDirection(caster, victim.Position3D);
            PlayAnimation("Spell1", 1f, caster, false, false, false);
            caster.DashToLocation(dest, speed, 0, false, true);
        }
    }

    public class FioraQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            float speed = spell.Data.MissileSpeed > 1f ? spell.Data.MissileSpeed : 2200f;
            FioraKit.Lunge(owner, target, rank, speed);
        }
    }

    public class FioraQLunge : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float speed = owner.Spells.Q.Data.MissileSpeed > 1f ? owner.Spells.Q.Data.MissileSpeed : 2200f;
            FioraKit.Lunge(owner, target, rank, speed);
        }
    }

    public class FioraRiposte : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target == owner)
            {
                foreach (var enemy in GetUnitsInArea(owner, owner.Position3D, 600f, FioraKit.EnemyChamps, default, true))
                {
                    if (enemy is Champion && !enemy.Stats.IsDead) return true;
                }
                return false;
            }
            if (target is Champion c)
            {
                return System.Numerics.Vector2.Distance(owner.Position, c.Position) <= 350f;
            }
            return false;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
            CastingBreaksStealth = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            AddBuff(attacker, owner, new Buffs.FioraRiposte(), 1, 1, spell.Data.Effect2Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class FioraRiposteMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            var data = owner.Spells.W.Data;
            int rank = System.Math.Clamp(owner.Spells.W.Level, 1, 5);
            // Reflect uses the parent W spell (Effect3 + Coefficient AP), not the missile's own numbers.
            float damage = data.Effect3Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
        }
    }

    public class FioraRiposteMissileTower : FioraRiposteMissile
    {
    }

    public class FioraRiposteMissileTowerChs : FioraRiposteMissile
    {
    }

    public class FioraRiposteMissileTowerDom : FioraRiposteMissile
    {
    }

    public class FioraBasicAttack2 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (hitResult is HitResult.HIT_Miss or HitResult.HIT_Dodge)
            {
                return;
            }
            ApplyDamage(owner, target, GetBaseAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, owner);
        }
    }

    public class FioraBasicAttackFast : FioraBasicAttack2
    {
    }

    public class FioraFlurry : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
            CastingBreaksStealth = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            AddBuff(attacker, owner, new Buffs.FioraFlurry(), 1, 1, spell.Data.Effect2Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class FioraFlurryDummy : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    public class FioraDance : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Untargetable | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c || c == owner) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.35f || targetHp < 0.55f) return true;
            if (myHp > 0.70f && targetHp > 0.75f) return false;
            return null;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 3);
            AddBuff(attacker, owner, new Buffs.FioraDance(target, rank), 1, 1, 3f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell2. FioraDanceStrike.ini is self-targeted, so casting it at a victim would hit Fiora:
    // Buffs.FioraDance deals the strikes itself.
    public class FioraDanceStrike : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    public class FioraQDash : BuffScript
    {
        readonly AttackableUnit _victim;
        readonly float _damage;
        bool _done;

        public FioraQDash(AttackableUnit victim = null, float damage = 0)
        {
            _victim = victim;
            _damage = damage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FioraQDash",
            BuffTextureName = "Fiora_Lunge.dds",
        };

        public override void OnActivate()
        {
            SetGhosted(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetGhosted(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            SetGhosted(owner, false);
        }

        public override void OnMoveSuccess()
        {
            Land();
        }

        public override void OnMoveFailure()
        {
            _done = true;
            SpellBuffRemoveCurrent(owner);
        }

        void Land()
        {
            if (_done || _victim == null)
            {
                return;
            }
            _done = true;
            if (!IsDead(_victim))
            {
                float gap = owner.CollisionRadius + _victim.CollisionRadius + 125f;
                if (Vector2.Distance(owner.Position, _victim.Position) <= gap)
                {
                    var caster = (ObjAIBase)owner;
                    BreakSpellShields(_victim);
                    ApplyDamage(caster, _victim, _damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, caster);
                }
            }
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class FioraQCD : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FioraQCD",
            BuffTextureName = "Fiora_Lunge.dds",
        };

        public override void OnDeactivate(bool expired)
        {
            if (owner is not ObjAIBase fiora)
            {
                return;
            }
            int rank = System.Math.Clamp(fiora.Spells.Q.Level, 1, 5);
            float cd = fiora.Spells.Q.Data.Cooldown[rank] * (1f + GetPercentCooldownMod(fiora));
            CreateTimer(0.05f, () =>
            {
                // A first Lunge cast in those 50 ms owns the slot again: leave its recast open.
                if (GetBuffCountFromCaster(fiora, fiora, nameof(FioraQCD)) == 0)
                {
                    SetSlotSpellCooldownTime(fiora, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, cd);
                }
            }, false);
        }
    }

    public class FioraRiposte : BuffScript
    {
        bool _used;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FioraRiposte",
            BuffTextureName = "Fiora_Parry.dds",
            AutoBuffActivateEffect = new[] { "Fiora_Parry_buf.troy" },
            AutoBuffActivateAttachBoneName = new[] { "C_BUFFBONE_GLB_CHEST_LOC" },
        };

        public override void OnBeingHit(ObjAIBase hitter, ref float damageAmount, DamageType damageType, DamageSource damageSource, HitResult hitResult)
        {
            if (_used || damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || owner is not ObjAIBase fiora
                || !CanBeParried(hitter))
            {
                return;
            }
            _used = true;
            damageAmount = 0;
            CancelAutoAttack(hitter, true);
            int rank = System.Math.Clamp(fiora.Spells.W.Level, 1, 5);
            SpellCast(fiora, hitter, hitter.Position3D, hitter.Position3D, 3, SpellSlotType.ExtraSlots, rank, true, false, false, false, false, false);
            SpellBuffRemoveCurrent(owner);
        }

        // Riposte works against champions, large monsters and large minions.
        static bool CanBeParried(ObjAIBase hitter) =>
            hitter is Champion
            || (hitter.CharData.UnitTags & (UnitTag.Monster_Large | UnitTag.Monster_Epic
                | UnitTag.Minion_Lane_Siege | UnitTag.Minion_Lane_Super)) != 0;
    }

    public class FioraRiposteBuff : BuffScript
    {
        readonly float _bonusAd;

        public FioraRiposteBuff(float bonusAd = 0)
        {
            _bonusAd = bonusAd;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FioraRiposteBuff",
            BuffTextureName = "Fiora_Parry.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            IncFlatPhysicalDamageMod(owner, _bonusAd);
        }
    }

    public class FioraFlurry : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FioraFlurry",
            BuffTextureName = "Fiora_BurstofSpeed.dds",
            AutoBuffActivateEffect = new[] { "Fiora_Flurry_AS.troy" },
            AutoBuffActivateAttachBoneName = new[] { "BUFFBONE_GLB_WEAPON_1" },
        };

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase fiora)
            {
                return;
            }
            int rank = System.Math.Clamp(fiora.Spells.E.Level, 1, 5);
            IncPercentAttackSpeedMod(owner, fiora.Spells.E.Data.Effect1Amount[rank] / 100f);
        }

        public override void OnLaunchAttack(AttackableUnit target)
        {
            AddDummy();
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellName is nameof(Spells.FioraQ) or nameof(Spells.FioraQLunge))
            {
                AddDummy();
            }
        }

        void AddDummy()
        {
            if (owner is not ObjAIBase fiora)
            {
                return;
            }
            int rank = System.Math.Clamp(fiora.Spells.E.Level, 1, 5);
            var data = fiora.Spells.E.Data;
            float duration = data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : 3f;
            int maxStacks = data.Effect5Amount[rank] > 0f ? (int)data.Effect5Amount[rank] : 3;
            AddBuff(fiora, fiora, new FioraFlurryDummy(), maxStacks, 1, duration,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class FioraFlurryDummy : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FioraFlurryDummy",
            BuffTextureName = "Fiora_BurstofSpeed.dds",
            AutoBuffActivateEffect = new[] { "Fiora_Flurry_MS.troy" },
            AutoBuffActivateAttachBoneName = new[] { "root" },
        };

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase fiora)
            {
                return;
            }
            int rank = System.Math.Clamp(fiora.Spells.E.Level, 1, 5);
            float bonus = fiora.Spells.E.Data.Effect3Amount[rank] / 100f;
            IncPercentMovementSpeedMod(owner, bonus);
        }
    }

    public class FioraDance : BuffScript
    {
        readonly AttackableUnit _primary;
        readonly int _rank;
        readonly HashSet<uint> _struck = new();
        int _done;
        float _next = 0.35f;

        public FioraDance(AttackableUnit primary = null, int rank = 1)
        {
            _primary = primary;
            _rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FioraDance",
            BuffTextureName = "Fiora_DanceofDeath.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            Lock(true);
            PlayAnimation("Spell4", 1f, owner, false, true, true);
            Strike();
        }

        public override void OnUpdateStats()
        {
            Lock(true);
        }

        public override void OnUpdateActions()
        {
            if (lifeTime < _next)
            {
                return;
            }
            _next += 0.35f;
            Strike();
        }

        public override void OnDeactivate(bool expired)
        {
            Lock(false);
            UnlockAnimation(owner, true);
        }

        void Strike()
        {
            if (owner is not ObjAIBase fiora)
            {
                return;
            }
            var data = fiora.Spells.R.Data;
            int strikes = data.Effect1Amount[_rank] > 0 ? (int)data.Effect1Amount[_rank] : 5;
            var pool = GetUnitsInArea(fiora, fiora.Position3D, 400f, Spells.FioraKit.EnemyChamps)
                .Where(unit => unit is Champion && ApiFunctionManager.IsValidEnemyTarget(fiora, unit))
                .ToList();
            bool primaryUp = _primary != null && ApiFunctionManager.IsValidEnemyTarget(fiora, _primary);
            if (_done >= strikes || (!primaryUp && pool.Count == 0))
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            _done++;
            // The first and last strikes go to the primary target; a dead one hands the rest to the others.
            AttackableUnit victim = _primary;
            bool bookend = _done == 1 || _done == strikes;
            if (pool.Count > 0 && (!primaryUp || !bookend))
            {
                victim = pool[System.Random.Shared.Next(pool.Count)];
            }
            Hit(fiora, victim);
            if (_done >= strikes)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        void Hit(ObjAIBase fiora, AttackableUnit target)
        {
            var data = fiora.Spells.R.Data;
            float bonusAd = GetTotalAttackDamage(fiora) - GetBaseAttackDamage(fiora);
            float damage = data.Effect2Amount[_rank] + bonusAd * data.Coefficient;
            if (!_struck.Add(target.NetId))
            {
                damage *= data.Effect3Amount[_rank] > 0f ? data.Effect3Amount[_rank] / 100f : 0.4f;
            }

            Vector2 delta = target.Position - fiora.Position;
            float dist = delta.Length();
            Vector2 land = dist < 1f
                ? target.Position
                : target.Position + delta / dist * (target.CollisionRadius + 175f);
            TeleportToPosition(fiora, land.ToVector3(fiora.Position3D.Y));
            FaceDirection(fiora, target.Position3D);
            SpellEffectCreate(out _, out _, "Fiora_Dance_tar.troy", default, GetTeamID_CS(fiora), 10, 0,
                TeamId.TEAM_UNKNOWN, default, fiora, false, target, default, default, target, default, default, true, false, false, false, false);
            BreakSpellShields(target);
            // Attack damage source: every strike applies on-hit effects. Not ApplyDamage: for attack damage it reuses the
            // result of the last basic attack on this target, so after a blinded or dodged one every strike would miss.
            target.TakeDamage(fiora, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK,
                DamageResultType.RESULT_NORMAL, ignoreDamageCrit: true);
        }

        void Lock(bool state)
        {
            if (owner is not ObjAIBase fiora)
            {
                return;
            }
            for (int slot = 0; slot < 4; slot++)
            {
                SealSpellSlot(slot, SpellSlotType.SpellSlots, fiora, state, SpellbookType.SPELLBOOK_CHAMPION);
            }
            SealSpellSlot(0, SpellSlotType.SummonerSpellSlots, fiora, state, SpellbookType.SPELLBOOK_SUMMONER);
            SealSpellSlot(1, SpellSlotType.SummonerSpellSlots, fiora, state, SpellbookType.SPELLBOOK_SUMMONER);
            SetCanMove(owner, !state);
            SetCanAttack(owner, !state);
            SetGhosted(owner, state);
            SetTargetable(owner, !state);
        }
    }

    public class FioraDuelistHotParticle : BuffScript
    {
        float _tick;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FioraDuelistHotParticle",
            BuffTextureName = "Fiora_Duelist.dds",
            AutoBuffActivateEffect = new[] { "Fiora_heal_buf.troy" },
            AutoBuffActivateAttachBoneName = new[] { "root" },
        };

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1f, ref _tick, true) && !IsDead(owner))
            {
                IncHealth(owner, (7f + GetLevel(owner)) / 6f, owner);
            }
        }
    }

    public class FioraDuelistHotParticle2 : BuffScript
    {
        float _tick;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FioraDuelistHotParticle2",
            BuffTextureName = "Fiora_Duelist.dds",
            AutoBuffActivateEffect = new[] { "Fiora_heal2_buf.troy" },
            AutoBuffActivateAttachBoneName = new[] { "root" },
        };

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(1f, ref _tick, true) && !IsDead(owner))
            {
                IncHealth(owner, (7f + GetLevel(owner)) / 6f, owner);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptFiora : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [0, 2, 3];    // Q -> E -> R (W riposte handled defensively)
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.30f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            RefreshParryAd();
        }

        public override void OnLevelUpSpell(int slot)
        {
            if (slot == 1)
            {
                RefreshParryAd();
            }
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageAmount <= 0f || target == null || target.Team == owner.Team
                || ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            if (target is Champion)
            {
                if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.FioraDuelistHotParticle2)) > 0)
                {
                    SpellBuffRemove(owner, nameof(Buffs.FioraDuelistHotParticle2), owner);
                    AddBuff(owner, owner, new Buffs.FioraDuelistHotParticle(), 4, 2, 6f,
                        BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                }
                else
                {
                    AddBuff(owner, owner, new Buffs.FioraDuelistHotParticle(), 4, 1, 6f,
                        BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                }
            }
            else if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.FioraDuelistHotParticle)) == 0)
            {
                AddBuff(owner, owner, new Buffs.FioraDuelistHotParticle2(), 1, 1, 6f,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            if (target is not Champion || owner.Spells.E.Level <= 0)
            {
                return;
            }
            SetSlotSpellCooldownTime(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0f);
        }

        public override void OnAssist(ObjAIBase attacker, AttackableUnit target)
        {
            if (target is not Champion || owner.Spells.E.Level <= 0)
            {
                return;
            }
            int rank = System.Math.Clamp(owner.Spells.E.Level, 1, 5);
            float halfBase = owner.Spells.E.Data.Cooldown[rank] * 0.5f;
            float current = GetSlotSpellCooldownTime(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            SetSlotSpellCooldownTime(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, System.MathF.Max(0f, current - halfBase));
        }

        void RefreshParryAd()
        {
            int rank = owner.Spells.W.Level;
            if (rank <= 0)
            {
                return;
            }
            rank = System.Math.Clamp(rank, 1, 5);
            float bonus = owner.Spells.W.Data.Effect1Amount[rank];
            AddBuff(owner, owner, new Buffs.FioraRiposteBuff(bonus), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}
