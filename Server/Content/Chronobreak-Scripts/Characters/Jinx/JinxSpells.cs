// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Jinx).
// Numbers come from the 4.20 spell data: JinxQ.ini, JinxW.ini, JinxE.ini, JinxR.ini.
// EffectNAmount is 1-based (index 0 is EffectNLevel0Amount).
using Chronobreak.GameServer.API;
using GameServerCore;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public static class JinxKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral;

        public const SpellDataFlags EnemyChamps = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

        public sealed class PendingMine
        {
            public bool Done;
            public Vector3 Pos;
            public Minion Dummy;
        }

        public static readonly Dictionary<uint, PendingMine> Mines = new();

        static JinxKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Mines.Remove(c.NetId);
        }

        public static void FinishMine(ObjAIBase jinx, PendingMine spot)
        {
            if (spot == null || spot.Done)
            {
                return;
            }
            spot.Done = true;
            if (spot.Dummy != null)
            {
                Mines.Remove(spot.Dummy.NetId);
            }
            if (spot.Dummy != null && !IsDead(spot.Dummy))
            {
                Kill(spot.Dummy, jinx);
            }
            Minion mine = SpawnMinion(
                "Cupcake Trap",
                "JinxMine",
                "",
                spot.Pos,
                jinx.Team,
                false,
                true,
                false,
                true,
                true,
                true,
                0f,
                false,
                false,
                jinx as Champion);
            mine.IsImmovable = true;
            SetTargetable(mine, false);
            SetInvulnerable(mine, true);
            AddBuff(jinx, mine, new Buffs.JinxEMine(), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public static void Kill(AttackableUnit unit, ObjAIBase killer)
        {
            SetInvulnerable(unit, false);
            SetTargetable(unit, true);
            unit.Die(new DeathData
            {
                Unit = unit,
                Killer = killer,
                DieType = DieType.MINION_DIE,
                DamageType = DamageType.DAMAGE_TYPE_TRUE,
                DamageSource = DamageSource.DAMAGE_SOURCE_INTERNALRAW,
                DeathDuration = 0.1f,
            });
        }
    }

    public class JinxQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override BotToggle BotToggle => new(HasBuff(owner, nameof(Buffs.JinxQ)), owner.GetTotalAttackRange() + 250f);

        // Bots: rockets to reach or to splash, minigun otherwise. True means "switch".
        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion || target == owner) return false;
            bool rockets = HasBuff(owner, nameof(Buffs.JinxQ));
            float bonus = spell.Data.Effect3Amount[System.Math.Clamp(spell.Level, 1, 5)];
            float minigun = owner.GetTotalAttackRange() - (rockets ? bonus : 0f) + target.CollisionRadius + owner.CollisionRadius;
            float distance = Vector2.Distance(owner.Position, target.Position);
            if (distance > minigun + bonus + 100f) return false;
            bool splash = GetUnitsInArea(owner, target.Position3D, 200f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true).Count(u => !u.Stats.IsDead) >= 2;
            // A little slack so stepping around the edge of the range doesn't swap weapons every second.
            bool wantRockets = splash || distance > minigun - (rockets ? 60f : 0f);
            return wantRockets != rockets;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
            CastingBreaksStealth = false,
        };

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.JinxQ)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.JinxQ), owner);
                AddBuff(owner, owner, new Buffs.JinxQIcon(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            else
            {
                SpellBuffRemove(owner, nameof(Buffs.JinxQIcon), owner);
                AddBuff(owner, owner, new Buffs.JinxQ(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    public class JinxQAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // An attack, not a spell: it goes through spell shields.
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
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

    public class JinxQAttack2 : JinxQAttack
    {
    }

    public class JinxQCritAttack : JinxQAttack
    {
    }

    public class JinxW : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        // The script gives the missile its own cast time, after the wrapper's.
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Delay: 0.6f, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 pos = GetCastSpellTargetPos(spell);
            int rank = System.Math.Clamp(level, 1, 5);
            SpellCast(owner, default, pos, pos, 6, SpellSlotType.ExtraSlots, rank, true, false, false, false, false, false);
            string anim = HasBuff(owner, nameof(Buffs.JinxQ)) ? "R_spell2" : "Spell2";
            owner.PlayAnimation(anim, 1f, flags: AnimationFlags.Override);
            // Zap's warning line, for as long as the wind-up. The client hears nothing of the missile's own cast time.
            SpellEffectCreate(out _, out _, "Jinx_W_Beam.troy", default, TeamId.TEAM_UNKNOWN, 0, FXFlags.GivenDirection,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, owner.Position3D, default, default, pos,
                true, false, false, false, false, orientTowards: pos);
        }
    }

    public class JinxWMissile : SpellScript
    {
        uint _spentMissile;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            SpellEffectCreate(out _, out _, "Jinx_W_Cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, "Cstm_Buffbone_Pistol", default, owner, default, default, true, false, false, false, false);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Team == owner.Team || IsDead(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            // Zap! stops at the first enemy it hits.
            if (missileNetworkID != null)
            {
                if (_spentMissile == missileNetworkID.NetId)
                {
                    return;
                }
                _spentMissile = missileNetworkID.NetId;
                missileNetworkID.SetToRemove();
            }
            var data = owner.Spells.W.Data;
            int rank = System.Math.Clamp(level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetTotalAttackDamage(owner) * data.Coefficient;
            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            float slow = -data.Effect2Amount[rank] / 100f;
            AddBuff(owner, target, new Buffs.JinxWSlow(slow), 1, 1, 2f,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            AddBuff(owner, target, new Buffs.JinxWSight(), 1, 1, 2f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }
    }

    public class JinxE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 1.2f, Range: 900);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 center = GetCastSpellTargetPos(spell);
            Vector2 aim = center.ToVector2() - owner.Position;
            if (aim.LengthSquared() < 1f)
            {
                aim = owner.Direction.ToVector2();
            }
            if (aim.LengthSquared() < 0.0001f)
            {
                aim = Vector2.UnitX;
            }
            aim = Vector2.Normalize(aim);
            Vector2 side = new Vector2(-aim.Y, aim.X);
            Vector2 origin = center.ToVector2();
            int rank = System.Math.Clamp(level, 1, 5);
            SpellEffectCreate(out _, out _, "Jinx_E_Sound.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
            foreach (float offset in new[] { -200f, 0f, 200f })
            {
                Vector3 pos = (origin + side * offset).ToVector3(center.Y);
                Minion dummy = SpawnMinion(
                    "JinxEDummy",
                    "TestCube",
                    "",
                    pos,
                    owner.Team,
                    true,
                    true,
                    true,
                    true,
                    true,
                    true,
                    0f);
                var spot = new JinxKit.PendingMine { Pos = pos, Dummy = dummy };
                JinxKit.Mines[dummy.NetId] = spot;
                // Fired without casting: as three casts in one frame, each would cancel the one before.
                SpellCast(owner, dummy, pos, pos, 4, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false);
                CreateTimer(0.55f, () => JinxKit.FinishMine(owner, spot), false);
            }
        }
    }

    public class JinxEHit : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (JinxKit.Mines.TryGetValue(target.NetId, out JinxKit.PendingMine spot))
            {
                JinxKit.FinishMine(owner, spot);
            }
        }
    }

    public class JinxR : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Range: 2500, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Champions);

        uint _spentMissile;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target is not Champion || target.Team == owner.Team || IsDead(target))
            {
                return;
            }
            if (missileNetworkID != null)
            {
                if (_spentMissile == missileNetworkID.NetId)
                {
                    return;
                }
                _spentMissile = missileNetworkID.NetId;
                missileNetworkID.SetToRemove();
            }

            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float min = data.Effect1Amount[rank] + bonusAd * data.Coefficient;
            float max = data.Effect2Amount[rank] + bonusAd * data.Coefficient2;
            Vector3 start = missileNetworkID != null ? missileNetworkID.StartPoint : owner.Position3D;
            float distance = Vector3.Distance(start, target.Position3D);
            float ramp = System.Math.Clamp(distance / 1700f, 0f, 1f);
            float missing = System.MathF.Max(0f, GetMaxHealth(target) - GetHealth(target));
            float damage = min + (max - min) * ramp + missing * (data.Effect3Amount[rank] / 100f);
            SpellEffectCreate(out _, out _, "Jinx_R_Tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN,
                default, default, false, default, default, target.Position3D, target, default, default, false, false, false, false, false);
            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, target.Position3D, 200f, JinxKit.Enemies).ToList())
            {
                if (unit == target || unit.Team == owner.Team || IsDead(unit) || ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage * 0.8f, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            }
        }
    }
}

namespace Buffs
{
    public class JinxQ : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxQ",
            BuffTextureName = "Jinx_Q1.dds",
            NonDispellable = true,
        };

        private static readonly (string State, string Rocket)[] RocketClips =
            [("Run", "R_Run"), ("Idle1", "R_idle1"), ("Attack1", "R_Attack1"), ("Attack2", "R_Attack2"),
             ("Spell2", "R_spell2"), ("Spell3", "R_spell3"), ("Spell4", "R_spell4")];

        public override void OnActivate()
        {
            if (owner is not ObjAIBase jinx)
            {
                return;
            }
            OverrideAutoAttack(2, SpellSlotType.ExtraSlots, jinx, 1, false);
            SetSlotSpellIcon(0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, jinx, 1);
            // The attack spell alone does not change the weapon she holds: the client's rocket clips do.
            foreach (var (state, rocket) in RocketClips)
            {
                OverrideAnimation(state, rocket, jinx);
            }
            PlayAnimation("Minigun_To_Rlauncher", 0, jinx, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is not ObjAIBase jinx)
            {
                return;
            }
            RemoveOverrideAutoAttack(jinx, false);
            foreach (var (state, _) in RocketClips)
            {
                ClearOverrideAnimation(state, jinx);
            }
            if (!IsDead(jinx))
            {
                PlayAnimation("Rlauncher_To_Minigun", 0, jinx, false, false, false);
            }
            SetSlotSpellIcon(0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, jinx, 0);
        }

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase jinx)
            {
                return;
            }
            int rank = System.Math.Clamp(jinx.Spells.Q.Level, 1, 5);
            float range = jinx.Spells.Q.Data.Effect3Amount[rank];
            IncFlatAttackRangeMod(jinx, range);
            IncAcquisitionRangeMod(jinx, range);
        }

        public override void OnLaunchAttack(AttackableUnit target)
        {
            if (owner is not ObjAIBase jinx)
            {
                return;
            }
            // Only the first rocket keeps the minigun's ramp: drop every stack, not one per rocket.
            SpellBuffClear(jinx, nameof(JinxQRamp));
            int rank = System.Math.Clamp(jinx.Spells.Q.Level, 1, 5);
            float cost = jinx.Spells.Q.Data.Effect4Amount[rank];
            if (GetPAR(jinx, PrimaryAbilityResourceType.MANA) < cost)
            {
                SpellBuffRemoveCurrent(owner);
                AddBuff(jinx, jinx, new JinxQIcon(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                return;
            }
            IncPAR(jinx, -cost, PrimaryAbilityResourceType.MANA);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss
                || owner is not ObjAIBase jinx)
            {
                return;
            }
            damageAmount *= 1.1f;
            if (target is BaseTurret)
            {
                return;
            }
            SpellEffectCreate(out _, out _, "Jinx_Q_Rocket_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, jinx, false, default, default, target.Position3D, target, default, target.Position3D, true, false, false, false, false);
            // The blast crits with the rocket; the engine only multiplies the hit itself, after this.
            float splash = damageAmount * (hitResult == HitResult.HIT_Critical ? jinx.Stats.CriticalDamage.Total : 1f);
            foreach (AttackableUnit unit in GetUnitsInArea(jinx, target.Position3D, 200f, Spells.JinxKit.Enemies).ToList())
            {
                if (unit == target || ApiFunctionManager.IsWard(unit) || IsDead(unit))
                {
                    continue;
                }
                ApplyDamage(jinx, unit, splash, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, jinx);
            }
        }
    }

    public class JinxQIcon : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxQIcon",
            BuffTextureName = "Jinx_Q1.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            if (owner is ObjAIBase jinx)
            {
                SetSlotSpellIcon(0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, jinx, 0);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target is BaseTurret || owner is not ObjAIBase jinx
                || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            AddBuff(jinx, jinx, new JinxQRamp(), 3, 1, 2.5f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class JinxQRamp : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxQRamp",
            BuffTextureName = "Jinx_Q1.dds",
        };

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase jinx)
            {
                return;
            }
            int rank = System.Math.Clamp(jinx.Spells.Q.Level, 1, 5);
            float perStack = jinx.Spells.Q.Data.Effect1Amount[rank] / 300f;
            IncPercentAttackSpeedMod(owner, perStack);
        }
    }

    public class JinxWSlow : BuffScript
    {
        readonly float _slow;

        public JinxWSlow(float slow = -0.3f)
        {
            _slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxWSlow",
            BuffTextureName = "Jinx_W.dds",
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            AutoBuffActivateAttachBoneName = new[] { "head" },
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, _slow);
        }
    }

    public class JinxWSight : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxWSight",
            BuffTextureName = "Jinx_W.dds",
        };

        public override void OnActivate()
        {
            SetRevealSpecificUnit(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetRevealSpecificUnit(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            SetRevealSpecificUnit(owner, false);
        }
    }

    public class JinxEMine : BuffScript
    {
        bool _triggered;
        bool _armed;
        EffectEmitter _idleFx;
        EffectEmitter _idleEnemyFx;
        EffectEmitter _readyFx;
        EffectEmitter _readyEnemyFx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxEMine",
            BuffTextureName = "Caitlyn_YordleSnapTrap.dds",
            AutoBuffActivateEffect = new[] { "Jinx_E_Mine_Set.troy" },
        };

        public override void OnActivate()
        {
            if (owner is not AttackableUnit mine || attacker is not ObjAIBase jinx)
            {
                return;
            }
            SpellEffectCreate(out _idleFx, out _idleEnemyFx,
                "Jinx_E_Mine_Idle_Green.troy", "Jinx_E_Mine_Idle_Red.troy",
                jinx.Team, 0, 0, TeamId.TEAM_UNKNOWN, default, default, false,
                mine, default, default, mine, default, default, false, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            if (_triggered || owner is not AttackableUnit mine || attacker is not ObjAIBase jinx)
            {
                return;
            }
            if (lifeTime < 0.7f)
            {
                return;
            }
            if (!_armed)
            {
                _armed = true;
                SpellEffectCreate(out _readyFx, out _readyEnemyFx,
                    "Jinx_E_Mine_Ready_Green.troy", "Jinx_E_Mine_Ready_Red.troy",
                    jinx.Team, 0, 0, TeamId.TEAM_UNKNOWN, default, default, false,
                    mine, default, default, mine, default, default, false, false, false, false, false);
            }
            foreach (AttackableUnit unit in GetUnitsInArea(mine, mine.Position3D, 115f, Spells.JinxKit.EnemyChamps).ToList())
            {
                if (unit is not Champion || IsDead(unit))
                {
                    continue;
                }
                if (GetBuffCountFromCaster(unit, jinx, nameof(JinxEMineLockout)) > 0)
                {
                    continue;
                }
                Trigger(jinx, unit);
                return;
            }
        }

        public override void OnDeactivate(bool expired)
        {
            ClearMineEffects();
            if (_triggered || !_armed || owner is not AttackableUnit mine || attacker is not ObjAIBase jinx)
            {
                return;
            }
            _triggered = true;
            Explode(jinx, mine);
            DamageAround(jinx, mine.Position3D, 125f, false);
        }

        void ClearMineEffects()
        {
            if (_idleFx != null) { SpellEffectRemove(_idleFx); _idleFx = null; }
            if (_idleEnemyFx != null) { SpellEffectRemove(_idleEnemyFx); _idleEnemyFx = null; }
            if (_readyFx != null) { SpellEffectRemove(_readyFx); _readyFx = null; }
            if (_readyEnemyFx != null) { SpellEffectRemove(_readyEnemyFx); _readyEnemyFx = null; }
        }

        // The mine has no death clip and would stay in sight while the client fades it: hide it, then kill it once the
        // client knows.
        void Explode(ObjAIBase jinx, AttackableUnit mine)
        {
            ClearMineEffects();
            Vector3 pos = mine.Position3D;
            SpellEffectCreate(out _, out _, "Jinx_E_Mine_Explosion.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, jinx, false, default, default, pos, default, default, pos, true, false, false, false, false);
            SpellEffectCreate(out _, out _, "Jinx_E_Mine_Trigger.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, jinx, false, default, default, pos, default, default, pos, true, false, false, false, false);
            SpellEffectCreate(out _, out _, "Jinx_E_Mine_Trigger_Sound.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, jinx, false, default, default, pos, default, default, pos, true, false, false, false, false);
            SetNoRender(mine, true);
            CreateTimer(0.1f, () => Spells.JinxKit.Kill(mine, jinx), false);
        }

        void Trigger(ObjAIBase jinx, AttackableUnit victim)
        {
            _triggered = true;
            Snare(jinx, victim);
            foreach (AttackableUnit unit in GetUnitsInArea(jinx, owner.Position3D, 115f, Spells.JinxKit.EnemyChamps).ToList())
            {
                if (unit != victim && unit is Champion && !IsDead(unit)
                    && GetBuffCountFromCaster(unit, jinx, nameof(JinxEMineLockout)) == 0)
                {
                    Snare(jinx, unit);
                }
            }
            if (owner is AttackableUnit mine)
            {
                Explode(jinx, mine);
            }
            SpellBuffRemoveCurrent(owner);
        }

        void Snare(ObjAIBase jinx, AttackableUnit victim)
        {
            BreakSpellShields(victim);
            AddBuff(jinx, victim, new JinxEMineLockout(), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            ApplyRoot(jinx, victim, 1.5f);
            AddBuff(jinx, victim, new JinxEMineSnare(), 1, 1, 1.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.SNARE, 0, true, false, false);
            AddBuff(jinx, victim, new JinxEFireBurn(), 1, 1, 1.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
            AddBuff(jinx, victim, new JinxEVision(), 1, 1, 2f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            int rank = System.Math.Clamp(jinx.Spells.E.Level, 1, 5);
            var data = jinx.Spells.E.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(jinx) * data.Coefficient;
            ApplyDamage(jinx, victim, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, jinx);
        }

        void DamageAround(ObjAIBase jinx, Vector3 center, float radius, bool championsOnly)
        {
            int rank = System.Math.Clamp(jinx.Spells.E.Level, 1, 5);
            var data = jinx.Spells.E.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(jinx) * data.Coefficient;
            SpellDataFlags flags = championsOnly ? Spells.JinxKit.EnemyChamps : Spells.JinxKit.Enemies;
            foreach (AttackableUnit unit in GetUnitsInArea(jinx, center, radius, flags).ToList())
            {
                if (unit.Team == jinx.Team || IsDead(unit) || ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                if (championsOnly && unit is not Champion)
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(jinx, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, jinx);
            }
        }
    }

    public class JinxEMineExplode : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxEMineExplode",
            BuffTextureName = "Jinx_E.dds",
        };
    }

    public class JinxEMineLockout : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxEMineLockout",
            BuffTextureName = "Jinx_E.dds",
        };
    }

    public class JinxEMineSnare : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxEMineSnare",
            BuffTextureName = "Caitlyn_YordleSnapTrap.dds",
            AutoBuffActivateEffect = new[] { "Jinx_E_Mine_Debuff.troy" },
            PopupMessage = new[] { "game_floatingtext_Snared" },
        };

        public override void OnActivate()
        {
            SetCanMove(owner, false);
        }

        public override void OnUpdateStats()
        {
            SetCanMove(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
        }
    }

    public class JinxEFireBurn : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxEFireBurn",
            BuffTextureName = "Jinx_E.dds",
            AutoBuffActivateEffect = new[] { "Jinx_E_Fire_Tar.troy" },
            AutoBuffActivateAttachBoneName = new[] { "root" },
        };
    }

    public class JinxEVision : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxEVision",
            BuffTextureName = "Jinx_E.dds",
        };

        public override void OnActivate()
        {
            SetRevealSpecificUnit(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetRevealSpecificUnit(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            SetRevealSpecificUnit(owner, false);
        }
    }

    public class Jinx_passiveMarker : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxPassiveMarker",
            BuffTextureName = "Jinx_Passive.dds",
        };

        public override void OnDeath(ObjAIBase killer, ref bool becomeZombie)
        {
            if (attacker is not ObjAIBase jinx || IsDead(jinx))
            {
                return;
            }
            AddBuff(jinx, jinx, new Jinx_passiveKill(), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class Jinx_passiveKill : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JinxPassiveKill",
            BuffTextureName = "Jinx_Passive.dds",
            AutoBuffActivateEffect = new[] { "Jinx_Passive_Buff.troy" },
            AutoBuffActivateAttachBoneName = new[] { "BUFFBONE_GLB_HAND_R" },
        };

        public override void OnUpdateStats()
        {
            float duration = Buff.Duration > 0 ? Buff.Duration : 4f;
            float remain = System.Math.Clamp(1f - lifeTime / duration, 0f, 1f);
            IncPercentMovementSpeedMod(owner, 1.75f * remain);
        }
    }
}

namespace CharScripts
{
    public class CharScriptJinx : CharScript
    {
        public override string? BotCombatStyle => "Marksman";
        public override int[]? BotOffenseOrder => [1, 2, 0, 3];
        public override int[]? BotSkillOrder => [0, 1, 2];
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.40f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            if (owner.Spells.Q.Level > 0)
            {
                AddBuff(owner, owner, new Buffs.JinxQIcon(), 1, 1, 25000f,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }

        // Death ends the rockets without a toggle: she comes back with a working minigun.
        public override void OnResurrect() => OnLevelUpSpell(0);

        public override void OnLevelUpSpell(int slot)
        {
            if (slot == 0 && owner.Spells.Q.Level > 0
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.JinxQ)) == 0
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.JinxQIcon)) == 0)
            {
                AddBuff(owner, owner, new Buffs.JinxQIcon(), 1, 1, 25000f,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageAmount <= 0 || IsDead(target))
            {
                return;
            }
            if (target is Champion || target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.AnimatedBuildings.Inhibitor)
            {
                AddBuff(owner, target, new Buffs.Jinx_passiveMarker(), 1, 1, 3f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }
    }
}
