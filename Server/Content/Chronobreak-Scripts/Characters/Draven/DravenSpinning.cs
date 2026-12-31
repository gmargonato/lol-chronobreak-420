using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using GameServerCore;
using GameServerLib.Services;

namespace Draven
{
    internal static class Effects
    {
        internal static string Skin(AttackableUnit unit) => GetSkinID(unit) switch
        {
            1 => "Skin01", 2 => "Skin02", 3 => "Skin03", _ => "Base"
        };

        internal static void At(ObjAIBase owner, string effect, Vector2 point)
        {
            var fx = new EffectEmitter("Draven", effect + ".troy", owner,
                position: point, lifetime: 1f, flags: FXFlags.BindDirection);
            SpecialEffectService.SpawnFx([fx], owner.NetId);
        }

        internal static void UltimateSound(ObjAIBase owner, string phase, Vector2 point)
        {
            string prefix = GetSkinID(owner) switch { 2 => "draven_gladiator", 3 => "draven_skin03", _ => "draven" };
            At(owner, $"{prefix}_r_missile_{phase}_sound", point);
        }
    }

    internal sealed class AxeState
    {
        internal const int RightReturnSlot = 3; // ExtraSpell4 in Draven.ini
        // Ward and item casts overwrite extra slot 7, even while an axe is in flight.
        internal const int LeftReturnSlot = 11;

        internal bool RightHeld;
        internal bool LeftHeld;
        internal bool NextLeft;

        internal bool UseLeft => LeftHeld && (!RightHeld || NextLeft);
        internal bool WindupLeft;
        internal bool Active(float now) => Held > 0 && HeldUntil > now;
        internal int SpinningSlot(bool critical)
        {
            // A catch can fill the other hand during windup. Keep the animated hand if available.
            bool left = LeftHeld && (!RightHeld || WindupLeft);
            return left ? (critical ? 6 : 5) : (critical ? 4 : 2);
        }

        internal int Held
        {
            get => (RightHeld ? 1 : 0) + (LeftHeld ? 1 : 0);
            set
            {
                if (value <= 0) { RightHeld = false; LeftHeld = false; }
                else if (value >= 2) { RightHeld = true; LeftHeld = true; }
                else if (!RightHeld && !LeftHeld) RightHeld = true;
            }
        }
        internal float HeldUntil;
        internal int Generation;
        internal int Adoration;
        internal readonly System.Runtime.CompilerServices.ConditionalWeakTable<AttackableUnit, Buffs.DravenDot> Bleeds = new();
        internal SpellLineMissile Ultimate;
        internal int UltimateHits;
        internal bool UltimateWasReturning;
        internal int UltimateGeneration;
        internal float UltimateCooldownEnd;
        internal readonly List<(SpellMissile Missile, Vector2 Landing, int Generation, float Expiry)> LandingAxes = new();
    }

    internal static class AxeLanding
    {
        private const float CatchRadius = 155f;
        internal static bool InReach(Vector2 owner, Vector2 landing) =>
            Vector2.DistanceSquared(owner, landing) <= CatchRadius * CatchRadius;

        // Follow the path only as far as Draven intends to walk, including turns.
        internal static Vector2 Predict(Vector2 start, IReadOnlyList<Vector2> path, int next,
            float speed, System.Func<Vector2, bool> walkable, System.Random random)
        {
            Vector2 point = start;
            bool moving = next >= 0 && next < path.Count && speed > 0;
            float remaining = moving ? System.Math.Clamp(speed * 0.8f, 200f, 450f) : 0f;
            if (!moving)
            {
                // Stationary scatter stays inside the catch circle.
                float angle = random.NextSingle() * System.MathF.Tau;
                float radius = System.MathF.Sqrt(random.NextSingle()) * 100f;
                Vector2 offset = new Vector2(System.MathF.Cos(angle), System.MathF.Sin(angle)) * radius;
                Advance(ref point, offset, radius, walkable);
                return point;
            }
            for (int i = next; i < path.Count && remaining > 0; i++)
            {
                Vector2 offset = path[i] - point;
                float length = offset.Length();
                if (length <= 0.001f) continue;
                float travel = System.Math.Min(remaining, length);
                if (!Advance(ref point, offset, travel, walkable)) break;
                remaining -= travel;
            }
            return point;
        }

        private static bool Advance(ref Vector2 point, Vector2 offset, float distance,
            System.Func<Vector2, bool> walkable)
        {
            if (distance <= 0.001f) return true;
            Vector2 origin = point;
            Vector2 direction = Vector2.Normalize(offset);
            int steps = (int)System.MathF.Ceiling(distance / 25f);
            for (int i = 1; i <= steps; i++)
            {
                Vector2 candidate = origin + direction * (distance * i / steps);
                if (!walkable(candidate)) return false;
                point = candidate;
            }
            return true;
        }
    }

    internal static class AxeStates
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ObjAIBase, AxeState> States = new();
        static AxeStates()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => States.Remove(c);
        }
        internal static AxeState For(ObjAIBase owner) => States.GetValue(owner, _ => new AxeState());
    }
}

namespace CharScripts
{
    public class CharScriptDraven : CharScript
    {
        public override string? BotCombatStyle => "Marksman";
        public override int[]? BotOffenseOrder => [0, 1, 2, 3];
        public override int[]? BotSkillOrder => [0, 1, 2];
        public override float BotManaReserve => 0.16f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.36f;

        public override Vector2? BotDesiredStep(AttackableUnit? target)
        {
            if (owner.Stats.IsDead) return null;
            var state = Draven.AxeStates.For(owner);
            if (state.LandingAxes.Count == 0) return null;

            float now = Time.GameTime / 1000f;
            float maxHp = owner.Stats.HealthPoints.Total;
            bool lowHp = maxHp > 0f && owner.Stats.CurrentHealth / maxHp < 0.40f;

            Vector2? best = null;
            float bestDistSq = 550f * 550f;
            for (int i = 0; i < state.LandingAxes.Count; i++)
            {
                var axe = state.LandingAxes[i];
                if (axe.Generation != state.Generation || axe.Expiry <= now) continue;

                float distSq = Vector2.DistanceSquared(owner.Position, axe.Landing);
                if (distSq > bestDistSq) continue;

                if (lowHp)
                {
                    bool unsafeMelee = false;
                    foreach (var unit in ApiFunctionManager.GetUnitsInRange(owner, 900f, true))
                    {
                        if (unit is Champion enemy && enemy.Team != owner.Team && !enemy.Stats.IsDead
                            && enemy.GetTotalAttackRange() <= 300f
                            && Vector2.DistanceSquared(axe.Landing, enemy.Position) < 250f * 250f)
                        {
                            unsafeMelee = true;
                            break;
                        }
                    }
                    if (unsafeMelee) continue;
                }

                bestDistSq = distSq;
                best = axe.Landing;
            }
            return best;
        }

        public override void OnActivate()
        {
            SetSpell(owner, 5, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, "DravenSpinningAttack2");
            SetSpell(owner, 6, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, "DravenSpinningAttack2Crit");
            SetSpell(owner, Draven.AxeState.LeftReturnSlot, SpellSlotType.ExtraSlots,
                SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.DravenSpinningReturnLeftAxe));
            AddBuff(owner, owner, new Buffs.DravenAxeController(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
        }
    }
}

namespace Spells
{
    public class DravenBasicAttack : SpellScript, IBasicAttackProjectile
    {
        protected virtual int NormalSlot => 8;

        public Spell SelectProjectile(AttackableUnit victim, HitResult result)
        {
            var state = Draven.AxeStates.For(owner);
            owner.HasAutoAttacked = true;
            if (state.Active(Time.GameTime / 1000f))
            {
                if (victim is BaseTurret or ObjBuilding)
                {
                    // A completed structure attack refreshes both axes without spending one.
                    state.HeldUntil = Time.GameTime / 1000f + 5.8f;
                }
                else
                {
                    // An axe caught during windup empowers this attack without a second cast.
                    var spinning = owner.Spells.Extra[state.SpinningSlot(result == HitResult.HIT_Critical)];
                    spinning.SetLevel(owner.Spells.Q.Level);
                    return spinning;
                }
            }
            return owner.Spells.Extra[NormalSlot];
        }
    }

    public class DravenBasicAttack2 : DravenBasicAttack { protected override int NormalSlot => 9; }
    public class DravenCritAttack : DravenBasicAttack { protected override int NormalSlot => 10; }

    public class DravenAttackP_R : SpellScript
    {
        // A basic attack, although it is released from an extra slot.
        public override SpellScriptMetadata MetaData { get; } = new() { DoesntBreakShields = true };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            hitResult = missile.CastInfo.Target?.HitResult ?? hitResult;
            if (target is BaseTurret or ObjBuilding && hitResult == HitResult.HIT_Critical)
                hitResult = HitResult.HIT_Normal;
            float multiplier = hitResult == HitResult.HIT_Critical ? owner.Stats.CriticalDamage.Total : 1f;
            ApplyDamage(owner, target, GetTotalAttackDamage(owner) * multiplier,
                DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, true, owner);
            if (hitResult == HitResult.HIT_Critical) Buffs.DravenDot.Apply(this, owner, target);
        }
    }
    public class DravenAttackP_L : DravenAttackP_R { }
    public class DravenAttackP_RC : DravenAttackP_R { }

    public class DravenSpinning : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;

        public override bool BotKeepUp
        {
            get
            {
                var state = Draven.AxeStates.For(owner);
                if (state.Held > 0) return false;
                if (owner.Stats.ManaPoints.Total > 0 && owner.Stats.CurrentMana < owner.Stats.ManaPoints.Total * 0.35f)
                    return false;
                foreach (var u in ApiFunctionManager.GetUnitsInRange(owner, 800f, true))
                {
                    if (u.Team != owner.Team && !u.Stats.IsDead && (u is Champion || u is Minion)) return true;
                }
                return false;
            }
        }

        public override bool? BotWantsCast(AttackableUnit target)
        {
            var state = Draven.AxeStates.For(owner);
            float now = Time.GameTime / 1000f;
            if (state.Held >= 2 && state.HeldUntil - now > 1.5f) return false;
            if (target != owner && state.Held < 2
                && Vector2.Distance(owner.Position, target.Position) <= owner.GetTotalAttackRange() + 150f)
            {
                return true;
            }
            return null;
        }

        public override void SelfExecute()
        {
            var state = Draven.AxeStates.For(owner);
            Draven.Effects.At(owner, $"Draven_{Draven.Effects.Skin(owner)}_Q_activation", owner.Position);
            state.Held = System.Math.Min(2, state.Held + 1);
            state.HeldUntil = Time.GameTime / 1000f + 5.8f;
        }
    }

    public class DravenSpinningAttack : SpellScript
    {
        protected virtual bool LeftAxe => false;
        private static readonly float[] Ratio = { 0.45f, 0.55f, 0.65f, 0.75f, 0.85f };
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            IsDamagingSpell = true,
            SpellFXOverrideSkins = new[] { "Draven_Gladiator", "DravenSkin03" }
        };

        // SelfExecute runs only after the attack windup completes.
        private sealed record Throw(int Generation, int Rank)
        {
            public Vector3? Impact;
        }
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<SpellMissile, Throw> launched = new();
        public override void SelfExecute()
        {
            if (spell.CurrentCastInfo?.Missile is not SpellMissile missile) return;
            var state = Draven.AxeStates.For(owner);
            if (owner.Stats.IsDead) return;
            owner.HasAutoAttacked = true;
            if (LeftAxe) state.LeftHeld = false;
            else state.RightHeld = false;
            state.NextLeft = !LeftAxe;
            launched.Add(missile, new Throw(state.Generation, System.Math.Clamp(level, 1, 5) - 1));
        }

        public override void OnMissileUpdate(SpellMissile missile)
        {
            // A dead target won't receive ApplyEffects. End the outbound leg where it is.
            if (missile.TargetUnit is not { Stats.IsDead: false } && launched.TryGetValue(missile, out _))
                missile.SetToRemove();
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (missile == null || !launched.TryGetValue(missile, out var attack) ||
                attack.Impact.HasValue || target.Stats.IsDead) return;
            // Resolve this projectile's hit even if another attack has since targeted the same unit.
            hitResult = missile.CastInfo.Target?.HitResult ?? hitResult;
            if (hitResult is HitResult.HIT_Miss or HitResult.HIT_Dodge)
            {
                launched.Remove(missile);
                return;
            }
            // Damage may kill the target and synchronously trigger removal.
            attack.Impact = GetUnitPosition(target);
            float basic = hitResult == HitResult.HIT_Critical ? owner.Stats.CriticalDamage.Total : 1f;
            float damage = GetTotalAttackDamage(owner) * (basic + Ratio[attack.Rank]);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, true, owner);

            // A critical spinning axe is still a single hit.
            Buffs.DravenDot.Apply(this, owner, target);
        }

        public override void OnMissileEnd(SpellMissile missile)
        {
            if (!launched.TryGetValue(missile, out var attack)) return;
            // Consume this throw once, before casting a separate, untargeted return.
            launched.Remove(missile);
            if (owner.Stats.IsDead || attack.Generation != Draven.AxeStates.For(owner).Generation) return;
            if (!attack.Impact.HasValue && missile.TargetUnit is { Stats.IsDead: false }) return;
            Rebound(attack.Rank, attack.Impact ?? missile.Position3D);
        }

        private void Rebound(int rank, Vector3 origin)
        {
            Vector3 ownerPos = GetUnitPosition(owner);
            Vector2 point = Draven.AxeLanding.Predict(owner.Position, owner.Waypoints,
                TargetIsMoving(owner) ? owner.CurrentWaypointKey : -1, owner.Stats.MoveSpeed.Total,
                static p => IsWalkable(p.X, p.Y), System.Random.Shared);
            var landing = new Vector3(point.X, ownerPos.Y, point.Y);
            int returnSlot = LeftAxe ? Draven.AxeState.LeftReturnSlot : Draven.AxeState.RightReturnSlot;
            SpellCast(owner, default, landing, landing, returnSlot, SpellSlotType.ExtraSlots,
                rank + 1, overrideCoolDownCheck: true, fireWithoutCasting: true,
                overrideCastPosition: true, overrideCastPos: origin);
        }
    }

    public class DravenSpinningReturn : SpellScript
    {
        protected virtual bool LeftAxe => false;
        private sealed record Flight(int Generation, EffectEmitter Marker);
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<SpellMissile, Flight> flights = new();
        private string Skin => GetSkinID(owner) switch { 1 => "Skin01", 2 => "Skin02", 3 => "Skin03", _ => "Base" };
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            SpellFXOverrideSkins = new[] { "Draven_Gladiator", "DravenSkin03" }
        };

        public override void SelfExecute()
        {
            if (spell.CurrentCastInfo?.Missile is not SpellMissile missile) return;
            var state = Draven.AxeStates.For(owner);
            float now = Time.GameTime / 1000f;
            float travelTime = spell.Data.MissileFixedTravelTime > 0f ? spell.Data.MissileFixedTravelTime : 1.5f;
            state.LandingAxes.RemoveAll(a => a.Generation != state.Generation || a.Expiry <= now);
            state.LandingAxes.Add((missile, missile.Destination, state.Generation, now + travelTime));
            var marker = new EffectEmitter("Draven", $"Draven_{Skin}_Q_reticle_self.troy", owner,
                position: missile.Destination, lifetime: spell.Data.MissileFixedTravelTime, flags: (FXFlags)48);
            flights.Add(missile, new Flight(state.Generation, marker));
            SpecialEffectService.SpawnFx([marker], owner.NetId);
        }

        public override void OnMissileEnd(SpellMissile missile)
        {
            if (!flights.TryGetValue(missile, out var flight)) return;
            flights.Remove(missile);
            flight.Marker.SetToRemove();
            var state = Draven.AxeStates.For(owner);
            state.LandingAxes.RemoveAll(a => a.Missile == missile);
            if (state.Generation != flight.Generation || owner.Stats.IsDead ||
                Vector2.DistanceSquared(missile.Position, missile.Destination) > 1f) return;
            if (!Draven.AxeLanding.InReach(owner.Position, missile.Destination)) return;
            if (LeftAxe && !state.LeftHeld) state.LeftHeld = true;
            else if (!LeftAxe && !state.RightHeld) state.RightHeld = true;
            else state.Held = System.Math.Min(2, state.Held + 1);
            state.HeldUntil = Time.GameTime / 1000f + 5.8f;
            if (!Buffs.DravenDot.Enabled) state.Adoration++;
            SetSlotSpellCooldownTimeVer2(0, 1, SpellSlotType.SpellSlots,
                SpellbookType.SPELLBOOK_CHAMPION, owner, true);
            if (!owner.IsAttacking && owner.CastSpell == null)
                owner.PlayAnimation(LeftAxe ? "spell1_Larm_catch" : "spell1_Rarm_catch");
            var success = new EffectEmitter("Draven", $"Draven_{Skin}_Q_ReticleCatchSuccess.troy", owner,
                position: missile.Destination, lifetime: 1f, flags: (FXFlags)48);
            SpecialEffectService.SpawnFx([success], owner.NetId);
        }
    }
    public class DravenSpinningReturnLeftAxe : DravenSpinningReturn { protected override bool LeftAxe => true; }

    public class DravenSpinningAttack2 : DravenSpinningAttack { protected override bool LeftAxe => true; }
    public class DravenSpinningAttackCrit : DravenSpinningAttack { }
    public class DravenSpinningAttack2Crit : DravenSpinningAttack2 { }
}

namespace Buffs
{
    public class DravenSpinning : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DravenSpinning", BuffTextureName = "Draven_SpinningAxe.dds", NonDispellable = true
        };
    }

    public class DravenPassiveStacks : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DravenPassiveStacks",
            BuffTextureName = "Draven_passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true
        };
    }

    public class DravenAxeController : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new() { PersistsThroughDeath = true };

        private EffectEmitter leftAxe;
        private EffectEmitter rightAxe;
        private int shownAxes;
        private float shownExpiry;
        private int pose;
        private DravenPassiveStacks counter;
        private int shownAdoration = -1;

        public override void OnUpdateActions()
        {
            var state = Draven.AxeStates.For((ObjAIBase)owner);
            float now = Time.GameTime / 1000f;
            if (state.Held > 0 && now >= state.HeldUntil)
            {
                state.Held = 0;
                Draven.Effects.At((ObjAIBase)owner, GetSkinID(owner) == 3 ?
                    "draven_skin03_spinning_buff_end_sound" : "draven_spinning_buff_end_sound", owner.Position);
            }
            if (shownAxes != state.Held || shownExpiry != state.HeldUntil)
            {
                shownAxes = state.Held;
                shownExpiry = state.HeldUntil;
                if (shownAxes == 0) SpellBuffClear(owner, nameof(DravenSpinning));
                else AddBuff((ObjAIBase)owner, owner, new DravenSpinning(), 2, shownAxes,
                    shownExpiry - now, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true);
            }
            if (!DravenDot.Enabled && !owner.Stats.IsDead && shownAdoration != state.Adoration)
            {
                shownAdoration = state.Adoration;
                if (shownAdoration == 0)
                {
                    SpellBuffClear(owner, nameof(DravenPassiveStacks));
                    counter = null;
                }
                else
                {
                    if (counter == null)
                    {
                        counter = new DravenPassiveStacks();
                        AddBuff((ObjAIBase)owner, owner, counter, 1, 1, 25000f,
                            BuffAddType.REPLACE_EXISTING, BuffType.COUNTER, 0, true);
                    }
                    counter.Buff?.SetCounter(shownAdoration);
                }
            }
            // There is no left-only idle/run in the client. Layer its spin over the default pose.
            int nextPose = state.RightHeld ? (state.LeftHeld ? 2 : 1) : 0;
            if (pose != nextPose)
            {
                pose = nextPose;
                owner.SetAnimStates("Idle1", pose == 2 ? "idle1_BothArms" : pose == 1 ? "idle1_Rarm_out" : "");
                owner.SetAnimStates("Run", pose == 2 ? "run_BothArms" : pose == 1 ? "run_Rarm_out" : "");
            }
            // Keep the other hand's emitter alive when one axe is thrown or caught.
            string skin = GetSkinID(owner) switch { 1 => "Skin01", 2 => "Skin02", 3 => "Skin03", _ => "Base" };
            string effect = $"Draven_{skin}_Q_buf.troy";
            if (!state.RightHeld)
            {
                if (rightAxe != null) owner.PlayAnimation("spell1_spin_right_stop");
                rightAxe?.SetToRemove();
                rightAxe = null;
            }
            else if (rightAxe == null)
            {
                owner.PlayAnimation("spell1_spin_right");
                rightAxe = new EffectEmitter("Draven", effect, owner, owner, owner, boneName: "R_weapon", flags: FXFlags.BindDirection);
                SpecialEffectService.SpawnFx([rightAxe], owner.NetId);
            }
            if (!state.LeftHeld)
            {
                if (leftAxe != null) owner.PlayAnimation("spell1_spin_left_stop");
                leftAxe?.SetToRemove();
                leftAxe = null;
            }
            else if (leftAxe == null)
            {
                owner.PlayAnimation("spell1_spin_left");
                leftAxe = new EffectEmitter("Draven", effect, owner, owner, owner, boneName: "L_weapon", flags: FXFlags.BindDirection);
                SpecialEffectService.SpawnFx([leftAxe], owner.NetId);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (leftCrit) owner.SetAnimStates("Crit", "");
            leftAxe?.SetToRemove();
            rightAxe?.SetToRemove();
        }
        private bool leftCrit;

        public override void OnPreAttack(AttackableUnit target)
        {
            var draven = (ObjAIBase)owner;
            var state = Draven.AxeStates.For(draven);
            bool empowered = state.Active(Time.GameTime / 1000f) && target is not (BaseTurret or ObjBuilding);
            state.WindupLeft = empowered ? state.UseLeft : draven.AutoAttackSpell.Script is Spells.DravenBasicAttack2;
            bool useLeftCrit = empowered && state.WindupLeft && draven.IsNextAutoCrit;
            if (leftCrit != useLeftCrit)
            {
                leftCrit = useLeftCrit;
                owner.SetAnimStates("Crit", leftCrit ? "crit_Left" : "");
            }

            // Choose only the windup hand here. All three basic scripts select the actual
            // projectile at release, after cancellations, catches and expired Q buffs.
            if (empowered && !draven.IsNextAutoCrit)
            {
                int slot = (int)SpellSlotType.BasicAttackNormalSlots + (state.WindupLeft ? 1 : 0);
                draven.SetAutoAttackSpell(slot, false);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            if (DravenDot.Enabled) return;
            var state = Draven.AxeStates.For((ObjAIBase)owner);
            if (target is Champion)
            {
                Draven.Effects.At((ObjAIBase)owner, $"Draven_{Draven.Effects.Skin(owner)}_P", owner.Position);
                IncGold(owner, 50 + 2 * state.Adoration);
                state.Adoration = 0;
            }
            else if (target is Minion)
            {
                state.Adoration++;
            }
        }

        public override void OnDeath(ObjAIBase killer, ref bool becomeZombie)
        {
            var state = Draven.AxeStates.For((ObjAIBase)owner);
            state.Generation++;
            state.Held = 0;
            if (!DravenDot.Enabled)
            {
                state.Adoration /= 2;
                shownAdoration = -1;
            }
        }
    }
}
