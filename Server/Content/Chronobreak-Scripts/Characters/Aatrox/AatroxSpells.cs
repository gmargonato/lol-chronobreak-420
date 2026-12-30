#nullable enable
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;

namespace Spells
{
    // Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba,
    // Content/LeagueSandbox-Scripts/Characters/Aatrox (Q ascent/descent and E replay measurements).
    // ---------------- Q: Dark Flight ----------------
    public class AatroxQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 650f, Radius: 150f, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 0.65f);
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.28f)
                return false; // don't pay 10% current HP to leap in when nearly dead
            if (target is not Champion c) return null;
            float dist = System.Numerics.Vector2.Distance(owner.Position, c.Position);
            if (dist > MaxRange + KnockupRadius) return false;
            // Never leap into a standing enemy turret unless target is near-executable and Aatrox is healthy.
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && System.Numerics.Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.65f || targetHp > 0.28f) return false;
                }
            }
            return null;
        }

        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 5) - 1;
            return BaseDamage[rank] + 0.6f * Aatrox.Kit.BonusAD(owner);
        }
        private static readonly float[] BaseDamage = { 70, 115, 160, 205, 250 };
        private const float MaxRange = 650f;       // leap range
        private const float DamageRadius = 285f;   // AatroxQ.ini CastRadius
        private const float KnockupRadius = 150f;
        private const float KnockupDuration = 1f;
        private const float HealthCostPercent = 0.10f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void SelfExecute()
        {
            Aatrox.Kit.PayHealth(owner, owner.Stats.CurrentHealth * HealthCostPercent);

            Vector3 start = GetUnitPosition(owner);
            Vector3 target = GetCastSpellTargetPos(spell);
            Vector3 dir = target - start;
            dir.Y = 0;
            float distance = dir.Length();
            if (distance > MaxRange)
            {
                target = start + dir / distance * MaxRange;
                distance = MaxRange;
            }
            if (distance > 0.01f) FaceDirection(owner, target);

            int rank = System.Math.Clamp(level, 1, 5) - 1;
            string skin = Aatrox.Kit.Skin(owner);
            string animation = distance <= 250f ? "Spell1_Close" : "Spell1";
            owner.PlayAnimation(animation, flags: AnimationFlags.UniqueOverride);
            var castFx = Aatrox.Kit.Fx(owner, "Aatrox_{skin}_Q_Cast.troy", owner, bone: "Root");
            Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(
                out var ally, out var enemy, $"Aatrox_{skin}_Q_Tar_Green.troy",
                $"Aatrox_{skin}_Q_Tar_Red.troy", pos: target, caster: owner);
            void Finish(bool landed)
            {
                owner.StopAnimation(animation, fade: true);
                castFx.SetToRemove();
                ally?.SetToRemove();
                enemy?.SetToRemove();
                if (landed) Land(rank);
            }

            var flight = new Buffs.AatroxQDash(Finish);
            AddBuff(owner, owner, flight, 1, 1, 1.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            Vector3 forward = distance > 0.01f ? Vector3.Normalize(dir) : owner.Direction;
            // DashToLocation takes the network gravity directly (Move halves it).
            owner.DashToLocation((start + forward * 48.8f).ToVector2(), 25.8f, 10f, true, false);
            var ascent = owner.MovementParameters;
            CreateTimer(0.358f, () =>
            {
                flight.Dive(target, owner.MovementParameters == ascent);
            }, false, false);
        }

        private void Land(int rank)
        {
            Vector3 center = GetUnitPosition(owner);
            if (owner.Stats.IsDead) return;
            Aatrox.Kit.Fx(owner, "Aatrox_{skin}_Q_Land.troy", at: center.ToVector2(), lifetime: 1.5f);
            float damage = BaseDamage[rank] + 0.6f * Aatrox.Kit.BonusAD(owner);
            foreach (var unit in GetUnitsInArea(owner, center, DamageRadius, Aatrox.Kit.Enemies, default, true).ToList())
            {
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, owner);
                Aatrox.Kit.Fx(owner, "Aatrox_{skin}_Q_Hit.troy", unit);
                if (!unit.Stats.IsDead && DistanceBetweenPoints(GetUnitPosition(unit), center) <= KnockupRadius + unit.CollisionRadius)
                {
                    AddBuff(owner, unit, new Buffs.AatroxQKnockup(), 1, 1, KnockupDuration,
                        BuffAddType.REPLACE_EXISTING, BuffType.KNOCKUP, 0, true, false, false);
                }
            }
        }
    }

    // ---------------- W: Blood Thirst / Blood Price ----------------
    // The every-third-attack effect lives in CharScriptAatrox.OnHitUnit.
    public class AatroxW : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent => Chronobreak.GameServer.Scripting.CSharp.BotIntent.Stance;
        public override bool BotUsesRecast => false;
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };

        public override void SelfExecute()
        {
            // Blood Thirst -> Blood Price
            Toggle(owner, bloodPrice: true, removeBuff: nameof(Buffs.AatroxWLife), nextSpell: nameof(AatroxW2));
        }

        // Flips the stance now; the matching glow buff is re-added by CharScriptAatrox each tick.
        // The slot swap waits a moment so it doesn't replace the spell while it is still casting.
        internal static void Toggle(ObjAIBase owner, bool bloodPrice, string removeBuff, string nextSpell)
        {
            Aatrox.Kit.For(owner).BloodPrice = bloodPrice;
            SpellBuffRemove(owner, removeBuff, owner, 0);
            Chronobreak.GameServer.API.ApiFunctionManager.CreateTimer(0.05f, () =>
            {
                if (Aatrox.Kit.For(owner).BloodPrice == bloodPrice)
                    owner.SetSpell(nextSpell, 1, true, networkOld: true);
            }, false, false, owner.NetId);
        }
    }

    public class AatroxW2 : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent => Chronobreak.GameServer.Scripting.CSharp.BotIntent.Stance;
        public override bool BotUsesRecast => false;
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };

        public override void SelfExecute()
        {
            // Blood Price -> Blood Thirst
            AatroxW.Toggle(owner, bloodPrice: false, removeBuff: nameof(Buffs.AatroxWPower), nextSpell: nameof(AatroxW));
        }
    }

    // ---------------- E: Blades of Torment ----------------
    public class AatroxE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "AatroxEConeMissile", Range: 1000);

        private const float HealthCostPercent = 0.05f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Aatrox.Kit.PayHealth(owner, owner.Stats.CurrentHealth * HealthCostPercent);
            Aatrox.Kit.For(owner).EHits.Clear();

            Vector3 start = GetUnitPosition(owner);
            Vector3 dir = GetCastSpellTargetPos(spell) - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f) dir = owner.Direction;
            dir = Vector3.Normalize(dir);
            Vector3 side = new Vector3(-dir.Z, 0, dir.X);
            Vector3 meet = start + dir * MeetDistance;
            FaceDirection(owner, meet);

            // Slot 0 carries the center missile. Slot 1 launches twice with independent origins.
            Vector3 left = start + side * SideOffset;
            Vector3 right = start - side * SideOffset;
            void Fire(int slot, Vector3 origin) =>
                SpellCast(owner, default, meet, meet, slot, SpellSlotType.ExtraSlots,
                    level, overrideCoolDownCheck: true, fireWithoutCasting: true,
                    overrideCastPosition: true, overrideCastPos: origin);
            Fire(0, start);
            Fire(1, left);
            Fire(1, right);
        }

        private const float SideOffset = 115f;
        private const float MeetDistance = 1000f; // where the two blades converge
    }

    public class AatroxEConeMissile : SpellScript
    {
        private static readonly float[] BaseDamage = { 75, 110, 145, 180, 215 };
        private static readonly float[] SlowDuration = { 1.75f, 2f, 2.25f, 2.5f, 2.75f };
        private const float Slow = 0.4f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            // Both blades share one hit list, so each enemy is damaged once per cast.
            if (!Aatrox.Kit.For(owner).EHits.Add(target.NetId)) return;
            int rank = System.Math.Clamp(level, 1, 5) - 1;
            float damage = BaseDamage[rank] + 0.6f * Aatrox.Kit.BonusAD(owner);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0.6f, 0, false, true, owner);
            if (!target.Stats.IsDead)
            {
                AddBuff(owner, target, new Buffs.AatroxEslow(Slow), 1, 1, SlowDuration[rank],
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }

    public class AatroxEConeMissile2 : AatroxEConeMissile { }

    // ---------------- R: Massacre ----------------
    public class AatroxR : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;

        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 3) - 1;
            return BaseDamage[rank] + GetFlatMagicDamageMod(owner);
        }
        private static readonly float[] BaseDamage = { 200, 300, 400 };
        private static readonly float[] AttackSpeed = { 0.40f, 0.50f, 0.60f };
        private const float Radius = 550f;
        private const float Duration = 12f;
        private const float FearDuration = 3f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // Broken by hand on each champion hit.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3) - 1;
            Vector3 center = GetUnitPosition(owner);
            Aatrox.Kit.Fx(owner, "Aatrox_{skin}_R_Activate.troy", owner, lifetime: 2f);
            // Patch 4.20: Massacre damages enemy champions only (Blood Well fill on R hit was added in Patch 5.6).
            const SpellDataFlags enemyChampions = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;
            foreach (var unit in GetUnitsInArea(owner, center, Radius, enemyChampions).ToList())
            {
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, BaseDamage[rank], DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 1.0f, 0, false, true, owner);
                Aatrox.Kit.Fx(owner, "Aatrox_{skin}_R_active_hit_tar.troy", unit);
                Aatrox.Kit.LaunchReturnMissile(owner, unit, 5, level);
            }
            // Custom (modern Aatrox): minions of both teams and jungle camps flee, champions don't.
            const SpellDataFlags allMinions = SpellDataFlags.AffectAllSides | SpellDataFlags.AffectMinions;
            foreach (var unit in GetUnitsInArea(owner, center, Radius, allMinions).ToList())
            {
                if (CanFear(unit)) ApplyFear(owner, unit, FearDuration);
            }
            AddBuff(owner, owner, new Buffs.AatroxR(AttackSpeed[rank]), 1, 1, Duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        private bool CanFear(AttackableUnit unit) => unit switch
        {
            Minion { IsWard: true } => false,
            NeutralMinion => !IsEpicMonster(unit),
            LaneMinion => true,
            // Fearing a clone but not its champion would give the clone away.
            Pet pet => !pet.IsClone && pet.Team != owner.Team,
            _ => false
        };

        // Baron's model is "Worm" on the old Summoner's Rift; "Spiderboss" is Vilemaw.
        private static bool IsEpicMonster(AttackableUnit unit) =>
            new[] { "Dragon", "Worm", "Baron", "Spiderboss" }.Any(name =>
                unit.Model.Contains(name, System.StringComparison.OrdinalIgnoreCase));
    }

    // ExtraSpell3–6 declared in Aatrox.ini.
    // AatroxWHeal (Extra[2]) and AatroxRHeal (Extra[5]) are launched cosmetically by Aatrox.Kit.LaunchReturnMissile.
    // AatroxWONHAttackLife (Extra[3]) and AatroxWONHAttackPower (Extra[4]) are handled via CharScriptAatrox.OnPreAttack / OnHitUnit.
    public class AatroxWHeal : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class AatroxWONHAttackLife : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class AatroxWONHAttackPower : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class AatroxRHeal : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }
}

namespace Buffs
{
    public class AatroxQDash : BuffScript
    {
        private System.Action<bool>? finish;
        public AatroxQDash(System.Action<bool>? finish = null) { this.finish = finish; }
        public override BuffScriptMetadataUnmutable MetaData { get; } = new() { BuffName = "AatroxQDash" };

        private void Complete(bool landed)
        {
            var callback = finish;
            finish = null;
            callback?.Invoke(landed);
        }

        private Vector2? landing;
        private bool interrupted;

        public override void OnActivate() => Buff.SetStatusEffect(StatusFlags.CanAttack, false);

        public override bool OnAllowAdd(ObjAIBase source, BuffType type, string name, int stacks, ref float duration)
        {
            if (type is BuffType.KNOCKUP or BuffType.KNOCKBACK || name == "AatroxPassiveDeath")
                interrupted = true;
            return true;
        }

        internal void Dive(Vector3 destination, bool ownsMovement)
        {
            if (finish == null) return;
            if (interrupted || !ownsMovement || owner.Stats.IsDead || HasBuff(owner, "AatroxPassiveDeath"))
            {
                if (ownsMovement && owner.MovementParameters != null) owner.SetDashingState(false);
                else SpellBuffRemoveCurrent(owner);
                return;
            }

            landing = destination.ToVector2();
            float distance = Vector2.Distance(owner.Position, destination.ToVector2());
            if (distance <= 1f)
            {
                owner.SetDashingState(false);
                return;
            }
            float speed = System.Math.Min(distance / 0.166f, 3214f);
            owner.DashToLocation(destination.ToVector2(), speed, 0, false, false);
            // The navigation grid can clamp a click in terrain to a nearby walkable point.
            landing = owner.MovementParameters?.FollowPosition;
        }

        public override void OnMoveSuccess()
        {
            // Chronobreak also reports "success" when another movement is stopped.
            Complete(!interrupted && landing is Vector2 end && Vector2.DistanceSquared(owner.Position, end) <= 1f
                && !HasBuff(owner, "AatroxPassiveDeath"));
        }
        public override void OnMoveEnd() => SpellBuffRemoveCurrent(owner);
        public override void OnDeactivate(bool expired) => Complete(false);
    }

    public class AatroxQKnockup : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AatroxQ",
            BuffTextureName = "Aatrox_Q.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup", },
        };

        public override void OnActivate()
        {
            Vector3 bouncePos = GetRandomPointInAreaUnit(owner, 10, 10);
            Move(owner, bouncePos, 10, 20, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, 10, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            ApplyAssistMarker(attacker, owner, 10);
            // Ends with this buff and leaves other stuns alone.
            Buff.SetStatusEffect(StatusFlags.CanAttack | StatusFlags.CanCast | StatusFlags.CanMove, false);
        }
    }

    public class AatroxEslow : BuffScript
    {
        private readonly float slow;
        public AatroxEslow(float slow = 0) { this.slow = slow; }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AatroxEConeMissile",
            BuffTextureName = "Aatrox_E.dds",
            AutoBuffActivateEffect = new[] { "Aatrox_Base_E_Slow.troy", },
            PopupMessage = new[] { "game_floatingtext_Slowed", },
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, -slow);
    }

    public class AatroxR : BuffScript
    {
        private const float BonusRange = 175f;
        private const float SizeBonus = 0.25f; // custom: visual growth only, the hitbox is unchanged
        private readonly float attackSpeed;
        private readonly List<EffectEmitter> effects = new();
        private static readonly (string From, string To)[] Animations =
        [
            ("Attack1", "Attack1_ULT"), ("Attack2", "Attack2_ULT"), ("Attack3", "Attack6"), ("Crit", "Crit2"),
            ("Run", "RUN_ULT"), ("Run2", "RUN_ULT"), ("Run_Haste", "RUN_ULT"),
            ("Run_IN", "Run_ULT_IN_BASE"), ("Run2_IN", "Run_ULT_IN_BASE"), ("Run_Haste_IN", "Run_ULT_IN_BASE"),
            ("Run_BASE", "Run_ULT_BASE"), ("Run2_BASE", "Run_ULT_BASE"),
            ("Idle_Sel", "Idle_ULT"), ("Idle1", "Idle_ULT"), ("Idle_in", "Idle_ULT_IN"), ("Idle_IN_BASE", "Idle_ULT_IN"),
            ("Idle1_BASE", "Idle_ULT_BASE"), ("Idle2_Base", "Idle_ULT_BASE"), ("Idle3_BASE", "Idle_ULT_BASE"),
            ("Spell2", "spell2_ULT"), ("Spell3", "Spell3_ULT")
        ];

        private bool alternateRig;
        private string AnimationName(string name) =>
            alternateRig && (name == "Run_Haste_IN" || name == "Idle_ULT_IN") ? name + "_BASE" : name;

        public AatroxR(float attackSpeed = 0) { this.attackSpeed = attackSpeed; }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AatroxR", BuffTextureName = "Aatrox_R.dds", NonDispellable = true
        };

        public override void OnActivate()
        {
            var unit = (ObjAIBase)owner;
            effects.Add(Aatrox.Kit.Fx(unit, "Aatrox_{skin}_RModel.troy", unit, lifetime: Buff.Duration));
            effects.Add(Aatrox.Kit.Fx(unit, "Aatrox_{skin}_R_decal.troy", unit, lifetime: Buff.Duration, bone: "Spine2"));
            effects.Add(Aatrox.Kit.Fx(unit, "Aatrox_{skin}_R_Aura_Self.troy", unit, lifetime: Buff.Duration));
            alternateRig = GetSkinID(owner) == 2;
            foreach (var (from, to) in Animations)
                owner.SetAnimStates(AnimationName(from), AnimationName(to));
            SetBuffToolTipVar(2, attackSpeed * 100f);
        }

        public override void OnDeactivate(bool expired)
        {
            foreach (var effect in effects) effect.SetToRemove();
            foreach (var (from, _) in Animations) owner.SetAnimStates(AnimationName(from), "");
            if (!owner.Stats.IsDead && !HasBuff(owner, "AatroxPassiveDeath"))
                owner.PlayAnimation("Spell4End", flags: AnimationFlags.Unknown5);
        }

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, attackSpeed);
            IncFlatAttackRangeMod(owner, BonusRange);
            IncScaleSkinCoef(SizeBonus, owner);
        }
    }

    public class AatroxWLife : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AatroxWLife",
            BuffTextureName = "Aatrox_W2.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class AatroxWPower : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AatroxWPower",
            BuffTextureName = "Aatrox_W1.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
            SpellToggleSlot = 2,
        };
    }

    public class AatroxWONHLifeBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AatroxWONHLifeBuff",
            BuffTextureName = "Aatrox_W2Passive.dds",
            NonDispellable = true,
        };
    }

    public class AatroxWONHPowerBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AatroxWONHPowerBuff",
            BuffTextureName = "Aatrox_W1Passive.dds",
            NonDispellable = true,
        };
    }
}
