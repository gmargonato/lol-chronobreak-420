// Patch 4.20 Gold Standard implementation for Olaf.
// Numbers come from 4.20 spell data (Olaf.ini, OlafAxeThrowCast.ini, OlafAxeThrow.ini,
// OlafFrenziedStrikes.ini, OlafRecklessStrike.ini, OlafRagnarok.ini).
// EffectNAmount is 1-indexed ([1..5]).
//
// Custom rework (not 4.20):
// - Q: the axe stays on the ground until Olaf touches it, recalls it or dies. Casting Q again recalls it for free:
//   it shakes for a second as a warning, then flies back to Olaf and deals half damage on the way. While the axe is on the ground the slot holds a second
//   spell, OlafAxeRecall (like Lee Sin's second casts), so the client never has one spell changed under it.
// - R: lightning strikes nearby enemies while Ragnarok is active.
using System;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using GameServerCore;
using Chronobreak.GameServer.Content;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class OlafKit
    {
        // Q tuning
        public const float PickupRadius = 160f;
        public const float PickupRefund = 4.5f;
        public const float RecallRefund = 4.5f;
        public const float RecallDamageRatio = 0.5f;
        // The axe shakes on the ground this long before it flies back, so enemies can step out of its way.
        public const float RecallDelay = 1f;

        // R tuning
        public const int StormStrikes = 6;
        public const float StormInterval = 1f;
        public const int StormTargets = 3;
        public const float StormRadius = 500f;
        public const float StormBonusAdRatio = 0.2f;
        public static readonly float[] StormDamage = { 25f, 40f, 55f };

        public enum AxePhase
        {
            Held,
            Thrown,
            Grounded,
            Returning,
        }

        public class AxeState
        {
            public AxePhase Phase;
            public Vector3 Position;
            public Vector3 Direction;
            public float SlowDuration = 2f;
            // When the cooldown of the last throw ends (game seconds). The slot shows Q as ready while the axe is
            // on the ground, so the real cooldown is kept here.
            public float CooldownEnd;
            public float LastRetarget;
            // The last time the flying axe was seen, to notice one that vanished.
            public float LastMissileTime;
            // Q's damage and speed: the slot may hold the recall, which has neither.
            public SpellData ThrowData;
            // When the recalled axe takes off (game seconds); 0 while nobody called it.
            public float RecallAt;
            public int RecallLevel;
            // The buff holding the axe on the ground. One that ends by itself means Olaf died.
            public object Pickup;
        }

        private static readonly ConditionalWeakTable<ObjAIBase, AxeState> States = new();

        public static AxeState For(ObjAIBase olaf) => States.GetValue(olaf, _ => new AxeState());

        public static float RemainingCooldown(ObjAIBase olaf) => Math.Max(0f, For(olaf).CooldownEnd - GetTime());

        // Swaps the slot the same way Lee Sin's second casts do.
        private static void SwapQ(ObjAIBase olaf, string spellName)
        {
            var q = olaf.Spells.Q;
            if (q.SpellName != spellName)
            {
                olaf.SetSpell(spellName, q.Slot, !q.Sealed);
            }
        }

        public static void ShowRecall(ObjAIBase olaf)
        {
            SwapQ(olaf, nameof(OlafAxeRecall));
            olaf.Spells.Q.SetCooldown(0.1f);
        }

        // The caller sets the cooldown: a freshly swapped spell has none.
        public static void ShowThrow(ObjAIBase olaf)
        {
            SwapQ(olaf, nameof(OlafAxeThrowCast));
        }

        // The axe is back in Olaf's hands (or lost with his death): Q is a normal throw again.
        public static void EndThrow(ObjAIBase olaf, float refund)
        {
            var state = For(olaf);
            state.Phase = AxePhase.Held;
            state.RecallAt = 0f;
            state.Pickup = null;
            ShowThrow(olaf);
            olaf.Spells.Q.SetCooldown(Math.Max(0f, RemainingCooldown(olaf) - refund));
        }

        public static void DropAxe(ObjAIBase olaf, Vector3 position, Vector3 direction)
        {
            var state = For(olaf);
            state.Position = position;
            state.Direction = direction;
            state.Phase = AxePhase.Grounded;
            state.RecallAt = 0f;
            AddBuff(olaf, olaf, new Buffs.OlafAxePickup(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            ShowRecall(olaf);
        }

        public static void Catch(ObjAIBase olaf, float refund)
        {
            EndThrow(olaf, refund);
            SpellEffectCreate(out _, out _, "olaf_axe_trigger.troy", default, GetTeamID_CS(olaf), 10, 0,
                TeamId.TEAM_UNKNOWN, default, olaf, false, olaf, default, default, olaf, default, default, true);
        }

        // The recall is cast: the axe starts to shake. OlafAxePickup lets it go when the time is up.
        public static void StartRecall(ObjAIBase olaf, int level)
        {
            var state = For(olaf);
            state.RecallAt = GetTime() + RecallDelay;
            state.RecallLevel = level;
            olaf.Spells.Q.SetCooldown(RecallDelay + 0.1f);
        }

        public static void Recall(ObjAIBase olaf, int level)
        {
            var state = For(olaf);
            Vector3 olafPos = GetUnitPosition(olaf);
            Vector3 axePos = state.Position;

            state.Phase = AxePhase.Returning;
            state.RecallAt = 0f;
            state.Pickup = null;
            state.LastRetarget = 0f;
            state.LastMissileTime = GetTime();
            SpellBuffRemove(olaf, nameof(Buffs.OlafAxePickup), olaf, 0);

            // Q is the throw again, on a visible cooldown at least until the axe arrives.
            ShowThrow(olaf);
            float flightTime = DistanceBetweenPoints(olafPos, axePos) / Math.Max(1f, state.ThrowData.MissileSpeed);
            olaf.Spells.Q.SetCooldown(Math.Max(RemainingCooldown(olaf), flightTime + 0.1f));

            // OlafAxeThrow turns this missile into a returning one on its first update.
            SpellCast(olaf, default, olafPos, olafPos, 0, SpellSlotType.ExtraSlots, level,
                true, true, false, false, false, true, axePos);
        }

        // Keeps Q usable if the axe was lost: no missile was made, or it vanished without ending.
        public static void Watch(ObjAIBase olaf)
        {
            var state = For(olaf);
            bool flying = state.Phase is AxePhase.Thrown or AxePhase.Returning;
            if (flying && GetTime() - state.LastMissileTime > 0.5f
                || state.Phase == AxePhase.Grounded && GetBuffCountFromCaster(olaf, olaf, nameof(Buffs.OlafAxePickup)) == 0)
            {
                EndThrow(olaf, 0f);
            }
        }

        public static bool IsBuilding(AttackableUnit unit) =>
            unit is BaseTurret || unit is ObjBuilding;

        public static float GetBonusAD(ObjAIBase unit) =>
            Math.Max(0f, GetTotalAttackDamage(unit) - GetBaseAttackDamage(unit));
    }

    // Passive spell slot placeholder (Berserker Rage handled in CharScriptOlaf).
    public class OlafBerzerkerRage : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // Q — Undertow (Cast wrapper): Clamps throw distance to 400..1000 and fires ExtraSpell1 (OlafAxeThrow).
    public class OlafAxeThrowCast : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            return data.Effect1Amount[rank] + OlafKit.GetBonusAD(owner) * data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            DropRefusedCast = true,
        };

        // A false here greys the button out on the client, so the cooldown does the refusing. The phase only
        // matters if the cooldown is over while the axe still flies.
        public override bool CanCast()
        {
            var phase = OlafKit.For(owner).Phase;
            return phase == OlafKit.AxePhase.Held || spell.CurrentCooldown > 0f;
        }

        public override void SelfExecute()
        {
            var state = OlafKit.For(owner);
            // The engine has already started the cooldown of this throw.
            state.CooldownEnd = GetTime() + spell.CurrentCooldown;
            state.Phase = OlafKit.AxePhase.Thrown;
            state.ThrowData = spell.Data;
            state.LastMissileTime = GetTime();

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float minDist = data.Effect6Amount[rank] > 0 ? data.Effect6Amount[rank] : 400f;
            float maxDist = 1000f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            float len = delta.Length();
            Vector3 dir = len > 1f ? delta / len : new Vector3(1, 0, 0);
            float clamped = Math.Clamp(len, minDist, maxDist);
            Vector3 end = start + dir * clamped;
            end.Y = start.Y;

            // Slow duration scales linearly from Effect4 (1.5s at min range) to Effect3 (2.5s at max range).
            float minSlowDur = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 1.5f;
            float maxSlowDur = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 2.5f;
            float t = (clamped - minDist) / Math.Max(1f, maxDist - minDist);
            state.SlowDuration = minSlowDur + (maxSlowDur - minSlowDur) * t;

            FaceDirection(owner, end);
            SpellCast(owner, default, end, end, 0, SpellSlotType.ExtraSlots, level,
                true, true, false, false, false, false, default);
        }
    }

    // Q while the axe lies on the ground: a free self cast from anywhere.
    public class OlafAxeRecall : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            var data = OlafKit.For(owner).ThrowData;
            if (data == null) return 0f;
            int rank = Math.Clamp(level, 1, 5);
            return (data.Effect1Amount[rank] + OlafKit.GetBonusAD(owner) * data.Coefficient) * OlafKit.RecallDamageRatio;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            DropRefusedCast = true,
        };

        // As far as the throw reaches, measured from Olaf.
        public override bool? BotWantsCast(AttackableUnit target) =>
            target != owner && !target.Stats.IsDead && OlafKit.For(owner).Phase == OlafKit.AxePhase.Grounded
            && Vector2.Distance(owner.Position, target.Position) <= 1000f + target.CollisionRadius;

        public override bool BotUsesRecast => false;

        public override void SelfExecute()
        {
            // Picked up or lost during the wind-up.
            var state = OlafKit.For(owner);
            if (state.Phase == OlafKit.AxePhase.Grounded && state.RecallAt <= 0f)
            {
                OlafKit.StartRecall(owner, level);
            }
        }
    }

    // ExtraSpell1 — Undertow axe missile. Thrown: damage + slow along the path, then drops the axe.
    // Returning: follows Olaf and deals half damage without the slow.
    public class OlafAxeThrow : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || OlafKit.IsBuilding(target))
            {
                return;
            }
            var state = OlafKit.For(owner);
            var qData = state.ThrowData;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float damage = qData.Effect1Amount[rank] + OlafKit.GetBonusAD(owner) * qData.Coefficient;
            float slow = -qData.Effect2Amount[rank] / 100f;
            bool returning = state.Phase == OlafKit.AxePhase.Returning;
            if (returning)
            {
                damage *= OlafKit.RecallDamageRatio;
            }

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, owner);
            if (!returning)
            {
                AddBuff(owner, target, new Buffs.OlafAxeThrowSlow(slow), 1, 1, state.SlowDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
            SpellEffectCreate(out _, out _, "olaf_axeThrow_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true);
        }

        public override void OnMissileUpdate(SpellMissile missile)
        {
            var state = OlafKit.For(owner);
            state.LastMissileTime = GetTime();
            if (state.Phase != OlafKit.AxePhase.Returning || missile is not SpellLineMissile line)
            {
                return;
            }
            if (owner.Stats.IsDead)
            {
                DestroyMissile(missile);
                return;
            }
            if (!line.Bounced)
            {
                line.ReturnToCaster();
                state.LastRetarget = GetTime();
            }
            else if (GetTime() - state.LastRetarget >= 0.1f)
            {
                // The client only knows the last point it was given, so keep it aimed at a moving Olaf.
                line.UpdateReturnTarget();
                state.LastRetarget = GetTime();
            }

            // Olaf may have run further away than the cooldown set at the recall allows for.
            var q = owner.Spells.Q;
            float eta = Vector2.Distance(owner.Position, missile.Position) / Math.Max(1f, state.ThrowData.MissileSpeed);
            if (q.CurrentCooldown < eta)
            {
                q.SetCooldown(eta + 0.1f);
            }
        }

        public override void OnMissileEnd(SpellMissile missile)
        {
            // Already given up on by the watchdog.
            if (OlafKit.For(owner).Phase == OlafKit.AxePhase.Held)
            {
                return;
            }
            if (owner.Stats.IsDead)
            {
                OlafKit.EndThrow(owner, 0f);
                return;
            }
            bool caught = OlafKit.For(owner).Phase == OlafKit.AxePhase.Returning
                && Vector2.Distance(owner.Position, missile.Position) <= OlafKit.PickupRadius;
            if (caught)
            {
                OlafKit.Catch(owner, OlafKit.RecallRefund);
            }
            else
            {
                // End of the throw, or stopped early by a wind wall in either direction.
                OlafKit.DropAxe(owner, missile.Position3D, missile.Direction);
            }
        }
    }

    // W — Vicious Strikes: 6s Attack Speed + Life Steal + increased healing based on missing Health.
    public class OlafFrenziedStrikes : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float asBonus = data.Effect1Amount[rank] / 100f;
            float lifeSteal = data.Effect2Amount[rank] / 100f;
            float missingPerPct = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 2f;

            AddBuff(owner, owner, new Buffs.OlafFrenziedStrikes(asBonus, lifeSteal, missingPerPct), 1, 1, 6f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // E — Reckless Swing: True damage + 30% HP cost (refunded on kill); basic attacks reduce CD by 1s in CharScriptOlaf.
    public class OlafRecklessStrike : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_TRUE;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            return data.Effect1Amount[rank] + GetTotalAttackDamage(owner) * data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetTotalAttackDamage(owner) * data.Coefficient;
            float hpCostPct = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 30f) / 100f;
            float hpCost = damage * hpCostPct;

            // Self-cost cannot kill Olaf; clamp to leave at least 1 HP.
            float actualCost = Math.Min(hpCost, Math.Max(0f, owner.Stats.CurrentHealth - 1f));
            if (actualCost > 0f)
            {
                IncHealth(owner, -actualCost, owner);
            }

            // The client plays olaf_recklessStrike_cas.troy (the enlarged axe) by itself. Started here it never expires.
            SpellEffectCreate(out _, out _, "olaf_recklessSwing_tar_02.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true);
            SpellEffectCreate(out _, out _, "olaf_recklessSwing_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true);

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);

            // Refund health cost if Reckless Swing kills the target.
            if (target.Stats.IsDead && actualCost > 0f)
            {
                IncHealth(owner, actualCost, owner);
            }
        }
    }

    // R — Ragnarok: Cleanses all disables, grants 6s CC immunity + bonus AD (loses passive resists while active).
    public class OlafRagnarok : SpellScript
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
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float duration = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 6f;
            float bonusAd = data.Effect3Amount[rank];

            // Cleanse all existing disables.
            SpellBuffRemoveType(owner, BuffType.STUN);
            SpellBuffRemoveType(owner, BuffType.SNARE);
            SpellBuffRemoveType(owner, BuffType.SLOW);
            SpellBuffRemoveType(owner, BuffType.TAUNT);
            SpellBuffRemoveType(owner, BuffType.CHARM);
            SpellBuffRemoveType(owner, BuffType.FEAR);
            SpellBuffRemoveType(owner, BuffType.FLEE);
            SpellBuffRemoveType(owner, BuffType.SLEEP);
            SpellBuffRemoveType(owner, BuffType.SILENCE);
            SpellBuffRemoveType(owner, BuffType.BLIND);
            SpellBuffRemoveType(owner, BuffType.SUPPRESSION);
            SpellBuffRemoveType(owner, BuffType.POLYMORPH);

            AddBuff(owner, owner, new Buffs.OlafRagnarok(bonusAd), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class OlafBerzerkerRage : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "OlafBerzerkerRage",
            BuffTextureName = "Olaf_Passive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            float maxHp = GetMaxHealth(owner);
            float missingPct = maxHp > 0f ? Math.Clamp(1f - owner.Stats.CurrentHealth / maxHp, 0f, 1f) : 0f;
            IncPercentAttackSpeedMod(owner, missingPct);
            SetBuffToolTipVar(1, missingPct * 100f);
        }
    }

    public class OlafAxeThrowSlow : BuffScript
    {
        private readonly float slow;

        public OlafAxeThrowSlow(float slow = -0.29f) => this.slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "olaf_waterLog_Slow.troy" },
            BuffName = "OlafAxeThrowSlow",
            BuffTextureName = "Olaf_AxeThrow.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }

    // The axe on the ground. Lasts until Olaf touches it, recalls it or dies.
    public class OlafAxePickup : BuffScript
    {
        private Minion axe;
        private EffectEmitter allyRing;
        private EffectEmitter enemyRing;
        private float spawnTime;
        private float nextShake;
        private bool shakeLeft;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "OlafAxePickup",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            spawnTime = GetTime();
            var olaf = (ObjAIBase)owner;
            var state = Spells.OlafKit.For(olaf);

            // The ring effects have no axe in them: the axe is a unit of its own, with one model per Olaf skin.
            axe = ApiFunctionManager.AddMinion(olaf, "OlafAxe", "OlafAxe", state.Position.ToVector2(), olaf.Team,
                olaf.SkinID, ignoreCollision: true, targetable: false, visionRadius: 1);
            axe.SetCollisionRadius(0);
            SetInvulnerable(axe, true);
            axe.FaceDirection(state.Direction);
            state.Pickup = this;

            SpellEffectCreate(out allyRing, out enemyRing, "olaf_axe_totem_team_id_green.troy",
                "olaf_axe_totem_team_id_red.troy", GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner,
                false, default, default, state.Position, default, default, state.Position, false);
        }

        public override void OnUpdateActions()
        {
            var olaf = (ObjAIBase)owner;
            if (owner.Stats.IsDead)
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            var q = olaf.Spells.Q;

            // Not while the recall is being cast: picking the axe up then would turn that cast into a free throw.
            var state = Spells.OlafKit.For(olaf);
            if (state.Phase == Spells.OlafKit.AxePhase.Grounded && q.State != SpellState.CASTING && GetTime() - spawnTime >= 0.25f
                && DistanceBetweenPoints(GetUnitPosition(owner), state.Position) <= Spells.OlafKit.PickupRadius)
            {
                Spells.OlafKit.Catch(olaf, Spells.OlafKit.PickupRefund);
                SpellBuffRemoveCurrent(owner);
                return;
            }

            if (state.Phase == Spells.OlafKit.AxePhase.Grounded && state.RecallAt > 0f)
            {
                if (GetTime() >= state.RecallAt)
                {
                    Spells.OlafKit.Recall(olaf, state.RecallLevel);
                }
                else
                {
                    Shake(state);
                }
            }
        }

        // Turns the axe quickly left and right of where it points.
        private void Shake(Spells.OlafKit.AxeState state)
        {
            if (GetTime() < nextShake)
            {
                return;
            }
            nextShake = GetTime() + 0.07f;
            shakeLeft = !shakeLeft;
            float angle = shakeLeft ? 0.35f : -0.35f;
            Vector3 forward = state.Direction.LengthSquared() > 0.001f ? state.Direction : Vector3.UnitX;
            axe.FaceDirection(Vector3.Transform(forward, Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle)), false, 0.07f);
        }

        // Clients only drop a unit when it dies. Hide it first so no corpse shows, and let that reach them before the kill.
        private static void RemoveAxe(Minion unit)
        {
            if (unit == null)
            {
                return;
            }
            SetNoRender(unit, true);
            Chronobreak.GameServer.API.ApiFunctionManager.CreateTimer(0.25f, () =>
            {
                SetInvulnerable(unit, false);
                ApplyDamage(unit, unit, 10000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW,
                    1, 0, 0, false, false, unit);
            }, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveAxe(axe);
            if (allyRing != null) SpellEffectRemove(allyRing);
            if (enemyRing != null) SpellEffectRemove(enemyRing);

            var olaf = (ObjAIBase)owner;
            // Neither picked up nor recalled: Olaf died.
            var state = Spells.OlafKit.For(olaf);
            if (state.Pickup == this && state.Phase == Spells.OlafKit.AxePhase.Grounded)
            {
                Spells.OlafKit.EndThrow(olaf, 0f);
            }
        }
    }

    public class OlafFrenziedStrikes : BuffScript
    {
        private readonly float asBonus;
        private readonly float lifeSteal;
        private readonly float missingPerPct;

        public OlafFrenziedStrikes(float asBonus = 0.4f, float lifeSteal = 0.09f, float missingPerPct = 2f)
        {
            this.asBonus = asBonus;
            this.lifeSteal = lifeSteal;
            this.missingPerPct = missingPerPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "olaf_viciousStrikes_self.troy", "olaf_viciousStrikes_weapon_glow.troy" },
            BuffName = "OlafFrenziedStrikes",
            BuffTextureName = "Olaf_ViciousStrikes.dds",
        };

        public override void OnActivate()
        {
            // Life steal, spell vamp and natural regen are raised through stats in OnUpdateStats (AttackableUnit runs
            // OnHeal after applying AddHealthType.RGEN, and natural regen bypasses TakeHeal entirely).
            Chronobreak.GameServer.API.ApiEventManager.OnHeal.AddListener(this, owner, heal =>
            {
                if (heal.HealType != GameServerCore.Enums.AddHealthType.RGEN && heal.HealAmount > 0f)
                {
                    heal.HealAmount *= 1f + HealBonus();
                }
            });
        }

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, asBonus);
            IncPercentLifeStealMod(owner, lifeSteal);
            float healBonus = HealBonus();
            IncPercentHPRegenMod(owner, healBonus);
            owner.Stats.LifeSteal.IncPercentMultiplicativeBonus(healBonus);
            owner.Stats.SpellVamp.IncPercentMultiplicativeBonus(healBonus);
        }

        private float HealBonus()
        {
            float maxHp = GetMaxHealth(owner);
            float missingPct = maxHp > 0f ? Math.Clamp(1f - owner.Stats.CurrentHealth / maxHp, 0f, 1f) * 100f : 0f;
            return (missingPct / Math.Max(0.1f, missingPerPct)) * 0.01f;
        }
    }

    public class OlafRagnarok : BuffScript
    {
        private readonly float bonusAd;
        private float lastStrike;
        private int strikes;

        public OlafRagnarok(float bonusAd = 40f) => this.bonusAd = bonusAd;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "olaf_ragnorok_buff.troy", "olaf_ragnorok_enraged.troy" },
            BuffName = "OlafRagnarok",
            BuffTextureName = "Olaf_Ragnarok.dds",
        };

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            return type is not (BuffType.STUN or BuffType.SNARE or BuffType.SLOW or BuffType.TAUNT
                or BuffType.CHARM or BuffType.FEAR or BuffType.FLEE or BuffType.SLEEP or BuffType.SILENCE
                or BuffType.BLIND or BuffType.SUPPRESSION or BuffType.POLYMORPH or BuffType.KNOCKUP or BuffType.KNOCKBACK);
        }

        public override void OnUpdateStats()
        {
            IncFlatPhysicalDamageMod(owner, bonusAd);
        }

        public override void OnActivate()
        {
            SpellEffectCreate(out _, out _, "StaticField_nova.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);
        }

        public override void OnUpdateActions()
        {
            if (owner.Stats.IsDead || strikes >= Spells.OlafKit.StormStrikes
                || !ExecutePeriodically(Spells.OlafKit.StormInterval, ref lastStrike, true))
            {
                return;
            }
            strikes++;

            var olaf = (ObjAIBase)owner;
            int rank = Math.Clamp(olaf.Spells.R.Level, 1, 3);
            float damage = Spells.OlafKit.StormDamage[rank - 1]
                + Spells.OlafKit.GetBonusAD(olaf) * Spells.OlafKit.StormBonusAdRatio;

            var targets = GetVisibleUnitsInArea(olaf, owner.Position3D, Spells.OlafKit.StormRadius,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions
                    | SpellDataFlags.AffectHeroes)
                .OrderByDescending(unit => unit is Champion)
                .ThenBy(unit => Vector2.DistanceSquared(unit.Position, owner.Position))
                .Take(Spells.OlafKit.StormTargets)
                .ToList();
            foreach (var unit in targets)
            {
                SpellEffectCreate(out _, out _, "StaticField_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, unit, false, unit, default, default, unit, default, default, true);
                ApplyDamage(olaf, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, olaf);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptOlaf : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [0, 2, 1, 3]; // Q -> E -> W -> R
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        public override Vector2? BotDesiredStep(AttackableUnit? target)
        {
            if (owner.Stats.IsDead) return null;
            var state = Spells.OlafKit.For(owner);
            if (state.Phase != Spells.OlafKit.AxePhase.Grounded || state.RecallAt > 0f) return null;

            Vector2 axePos = state.Position.ToVector2();
            if (Vector2.Distance(owner.Position, axePos) > 500f) return null;
            if (target != null && target != owner && !target.Stats.IsDead
                && Vector2.Distance(axePos, target.Position) > 450f)
            {
                return null;
            }
            return axePos;
        }

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.OlafBerzerkerRage(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnUpdateActions() => Spells.OlafKit.Watch(owner);

        public override void OnUpdateStats()
        {
            // Ragnarok passive: +10/20/30 Armor & MR while Ragnarok active is NOT up.
            if (owner.Spells.R.Level > 0 && GetBuffCountFromCaster(owner, owner, nameof(Buffs.OlafRagnarok)) == 0)
            {
                int rank = Math.Clamp(owner.Spells.R.Level, 1, 3);
                float resists = owner.Spells.R.Data.Effect1Amount[rank];
                IncFlatArmorMod(owner, resists);
                IncFlatSpellBlockMod(owner, resists);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                return;
            }
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            // Reckless Swing (E, slot 2) cooldown reduced by 1s per basic attack.
            if (owner.Spells.E.Level > 0)
            {
                float cd = GetSlotSpellCooldownTime(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (cd > 0f)
                {
                    SetSlotSpellCooldownTimeVer2(Math.Max(0f, cd - 1f), 2, SpellSlotType.SpellSlots,
                        SpellbookType.SPELLBOOK_CHAMPION, owner, false);
                }
            }
        }
    }
}
