// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Mordekaiser).
// Numbers come from the 4.20 spell data: MordekaiserMaceOfSpades.ini, MordekaiserCreepingDeathCast.ini,
// MordekaiserSyphonOfDestruction.ini, MordekaiserChildrenOfTheGrave.ini.
// The passive, W and E (claws and pull) are a custom rework, not 4.20.
// EffectNAmount is 1-based (index 0 is EffectNLevel0Amount).
using GameServerCore;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public static class MordeKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral;

        /// <summary>Enemy champions and large or epic monsters feed the passive storm.</summary>
        public static bool FeedsStorm(ObjAIBase morde, AttackableUnit unit) =>
            unit is Champion champion ? champion.Team != morde.Team
            : unit is NeutralMinion && (unit.CharData.UnitTags & (UnitTag.Monster_Large | UnitTag.Monster_Epic)) != 0;

        /// <summary>One stack; three raise the storm, and hits during it keep it up. Call once per attack or cast.</summary>
        public static void GainStormStack(ObjAIBase morde)
        {
            AddBuff(morde, morde, new Buffs.MordekaiserIronMan(), 3, 1, 4f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COUNTER, 0, true, false, false);
            if (GetBuffCountFromCaster(morde, morde, nameof(Buffs.MordekaiserIronMan)) >= 3)
            {
                AddBuff(morde, morde, new Buffs.MordekaiserCreepingDeath(), 1, 1, StormSeconds,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }

        // A hair over 4 s, so the fourth tick lands before the buff ends.
        public const float StormSeconds = 4.02f;

        public static void Leech(ObjAIBase morde, AttackableUnit victim, float amount)
        {
            float before = GetHealth(victim);
            ApplyDamage(morde, victim, amount, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST, 1, 0, 0, false, false, morde);
            // Heals for the health actually taken (after resists and shields).
            float dealt = before - System.MathF.Max(0f, GetHealth(victim));
            if (dealt > 0f && !IsDead(morde))
            {
                IncHealth(morde, dealt, morde);
            }
        }
    }

    public class MordekaiserMaceOfSpades : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
            CastingBreaksStealth = true,
        };

        public override void SelfExecute()
        {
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
            ApplyDamage(owner, target, Damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
        }
    }

    // W: the resource bar becomes a shield. Pressing again trades what is left of the shield for health.
    public class MordekaiserCreepingDeathCast : SpellScript
    {
        private static readonly float[] HealShare = { 0f, 0.35f, 0.375f, 0.40f, 0.425f, 0.45f };
        private Buffs.MordekaiserCreepingDeathShield shield;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
            NotSingleTargetSpell = true,
        };

        // A bot trades the shield back only when it needs the health.
        public override bool? BotWantsCast(AttackableUnit target) =>
            Held ? GetHealth(owner) < GetMaxHealth(owner) * 0.7f : null;

        private bool Held => GetBuffCountFromCaster(owner, owner, nameof(Buffs.MordekaiserCreepingDeathShield)) > 0;

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            if (Held)
            {
                IncHealth(owner, shield.Remaining * HealShare[rank], owner);
                SpellBuffRemove(owner, nameof(Buffs.MordekaiserCreepingDeathShield), owner);
                return;
            }

            float stored = GetPAR(owner, PrimaryAbilityResourceType.Shield);
            IncPAR(owner, -stored, PrimaryAbilityResourceType.Shield);
            float amount = System.MathF.Max(stored, GetMaxHealth(owner) * 0.05f);
            // The cooldown counts from this cast. It waits until the shield is gone, so that W stays pressable.
            float readyAt = GetGameTime() + owner.Spells.W.CurrentCooldown;
            owner.Spells.W.SetCooldown(0.25f);
            shield = new Buffs.MordekaiserCreepingDeathShield(amount, readyAt);
            AddBuff(owner, owner, shield, 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, true);
        }
    }

    // ExtraSpell2: the old ally cast. Kept empty so the older converted script does not take its place.
    public class MordekaiserCreepingDeath : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // E: claws rise in a circle at the mouse and drag enemies towards him.
    public class MordekaiserSyphonOfDestruction : SpellScript
    {
        // From the press, so that there is time to step out of the circle.
        private const float RiseSeconds = 0.5f;
        private const float ClawSeconds = 0.7f;
        private const float PullDistance = 250f;
        private const float PullSpeed = 1000f;

        private int _casts;
        private int _swung;

        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: RiseSeconds);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            // The claws break spell shields when they rise, not when E is cast.
            DoesntBreakShields = true,
        };

        public override void Init(Chronobreak.GameServer.GameObjects.SpellNS.Spell spell, ObjAIBase owner)
        {
            base.Init(spell, owner);
            ApiEventManager.OnSpellCast.AddListener(this, spell, _ => Press());
        }

        private void Press()
        {
            int cast = ++_casts;
            ObjAIBase morde = owner;
            Vector3 spot = GetSpellTargetPos(spell);
            SpellEffectCreate(out var greenWarn, out var redWarn, "Swain_shadowGrasp_warning_green.troy",
                "Swain_shadowGrasp_warning_red.troy", morde.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, morde, false,
                default, default, spot, default, default, spot, false, false, false, false, false);
            CreateTimer(RiseSeconds, () =>
            {
                greenWarn?.SetToRemove();
                redWarn?.SetToRemove();
                // A swing that was interrupted raises nothing.
                if (_swung == cast && !morde.Stats.IsDead)
                {
                    Rise(spot);
                }
            }, false, false);
        }

        public override void SelfExecute()
        {
            _swung = _casts;
        }

        private void Rise(Vector3 spot)
        {
            ObjAIBase morde = owner;
            int rank = System.Math.Clamp(spell.Level, 1, 5);
            float damage = spell.Data.Effect3Amount[rank] + GetFlatMagicDamageMod(morde) * spell.Data.Coefficient;

            SpellEffectCreate(out var claws, out _, "SwainShadowGraspRootTemp.troy", default, morde.Team, 10, 0,
                TeamId.TEAM_UNKNOWN, default, morde, false, default, default, spot, default, default, spot,
                false, false, false, false, false);
            CreateTimer(ClawSeconds, () => SpellEffectRemove(claws), false, false);

            // Thresh's wave, rolling back towards Mordekaiser. No caster: the package would take Mordekaiser's skin
            // number, and only Thresh's base skin is preloaded.
            Vector2 centre = spot.ToVector2();
            Vector2 back = morde.Position - centre;
            back = back.LengthSquared() > 1f ? Vector2.Normalize(back) : Vector2.UnitX;
            var wave = new EffectEmitter("Thresh", "Thresh_E_mis.troy", null!, position: centre,
                orientation: new Vector3(back.X, 0, back.Y), lifetime: ClawSeconds, flags: FXFlags.GivenDirection,
                team: morde.Team);
            GameServerLib.Services.SpecialEffectService.SpawnFx([wave], morde.NetId);

            bool hit = false;
            bool feeds = false;
            foreach (AttackableUnit unit in GetUnitsInArea(morde, spot, spell.Data.CastRadius[0], MordeKit.Enemies, default, true).ToList())
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(morde, unit))
                {
                    continue;
                }
                // A spell shield refuses the marker, and with it blocks the damage and the pull.
                BreakSpellShields(unit);
                if (!HasBuff(unit, "SpellShieldMarker"))
                {
                    continue;
                }
                hit = true;
                feeds |= MordeKit.FeedsStorm(morde, unit);
                SpellEffectCreate(out _, out _, "mordakaiser_siphonOfDestruction_tar.troy", default, GetTeamID_CS(morde), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, morde, false, unit, default, default, unit, default, default, true, false, false, false, false);
                ApplyDamage(morde, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, morde);
                Pull(morde, unit);
            }
            if (hit)
            {
                AddBuff(morde, morde, new Buffs.MordekaiserSyphonParticle(), 1, 1, 0.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            if (feeds)
            {
                MordeKit.GainStormStack(morde);
            }
        }

        // Towards where he stands now, stopping at his edge.
        private void Pull(ObjAIBase morde, AttackableUnit unit)
        {
            if (IsDead(unit) || !unit.IsDisplaceable || ApiFunctionManager.IsWard(unit)
                || (unit.CharData.UnitTags & UnitTag.Monster_Epic) != 0)
            {
                return;
            }
            Vector2 to = morde.Position - unit.Position;
            float gap = to.Length();
            float distance = System.MathF.Min(PullDistance, gap - morde.CollisionRadius - unit.CollisionRadius);
            if (distance <= 0f)
            {
                return;
            }
            // Units immune to crowd control refuse the knock and stay.
            AddBuff(morde, unit, new Buffs.MordekaiserSyphonPull(), 1, 1, distance / PullSpeed,
                BuffAddType.REPLACE_EXISTING, BuffType.KNOCKBACK, 0, true, false, true);
            if (HasBuff(unit, nameof(Buffs.MordekaiserSyphonPull)))
            {
                unit.DashToLocation(unit.Position + to / gap * distance, PullSpeed, 0, false, false);
            }
        }
    }

    public class MordekaiserChildrenOfTheGrave : SpellScript
    {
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
            // The swing is an attack, so the passive counts a hit on its target; this is for the splash alone.
            if (!Spells.MordeKit.FeedsStorm(morde, target) && nearby.OrderBy(unit => Vector2.DistanceSquared(unit.Position, target.Position))
                    .Take(3).Any(unit => Spells.MordeKit.FeedsStorm(morde, unit)))
            {
                Spells.MordeKit.GainStormStack(morde);
            }
            BreakSpellShields(target);
            ApplyDamage(morde, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, morde);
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

    // The passive storm: the old W cloud around Mordekaiser, one tick a second that grows with his level.
    public class MordekaiserCreepingDeath : BuffScript
    {
        const float FirstLevelDamage = 24f;
        const float LastLevelDamage = 80f;
        const float SpeedBonus = 0.05f;

        float _next;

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
            IncPercentMovementSpeedMod(owner, SpeedBonus);
        }

        public override void OnUpdateActions()
        {
            if (GetGameTime() < _next || owner is not ObjAIBase morde || IsDead(morde))
            {
                return;
            }
            _next += 1f;
            int level = morde is Champion champion ? System.Math.Clamp(champion.Experience.Level, 1, 18) : 1;
            float tick = FirstLevelDamage + (level - 1) * (LastLevelDamage - FirstLevelDamage) / 17f
                + GetFlatMagicDamageMod(morde) * morde.Spells.W.Data.Coefficient;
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

    // W's shield. Its end, by recast, damage, time or death, starts what is left of W's cooldown.
    public class MordekaiserCreepingDeathShield : BuffScript
    {
        readonly float _amount;
        readonly float _readyAt;
        Shield _shield;

        public MordekaiserCreepingDeathShield(float amount = 0, float readyAt = 0)
        {
            _amount = amount;
            _readyAt = readyAt;
        }

        public float Remaining => _shield?.Amount ?? 0f;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserCreepingDeathShield",
            BuffTextureName = "MordekaiserCreepingDeath.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            _shield = ApiFunctionManager.AddShield((ObjAIBase)owner, owner, _amount, true, true);
        }

        public override void OnUpdateActions()
        {
            if (Remaining <= 0f)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (_shield != null)
            {
                ApiFunctionManager.RemoveShield(owner, _shield);
            }
            ((ObjAIBase)owner).Spells.W.SetCooldown(System.MathF.Max(0f, _readyAt - GetGameTime()));
        }
    }

    // E's knock. Refused by whoever is immune to crowd control, who is then not pulled.
    public class MordekaiserSyphonPull : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserSyphonPull",
            BuffTextureName = "MordekaiserSiphonOfDestruction.dds",
        };
    }

    public class MordekaiserSyphonParticle : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserSyphonParticle",
            BuffTextureName = "MordekaiserSiphonOfDestruction.dds",
            AutoBuffActivateEffect = new[] { "mordakaiser_siphonOfDestruction_self.troy" },
            AutoBuffActivateAttachBoneName = new[] { "BUFFBONE_CSTM_WEAPON_1" },
        };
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

    // The storm stacks, shown under the passive's icon.
    public class MordekaiserIronMan : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserIronMan",
            BuffTextureName = "Mordekaiser_IronMan.dds",
            NonDispellable = true,
        };
    }

    // The resource bar stores part of the damage dealt and taken, up to 30% of maximum health, for W.
    public class MordekaiserBar : BuffScript
    {
        const float CapShare = 0.3f;
        const float DealtShare = 0.45f;
        // Minions and other small targets fill the bar much more slowly.
        const float SmallDealtShare = 0.15f;
        const float TakenShare = 0.15f;
        const float OutOfCombatSeconds = 5f;

        float _cap;
        float _next = 1f;
        float _lastCombat = -OutOfCombatSeconds;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MordekaiserBar",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            _cap = GetMaxHealth(owner) * CapShare;
            SpendAll();
        }

        public override void OnResurrect()
        {
            SpendAll();
        }

        public override void OnUpdateStats()
        {
            IncFlatPARPoolMod(owner, _cap - GetMaxPAR(owner, PrimaryAbilityResourceType.Shield), PrimaryAbilityResourceType.Shield);
        }

        public override void OnUpdateActions()
        {
            // Measured here, after every health bonus of this tick is in.
            _cap = GetMaxHealth(owner) * CapShare;
            if (owner is ObjAIBase morde && morde.Spells.W.Level > 0 && morde.Spells.W.TargetingType != TargetingType.Self)
            {
                // The data aims W at an ally; it is self only now.
                morde.Spells.W.TargetingType = TargetingType.Self;
            }
            if (lifeTime < _next)
            {
                return;
            }
            _next += 1f;
            if (!IsDead(owner) && GetGameTime() - _lastCombat >= OutOfCombatSeconds)
            {
                IncPAR(owner, -0.03f * _cap, PrimaryAbilityResourceType.Shield);
            }
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (target != owner && damageAmount > 0f && owner is ObjAIBase morde)
            {
                Store(damageAmount * (Spells.MordeKit.FeedsStorm(morde, target) ? DealtShare : SmallDealtShare));
            }
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (attacker != owner && damageAmount > 0f)
            {
                Store(damageAmount * TakenShare);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource == DamageSource.DAMAGE_SOURCE_ATTACK && hitResult is not (HitResult.HIT_Miss or HitResult.HIT_Dodge)
                && owner is ObjAIBase morde && Spells.MordeKit.FeedsStorm(morde, target))
            {
                Spells.MordeKit.GainStormStack(morde);
            }
        }

        void Store(float amount)
        {
            _lastCombat = GetGameTime();
            IncPAR(owner, amount, PrimaryAbilityResourceType.Shield);
        }

        void SpendAll()
        {
            IncPAR(owner, -GetPAR(owner, PrimaryAbilityResourceType.Shield), PrimaryAbilityResourceType.Shield);
        }
    }
}

namespace CharScripts
{
    public class CharScriptMordekaiser : CharScript
    {
        private bool _preloaded;
        private bool _areaSent;

        public override void OnUpdateActions()
        {
            // E's wave is in Thresh's folder, which a client only loads when told. Not in OnActivate: nobody is
            // connected yet.
            if (!_preloaded)
            {
                _preloaded = true;
                ApiFunctionManager.PreloadCharacter("Thresh", 0);
            }
            var e = owner.Spells.E;
            if (!_areaSent && e.Level > 0)
            {
                // The client's data still aims a cone, and only a change is sent.
                _areaSent = true;
                e.TargetingType = TargetingType.Cone;
                e.TargetingType = TargetingType.Area;
            }
        }

        // A reconnecting client has neither.
        public override void OnReconnect()
        {
            _preloaded = false;
            _areaSent = false;
            OnUpdateActions();
        }

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.MordekaiserBar(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }
    }
}
