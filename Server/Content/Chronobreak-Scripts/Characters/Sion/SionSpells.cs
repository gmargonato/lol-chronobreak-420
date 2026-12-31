#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Patch 4.20 Sion (4.18 VGU) — Glory in Death, Decimating Smash, Soul Furnace, Roar of the Slayer, Unstoppable Onslaught.
    public class SionPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class SionPassiveSpeed : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };

        public override void SelfExecute()
        {
            Buffs.SionPassiveZombie.TryTriggerDeathSurge(owner);
        }
    }

    // Q — Decimating Smash (up to 2s charge cone: <1s slow, >=1s knockup + stun scaling up to 2.25s)
    public class SionQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override float BotRange => 600f;

        private const float ZoneLength = 750f;
        private const float HalfWidth = 150f;
        private const StatusFlags Interrupts = StatusFlags.Stunned | StatusFlags.Silenced | StatusFlags.Suppressed
            | StatusFlags.Feared | StatusFlags.Charmed | StatusFlags.Taunted | StatusFlags.Sleep;

        private float chargeStart;
        private Vector3 aimDir;
        private bool slammed;
        private bool surged;
        private EffectEmitter? indicatorFx;

        // Charging Q would stop him in the middle of Unstoppable Onslaught and waste it.
        public override bool CanCast() => !HasBuff(owner, nameof(Buffs.SionRCharge));

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // A queued Q would stop the charge as well.
            DropRefusedCast = true,
            CastingBreaksStealth = true,
            ChannelDuration = 2f,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void ChannelingStart()
        {
            // In zombie form the press is Death Surge. The channel can only be stopped once it is running.
            surged = Buffs.SionPassiveZombie.TryTriggerDeathSurge(owner);
            if (surged)
            {
                slammed = true;
                return;
            }

            chargeStart = GetGameTime();
            slammed = false;
            Vector3 start = GetUnitPosition(owner);
            Vector3 dir = GetCastSpellTargetPos(spell) - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f) dir = owner.Direction;
            aimDir = Vector3.Normalize(dir);
            FaceDirection(owner, start + aimDir * 200f);

            SpellEffectCreate(out indicatorFx, out _, "Sion_Base_Q_Indicator.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        // Pressing Q again while charging releases the slam. The channel ends and goes on cooldown here,
        // before the press is checked, so it cannot start a second charge.
        public override void AdjustCastInfo()
        {
            if (spell.State == SpellState.CHANNELING)
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Casting);
            }
        }

        // Bots: slam once it stuns, or early when the last champion is walking out.
        public override void ChannelingUpdateActions()
        {
            if (surged)
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Casting);
                return;
            }
            if (!owner.IsBot || slammed) return;
            float elapsed = GetGameTime() - chargeStart;
            Vector2 aim = new(aimDir.X, aimDir.Z);
            bool caught = GetUnitsInArea(owner, owner.Position3D, ZoneLength + 100f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true).Any(u =>
            {
                Vector2 to = u.Position - owner.Position;
                float along = Vector2.Dot(to, aim);
                return !IsDead(u) && along > 0f && along <= ZoneLength && (to - aim * along).Length() <= HalfWidth;
            });
            if (elapsed >= 1.05f || !caught)
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Casting);
            }
        }

        public override void ChannelingCancelStop() => Slam();

        public override void ChannelingSuccessStop() => Slam();

        private void Slam()
        {
            indicatorFx?.SetToRemove();
            // Crowd control that interrupts the charge stops the slam; a knock-up only takes his casting away.
            if (slammed || IsDead(owner) || (owner.Status & Interrupts) != 0 || !GetCanCast(owner)) return;
            slammed = true;

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float elapsed = Math.Clamp(GetGameTime() - chargeStart, 0f, 2f);
            float t = elapsed / 2f;

            float totalAd = GetTotalAttackDamage(owner);
            float minDmg = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (20f * rank)) + totalAd * 0.6f;
            float maxDmg = (data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : (60f * rank)) + totalAd * 1.8f;
            float damage = minDmg + (maxDmg - minDmg) * t;
            bool heavy = elapsed >= 1.0f;
            float stunDur = heavy ? (1.25f + (elapsed - 1.0f)) : 0f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 center = start + aimDir * (ZoneLength * 0.5f);
            string hitFx = heavy ? "Sion_Base_Q_Hit3.troy" : "Sion_Base_Q_Hit1.troy";

            SpellEffectCreate(out _, out _, heavy ? "Sion_Base_Q3_tar.troy" : "Sion_Base_Q1_tar.troy", default,
                GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, center,
                default, default, center, true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(owner, center, ZoneLength * 0.6f + HalfWidth,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit)) continue;
                Vector3 toU = GetUnitPosition(unit) - start;
                toU.Y = 0;
                float proj = Vector3.Dot(toU, aimDir);
                if (proj < -40f || proj > ZoneLength + unit.CollisionRadius) continue;
                float perp = (toU - aimDir * proj).Length();
                if (perp > HalfWidth + unit.CollisionRadius) continue;

                BreakSpellShields(unit);
                float unitDmg = unit is Champion ? damage : unit is NeutralMinion ? damage * 0.8f : damage * 0.6f;
                ApplyDamage(owner, unit, unitDmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
                SpellEffectCreate(out _, out _, hitFx, default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN,
                    default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);

                if (heavy)
                {
                    Vector3 bounce = GetRandomPointInAreaUnit(unit, 10f, 10f);
                    Move(unit, bounce, 10f, 20f, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                        ForceMovementOrdersType.CANCEL_ORDER, 10f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
                    ApplyStun(owner, unit, stunDur);
                }
                else
                {
                    AddBuff(owner, unit, new Buffs.SionSlow(0.50f), 1, 1, 0.25f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }
    }

    // W — Soul Furnace (max-HP scaling shield that detonates after 2s/recast for % max HP magic dmg)
    public class SionW : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (Buffs.SionPassiveZombie.TryTriggerDeathSurge(owner)) return;
            if (Buffs.SionWShield.TryDetonate(owner))
            {
                // Detonating is free; the press was charged like a cast.
                IncPAR(owner, spell.Data.ManaCost[Math.Clamp(level, 1, 5)], PrimaryAbilityResourceType.MANA);
                return;
            }

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float maxHp = GetMaxHealth(owner);
            float shieldAmt = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (5f + 25f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.4f)
                + maxHp * ((data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 10f) / 100f);

            float detBase = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (15f + 25f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.4f);
            float detPct = (data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : (9f + rank)) / 100f;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 400f;

            AddBuff(owner, owner, new Buffs.SionWShield(rank, shieldAmt, detBase, detPct, radius), 1, 1, 6f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SetSlotSpellCooldownTimeVer2(2f, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
        }
    }

    public class SionWDetonate : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute() => Buffs.SionWShield.TryDetonate(owner);
    }

    // E — Roar of the Slayer (line shout slowing + 20% armor shred; kicks first minion/monster back dealing +50% dmg + slow)
    public class SionE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new();

        private const float ShoutRange = 800f;
        private const float KickRange = 1300f;
        private const float Speed = 1800f;
        private const float HalfWidth = 80f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (Buffs.SionPassiveZombie.TryTriggerDeathSurge(owner)) return;

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (35f + 35f * rank))
                + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.4f);
            float slowPct = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (35f + 5f * rank)) / 100f;
            float armorShredPct = (data.Effect5Amount[rank] > 0 ? data.Effect5Amount[rank] : 20f) / 100f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 dir = GetCastSpellTargetPos(spell) - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f) dir = owner.Direction;
            dir = Vector3.Normalize(dir);
            FaceDirection(owner, start + dir * 200f);

            SpellEffectCreate(out _, out _, "Sion_Base_E_Cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            AttackableUnit? firstHit = null;
            float bestDist = ShoutRange;
            foreach (var unit in GetUnitsInArea(owner, start + dir * (ShoutRange * 0.5f), ShoutRange * 0.55f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit) || ApiFunctionManager.IsWard(unit)) continue;
                Vector3 toU = GetUnitPosition(unit) - start;
                toU.Y = 0;
                float proj = Vector3.Dot(toU, dir);
                if (proj < 0 || proj > ShoutRange) continue;
                float perp = (toU - dir * proj).Length();
                if (perp <= HalfWidth + unit.CollisionRadius && proj < bestDist)
                {
                    bestDist = proj;
                    firstHit = unit;
                }
            }

            Vector3 hitPos = start + dir * bestDist;
            hitPos.Y = start.Y;
            SpellEffectCreate(out _, out _, "Sion_Base_E_Mis.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, default, default, hitPos,
                true, false, false, false, false);

            if (firstHit == null) return;

            var caster = owner;
            float travelTime = Math.Max(0.05f, bestDist / Speed);
            CreateTimer(travelTime, () =>
            {
                if (IsDead(firstHit)) return;
                BreakSpellShields(firstHit);
                ApplyDamage(caster, firstHit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                    1, 0, 0, false, false, caster);
                AddBuff(caster, firstHit, new Buffs.SionSlow(slowPct), 1, 1, 2.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                AddBuff(caster, firstHit, new Buffs.SionEArmorShred(armorShredPct), 1, 1, 2.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
                SpellEffectCreate(out _, out _, "Sion_Base_E_Tar.troy", default, GetTeamID_CS(caster), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, caster, false, firstHit, default, default, firstHit, default, default,
                    true, false, false, false, false);

                if (firstHit is not Champion)
                {
                    // Knock non-champion unit back along line, dealing +50% dmg and slow to enemies passed through
                    Vector3 kickStart = GetUnitPosition(firstHit);
                    Vector3 kickEnd = kickStart + dir * KickRange;
                    kickEnd.Y = kickStart.Y;
                    Move(firstHit, kickEnd, Speed, 0, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                        ForceMovementOrdersType.CANCEL_ORDER, KickRange, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);

                    float bonusDmg = damage * 1.5f;
                    foreach (var victim in GetUnitsInArea(caster, kickStart + dir * (KickRange * 0.5f), KickRange * 0.55f,
                        SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                        default, true))
                    {
                        if (victim == firstHit || IsDead(victim) || ApiFunctionManager.IsWard(victim)) continue;
                        Vector3 toV = GetUnitPosition(victim) - kickStart;
                        toV.Y = 0;
                        float proj = Vector3.Dot(toV, dir);
                        if (proj < 0 || proj > KickRange) continue;
                        float perp = (toV - dir * proj).Length();
                        if (perp > HalfWidth + victim.CollisionRadius) continue;

                        // Hit as the kicked unit reaches it.
                        AttackableUnit passed = victim;
                        CreateTimer(Math.Max(0.01f, proj / Speed), () =>
                        {
                            if (IsDead(passed)) return;
                            BreakSpellShields(passed);
                            ApplyDamage(caster, passed, bonusDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                                1, 0, 0, false, false, caster);
                            AddBuff(caster, passed, new Buffs.SionSlow(slowPct), 1, 1, 2.5f,
                                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                            AddBuff(caster, passed, new Buffs.SionEArmorShred(armorShredPct), 1, 1, 2.5f,
                                BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
                        }, false, false);
                    }
                }
            }, false, false);
        }
    }

    // R — Unstoppable Onslaught (unstoppable charge scaling dmg & stun with distance, recastable)
    public class SionR : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose;
        // Bots: a straight charge from middle range, ahead of where the target is walking.
        public override float BotRange => 1600f;
        public override bool? BotWantsCast(AttackableUnit target) => target is Champion
            && Vector2.Distance(owner.Position, target.Position) is > 350f and < 1600f ? null : false;
        public override Vector2? BotAim(AttackableUnit target)
        {
            if (target.Waypoints is not { Count: > 0 } path) return null;
            Vector2 travel = path[^1] - target.Position;
            float left = travel.Length();
            float lead = target.Stats.MoveSpeed.Total * Vector2.Distance(owner.Position, target.Position) / 950f;
            return left < 1f ? target.Position : target.Position + travel / left * System.Math.Min(left, lead);
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        private bool surged;

        // Pressing R during the charge ends it. The charge goes on cooldown here, before the press is
        // checked, so it cannot start a second one (and costs no mana).
        public override void AdjustCastInfo() => Buffs.SionRCharge.TryCancel(owner);

        // The data makes R an 8 s channel that can move. The charge starts with the channel; the dash then
        // ends the channel, so nothing here may wait for it to complete.
        public override void ChannelingStart()
        {
            surged = Buffs.SionPassiveZombie.TryTriggerDeathSurge(owner);
            if (!surged) Charge();
        }

        public override void ChannelingUpdateActions()
        {
            if (surged)
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Casting);
            }
        }

        private void Charge()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float minDmg = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (150f * rank)) + bonusAd * 0.4f;
            float maxDmg = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (300f * rank)) + bonusAd * 0.8f;
            float slowPct = (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (35f + 5f * rank)) / 100f;
            float minStun = data.Effect5Amount[rank] > 0 ? data.Effect5Amount[rank] : 0.75f;
            float maxStun = data.Effect6Amount[rank] > 0 ? data.Effect6Amount[rank] : 1.75f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 dir = GetCastSpellTargetPos(spell) - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f) dir = owner.Direction;
            dir = Vector3.Normalize(dir);
            FaceDirection(owner, start + dir * 200f);

            SpellEffectCreate(out _, out _, "Sion_Base_R_Cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            AddBuff(owner, owner, new Buffs.SionRCharge(rank, dir, start, minDmg, maxDmg, slowPct, minStun, maxStun),
                1, 1, 8f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class SionRRun : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
        public override void SelfExecute() => Buffs.SionRCharge.TryCancel(owner);
    }

    // ExtraSpells
    public class SionQDamage : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SionEMissile : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SionQHitParticleMissile : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SionQHitParticleMissile2 : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SionQIndicatorMissile : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SionQIndicatorMissile2 : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SionQShapeCut : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SionBasicAttackTower : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SionBasicAttackTower2 : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SionBasicAttackPassive : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SionBasicAttackPassive2 : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class SionVOModeChange : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
}

namespace Buffs
{
    // Passive — Glory in Death trigger + Soul Furnace permanent HP stacking
    public class SionPassive : BuffScript
    {
        private static readonly Dictionary<uint, float> BonusHpMap = new();

        static SionPassive()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => BonusHpMap.Remove(c.NetId);
        }

        public static void Reset(uint netId) => BonusHpMap[netId] = 0f;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SionPassive",
            BuffTextureName = "Sion_Passive1.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnDeath(ObjAIBase killer, ref bool becomeZombie)
        {
            if (SpellBuffCount(owner, nameof(SionPassiveZombie), (ObjAIBase)owner) > 0)
            {
                return;
            }
            becomeZombie = true;
            if (owner is ObjAIBase sion)
            {
                AddBuff(sion, sion, new SionPassiveZombie(), 1, 1, 20f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            if (owner is not ObjAIBase sion || target == null) return;
            if (GetSlotSpellLevel(sion, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) <= 0) return;

            const UnitTag Large = UnitTag.Monster_Large | UnitTag.Monster_Epic | UnitTag.Minion_Lane_Siege | UnitTag.Minion_Lane_Super;
            bool isLarge = target is Champion || (target is ObjAIBase unit && (unit.CharData.UnitTags & Large) != 0);
            float gain = isLarge ? 10f : 2f;
            IncPermanentFlatHPPoolMod(sion, gain);
            IncHealth(sion, gain, sion);
            float total = (BonusHpMap.TryGetValue(sion.NetId, out float cur) ? cur : 0f) + gain;
            BonusHpMap[sion.NetId] = total;
            SetSpellToolTipVar(total, 1, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, sion);
        }

        public override void OnAssist(ObjAIBase attacker, AttackableUnit target)
        {
            if (owner is not ObjAIBase sion || target is not Champion) return;
            if (GetSlotSpellLevel(sion, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) <= 0) return;

            IncPermanentFlatHPPoolMod(sion, 10f);
            IncHealth(sion, 10f, sion);
            float total = (BonusHpMap.TryGetValue(sion.NetId, out float cur) ? cur : 0f) + 10f;
            BonusHpMap[sion.NetId] = total;
            SetSpellToolTipVar(total, 1, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, sion);
        }
    }

    public class SionPassiveZombie : BuffScript
    {
        private static readonly Dictionary<uint, SionPassiveZombie> Active = new();

        static SionPassiveZombie()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Active.Remove(c.NetId);
        }

        private float nextDrainTime;
        private int drainTicks;
        private bool surgeUsed;
        private EffectEmitter? fx;

        public static bool TryTriggerDeathSurge(ObjAIBase sion)
        {
            if (!Active.TryGetValue(sion.NetId, out var z)) return false;
            if (!z.surgeUsed)
            {
                z.surgeUsed = true;
                z.AddBuff(sion, sion, new SionPassiveSpeedBuff(), 1, 1, 1.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
            return true;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SionPassiveZombie",
            BuffTextureName = "Sion_Passive2.dds",
            // It is added as he dies: without this the death takes it straight off again.
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            Active[owner.NetId] = this;
            IncHealth(owner, GetMaxHealth(owner), owner);
            nextDrainTime = GetGameTime() + 0.25f;
            SpellEffectCreate(out fx, out _, "Sion_Base_Passive_Skin.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (Active.TryGetValue(owner.NetId, out var cur) && cur == this)
            {
                Active.Remove(owner.NetId);
            }
            fx?.SetToRemove();
            // Still standing when the time runs out: he falls now.
            if (owner.Stats.IsZombie) ForceDead(owner);
        }

        public override void OnUpdateStats()
        {
            IncPercentLifeStealMod(owner, 1.0f);
            IncPercentAttackSpeedMod(owner, 1.0f);
        }

        public override void OnUpdateActions()
        {
            // The drain or an enemy finished the zombie off.
            if (!owner.Stats.IsZombie)
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            float now = GetGameTime();
            if (now < nextDrainTime) return;
            nextDrainTime = now + 0.25f;
            drainTicks++;

            int lvl = Math.Clamp(GetLevel(owner), 1, 18);
            float drain = (2f + 1.4f * lvl) * (1f + drainTicks * 0.12f);
            ApplyDamage((ObjAIBase)owner, owner, drain, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW,
                1, 0, 0, false, false, (ObjAIBase)owner);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target == null || owner is not ObjAIBase sion) return;
            if (target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding) return;

            float bonus = GetMaxHealth(target) * 0.10f;
            if (target is not Champion && target.Team == TeamId.TEAM_NEUTRAL)
            {
                bonus = Math.Min(75f, bonus);
            }
            damageAmount += bonus;
            SpellEffectCreate(out _, out _, "Sion_Base_Passive_Tar.troy", default, GetTeamID_CS(sion), 10, 0,
                TeamId.TEAM_UNKNOWN, default, sion, false, target, default, default, target, default, default,
                true, false, false, false, false);
        }
    }

    public class SionPassiveSpeedBuff : BuffScript
    {
        private EffectEmitter? fx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SionPassiveSpeed",
            BuffTextureName = "Sion_Passive2.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "Sion_Base_Passive_Speed.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => fx?.SetToRemove();
        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, 0.50f);
    }

    public class SionWShield : BuffScript
    {
        private static readonly Dictionary<uint, SionWShield> Active = new();

        static SionWShield()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Active.Remove(c.NetId);
        }

        private readonly int rank;
        private readonly float amount;
        private readonly float detBase;
        private readonly float detPct;
        private readonly float radius;
        private float startTime;
        private bool detonated;
        private Shield? shield;
        private EffectEmitter? fx;

        public SionWShield(int rank = 1, float amount = 30f, float detBase = 40f, float detPct = 0.10f, float radius = 400f)
        {
            this.rank = rank;
            this.amount = amount;
            this.detBase = detBase;
            this.detPct = detPct;
            this.radius = radius;
        }

        public static bool TryDetonate(ObjAIBase sion)
        {
            if (Active.TryGetValue(sion.NetId, out var s) && !s.detonated)
            {
                if (GetGameTime() - s.startTime < 2f) return true; // ignore premature recast
                s.Detonate();
                SpellBuffRemove(sion, nameof(SionWShield), sion);
                return true;
            }
            return false;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SionW",
            BuffTextureName = "Sion_W1.dds",
        };

        public override void OnActivate()
        {
            Active[owner.NetId] = this;
            startTime = GetGameTime();
            shield = AddShield((ObjAIBase)owner, owner, amount, true, true);
            SpellEffectCreate(out fx, out _, "Sion_Base_W_Shield.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            if (shield != null && shield.Amount <= 0f)
            {
                detonated = true; // shield broken before detonation
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (Active.TryGetValue(owner.NetId, out var cur) && cur == this)
            {
                Active.Remove(owner.NetId);
            }
            fx?.SetToRemove();
            if (shield != null) RemoveShield(owner, shield);

            if (expired && !detonated && !IsDead(owner))
            {
                Detonate();
            }

            if (owner is ObjAIBase sion)
            {
                float cd = sion.Spells.W.Data.Cooldown[rank];
                if (cd <= 0) cd = 13f;
                float cdr = GetPercentCooldownMod(sion);
                SetSlotSpellCooldownTimeVer2(cd * (1f + cdr), 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, sion, false);
            }
        }

        private void Detonate()
        {
            if (detonated || owner is not ObjAIBase sion) return;
            detonated = true;

            Vector3 pos = GetUnitPosition(sion);
            SpellEffectCreate(out _, out _, "Sion_Base_W_Nova.troy", default, GetTeamID_CS(sion), 10, 0,
                TeamId.TEAM_UNKNOWN, default, sion, false, sion, default, default, sion, default, default,
                true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(sion, pos, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit)) continue;
                BreakSpellShields(unit);
                float pctDmg = GetMaxHealth(unit) * detPct;
                if (unit is not Champion) pctDmg = Math.Min(400f, pctDmg);
                ApplyDamage(sion, unit, detBase + pctDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, sion);
            }
        }
    }

    public class SionSlow : BuffScript
    {
        private readonly float slow;

        public SionSlow(float slow = 0.40f) => this.slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SionSlow",
            BuffTextureName = "Sion_E.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, -slow);
    }

    public class SionEArmorShred : BuffScript
    {
        private readonly float shredPct;

        public SionEArmorShred(float shredPct = 0.20f) => this.shredPct = shredPct;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SionEArmorShred",
            BuffTextureName = "Sion_E.dds",
        };

        public override void OnUpdateStats() => IncPercentArmorMod(owner, -shredPct);
    }

    public class SionRCharge : BuffScript
    {
        private static readonly Dictionary<uint, SionRCharge> Active = new();

        static SionRCharge()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Active.Remove(c.NetId);
        }

        private readonly int rank;
        private readonly Vector3 dir;
        private readonly Vector3 startPos;
        private readonly float minDmg;
        private readonly float maxDmg;
        private readonly float slowPct;
        private readonly float minStun;
        private readonly float maxStun;
        private bool impacted;
        private bool recastOpen;
        private EffectEmitter? fx;

        public SionRCharge(int rank = 1, Vector3 dir = default, Vector3 startPos = default,
            float minDmg = 150f, float maxDmg = 300f, float slowPct = 0.40f, float minStun = 0.75f, float maxStun = 1.75f)
        {
            this.rank = rank;
            this.dir = dir;
            this.startPos = startPos;
            this.minDmg = minDmg;
            this.maxDmg = maxDmg;
            this.slowPct = slowPct;
            this.minStun = minStun;
            this.maxStun = maxStun;
        }

        public static bool TryCancel(ObjAIBase sion)
        {
            if (Active.TryGetValue(sion.NetId, out var c) && !c.impacted)
            {
                c.Impact();
                SpellBuffRemove(sion, nameof(SionRCharge), sion);
                return true;
            }
            return false;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SionR",
            BuffTextureName = "Sion_R1.dds",
        };

        public override bool OnAllowAdd(ObjAIBase attacker, BuffType type, string scriptName, int maxStack, ref float duration)
        {
            if (type is BuffType.STUN or BuffType.SNARE or BuffType.SLOW or BuffType.SILENCE
                or BuffType.TAUNT or BuffType.FEAR or BuffType.CHARM or BuffType.KNOCKUP
                or BuffType.POLYMORPH or BuffType.SUPPRESSION or BuffType.SLEEP)
            {
                return false;
            }
            return true;
        }

        public override void OnActivate()
        {
            Active[owner.NetId] = this;
            Vector3 dest = startPos + dir * 7500f;
            dest.Y = startPos.Y;
            Move(owner, dest, 950f, 0, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, 7500f, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            SpellEffectCreate(out fx, out _, "Sion_Base_R_Skin.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnMoveEnd()
        {
            if (!impacted) Impact();
            SpellBuffRemoveCurrent(owner);
        }

        public override void OnUpdateActions()
        {
            if (impacted || owner is not ObjAIBase sion || IsDead(sion)) return;
            // The cancelled channel put R on cooldown: open it again for the recast.
            if (!recastOpen && sion.Spells.R.State == SpellState.COOLDOWN)
            {
                recastOpen = true;
                SetSlotSpellCooldownTimeVer2(0.5f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, sion, false);
            }
            Vector3 pos = GetUnitPosition(sion);
            // A bot that missed stops instead of running on into the enemy base.
            if (sion.IsBot && DistanceBetweenPoints(startPos, pos) >= 2000f)
            {
                Impact();
                SpellBuffRemoveCurrent(owner);
                return;
            }
            foreach (var unit in GetUnitsInArea(sion, pos, 175f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (!IsDead(unit))
                {
                    Impact();
                    SpellBuffRemoveCurrent(owner);
                    return;
                }
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (Active.TryGetValue(owner.NetId, out var cur) && cur == this)
            {
                Active.Remove(owner.NetId);
            }
            fx?.SetToRemove();
            if (!impacted && !IsDead(owner)) Impact();
            else if (!impacted && owner is ObjAIBase dead) StartCooldown(dead);
        }

        private void StartCooldown(ObjAIBase sion)
        {
            float cd = sion.Spells.R.Data.Cooldown[rank];
            if (cd <= 0) cd = 180f - 40f * rank;
            float cdr = GetPercentCooldownMod(sion);
            SetSlotSpellCooldownTimeVer2(cd * (1f + cdr), 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, sion, false);
        }

        private void Impact()
        {
            if (impacted || owner is not ObjAIBase sion) return;
            impacted = true;
            StopMove(sion);
            StartCooldown(sion);

            Vector3 pos = GetUnitPosition(sion);
            float dist = DistanceBetweenPoints(startPos, pos);
            float t = Math.Clamp(dist / 2500f, 0f, 1f);
            float damage = minDmg + (maxDmg - minDmg) * t;
            float stunDur = minStun + (maxStun - minStun) * t;

            SpellEffectCreate(out _, out _, "Sion_Base_R_Explosion.troy", default, GetTeamID_CS(sion), 10, 0,
                TeamId.TEAM_UNKNOWN, default, sion, false, default, default, pos, default, default, pos,
                true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(sion, pos, 450f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(sion, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, sion);
                SpellEffectCreate(out _, out _, "Sion_Base_R_Tar.troy", default, GetTeamID_CS(sion), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, sion, false, unit, default, default, unit, default, default,
                    true, false, false, false, false);

                if (DistanceBetweenPoints(GetUnitPosition(unit), pos) <= 250f + unit.CollisionRadius)
                {
                    ApplyStun(sion, unit, stunDur);
                }
                else
                {
                    AddBuff(sion, unit, new SionSlow(slowPct), 1, 1, 3f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptSion : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [3, 2, 0];    // R -> E -> Q (W shield handled defensively)
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.26f;

        public override void OnActivate()
        {
            Buffs.SionPassive.Reset(owner.NetId);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.SionPassive(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1,
                true, false, false, false, false, false);
        }
    }
}
