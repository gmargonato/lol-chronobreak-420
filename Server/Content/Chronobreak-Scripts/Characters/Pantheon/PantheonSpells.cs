// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Pantheon).
// Numbers come from the 4.20 spell data: PantheonQ.ini, PantheonW.ini, PantheonE.ini,
// PantheonRJump.ini, PantheonRFall.ini. EffectNAmount is 1-based (index 0 is Level0).
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    // Q — Spear Shot. Missile comes from the spell data. Effect2 is the base damage.
    // Coefficient (1.3) is the bonus-AD ratio.
    public class PantheonQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float damage = data.Effect2Amount[rank] + bonusAd * data.Coefficient;
            bool execute = GetBuffCountFromCaster(owner, owner, nameof(Buffs.PantheonEpassive)) > 0
                && target.Stats.CurrentHealth < target.Stats.HealthPoints.Total * 0.15f;
            if (execute)
            {
                // Certain Death grants 1.5x damage on Spear Shot against targets below 15% Health.
                damage *= 1.5f;
                hitResult = HitResult.HIT_Critical;
            }
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, execute, attacker);
        }
    }

    // W — Aegis of Zeonia. Leap, then magic damage and a stun once the dash lands.
    public class PantheonW : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is LaneMinion || target == owner) return false;
            if (target is not Champion c) return null;
            float dist = System.Numerics.Vector2.Distance(owner.Position, c.Position);
            if (dist > MaxLeapRange + 50f) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.25f && targetHp > 0.25f) return false;
            bool hasPassive = GetBuffCountFromCaster(owner, owner, nameof(Buffs.PantheonpassiveShield)) > 0;
            foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && System.Numerics.Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    float safeHp = hasPassive ? 0.45f : 0.55f;
                    if (myHp < safeHp || targetHp > 0.30f) return false;
                }
            }
            return null;
        }
        private const float MaxLeapRange = 600f;
        private const float CloseRange = 75f;
        private const float LandingBuffer = 125f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float stun = data.Effect2Amount[rank];

            Vector3 delta = target.Position3D - owner.Position3D;
            delta.Y = 0;
            float distance = delta.Length();
            float capped = System.Math.Min(distance, MaxLeapRange);
            float travel = capped;
            if (distance >= CloseRange)
            {
                travel = System.Math.Max(0f, capped - target.CollisionRadius - LandingBuffer);
            }
            float anim = distance >= CloseRange ? (capped >= CloseRange ? System.Math.Max(0f, capped - target.CollisionRadius - LandingBuffer) : capped) / 750f : distance / 650f;
            anim = System.Math.Clamp(anim, 0.5f, 1.25f);
            PlayAnimation("Spell2", anim, owner, false, false, true);

            var leap = new Buffs.PantheonWLeap(target, damage, stun);
            AddBuff(owner, owner, leap, 1, 1, 1.5f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            if (travel < 1f || distance < 1f)
            {
                leap.Land();
                return;
            }

            (float gravity, float speed) = Leap(capped);
            Vector3 dest = owner.Position3D + Vector3.Normalize(delta) * travel;
            FaceDirection(owner, dest);
            owner.DashToLocation(dest.ToVector2(), speed, gravity, true, false);
            CreateTimer(System.Math.Max(0.05f, travel / speed) + 0.1f, leap.Land, false, false);
        }

        private static (float Gravity, float Speed) Leap(float dist)
        {
            if (dist >= 600f) return (120f, 2300f);
            if (dist >= 500f) return (140f, 2150f);
            if (dist >= 375f) return (160f, 2000f);
            if (dist >= 275f) return (200f, 1900f);
            if (dist >= 175f) return (240f, 1800f);
            if (dist >= 75f) return (300f, 1750f);
            return (600f, 1700f);
        }
    }

    // E — Heartseeker Strike. The cone channel is ExtraSpell1 (slot 0).
    public class PantheonE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override float BotRange => 625f;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Range: 625f, Radius: 140f, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 0.25f);
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            Vector3 aim = GetSpellTargetPos(spell);
            StopMove(owner);
            FaceDirection(owner, aim);
            SpellCast(owner, default, aim, aim, 0, SpellSlotType.ExtraSlots, rank, true, false, false, false);
            PantheonKit.EnsureCertainDeath(owner);
        }
    }

    public class PantheonEChannel : SpellScript
    {
        private const float HalfAngle = 35f;
        private const float ConeRange = 675f;
        private Vector3 aim;
        private int strikes;
        private float nextStrike;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // PantheonE already did the wind-up: a second one delays the spears and the first hit.
            CastTime = 0.01f,
            ChannelDuration = 0.75f,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void ChannelingStart()
        {
            aim = GetSpellTargetPos(spell) - owner.Position3D;
            aim.Y = 0;
            strikes = 0;
            nextStrike = 0f;
            AddBuff(owner, owner, new Buffs.PantheonESound(), 1, 1, 0.75f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            Strike();
        }

        public override void ChannelingUpdateActions()
        {
            if (GetGameTime() < nextStrike)
            {
                return;
            }
            Strike();
        }

        public override void ChannelingSuccessStop() => SpellBuffRemove(owner, nameof(Buffs.PantheonESound), owner, 0);

        public override void ChannelingCancelStop() => SpellBuffRemove(owner, nameof(Buffs.PantheonESound), owner, 0);

        private void Strike()
        {
            if (strikes >= 3 || owner.Stats.IsDead)
            {
                return;
            }
            strikes++;
            nextStrike = GetGameTime() + 0.25f;
            int rank = System.Math.Clamp(owner.Spells.E.Level, 1, 5);
            // The channel spell's Coefficient is 0. The AD ratio lives on PantheonE (0.5).
            var data = owner.Spells.E.Data;
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float damage = data.Effect1Amount[rank] + bonusAd * data.Coefficient;
            var flags = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, ConeRange, flags, default, true))
            {
                if (!InCone(unit))
                {
                    continue;
                }
                float dealt = unit is Champion ? damage * 2f : damage;
                ApplyDamage(owner, unit, dealt, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
            }
        }

        private bool InCone(AttackableUnit unit)
        {
            Vector3 delta = unit.Position3D - owner.Position3D;
            delta.Y = 0;
            if (delta.LengthSquared() < 1f || delta.Length() > ConeRange || aim.LengthSquared() < 1f)
            {
                return false;
            }
            float dot = System.Math.Clamp(Vector3.Dot(Vector3.Normalize(aim), Vector3.Normalize(delta)), -1f, 1f);
            float degrees = System.MathF.Acos(dot) * (180f / System.MathF.PI);
            return degrees <= HalfAngle;
        }
    }

    // R — Grand Skyfall. 2 second channel, then the fall spell (ExtraSpell2, slot 1).
    public class PantheonRJump : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 5500f, Radius: 450f, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 2.5f);

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c || c == owner) return false;
            float dist = System.Numerics.Vector2.Distance(owner.Position, c.Position);
            if (dist < 900f || dist > 5500f) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.45f) return false;
            // Do not start a 2s channel with an enemy champion already on top of Pantheon.
            foreach (var threat in GetUnitsInArea(owner, owner.Position3D, 700f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (threat is Champion && !threat.Stats.IsDead) return false;
            }
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && System.Numerics.Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.70f || targetHp > 0.35f) return false;
                }
            }
            int clustered = 0;
            foreach (var enemy in GetUnitsInArea(owner, c.Position3D, 500f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (enemy is Champion && !enemy.Stats.IsDead) clustered++;
            }
            return (targetHp <= 0.60f || clustered >= 2) ? null : false;
        }
        private Vector3 targetPos;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            ChannelDuration = 2f,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
        };

        public override void ChannelingStart()
        {
            targetPos = GetSpellTargetPos(spell);
            FaceDirection(owner, targetPos);
            PantheonKit.SealBasics(owner, true);
            SpellEffectCreate(out _, out _, "Pantheon_Base_R_cas.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default,
                owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            PantheonKit.AddCounter(owner);
        }

        public override void ChannelingSuccessStop()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            AddPosPerceptionBubble(owner.Team, 700f, targetPos, 6f, null, false);
            SpellEffectCreate(out _, out _, "Pantheon_Base_R_jump.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default,
                owner, false, default, default, owner.Position3D, default, default, owner.Position3D, true, false, false, false, false);
            SpellCast(owner, default, targetPos, targetPos, 1, SpellSlotType.ExtraSlots, rank, true, false, false, true);
        }

        public override void ChannelingCancelStop()
        {
            PantheonKit.SealBasics(owner, false);
            int rank = System.Math.Clamp(owner.Spells.R.Level, 1, 3);
            SetSlotSpellCooldownTimeVer2(30f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, true);
            IncPAR(owner, owner.Spells.R.Data.Effect3Amount[rank], PrimaryAbilityResourceType.MANA);
        }
    }

    public class PantheonRFall : SpellScript
    {
        private const float InnerRadius = 250f;
        private Vector3 landPos;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            ChannelDuration = 0.1f, // the leap itself is the half second of cast time before it; then straight down
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void ChannelingStart()
        {
            landPos = GetSpellTargetPos(spell);
            AddBuff(owner, owner, new Buffs.PantheonRJump(), 1, 1, 2f,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void ChannelingSuccessStop()
        {
            SpellBuffRemove(owner, nameof(Buffs.PantheonRJump), owner, 0);
            TeleportToPosition(owner, landPos);
            PantheonKit.SealBasics(owner, false);
            SpellEffectCreate(out _, out _, "Pantheon_Base_R_aoe_explosion.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default,
                owner, false, default, default, landPos, default, default, landPos, true, false, false, false, false);
            Impact();
        }

        public override void ChannelingCancelStop()
        {
            SpellBuffRemove(owner, nameof(Buffs.PantheonRJump), owner, 0);
            PantheonKit.SealBasics(owner, false);
        }

        private void Impact()
        {
            int rank = System.Math.Clamp(owner.Spells.R.Level, 1, 3);
            var data = owner.Spells.R.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float maxDamage = data.Effect1Amount[rank] + ap * data.Coefficient;
            float minDamage = data.Effect1Amount[rank] * 0.5f + ap * data.Coefficient * 0.5f;
            float outer = spell.Data.CastRadius[0] > 1f ? spell.Data.CastRadius[0] : 700f;
            float slow = -data.Effect4Amount[rank] / 100f;
            var flags = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, outer, flags, default, true))
            {
                float distance = DistanceBetweenObjects(owner, unit);
                float damage;
                if (distance <= InnerRadius)
                {
                    damage = maxDamage;
                }
                else
                {
                    float span = System.Math.Max(1f, outer - InnerRadius);
                    float factor = 1f - ((distance - InnerRadius) / span);
                    factor = System.Math.Clamp(factor, 0f, 1f);
                    damage = minDamage + factor * (maxDamage - minDamage);
                }
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
                AddBuff(owner, unit, new Buffs.PantheonSkyfallSlow(slow), 1, 1, 1f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }

    internal static class PantheonKit
    {
        public static void SealBasics(ObjAIBase pantheon, bool isSealed)
        {
            SealSpellSlot(0, SpellSlotType.SpellSlots, pantheon, isSealed, SpellbookType.SPELLBOOK_CHAMPION);
            SealSpellSlot(1, SpellSlotType.SpellSlots, pantheon, isSealed, SpellbookType.SPELLBOOK_CHAMPION);
            SealSpellSlot(2, SpellSlotType.SpellSlots, pantheon, isSealed, SpellbookType.SPELLBOOK_CHAMPION);
        }

        public static void AddCounter(ObjAIBase pantheon)
        {
            int stacks = GetBuffCountFromCaster(pantheon, pantheon, nameof(Buffs.PantheonpassiveCounter));
            bool shielded = GetBuffCountFromCaster(pantheon, pantheon, nameof(Buffs.PantheonpassiveShield)) > 0;
            if (shielded && stacks == 3)
            {
                return;
            }
            AddBuff(pantheon, pantheon, new Buffs.PantheonpassiveCounter(), 4, 1, 25000,
                BuffAddType.STACKS_AND_OVERLAPS, BuffType.AURA, 0, true, false, false);
        }

        public static void EnsureCertainDeath(ObjAIBase pantheon)
        {
            if (GetSlotSpellLevel(pantheon, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) <= 0)
            {
                return;
            }
            if (GetBuffCountFromCaster(pantheon, pantheon, nameof(Buffs.PantheonEpassive)) > 0)
            {
                return;
            }
            AddBuff(pantheon, pantheon, new Buffs.PantheonEpassive(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class PantheonWLeap : BuffScript
    {
        private readonly AttackableUnit victim;
        private readonly float damage;
        private readonly float stun;
        private bool landed;

        public PantheonWLeap(AttackableUnit victim, float damage = 0, float stun = 1f)
        {
            this.victim = victim;
            this.damage = damage;
            this.stun = stun;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PantheonWLeap",
        };

        public override void OnMoveSuccess() => Land();

        public override void OnMoveFailure() => Land();

        public void Land()
        {
            if (landed)
            {
                return;
            }
            landed = true;
            if (owner is ObjAIBase body)
            {
                body.StopAnimation("Spell2", fade: true);
            }
            if (victim == null || victim.Stats.IsDead || owner.Stats.IsDead)
            {
                return;
            }
            // The spell data misspells this effect. It also carries the sound of the hit.
            SpellEffectCreate(out _, out _, "Pantheon_Base_W_tar.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default,
                (ObjAIBase)owner, false, victim, default, default, victim, default, default, true, false, false, false, false);
            ApplyDamage((ObjAIBase)attacker, victim, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, (ObjAIBase)attacker);
            ApplyStun((ObjAIBase)attacker, victim, stun);
            AddBuff((ObjAIBase)attacker, owner, new PantheonpassiveShield(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            if (victim is Champion && victim.Team != owner.Team)
            {
                IssueOrder(owner, OrderType.AttackTo, default, victim);
            }
        }
    }

    public class PantheonEpassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PantheonCertainDeath",
            BuffTextureName = "Pantheon_CD.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                return;
            }
            if (target.Stats.CurrentHealth >= target.Stats.HealthPoints.Total * 0.15f)
            {
                return;
            }
            damageAmount = GetTotalAttackDamage(owner) * 2f;
        }
    }

    public class PantheonESound : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Pantheon HeartseekerSound",
            BuffTextureName = "Pantheon_HSS.dds",
        };

        private EffectEmitter spears;

        public override void OnActivate()
        {
            // The client draws the spears against the direction it is given. Without one they follow the pose of his hand.
            Vector3 behind = owner.Position3D - owner.Direction * 100f;
            SpellEffectCreate(out spears, out _, "Pantheon_Base_E_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, FXFlags.GivenDirection,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, "L_BUFFBONE_GLB_HAND_LOC", default, owner, default, default,
                false, false, false, false, false, orientTowards: behind);
        }

        public override void OnDeactivate(bool expired)
        {
            if (spears != null)
            {
                SpellEffectRemove(spears);
            }
        }
    }

    public class PantheonpassiveCounter : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Pantheon Aegis Counter",
            BuffTextureName = "Pantheon_AOZ_Charging.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            if (GetBuffCountFromCaster(owner, attacker, nameof(PantheonpassiveCounter)) < 4)
            {
                return;
            }
            if (GetBuffCountFromCaster(owner, attacker, nameof(PantheonpassiveShield)) > 0)
            {
                return;
            }
            AddBuff((ObjAIBase)attacker, owner, new PantheonpassiveShield(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            SpellBuffClear(owner, nameof(PantheonpassiveCounter));
        }
    }

    public class PantheonpassiveShield : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "C_BUFFBONE_GLB_CENTER_LOC" },
            AutoBuffActivateEffect = new[] { "pantheon_aoz_passive.troy" },
            BuffName = "PantheonAegisShield",
            BuffTextureName = "Pantheon_AOZ.dds",
            NonDispellable = true,
        };

        public override void OnBeingHit(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                return;
            }
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            if (attacker.Team == owner.Team || !Blocks(attacker))
            {
                return;
            }
            damageAmount = 0f;
            SpellBuffRemoveCurrent(owner);
            ApiHandlers.PacketNotifier.NotifyDisplayFloatingText(new FloatingTextData(owner, "Blocked!", FloatTextType.Absorbed, 1073741833));
        }

        // Lane minions and small monsters do not use up the block. A turret's missile is blocked, a laser is not.
        private static bool Blocks(ObjAIBase unit) => unit is Champion
            || (unit is BaseTurret && unit.AutoAttackSpell?.Data.CastType == CastType.CAST_TargetMissile)
            || (unit is NeutralMinion && (unit.CharData.UnitTags & (UnitTag.Monster_Large | UnitTag.Monster_Epic)) != 0);

        public override void OnDeactivate(bool expired)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(PantheonpassiveCounter)) < 4)
            {
                return;
            }
            if (owner is not ObjAIBase body)
            {
                return;
            }
            AddBuff(body, owner, new PantheonpassiveShield(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            SpellBuffClear(owner, nameof(PantheonpassiveCounter));
        }
    }

    public class PantheonRJump : BuffScript
    {
        private float hideAt;
        private bool hidden;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Pantheon Grand Skyfall",
            BuffTextureName = "Pantheon_GrandSkyfall.dds",
        };

        public override void OnActivate()
        {
            hideAt = GetGameTime() + 0.15f;
        }

        public override void OnUpdateStats()
        {
            if (GetGameTime() < hideAt)
            {
                return;
            }
            hidden = true;
            SetCanAttack(owner, false);
            SetTargetable(owner, false);
            SetNoRender(owner, true);
            SetInvulnerable(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            if (!hidden)
            {
                return;
            }
            SetCanAttack(owner, true);
            SetTargetable(owner, true);
            SetNoRender(owner, false);
            SetInvulnerable(owner, false);
        }
    }

    public class PantheonSkyfallSlow : BuffScript
    {
        private readonly float moveSpeedMod;

        public PantheonSkyfallSlow(float moveSpeedMod = -0.35f)
        {
            this.moveSpeedMod = moveSpeedMod;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "GLOBAL_SLOW.TROY" },
            BuffName = "PantheonSkyfallSlow",
            BuffTextureName = "Pantheon_GrandSkyfall.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeedMod);
        }
    }
}

namespace CharScripts
{
    public class CharScriptPantheon : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [1, 0, 2, 3]; // W -> Q -> E -> R (PantheonRJump.BotWantsCast gates R to 900-5500 engages)
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.30f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            Spells.PantheonKit.EnsureCertainDeath(owner);
        }

        private bool rangeShown;

        // R is global [CUSTOM], but the client's own data still says 5500.
        private void ShowGlobalRange()
        {
            if (owner is Champion player)
            {
                ApiFunctionManager.SetClientCastRange(player, 3, 25000);
            }
        }

        public override void OnUpdateActions()
        {
            if (!rangeShown && GetGameTime() >= 1f)
            {
                rangeShown = true;
                ShowGlobalRange();
            }
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            SetSpellToolTipVar(bonusAd * owner.Spells.Q.Data.Coefficient, 1, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            SetSpellToolTipVar(bonusAd * owner.Spells.E.Data.Coefficient, 1, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }

        public override void OnLevelUpSpell(int slot)
        {
            if (slot == 2)
            {
                Spells.PantheonKit.EnsureCertainDeath(owner);
            }
            if (slot == 3) ShowGlobalRange();
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellName is nameof(Spells.PantheonQ) or nameof(Spells.PantheonE))
            {
                Spells.PantheonKit.AddCounter(owner);
            }
        }

        public override void OnLaunchAttack(AttackableUnit target)
        {
            Spells.PantheonKit.AddCounter(owner);
        }
    }
}
