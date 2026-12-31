// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Vayne). Numbers come from spell data.
// EffectNAmount is 1-based (index 0 is level 0).
using GameServerCore;
using FCS = Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    // Q — Tumble. Next attack is ExtraSpell3, or ExtraSpell6 during Final Hour.
    public class VayneTumble : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        // Bots: roll into range, away from someone on top of us, sideways otherwise.
        public override bool? BotWantsCast(AttackableUnit target) => target != owner
            && Vector2.Distance(owner.Position, target.Position) <= owner.GetTotalAttackRange() + 330f ? null : false;

        public override Vector2? BotAim(AttackableUnit target)
        {
            Vector2 to = target.Position - owner.Position;
            float distance = to.Length();
            if (distance < 1f) return null;
            to /= distance;
            if (distance > owner.GetTotalAttackRange() + target.CollisionRadius) return owner.Position + to * 300f;
            if (distance < 300f) return owner.Position - to * 300f;
            var side = new Vector2(-to.Y, to.X);
            Vector2 left = owner.Position + side * 300f;
            return IsWalkable(left.X, left.Y) ? left : owner.Position - side * 300f;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 aim = spell.CurrentCastInfo?.TargetPosition ?? owner.Position3D;
            Vector2 delta = aim.ToVector2() - owner.Position;
            if (delta.LengthSquared() < 1f)
            {
                delta = owner.Direction.ToVector2();
            }
            if (delta.LengthSquared() < 0.0001f)
            {
                delta = new Vector2(1, 0);
            }
            delta = Vector2.Normalize(delta) * 300f;
            owner.DashToLocation(owner.Position + delta, GetMovementSpeed(owner) + 500f, 0, false, false);
            AddBuff(owner, owner, new Buffs.VayneTumbleBonus(), 1, 1, 6,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.VayneInquisition)) > 0)
            {
                int rank = System.Math.Clamp(owner.Spells.R.Level, 1, 3);
                float stealth = owner.Spells.R.Data.Effect3Amount[rank];
                if (stealth <= 0)
                {
                    stealth = 1f;
                }
                AddBuff(owner, owner, new Buffs.VayneInquisitionStealth(), 1, 1, stealth,
                    BuffAddType.REPLACE_EXISTING, BuffType.INVISIBILITY, 0, true, false, false);
            }
        }
    }

    public class VayneTumbleAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            VayneHits.Attack(owner, target, hitResult, true);
        }
    }

    public class VayneTumbleUltAttack : VayneTumbleAttack
    {
    }

    // ExtraSpell5. Final Hour without Tumble still has to swing, or the auto would deal nothing.
    public class VayneUltAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            VayneHits.Attack(owner, target, hitResult, false);
        }
    }

    // W — Silver Bolts. The passive is the buff; this cast only makes sure it is on.
    public class VayneSilveredBolts : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override bool? BotWantsCast(AttackableUnit target) => false; // passive

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            AddBuff(owner, owner, new Buffs.VayneSilverBolts(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }
    }

    // E — Condemn. Damage and the push are on the ExtraSpell2 missile.
    public class VayneCondemn : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            Buffs.VayneCondemnCast.From = owner.Position3D;
            AddBuff(owner, owner, new Buffs.VayneCondemnAALock(), 1, 1, 0.25f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            SpellCast(owner, target, target.Position3D, target.Position3D, 1, SpellSlotType.ExtraSlots,
                level, true, false, false, true, false, false, default);
        }
    }

    public class VayneCondemnMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(owner.Spells.E.Level, 1, 5);
            var data = owner.Spells.E.Data;
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float damage = data.Effect1Amount[rank] + bonusAd * data.Coefficient;
            float wallDamage = (data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : data.Effect1Amount[rank]) + bonusAd * data.Coefficient;
            float stun = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 1.5f;
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            Buffs.VayneSilverBolts.AddBolt(owner, target);
            if (target is BaseTurret)
            {
                return;
            }

            // OnCollisionTerrain is not wired, and Move ignores ForceMovementType. Walk the push in 25-unit steps
            // and stop at the last walkable point. A shortened push is the wall stun.
            Vector3 from = Buffs.VayneCondemnCast.From == default ? owner.Position3D : Buffs.VayneCondemnCast.From;
            Vector2 dir = target.Position - from.ToVector2();
            if (dir.LengthSquared() < 1f)
            {
                dir = target.Direction.ToVector2();
            }
            if (dir.LengthSquared() < 0.0001f)
            {
                dir = new Vector2(1, 0);
            }
            dir = Vector2.Normalize(dir);
            // A unit standing on an unwalkable cell means the navmesh query is not usable. Push the full distance.
            if (!ApiFunctionManager.IsWalkable(target.Position.X, target.Position.Y))
            {
                target.DashToLocation(target.Position + dir * 475f, 2500, 0, true, true);
                return;
            }
            float travel = 0f;
            for (float step = 25f; step <= 475f; step += 25f)
            {
                Vector2 sample = target.Position + dir * step;
                if (!ApiFunctionManager.IsWalkable(sample.X, sample.Y))
                {
                    break;
                }
                travel = step;
            }
            if (travel > 0f)
            {
                target.DashToLocation(target.Position + dir * travel, 2500, 0, true, true);
            }
            if (travel >= 470f)
            {
                return;
            }
            AttackableUnit knocked = target;
            CreateTimer(0.2f, () =>
            {
                if (IsDead(knocked))
                {
                    return;
                }
                ApplyStun(owner, knocked, stun);
                ApplyDamage(owner, knocked, wallDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
                SpellEffectCreate(out _, out _, "Vayne_WallHit_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, knocked, false, knocked, default, default, knocked, default, default, false, default, default, false, false);
            }, false, false);
        }
    }

    // R — Final Hour.
    public class VayneInquisition : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            AddBuff(owner, owner, new Buffs.VayneInquisition(data.Effect1Amount[rank]), 1, 1, data.Effect2Amount[rank],
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    static class VayneHits
    {
        public static void Attack(ObjAIBase vayne, AttackableUnit target, HitResult hitResult, bool tumble)
        {
            if (hitResult is HitResult.HIT_Miss or HitResult.HIT_Dodge)
            {
                return;
            }
            ApplyDamage(vayne, target, GetBaseAttackDamage(vayne), DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, vayne);
            if (tumble && vayne.Spells.Q.Level > 0)
            {
                int rank = System.Math.Clamp(vayne.Spells.Q.Level, 1, 5);
                float bonus = GetTotalAttackDamage(vayne) * vayne.Spells.Q.Data.Effect2Amount[rank] / 100f;
                ApplyDamage(vayne, target, bonus, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, vayne);
                SpellBuffRemove(vayne, nameof(Buffs.VayneTumbleBonus), vayne);
            }
        }
    }
}

namespace Buffs
{
    public static class VayneCondemnCast
    {
        public static Vector3 From;
    }

    static class VayneAnims
    {
        public static void Tumble(AttackableUnit unit, bool ult)
        {
            string idle = ult ? "Idle_TumbleUlt" : "Idle_Tumble";
            string run = ult ? "Run_TumbleUlt" : "Run_Tumble";
            string attack = ult ? "Attack_TumbleUlt" : "Attack_Tumble";
            OverrideAnimation("Idle1", idle, unit);
            OverrideAnimation("Idle2", idle, unit);
            OverrideAnimation("Idle3", idle, unit);
            OverrideAnimation("Idle4", idle, unit);
            OverrideAnimation("Attack1", attack, unit);
            OverrideAnimation("Attack2", attack, unit);
            OverrideAnimation("Crit", attack, unit);
            OverrideAnimation("Run", run, unit);
            if (ult)
            {
                OverrideAnimation("Spell3", attack, unit);
            }
        }

        public static void Ult(AttackableUnit unit)
        {
            OverrideAnimation("Idle1", "Idle_Ult", unit);
            OverrideAnimation("Idle2", "Idle_Ult", unit);
            OverrideAnimation("Idle3", "Idle_Ult", unit);
            OverrideAnimation("Idle4", "Idle_Ult", unit);
            OverrideAnimation("Attack1", "Attack_Ult", unit);
            OverrideAnimation("Attack2", "Attack_Ult", unit);
            OverrideAnimation("Crit", "Attack_Ult", unit);
            OverrideAnimation("Spell3", "Attack_Ult", unit);
            OverrideAnimation("Run", "Run_Ult", unit);
        }

        public static void Clear(AttackableUnit unit)
        {
            ClearOverrideAnimation("Idle1", unit);
            ClearOverrideAnimation("Idle2", unit);
            ClearOverrideAnimation("Idle3", unit);
            ClearOverrideAnimation("Idle4", unit);
            ClearOverrideAnimation("Attack1", unit);
            ClearOverrideAnimation("Attack2", unit);
            ClearOverrideAnimation("Crit", unit);
            ClearOverrideAnimation("Spell3", unit);
            ClearOverrideAnimation("Run", unit);
        }
    }

    // TestGrounds names the next-attack buff VayneTumbleBonus. The client name stays VayneTumble.
    public class VayneTumbleBonus : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "l_hand", "r_hand" },
            AutoBuffActivateEffect = new[] { "vayne_Q_buf.troy", "vayne_Q_buf.troy" },
            BuffName = "VayneTumble",
            BuffTextureName = "Vayne_Tumble.dds",
        };

        public override void OnActivate()
        {
            bool ult = GetBuffCountFromCaster(owner, owner, nameof(VayneInquisition)) > 0;
            VayneAnims.Tumble(owner, ult);
            OverrideAutoAttack(ult ? 5 : 2, SpellSlotType.ExtraSlots, owner, 1, false);
            SealSpellSlot(0, SpellSlotType.SpellSlots, (ObjAIBase)owner, true, SpellbookType.SPELLBOOK_CHAMPION);
        }

        public override void OnDeactivate(bool expired)
        {
            var vayne = (ObjAIBase)owner;
            SealSpellSlot(0, SpellSlotType.SpellSlots, vayne, false, SpellbookType.SPELLBOOK_CHAMPION);
            int rank = System.Math.Clamp(vayne.Spells.Q.Level, 1, 5);
            vayne.Spells.Q.SetCooldown(vayne.Spells.Q.Data.Cooldown[rank] * (1f + GetPercentCooldownMod(vayne)));
            RemoveOverrideAutoAttack(owner, false);
            if (GetBuffCountFromCaster(owner, owner, nameof(VayneInquisition)) > 0)
            {
                VayneAnims.Ult(owner);
                OverrideAutoAttack(4, SpellSlotType.ExtraSlots, owner, 1, false);
            }
            else
            {
                VayneAnims.Clear(owner);
            }
        }

        public override void OnUpdateStats()
        {
            bool ult = GetBuffCountFromCaster(owner, owner, nameof(VayneInquisition)) > 0;
            OverrideAutoAttack(ult ? 5 : 2, SpellSlotType.ExtraSlots, owner, 1, false);
        }
    }

    public class VayneSilverBolts : BuffScript
    {
        private static readonly Dictionary<uint, AttackableUnit> LastTarget = new();

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VayneSilverBolts",
            BuffTextureName = "Vayne_SilveredBolts.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public static void AddBolt(ObjAIBase vayne, AttackableUnit victim)
        {
            if (victim == null || victim is BaseTurret || victim.Team == vayne.Team)
            {
                return;
            }
            if (GetSlotSpellLevel(vayne, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) <= 0)
            {
                return;
            }
            if (LastTarget.TryGetValue(vayne.NetId, out var previous) && previous != null && previous != victim && !IsDead(previous))
            {
                SpellBuffClear(previous, nameof(VayneSilverDebuff));
            }
            LastTarget[vayne.NetId] = victim;
            if (GetBuffCountFromCaster(victim, vayne, nameof(VayneSilverDebuff)) >= 2)
            {
                SpellBuffClear(victim, nameof(VayneSilverDebuff));
                Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS.AddBuff(vayne, victim, new VayneSilveredDebuff(), 1, 1, 1,
                    BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
            }
            else
            {
                Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS.AddBuff(vayne, victim, new VayneSilverDebuff(), 3, 1, 3.5f,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                return;
            }
            if (hitResult is HitResult.HIT_Miss or HitResult.HIT_Dodge)
            {
                return;
            }
            AddBolt((ObjAIBase)owner, target);
        }
    }

    public class VayneSilverDebuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VayneSilverDebuff",
            BuffTextureName = "Vayne_SilveredBolts.dds",
        };

        // Each stack is a buff of its own: it shows the rings for its count until a newer stack replaces it.
        private int shownStacks;
        private EffectEmitter rings;

        public override void OnActivate()
        {
            shownStacks = GetBuffCountFromCaster(owner, attacker, nameof(VayneSilverDebuff));
            SpellEffectCreate(out rings, out _, shownStacks >= 2 ? "vayne_W_ring2.troy" : "vayne_W_ring1.troy", default,
                TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, attacker, false, owner, default, default,
                owner, default, default, false, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            if (rings != null && GetBuffCountFromCaster(owner, attacker, nameof(VayneSilverDebuff)) > shownStacks)
            {
                SpellEffectRemove(rings);
                rings = null;
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (rings != null)
            {
                SpellEffectRemove(rings);
            }
        }
    }

    public class VayneSilveredDebuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VayneSilveredDebuff",
            BuffTextureName = "Vayne_SilveredBolts.dds",
            IsDeathRecapSource = true,
        };

        public override void OnActivate()
        {
            int rank = System.Math.Clamp(attacker.Spells.W.Level, 1, 5);
            var data = attacker.Spells.W.Data;
            float damage = GetMaxHealth(owner) * (data.Effect1Amount[rank] / 100f) + data.Effect2Amount[rank];
            if (owner.Team == TeamId.TEAM_NEUTRAL)
            {
                damage = System.Math.Min(damage, 200f);
            }
            ApplyDamage(attacker, owner, damage, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, attacker);
            SpellEffectCreate(out _, out _, "vayne_W_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, default, default, false, false);
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class VayneCondemnAALock : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VayneCondemnAALock",
            BuffTextureName = "Vayne_Condemn.dds",
        };

        public override void OnActivate()
        {
            SetCanAttack(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
        }
    }

    public class VayneInquisition : BuffScript
    {
        private readonly float bonusAd;

        public VayneInquisition(float bonusAd = 30)
        {
            this.bonusAd = bonusAd;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "C_BUFFBONE_GLB_CHEST_LOC", "C_BUFFBONE_GLB_CENTER_LOC" },
            AutoBuffActivateEffect = new[] { "vayne_ult_primary_buf.troy", "vayne_ult_primary_buf_02.troy" },
            BuffName = "VayneInquisition",
            BuffTextureName = "Vayne_Inquisition.dds",
        };

        public override void OnActivate()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(VayneTumbleBonus)) > 0)
            {
                VayneAnims.Tumble(owner, true);
                OverrideAutoAttack(5, SpellSlotType.ExtraSlots, owner, 1, false);
            }
            else
            {
                VayneAnims.Ult(owner);
                OverrideAutoAttack(4, SpellSlotType.ExtraSlots, owner, 1, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(VayneTumbleBonus)) > 0)
            {
                VayneAnims.Tumble(owner, false);
                OverrideAutoAttack(2, SpellSlotType.ExtraSlots, owner, 1, false);
            }
            else
            {
                VayneAnims.Clear(owner);
                RemoveOverrideAutoAttack(owner, false);
            }
        }

        public override void OnUpdateStats()
        {
            IncFlatPhysicalDamageMod(owner, bonusAd);
            if (GetBuffCountFromCaster(owner, owner, nameof(VayneTumbleBonus)) > 0)
            {
                OverrideAutoAttack(5, SpellSlotType.ExtraSlots, owner, 1, false);
            }
            else
            {
                OverrideAutoAttack(4, SpellSlotType.ExtraSlots, owner, 1, false);
            }
        }
    }

    public class VayneInquisitionStealth : BuffScript
    {
        private Fade fade;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VayneInquisitionStealth",
            BuffTextureName = "Vayne_Inquisition.dds",
        };

        public override void OnActivate()
        {
            SetStealthed(owner, true);
            fade = PushCharacterFade(owner, 0.3f, 0.1f);
        }

        public override void OnDeactivate(bool expired)
        {
            SetStealthed(owner, false);
            if (fade != null)
            {
                PopCharacterFade(owner, fade);
            }
        }

        public override void OnUpdateStats()
        {
            SetStealthed(owner, true);
        }

        public override void OnLaunchAttack(AttackableUnit target)
        {
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class VayneNightHunter : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VayneNightHunter",
            BuffTextureName = "Vayne_NightHunter.dds",
        };

        public override void OnUpdateStats()
        {
            float speed = GetBuffCountFromCaster(owner, owner, nameof(VayneInquisition)) > 0 ? 90f : 30f;
            IncFlatMovementSpeedMod(owner, speed);
        }
    }
}

namespace CharScripts
{
    public class CharScriptVayne : CharScript
    {
        public override string? BotCombatStyle => "Marksman";
        public override int[]? BotOffenseOrder => [3, 0, 2]; // R -> Q -> E; W (Silver Bolts passive) omitted from offense
        public override int[]? BotSkillOrder => [1, 0, 2];
        public override float BotManaReserve => 0.15f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        private const SpellDataFlags EnemyChampions =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            LearnSilver();
        }

        public override void OnLevelUpSpell(int slot)
        {
            LearnSilver();
        }

        public override void OnUpdateActions()
        {
            // W is a passive. Learning a rank opens the slot, so close it again.
            if (!owner.Spells.W.Sealed)
            {
                SealSpellSlot(1, SpellSlotType.SpellSlots, owner, true, SpellbookType.SPELLBOOK_CHAMPION);
            }
            // CanSeeTarget always returns true here, so the "recently seen" check cannot be applied.
            bool hunting = false;
            foreach (var unit in FCS.GetUnitsInArea(owner, owner.Position3D, 2000, EnemyChampions))
            {
                if (unit is Champion && FCS.IsInFront(owner, unit))
                {
                    hunting = true;
                    break;
                }
            }
            if (hunting)
            {
                AddBuff(owner, owner, new Buffs.VayneNightHunter(), 1, 1, 0.5f,
                    BuffAddType.RENEW_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
        }

        public override void OnDeactivate()
        {
            SealSpellSlot(1, SpellSlotType.SpellSlots, owner, false, SpellbookType.SPELLBOOK_CHAMPION);
        }

        private void LearnSilver()
        {
            if (GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) > 0)
            {
                AddBuff(owner, owner, new Buffs.VayneSilverBolts(), 1, 1, 25000,
                    BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }
    }
}
