// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Master Yi).
// Numbers come from the 4.20 spell data under Characters/MasterYi/Spells:
// AlphaStrike.ini, Meditate.ini, WujuStyle.ini, Highlander.ini.
// EffectNAmount is 1-based (index 0 is EffectNLevel0Amount).
using System;
using Chronobreak.GameServer.API;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Q — Alpha Strike. The missile data cannot name a bounce spell, so the strikes are resolved together when the vanish ends.
    public class AlphaStrike : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetTotalAttackDamage(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Untargetable | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (SpellBuffCount(owner, nameof(Buffs.AlphaStrike), owner) > 0 || target == owner) return false;
            if (target is not Champion c) return null;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && System.Numerics.Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if ((myHp < 0.50f || targetHp > 0.30f) && (myHp < 0.70f || targetHp > 0.45f)) return false;
                }
            }
            return null;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true, // the strike at the end of the vanish does
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override bool CanCast()
        {
            return GetCanMove(owner);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (SpellBuffCount(owner, nameof(Buffs.AlphaStrike), owner) > 0)
            {
                return;
            }

            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float hop = data.Effect5Amount[rank];
            if (hop <= 0)
            {
                hop = 0.25f;
            }

            float radius = data.CastRadius[rank] > 0 ? data.CastRadius[rank] : 300f;
            var hits = new List<AttackableUnit> { target };
            foreach (var unit in GetUnitsInArea(owner, target.Position3D, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (unit == target || IsDead(unit) || ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                hits.Add(unit);
                if (hits.Count >= 4)
                {
                    break;
                }
            }

            float hitDamage = data.Effect1Amount[rank] + GetTotalAttackDamage(owner) * data.Coefficient;
            float duration = System.Math.Max(hop, hits.Count * hop);
            AddBuff(attacker, owner, new Buffs.AlphaStrike(target, hits.ToArray(), hitDamage, data.Effect3Amount[rank], data.Effect6Amount[rank]),
                1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell3. Damage is dealt by the vanish buff, so a real bounce cast must not strike again.
    public class AlphaStrikeBounce : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // Only shows the hop: a spell shield is broken by the damage, not by this.
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
        }
    }

    // ExtraSpell2. The vanish buff teleports on its own. This only runs if something casts the extra slot.
    public class AlphaStrikeTeleport : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (!IsDead(owner))
            {
                TeleportToPosition(owner, GetSpellTargetPos(spell));
            }
        }
    }

    // ExtraSpell1. The fourth attack's animation: one normal attack here, the passive adds the second hit.
    public class MasterYiDoubleStrike : SpellScript
    {
        public static bool ScriptedAttack;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            ApplyDamage(attacker, target, GetBaseAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, attacker);
        }
    }

    // W — Meditate. Four heals over the channel. The buff is the damage reduction.
    public class Meditate : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (myHp >= 0.60f) return false;
            if (target is Champion c && c != owner)
            {
                float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
                if (targetHp <= 0.30f && myHp >= 0.25f) return false;
                return myHp <= 0.40f;
            }
            return target == owner ? myHp <= 0.45f : myHp <= 0.50f;
        }
        private int heals;
        private float nextHeal;
        private float baseHeal;
        private float apRatio;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            ChannelDuration = 4f,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void ChannelingStart()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            baseHeal = data.Effect1Amount[rank];
            apRatio = data.Coefficient;
            heals = 0;
            nextHeal = 0;
            CancelAutoAttack(owner, true);
            AddBuff(owner, owner, new Buffs.Meditate(data.Effect3Amount[rank] / 100f), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.HEAL, 0, true, false, false);
        }

        public override void ChannelingUpdateActions()
        {
            if (heals >= 4)
            {
                return;
            }
            if (nextHeal > 0 && GetGameTime() < nextHeal)
            {
                return;
            }

            heals++;
            nextHeal = GetGameTime() + 1f;
            float maxHealth = GetMaxHealth(owner);
            float missing = maxHealth > 0 ? 1f - owner.Stats.CurrentHealth / maxHealth : 0f;
            if (missing < 0)
            {
                missing = 0;
            }
            float heal = (baseHeal + GetFlatMagicDamageMod(owner) * apRatio) * (1f + missing);
            IncHealth(owner, heal, owner);
            SpellEffectCreate(out _, out _, "Meditate_eff.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }

        public override void ChannelingCancelStop()
        {
            SpellBuffRemove(owner, nameof(Buffs.Meditate), owner);
        }

        public override void ChannelingSuccessStop()
        {
            SpellBuffRemove(owner, nameof(Buffs.Meditate), owner);
        }
    }

    // E — Wuju Style. Passive bonus AD while the strike is ready. Active is on-hit true damage.
    public class WujuStyle : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            AddBuff(owner, owner, new Buffs.WujuStyleSuperChargedVisual(), 1, 1, spell.Data.Effect5Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // R — Highlander.
    public class Highlander : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            SpellBuffRemoveType(owner, BuffType.SLOW);
            AddBuff(attacker, owner, new Buffs.Highlander(data.Effect2Amount[rank] / 100f, data.Effect3Amount[rank] / 100f, data.Effect4Amount[rank], rank),
                1, 1, data.Effect1Amount[rank], BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }

    // Passive slot. The aura itself is started from the character script.
    public class MasterYiPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    public class AlphaStrike : BuffScript
    {
        private readonly AttackableUnit primary;
        private readonly AttackableUnit[] hits;
        private readonly float hitDamage;
        private readonly float minionBonus;
        private readonly float critRatio;
        private Vector3 from;
        private int hop;

        public AlphaStrike(AttackableUnit primary = null, AttackableUnit[] hits = null, float hitDamage = 0, float minionBonus = 0, float critRatio = 0.6f)
        {
            this.primary = primary;
            this.hits = hits ?? new AttackableUnit[0];
            this.hitDamage = hitDamage;
            this.minionBonus = minionBonus;
            this.critRatio = critRatio;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Alpha Striking",
            BuffTextureName = "MasterYi_LeapStrike.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out _, out _, "MasterYi_Base_Q_Cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, owner.Position3D, default, default, owner.Position3D, true, false, false, false, false);
            Vanish(true);
        }

        public override void OnUpdateStats()
        {
            Vanish(true);
        }

        // Shows him striking one target after another. The damage still lands on all of them at the end.
        public override void OnUpdateActions()
        {
            if (hop >= hits.Length || lifeTime < hop * Buff.Duration / hits.Length)
            {
                return;
            }
            var unit = hits[hop++];
            if (unit == null || IsDead(unit))
            {
                return;
            }
            // ExtraSpell3 = AlphaStrikeBounce, his streak from one target to the next. Q's own missile shows the first.
            if (hop > 1) SpellCast((ObjAIBase)owner, unit, unit.Position3D, unit.Position3D, 2, SpellSlotType.ExtraSlots, 1, true, true, false, false, false, true, from);
            SpellEffectCreate(out _, out _, "MasterYi_Base_Q_Tar_Mark.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
            from = unit.Position3D;
        }

        public override void OnDeactivate(bool expired)
        {
            Vanish(false);
            var yi = (ObjAIBase)owner;
            float critChance = yi.Stats.CriticalChance.Total;
            foreach (var unit in hits)
            {
                if (unit == null || IsDead(unit))
                {
                    continue;
                }
                float damage = hitDamage;
                if (unit is Minion && !ApiFunctionManager.IsWard(unit))
                {
                    damage += minionBonus;
                }
                bool crit = critChance > 0 && Random.Shared.NextDouble() < critChance;
                if (crit)
                {
                    damage += GetTotalAttackDamage(yi) * critRatio;
                }
                // The damage lands here, not on a missile, so no hit effect would show by itself.
                SpellEffectCreate(out _, out _, crit ? "MasterYi_Base_Q_Crit_tar.troy" : "MasterYi_Base_Q_Tar.troy", default, yi.Team, 10, 0,
                    TeamId.TEAM_UNKNOWN, default, yi, false, unit, default, default, unit, default, default, true, false, false, false, false);
                SpellEffectCreate(out _, out _, "MasterYi_Base_Q_Hit.troy", default, yi.Team, 10, 0,
                    TeamId.TEAM_UNKNOWN, default, yi, false, unit, default, default, unit, default, default, true, false, false, false, false);
                Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS.BreakSpellShields(unit);
                ApplyDamage(yi, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, true, yi);
            }

            if (IsDead(owner) || primary == null)
            {
                return;
            }

            Vector3 dest = primary.Position3D;
            Vector3 back = owner.Position3D - dest;
            float length = back.Length();
            if (length > 1f)
            {
                dest += back / length * 75f;
            }
            TeleportToPosition(owner, dest);
            SpellEffectCreate(out _, out _, "MasterYi_Base_Q_End.troy", default, yi.Team, 10, 0,
                TeamId.TEAM_UNKNOWN, default, yi, false, yi, default, default, yi, default, default, true, false, false, false, false);
            if (primary is Champion && !IsDead(primary))
            {
                IssueOrder(owner, OrderType.AttackTo, null, primary);
            }
        }

        private void Vanish(bool active)
        {
            var yi = (ObjAIBase)owner;
            SetTargetable(owner, !active);
            SetCanAttack(owner, !active);
            SetCanMove(owner, !active);
            SetGhosted(owner, active);
            SetNoRender(owner, active);
            SealSpellSlot(0, SpellSlotType.SpellSlots, yi, active, SpellbookType.SPELLBOOK_CHAMPION);
        }
    }

    public class DoubleStrike : BuffScript
    {
        private readonly float damage;

        public DoubleStrike(float damage = 0)
        {
            this.damage = damage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Double Strike",
            BuffTextureName = "MasterYi_DoubleStrike.dds",
        };

        public override void OnActivate()
        {
            if (damage > 0 && !IsDead(owner))
            {
                // A second attack, so that on-hit effects (Wuju Style, items) apply to it too.
                Spells.MasterYiDoubleStrike.ScriptedAttack = true;
                ApplyDamage(attacker, owner, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, true, attacker);
                Spells.MasterYiDoubleStrike.ScriptedAttack = false;
                int qRank = GetSlotSpellLevel(attacker, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (qRank > 0)
                {
                    qRank = System.Math.Clamp(qRank, 1, 5);
                    float cd = GetSlotSpellCooldownTime(attacker, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                    if (cd > 0)
                    {
                        float step = attacker.Spells.Q.Data.Effect4Amount[qRank];
                        SetSlotSpellCooldownTime(attacker, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, System.Math.Max(0, cd - step));
                    }
                }
            }
        }
    }

    public class DoubleStrikeReady : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DoubleStrikeReady",
            BuffTextureName = "MasterYi_DoubleStrike.dds",
        };

        public override void OnUpdateStats() => OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, 1, false);

        public override void OnDeactivate(bool expired) => RemoveOverrideAutoAttack(owner, false);
    }

    public class DoubleStrikeStacks : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DoubleStrikeCharge",
            BuffTextureName = "DoubleStrike_Counter.dds",
        };
    }

    public class Meditate : BuffScript
    {
        private readonly float reduction;
        private bool turretHit;

        public Meditate(float reduction = 0.5f)
        {
            this.reduction = reduction;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Meditate",
            BuffTextureName = "MasterYi_Vanish.dds",
        };

        public override void OnBeingHit(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource, HitResult hitResult)
        {
            turretHit = attacker is BaseTurret;
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType == DamageType.DAMAGE_TYPE_TRUE)
            {
                turretHit = false;
                return;
            }
            float amount = turretHit && damageSource == DamageSource.DAMAGE_SOURCE_ATTACK ? reduction * 0.5f : reduction;
            turretHit = false;
            damageAmount *= 1f - amount;
        }
    }

    public class WujuStyleVisual : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Wuju Style",
            BuffTextureName = "MasterYi_SunderingStrikes.dds",
        };

        public override void OnUpdateStats()
        {
            var yi = (ObjAIBase)owner;
            int rank = GetSlotSpellLevel(yi, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank <= 0)
            {
                return;
            }
            rank = System.Math.Clamp(rank, 1, 5);
            IncPercentTotalAttackDamage(owner, yi.Spells.E.Data.Effect1Amount[rank] / 100f);
        }
    }

    public class WujuStyleSuperChargedVisual : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Wuju Style",
            BuffTextureName = "MasterYi_SunderingStrikes.dds",
        };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss
                || ApiFunctionManager.IsStructure(target))
            {
                return;
            }
            var yi = (ObjAIBase)owner;
            int rank = GetSlotSpellLevel(yi, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank <= 0)
            {
                return;
            }
            rank = System.Math.Clamp(rank, 1, 5);
            var data = yi.Spells.E.Data;
            float trueDamage = data.Effect3Amount[rank] + GetTotalAttackDamage(yi) * (data.Effect2Amount[rank] / 100f);
            ApplyDamage(yi, target, trueDamage, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, true, yi);
        }
    }

    public class Highlander : BuffScript
    {
        private readonly float attackSpeed;
        private readonly float moveSpeed;
        private readonly float extension;
        private readonly int rank;
        private EffectEmitter particle;

        public Highlander(float attackSpeed = 0, float moveSpeed = 0, float extension = 4f, int rank = 1)
        {
            this.attackSpeed = attackSpeed;
            this.moveSpeed = moveSpeed;
            this.extension = extension;
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Highlander",
            BuffTextureName = "MasterYi_InnerFocus2.dds",
        };

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            if (attacker != null && owner.Team != attacker.Team && type == BuffType.SLOW)
            {
                return false;
            }
            return true;
        }

        public override void OnActivate()
        {
            SpellBuffRemoveType(owner, BuffType.SLOW);
            string effect = rank switch
            {
                1 => "MasterYi_Base_R_Buf.troy",
                2 => "MasterYi_Base_R_Buf_Lvl2.troy",
                _ => "MasterYi_Base_R_Buf_Lvl3.troy",
            };
            SpellEffectCreate(out particle, out _, effect, default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            particle?.SetToRemove();
        }

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, attackSpeed);
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeed);
        }

        public override void OnKill(AttackableUnit target)
        {
            Extend(target);
        }

        public override void OnAssist(ObjAIBase attacker, AttackableUnit target)
        {
            Extend(target);
        }

        private void Extend(AttackableUnit victim)
        {
            if (victim is not Champion)
            {
                return;
            }
            float duration = Buff.RemainingDuration + extension;
            AddBuff((ObjAIBase)owner, owner, new Highlander(attackSpeed, moveSpeed, extension, rank), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }

    public class MasterYiPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Double Strike",
            BuffTextureName = "MasterYi_DoubleStrike.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions()
        {
            var yi = (ObjAIBase)owner;
            int rank = GetSlotSpellLevel(yi, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            bool supercharged = SpellBuffCount(owner, nameof(WujuStyleSuperChargedVisual), yi) > 0;
            float cooldown = GetSlotSpellCooldownTime(yi, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            bool visual = SpellBuffCount(owner, nameof(WujuStyleVisual), yi) > 0;
            if (rank > 0 && (supercharged || cooldown <= 0) && !visual)
            {
                AddBuff(yi, owner, new WujuStyleVisual(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
            else if ((rank <= 0 || (!supercharged && cooldown > 0)) && visual)
            {
                SpellBuffRemove(owner, nameof(WujuStyleVisual), yi);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || Spells.MasterYiDoubleStrike.ScriptedAttack)
            {
                return;
            }
            if (hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss || damageAmount <= 0)
            {
                return;
            }

            var yi = (ObjAIBase)owner;
            int stacks = SpellBuffCount(owner, nameof(DoubleStrikeStacks), yi);
            if (stacks >= 3)
            {
                // All three: SpellBuffRemove takes only one stack.
                Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS.SpellBuffRemoveStacks(owner, yi, nameof(DoubleStrikeStacks), 0);
                SpellBuffRemove(owner, nameof(DoubleStrikeReady), yi);
                float strike = damageAmount;
                if (hitResult == HitResult.HIT_Critical)
                {
                    float crit = yi.Stats.CriticalDamage.Total;
                    if (crit < 1f)
                    {
                        crit = 2f;
                    }
                    strike *= crit;
                }
                AddBuff(yi, target, new DoubleStrike(strike * 0.5f), 1, 1, 0.05f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
            else
            {
                AddBuff(yi, owner, new DoubleStrikeStacks(), 3, 1, 4f, BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                if (stacks + 1 >= 3)
                {
                    AddBuff(yi, owner, new DoubleStrikeReady(), 1, 1, 4f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                }
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptMasterYi : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [3, 2, 0];    // R -> E -> Q (W meditate handled defensively)
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.15f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.32f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.MasterYiPassive(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || Spells.MasterYiDoubleStrike.ScriptedAttack
                || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            int rank = GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank <= 0)
            {
                return;
            }
            rank = System.Math.Clamp(rank, 1, 5);
            float cooldown = GetSlotSpellCooldownTime(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (cooldown <= 0)
            {
                return;
            }
            float step = owner.Spells.Q.Data.Effect4Amount[rank];
            SetSlotSpellCooldownTime(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, System.Math.Max(0, cooldown - step));
        }

        public override void OnKill(AttackableUnit target)
        {
            ReduceBasicCooldowns(target);
        }

        public override void OnAssist(ObjAIBase attacker, AttackableUnit target)
        {
            ReduceBasicCooldowns(target);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }

        private void ReduceBasicCooldowns(AttackableUnit victim)
        {
            if (victim is not Champion)
            {
                return;
            }
            if (GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) <= 0)
            {
                return;
            }
            for (int slot = 0; slot < 3; slot++)
            {
                float cooldown = GetSlotSpellCooldownTime(owner, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                SetSlotSpellCooldownTime(owner, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, cooldown * 0.3f);
            }
        }
    }
}
