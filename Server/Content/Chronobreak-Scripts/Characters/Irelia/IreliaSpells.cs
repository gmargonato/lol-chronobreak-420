// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Irelia).
// Numbers come from the 4.20 spell data: IreliaGatotsu.ini, IreliaHitenStyle.ini,
// IreliaEquilibriumStrike.ini, IreliaTranscendentBlades.ini.
// EffectNAmount is 1-based (index 0 is EffectNLevel0Amount).
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public static class IreliaKit
    {
        public const SpellDataFlags EnemyChamps = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

        public static readonly float[] TenacityByNearby = { 0f, 0.10f, 0.25f, 0.40f };

        public static void SetAnims(AttackableUnit unit, string suffix)
        {
            foreach (string name in new[] { "Attack1", "Attack2", "Crit", "Idle1", "Run" })
            {
                OverrideAnimation(name, name + suffix, unit);
            }
        }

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
    }

    public class IreliaGatotsu : SpellScript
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
            float damage = spell.Data.Effect1Amount[rank] + GetTotalAttackDamage(owner);
            float speed = owner.Stats.MoveSpeed.Total + 1400f;
            Vector2 dest = IreliaKit.StopShort(owner, target);
            if (Vector2.Distance(owner.Position, dest) < 15f)
            {
                Buffs.IreliaGatotsuDash.Payoff(owner, target, damage);
                return;
            }
            AddBuff(owner, owner, new Buffs.IreliaGatotsuDash(target, damage), 1, 1, 2f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            FaceDirection(owner, target.Position3D);
            PlayAnimation("Spell1", 1f, owner, false, false, false);
            owner.DashToLocation(dest, speed, 0, false, true);
        }
    }

    public class IreliaHitenStyle : SpellScript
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
            SpellBuffRemove(owner, nameof(Buffs.IreliaHitenStyle), owner);
            int rank = System.Math.Clamp(level, 1, 5);
            float heal = spell.Data.Effect1Amount[rank] * 2f;
            float trueDamage = spell.Data.Effect2Amount[rank];
            AddBuff(owner, owner, new Buffs.IreliaHitenStyleCharged(trueDamage, heal), 1, 1, 6f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class IreliaEquilibriumStrike : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            float ap = GetFlatMagicDamageMod(owner);
            float damage = spell.Data.Effect1Amount[rank] + ap * spell.Data.Coefficient;
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            float duration = spell.Data.Effect2Amount[rank];
            if (GetHealthPercent(target) >= GetHealthPercent(owner))
            {
                ApplyStun(owner, target, duration);
            }
            else
            {
                AddBuff(owner, target, new Buffs.IreliaEquilibriumStrikeSlow(-0.6f), 1, 1, duration,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }

    public class IreliaTranscendentBlades : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "IreliaTranscendentBladesSpell", Range: 1200);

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
            Vector3 pos = GetCastSpellTargetPos(spell);
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.IreliaTranscendentBladesSpell)) == 0)
            {
                float cooldown = spell.Data.Cooldown[rank];
                AddBuff(owner, owner, new Buffs.IreliaTranscendentBlades(cooldown), 1, 1, 10f,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                AddBuff(owner, owner, new Buffs.IreliaTranscendentBladesSpell(), 4, 4, 10f,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                PlayAnimation("Spell4", 1.5f, owner, false, true, true);
                CreateTimer(0.5f, () => UnlockAnimation(owner, true), false);
            }
            int count = GetBuffCountFromCaster(owner, owner, nameof(Buffs.IreliaTranscendentBladesSpell));
            SpellCast(owner, default, pos, pos, 0, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false);
            SpellBuffRemove(owner, nameof(Buffs.IreliaTranscendentBladesSpell), owner);
            if (count <= 1)
            {
                SpellBuffRemove(owner, nameof(Buffs.IreliaTranscendentBlades), owner);
            }
            else
            {
                CreateTimer(0.05f, () =>
                {
                    if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.IreliaTranscendentBladesSpell)) > 0)
                    {
                        SetSlotSpellCooldownTime(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0.5f);
                    }
                }, false);
            }
        }
    }

    public class IreliaTranscendentBladesSpell : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Team == owner.Team || IsDead(target))
            {
                return;
            }
            var data = owner.Spells.R.Data;
            int rank = System.Math.Clamp(level, 1, 3);
            float ap = GetFlatMagicDamageMod(owner);
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float damage = data.Effect1Amount[rank] + ap * data.Coefficient + bonusAd * data.Coefficient2;
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            float heal = damage * (target is Champion ? 0.25f : 0.10f);
            IncHealth(owner, heal, owner);
        }
    }
}

namespace Buffs
{
    public class IreliaGatotsuDash : BuffScript
    {
        readonly AttackableUnit _victim;
        readonly float _damage;
        bool _done;

        public IreliaGatotsuDash(AttackableUnit victim = null, float damage = 0)
        {
            _victim = victim;
            _damage = damage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "IreliaGatotsuDash",
            BuffTextureName = "Irelia_Bladesurge.dds",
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
            if (_done)
            {
                return;
            }
            _done = true;
            if (owner is ObjAIBase irelia && _victim != null)
            {
                float gap = owner.CollisionRadius + _victim.CollisionRadius + 125f;
                if (!IsDead(_victim) && Vector2.Distance(owner.Position, _victim.Position) <= gap)
                {
                    Payoff(irelia, _victim, _damage);
                }
            }
            SpellBuffRemoveCurrent(owner);
        }

        public override void OnMoveFailure()
        {
            _done = true;
            SpellBuffRemoveCurrent(owner);
        }

        public static void Payoff(ObjAIBase irelia, AttackableUnit victim, float damage)
        {
            ApplyDamage(irelia, victim, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, irelia);
            if (IsDead(victim))
            {
                SetSlotSpellCooldownTime(irelia, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0);
                IncPAR(irelia, 35f, PrimaryAbilityResourceType.MANA);
            }
            else if (victim is Champion)
            {
                IssueOrder(irelia, OrderType.AttackTo, null, victim);
            }
        }
    }

    public class IreliaHitenStyle : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "IreliaHitenStyle",
            BuffTextureName = "Irelia_HitenStyleReady.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            Spells.IreliaKit.SetAnims(owner, "b");
        }

        public override void OnDeactivate(bool expired)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(IreliaHitenStyleCharged)) == 0)
            {
                Spells.IreliaKit.SetAnims(owner, "");
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || owner is not ObjAIBase irelia)
            {
                return;
            }
            int rank = System.Math.Clamp(irelia.Spells.W.Level, 1, 5);
            IncHealth(owner, irelia.Spells.W.Data.Effect1Amount[rank], owner);
        }
    }

    public class IreliaHitenStyleCharged : BuffScript
    {
        readonly float _trueDamage;
        readonly float _heal;

        public IreliaHitenStyleCharged(float trueDamage = 0, float heal = 0)
        {
            _trueDamage = trueDamage;
            _heal = heal;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "IreliaHitenStyleCharged",
            BuffTextureName = "Irelia_HitenStyle.dds",
            AutoBuffActivateEffect = new[] { "irelia_hitenStyle_activate.troy" },
            AutoBuffActivateAttachBoneName = new[] { "BUFFBONE_CSTM_WEAPON_1" },
        };

        public override void OnActivate()
        {
            Spells.IreliaKit.SetAnims(owner, "c");
        }

        public override void OnDeactivate(bool expired)
        {
            Spells.IreliaKit.SetAnims(owner, "");
            if (owner is ObjAIBase irelia && irelia.Spells.W.Level > 0)
            {
                AddBuff(irelia, irelia, new IreliaHitenStyle(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || owner is not ObjAIBase irelia)
            {
                return;
            }
            if (target is not BaseTurret)
            {
                ApplyDamage(irelia, target, _trueDamage, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, irelia);
            }
            IncHealth(owner, _heal, owner);
        }
    }

    public class IreliaEquilibriumStrikeSlow : BuffScript
    {
        readonly float _slow;

        public IreliaEquilibriumStrikeSlow(float slow = -0.6f)
        {
            _slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "IreliaEquilibriumStrike",
            BuffTextureName = "Wolfman_SeverArmor.dds",
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            AutoBuffActivateAttachBoneName = new[] { "head" },
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, _slow);
        }
    }

    public class IreliaTranscendentBlades : BuffScript
    {
        readonly float _cooldown;

        public IreliaTranscendentBlades(float cooldown = 60f)
        {
            _cooldown = cooldown;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "IreliaTranscendentBlades",
            BuffTextureName = "Irelia_TranscendentBladesReady.dds",
            NonDispellable = true,
            AutoBuffActivateEffect = new[]
            {
                "Irelia_ult_dagger_active_04.troy",
                "Irelia_ult_dagger_active_04.troy",
                "Irelia_ult_dagger_active_04.troy",
                "Irelia_ult_dagger_active_04.troy",
            },
            AutoBuffActivateAttachBoneName = new[]
            {
                "BUFFBONE_CSTM_DAGGER1",
                "BUFFBONE_CSTM_DAGGER2",
                "BUFFBONE_CSTM_DAGGER4",
                "BUFFBONE_CSTM_DAGGER5",
            },
        };

        public override void OnActivate()
        {
            if (owner is not ObjAIBase irelia)
            {
                return;
            }
            SetTargetingType(3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, TargetingType.Location, irelia);
            SetPARCostInc(irelia, 3, SpellSlotType.SpellSlots, -100f, PrimaryAbilityResourceType.MANA);
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is not ObjAIBase irelia)
            {
                return;
            }
            SetTargetingType(3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, TargetingType.SelfAOE, irelia);
            SetPARCostInc(irelia, 3, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
            SpellBuffRemove(owner, nameof(IreliaTranscendentBladesSpell), irelia);
            float cooldown = _cooldown * (1f + GetPercentCooldownMod(irelia));
            CreateTimer(0.1f, () =>
            {
                SetSlotSpellCooldownTime(irelia, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, cooldown);
            }, false);
        }
    }

    public class IreliaTranscendentBladesSpell : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "IreliaTranscendentBladesSpell",
            BuffTextureName = "Irelia_TranscendentBladesReady.dds",
        };
    }

    public class IreliaIonianDuelist : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "IreliaIonianDuelist",
            BuffTextureName = "Irelia_IonianFervor.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase irelia || IsDead(irelia))
            {
                return;
            }
            int nearby = GetUnitsInArea(irelia, irelia.Position3D, 1400f, Spells.IreliaKit.EnemyChamps)
                .Count(unit => unit is Champion && !IsDead(unit));
            int index = System.Math.Clamp(nearby, 0, 3);
            irelia.Stats.Tenacity.IncPercentBonus(Spells.IreliaKit.TenacityByNearby[index]);
        }
    }
}

namespace CharScripts
{
    public class CharScriptIrelia : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [0, 2, 1, 3]; // Q -> E -> W -> R
        public override int[]? BotSkillOrder => [1, 2, 0];      // Max W -> E -> Q
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.30f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.IreliaIonianDuelist(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            if (owner.Spells.W.Level > 0)
            {
                AddBuff(owner, owner, new Buffs.IreliaHitenStyle(), 1, 1, 25000f,
                    BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }

        public override void OnLevelUpSpell(int slot)
        {
            if (slot != 1)
            {
                return;
            }
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.IreliaHitenStyle)) == 0
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.IreliaHitenStyleCharged)) == 0)
            {
                AddBuff(owner, owner, new Buffs.IreliaHitenStyle(), 1, 1, 25000f,
                    BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }
    }
}
