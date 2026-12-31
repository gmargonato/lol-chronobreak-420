// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Mordekaiser).
// Numbers come from the 4.20 spell data: MordekaiserMaceOfSpades.ini, MordekaiserCreepingDeathCast.ini,
// MordekaiserSyphonOfDestruction.ini, MordekaiserChildrenOfTheGrave.ini.
// P (Iron Man), Q, E (cone), and R follow 4.20.
// W (Creeping Death) is a custom rankable passive (sealed slot): 3 hits/casts on enemy champions
// or large/epic monsters raise the shard storm around Mordekaiser. W does not feed Iron Man.
// EffectNAmount is 1-based (index 0 is EffectNLevel0Amount).
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using GameServerCore;
using GameServerCore.Enums;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public static class MordeKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral;

        // A hair over 4 s, so the fourth tick lands before the buff ends.
        public const float StormSeconds = 4.02f;

        private const float ChampionShieldShare = 0.35f;
        private const float NonChampionShieldShare = 0.175f;

        /// <summary>Enemy champions and large or epic monsters feed the passive W storm.</summary>
        public static bool FeedsStorm(ObjAIBase morde, AttackableUnit unit) =>
            unit is Champion champion ? champion.Team != morde.Team
            : unit is NeutralMinion && (unit.CharData.UnitTags & (UnitTag.Monster_Large | UnitTag.Monster_Epic)) != 0;

        /// <summary>One stack toward W's storm (only when W is learned); three raise or refresh it.</summary>
        public static void GainStormStack(ObjAIBase morde)
        {
            if (morde.Spells.W.Level <= 0 || IsDead(morde))
            {
                return;
            }
            AddBuff(morde, morde, new Buffs.MordekaiserCreepingDeathStacks(), 3, 1, 4f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COUNTER, 0, true, false, false);
            if (GetBuffCountFromCaster(morde, morde, nameof(Buffs.MordekaiserCreepingDeathStacks)) >= 3)
            {
                AddBuff(morde, morde, new Buffs.MordekaiserCreepingDeath(), 1, 1, StormSeconds,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }

        /// <summary>Spends health without dropping Mordekaiser below 1 HP. Does not trigger Iron Man absorption.</summary>
        public static void SpendHealth(ObjAIBase morde, float cost)
        {
            if (cost <= 0f)
            {
                return;
            }
            float curHp = GetHealth(morde);
            if (cost >= curHp)
            {
                cost = System.MathF.Max(0f, curHp - 1f);
            }
            if (cost > 0f)
            {
                IncHealth(morde, -cost, morde);
            }
        }

        /// <summary>Feeds Iron Man shield bar from post-mitigation damage dealt (35% champs, 17.5% non-champs).</summary>
        public static void AddShield(ObjAIBase morde, AttackableUnit victim, float damageDealt)
        {
            if (damageDealt <= 0f || IsDead(morde))
            {
                return;
            }
            float share = victim is Champion ? ChampionShieldShare : NonChampionShieldShare;
            IncPAR(morde, damageDealt * share, PrimaryAbilityResourceType.Shield);
        }

        /// <summary>Applies magic damage and feeds Iron Man with the actual health taken.</summary>
        public static float ApplyDamageWithShield(ObjAIBase morde, AttackableUnit victim, float amount, DamageSource source)
        {
            float before = GetHealth(victim);
            ApplyDamage(morde, victim, amount, DamageType.DAMAGE_TYPE_MAGICAL, source, 1, 0, 0, false, false, morde);
            float dealt = before - System.MathF.Max(0f, GetHealth(victim));
            AddShield(morde, victim, dealt);
            return dealt;
        }

        /// <summary>R drain: deals magic damage, heals Mordekaiser for health taken, and feeds Iron Man.</summary>
        public static void Leech(ObjAIBase morde, AttackableUnit victim, float amount)
        {
            float dealt = ApplyDamageWithShield(morde, victim, amount, DamageSource.DAMAGE_SOURCE_SPELLPERSIST);
            if (dealt > 0f && !IsDead(morde))
            {
                IncHealth(morde, dealt, morde);
            }
        }
    }

    public class MordekaiserMaceOfSpades : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
            CastingBreaksStealth = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            MordeKit.SpendHealth(owner, spell.Data.Effect3Amount[rank]);
            CancelAutoAttack(owner, true);
            AddBuff(owner, owner, new Buffs.MordekaiserMaceOfSpades(), 1, 1, 10f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            CreateTimer(0.05f, () =>
            {
                if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.MordekaiserMaceOfSpades)) > 0)
                {
                    SetSlotSpellCooldownTime(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0);
                }
            }, false);
        }
    }

    public class MordekaiserNukeOfTheBeast : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        // Set by the Mace of Spades swing that launches the splash.
        internal float Damage;

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (!ApiFunctionManager.IsValidEnemyTarget(owner, target))
            {
                return;
            }
            BreakSpellShields(target);
            MordeKit.ApplyDamageWithShield(owner, target, Damage, DamageSource.DAMAGE_SOURCE_SPELLAOE);
        }
    }

    // W is a rankable passive (sealed slot). Kept empty so the older converted script does not take its place.
    public class MordekaiserCreepingDeathCast : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            DoesntBreakShields = true,
            NotSingleTargetSpell = true,
        };
    }

    // ExtraSpell2: the old ally cast. Kept empty so the older converted script does not take its place.
    public class MordekaiserCreepingDeath : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // E: stock 4.20 cone (Siphon of Destruction). Restores HP cost, deals 70/115/160/205/250 + 0.6 AP,
    // feeds Iron Man (post-mitigation), and grants at most 1 W storm stack per cast.
    public class MordekaiserSyphonOfDestruction : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        private bool _stormStackGiven;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            _stormStackGiven = false;
            int rank = System.Math.Clamp(level, 1, 5);
            MordeKit.SpendHealth(owner, spell.Data.Effect1Amount[rank]);
            TeamId teamID = GetTeamID_CS(owner);
            SpellEffectCreate(out _, out _, "mordakaiser_siphonOfDestruction_self.troy", default, teamID, 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);
            SpellEffectCreate(out _, out _, "mordakeiser_hallowedStrike_self_skin.troy", default, teamID, 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (!ApiFunctionManager.IsValidEnemyTarget(owner, target))
            {
                return;
            }
            BreakSpellShields(target);
            if (!HasBuff(target, "SpellShieldMarker"))
            {
                return;
            }
            int rank = System.Math.Clamp(level, 1, 5);
            float damage = spell.Data.Effect3Amount[rank] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
            MordeKit.ApplyDamageWithShield(owner, target, damage, DamageSource.DAMAGE_SOURCE_SPELLAOE);
            if (!_stormStackGiven && MordeKit.FeedsStorm(owner, target))
            {
                _stormStackGiven = true;
                MordeKit.GainStormStack(owner);
            }
            TeamId teamID = GetTeamID_CS(owner);
            SpellEffectCreate(out _, out _, "mordakaiser_siphonOfDestruction_tar_02.troy", default, teamID, 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
            SpellEffectCreate(out _, out _, "mordakaiser_siphonOfDestruction_tar.troy", default, teamID, 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    public class MordekaiserChildrenOfTheGrave : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target is not Champion || target.Team == owner.Team || IsDead(target))
            {
                return;
            }
            int rank = System.Math.Clamp(level, 1, 3);
            float ap = GetFlatMagicDamageMod(owner);
            float fraction = (spell.Data.Effect1Amount[rank] + ap * spell.Data.Coefficient) / 100f;
            float upfront = fraction * 0.5f * GetMaxHealth(target);
            MordeKit.GainStormStack(owner);
            BreakSpellShields(target);
            AddBuff(owner, target, new Buffs.MordekaiserCOTGDot(upfront), 1, 1, 10.4f,
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
            AddBuff(owner, target, new Buffs.MordekaiserCOTGRevive(), 1, 1, 10.4f,
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.MordekaiserChildrenOfTheGrave(), 1, 1, 10.4f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // R again while the ghost follows: order it to move or attack.
    public class MordekaiserCotGGuide : SpellScript
    {
        // Bots: an order deals no damage of its own.
        public override float? BotDamage(AttackableUnit target) => 0f;

        private float botNextOrder;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            float now = GetGameTime();
            if (target is not Champion || target.Team == owner.Team || now < botNextOrder)
            {
                return false;
            }
            botNextOrder = now + 2.5f;
            return null;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Pet ghost = owner.GetPet();
            if (ghost == null || ghost.Stats.IsDead)
            {
                return;
            }
            if (target != null && target != owner && target != ghost && target.Team != owner.Team && !target.Stats.IsDead)
            {
                IssueOrder(ghost, OrderType.PetHardAttack, target.Position3D, target);
            }
            else
            {
                IssueOrder(ghost, OrderType.PetHardMove, GetSpellTargetPos(spell), null);
            }
        }
    }

    public class MordekaiserCOTGRevive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    public class MordekaiserMaceOfSpades : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserMaceOfSpades",
            BuffTextureName = "MordekaiserMaceOfSpades.dds",
            AutoBuffActivateEffect = new[] { "mordakaiser_maceOfSpades_activate.troy" },
            AutoBuffActivateAttachBoneName = new[] { "BUFFBONE_CSTM_WEAPON_1" },
        };

        public override void OnActivate()
        {
            Seal(true);
            SetDodgePiercing(owner, true);
        }

        public override void OnUpdateStats()
        {
            Seal(true);
            SetDodgePiercing(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            Seal(false);
            SetDodgePiercing(owner, false);
            if (owner is not ObjAIBase morde)
            {
                return;
            }
            int rank = System.Math.Clamp(morde.Spells.Q.Level, 1, 5);
            float cooldown = morde.Spells.Q.Data.Cooldown[rank] * (1f + GetPercentCooldownMod(morde));
            CreateTimer(0.1f, () =>
            {
                SetSlotSpellCooldownTime(morde, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, cooldown);
            }, false);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult is HitResult.HIT_Miss or HitResult.HIT_Dodge
                || ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target) || owner is not ObjAIBase morde)
            {
                return;
            }
            damageAmount = 0;
            int rank = System.Math.Clamp(morde.Spells.Q.Level, 1, 5);
            var qData = morde.Spells.Q.Data;
            float ap = GetFlatMagicDamageMod(morde);
            float damage = qData.Effect2Amount[rank] + GetTotalAttackDamage(morde) + ap * qData.Coefficient;
            var nearby = GetUnitsInArea(morde, target.Position3D, 450f, Spells.MordeKit.Enemies)
                .Where(unit => unit != target && ApiFunctionManager.IsValidEnemyTarget(morde, unit))
                .ToList();
            if (nearby.Count == 0)
            {
                damage *= 1.65f;
            }
            // The swing is an attack, so Iron Man's OnHitUnit counts a hit on its target; this is for the splash alone.
            if (!Spells.MordeKit.FeedsStorm(morde, target) && nearby.OrderBy(unit => Vector2.DistanceSquared(unit.Position, target.Position))
                    .Take(3).Any(unit => Spells.MordeKit.FeedsStorm(morde, unit)))
            {
                Spells.MordeKit.GainStormStack(morde);
            }
            BreakSpellShields(target);
            Spells.MordeKit.ApplyDamageWithShield(morde, target, damage, DamageSource.DAMAGE_SOURCE_SPELL);
            if (nearby.Count > 0)
            {
                ((Spells.MordekaiserNukeOfTheBeast)morde.Spells.Extra[2].Script).Damage = damage;
                int splashRank = rank;
                foreach (AttackableUnit unit in nearby.OrderBy(unit => Vector2.DistanceSquared(unit.Position, target.Position)).Take(3))
                {
                    SpellCast(morde, unit, unit.Position3D, unit.Position3D, 2, SpellSlotType.ExtraSlots, splashRank, true, true, false, false, false, true, target.Position3D);
                }
            }
            SpellBuffRemoveCurrent(owner);
        }

        void Seal(bool state)
        {
            if (owner is ObjAIBase morde)
            {
                SealSpellSlot(0, SpellSlotType.SpellSlots, morde, state, SpellbookType.SPELLBOOK_CHAMPION);
            }
        }
    }

    public class MordekaiserMaceOfSpadesDmg : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserMaceOfSpadesDmg",
            BuffTextureName = "MordekaiserMaceOfSpades.dds",
        };
    }

    // W passive stack counter (uses the W icon).
    public class MordekaiserCreepingDeathStacks : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserCreepingDeathStacks",
            BuffTextureName = "MordekaiserCreepingDeath.dds",
            NonDispellable = true,
        };
    }

    // W passive storm: shard cloud around Mordekaiser, scaling with W rank.
    // Deals 24/38/52/66/80 (+0.2 AP) magic damage/s in 350 range and grants 4/5/6/7/8% move speed.
    // Does not feed Iron Man.
    public class MordekaiserCreepingDeath : BuffScript
    {
        private static readonly float[] MoveSpeedBonus = { 0f, 0.04f, 0.05f, 0.06f, 0.07f, 0.08f };
        private float _next;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserCreepingDeath",
            BuffTextureName = "MordekaiserCreepingDeath.dds",
            AutoBuffActivateEffect = new[] { "mordekaiser_creepingDeath_aura.troy" },
            AutoBuffActivateAttachBoneName = new[] { "C_BUFFBONE_GLB_CHEST_LOC" },
        };

        public override void OnActivate()
        {
            _next = GetGameTime() + 1f;
        }

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase morde || morde.Spells.W.Level <= 0)
            {
                return;
            }
            int rank = System.Math.Clamp(morde.Spells.W.Level, 1, 5);
            IncPercentMovementSpeedMod(owner, MoveSpeedBonus[rank]);
        }

        public override void OnUpdateActions()
        {
            if (GetGameTime() < _next || owner is not ObjAIBase morde || IsDead(morde) || morde.Spells.W.Level <= 0)
            {
                return;
            }
            _next += 1f;
            int rank = System.Math.Clamp(morde.Spells.W.Level, 1, 5);
            float tick = morde.Spells.W.Data.Effect2Amount[rank] + GetFlatMagicDamageMod(morde) * morde.Spells.W.Data.Coefficient;
            foreach (AttackableUnit unit in GetUnitsInArea(morde, morde.Position3D, 350f, Spells.MordeKit.Enemies).ToList())
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(morde, unit))
                {
                    continue;
                }
                ApplyDamage(morde, unit, tick, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, morde);
            }
        }
    }

    // P: Original 4.20 Iron Man. Automatic shield bar capped at 90 + 30 * level, decaying 3% of max/s.
    // Also tracks basic attack hits to trigger W's 3-hit passive storm.
    public class MordekaiserIronMan : BuffScript
    {
        private float _maxShield;
        private float _next = 1f;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserIronMan",
            BuffTextureName = "Mordekaiser_IronMan.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            _maxShield = CalcMaxShield();
            SetBuffToolTipVar(1, _maxShield);
            SetBuffToolTipVar(2, 35f);
            ClearShield();
        }

        public override void OnResurrect()
        {
            ClearShield();
        }

        public override void OnUpdateStats()
        {
            _maxShield = CalcMaxShield();
            IncFlatPARPoolMod(owner, _maxShield - GetMaxPAR(owner, PrimaryAbilityResourceType.Shield), PrimaryAbilityResourceType.Shield);
        }

        public override void OnUpdateActions()
        {
            if (lifeTime < _next)
            {
                return;
            }
            _next += 1f;
            SetBuffToolTipVar(1, _maxShield);
            SetBuffToolTipVar(2, 35f);
            if (!IsDead(owner))
            {
                IncPAR(owner, -_maxShield * 0.03f, PrimaryAbilityResourceType.Shield);
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageAmount <= 0f)
            {
                return;
            }
            float currentShield = GetPAR(owner, PrimaryAbilityResourceType.Shield);
            if (currentShield <= 0f)
            {
                return;
            }
            float absorbed = System.MathF.Min(currentShield, damageAmount);
            IncPAR(owner, -absorbed, PrimaryAbilityResourceType.Shield);
            damageAmount -= absorbed;
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource == DamageSource.DAMAGE_SOURCE_ATTACK && hitResult is not (HitResult.HIT_Miss or HitResult.HIT_Dodge)
                && owner is ObjAIBase morde && Spells.MordeKit.FeedsStorm(morde, target))
            {
                Spells.MordeKit.GainStormStack(morde);
            }
        }

        private float CalcMaxShield()
        {
            int level = owner is Champion champion ? System.Math.Clamp(champion.Experience.Level, 1, 18) : GetLevel(owner);
            return 90f + 30f * level;
        }

        private void ClearShield()
        {
            float current = GetPAR(owner, PrimaryAbilityResourceType.Shield);
            if (current != 0f)
            {
                IncPAR(owner, -current, PrimaryAbilityResourceType.Shield);
            }
        }
    }

    public class MordekaiserChildrenOfTheGrave : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserChildrenOfTheGrave",
            BuffTextureName = "Mordekaiser_COTG.dds",
        };
    }

    // While the ghost lives: 20% of its champion's AP and AD, and R commands it.
    public class MordekaiserCOTGSelf : BuffScript
    {
        readonly Pet _ghost;
        readonly float _attackDamage;
        readonly float _abilityPower;
        readonly float _cooldownEnd;

        public MordekaiserCOTGSelf(Pet ghost = null, float attackDamage = 0, float abilityPower = 0, float cooldownEnd = 0)
        {
            _ghost = ghost;
            _attackDamage = attackDamage;
            _abilityPower = abilityPower;
            _cooldownEnd = cooldownEnd;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserCOTGSelf",
            BuffTextureName = "Mordekaiser_COTG.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            IncFlatPhysicalDamageMod(owner, _attackDamage);
            IncFlatMagicDamageMod(owner, _abilityPower);
        }

        public override void OnUpdateActions()
        {
            if (_ghost == null || _ghost.Stats.IsDead)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is not ObjAIBase morde)
            {
                return;
            }
            SetSpell(morde, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.MordekaiserChildrenOfTheGrave));
            morde.Spells.R.SetCooldown(System.MathF.Max(0f, _cooldownEnd - GetGameTime()));
        }
    }

    public class MordekaiserCOTGDot : BuffScript
    {
        readonly float _upfront;
        bool _struck;
        float _next = 1f;
        int _ticks;

        EffectEmitter _mark;

        public MordekaiserCOTGDot(float upfront = 0)
        {
            _upfront = upfront;
        }

        // The ghost helmet over the cursed champion.
        public override void OnActivate()
        {
            SpellEffectCreate(out _mark, out _, "mordekeiser_cotg_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(_mark);
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserCOTGDot",
            BuffTextureName = "Mordekaiser_COTG.dds",
            IsDeathRecapSource = true,
        };

        public override void OnUpdateActions()
        {
            // Not in OnActivate: a kill there came before the revive buff and R's cooldown, so no ghost rose.
            if (!_struck && attacker is ObjAIBase caster && !IsDead(owner))
            {
                _struck = true;
                Spells.MordeKit.Leech(caster, owner, _upfront);
            }
            if (_ticks >= 10 || lifeTime < _next || attacker is not ObjAIBase morde || IsDead(owner))
            {
                return;
            }
            _next += 1f;
            _ticks++;
            Spells.MordeKit.Leech(morde, owner, _upfront * 0.1f);
        }
    }

    public class MordekaiserCOTGRevive : BuffScript
    {
        bool _spawned;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserCOTGRevive",
            BuffTextureName = "Mordekaiser_COTG.dds",
        };

        public override void OnDeath(ObjAIBase killer, ref bool becomeZombie)
        {
            if (_spawned || owner is not Champion dead)
            {
                return;
            }
            _spawned = true;
            Pet ghost = CloneUnitPet(dead, nameof(MordekaiserCOTGPet), 30f, dead.Position3D, 0, 0, false);
            SetFullHealth(ghost);
            IssueOrder(ghost, OrderType.AttackMove, ghost.Position3D, null);
            if (attacker is not ObjAIBase morde)
            {
                return;
            }
            // R commands the ghost while it lasts; the cooldown keeps running underneath.
            float cooldownEnd = GetGameTime() + morde.Spells.R.CurrentCooldown;
            var stats = new MordekaiserCOTGSelf(ghost, GetTotalAttackDamage(dead) * 0.2f, GetFlatMagicDamageMod(dead) * 0.2f, cooldownEnd);
            AddBuff(morde, morde, stats, 1, 1, 30f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SetSpell(morde, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.MordekaiserCotGGuide));
            morde.Spells.R.SetCooldown(0);
        }
    }

    public class MordekaiserCOTGPet : BuffScript
    {
        EffectEmitter _skin;
        EffectEmitter _ring;

        public override void OnActivate()
        {
            SpellEffectCreate(out _skin, out _, "mordekeiser_cotg_skin.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            SpellEffectCreate(out _ring, out _, "mordekaiser_cotg_ring.troy", default, GetTeamID_CS(owner), 500, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(_skin);
            SpellEffectRemove(_ring);
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserCOTGPet",
            BuffTextureName = "Mordekaiser_COTG.dds",
            IsPetDurationBuff = true,
        };
    }
}

namespace CharScripts
{
    public class CharScriptMordekaiser : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [2, 0, 1, 3];
        public override int[]? BotSkillOrder => [2, 0, 1];
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.35f;

        private const int WSlot = 1;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.MordekaiserIronMan(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            SealW();
        }

        public override void OnUpdateActions()
        {
            if (owner is ObjAIBase morde && !morde.Spells.W.Sealed)
            {
                SealW();
            }
        }

        public override void OnDeactivate()
        {
            SealSpellSlot(WSlot, SpellSlotType.SpellSlots, owner, false, SpellbookType.SPELLBOOK_CHAMPION);
        }

        private void SealW()
        {
            SealSpellSlot(WSlot, SpellSlotType.SpellSlots, owner, true, SpellbookType.SPELLBOOK_CHAMPION);
        }
    }
}
