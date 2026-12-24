#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Patch 4.20 Xerath (4.2 rework) — Mana Surge, Arcanopulse, Eye of Destruction, Shocking Orb, Rite of the Arcane.
    public class XerathAscended2 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Arcanopulse (1.5s charge extending range 750->1400 + self-slow, fires instant line beam)
    public class XerathArcanopulseChargeUp : SpellScript
    {
        public override float BotRange => 1300f;

        private const float MinRange = 750f;
        private const float MaxRange = 1400f;
        private const float MaxChargeTime = 1.5f;
        private const float HalfWidth = 90f;

        private float chargeStart;
        private bool fired;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            ChannelDuration = 3f,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void ChannelingStart()
        {
            chargeStart = GetGameTime();
            fired = false;
            if (owner.IsBot)
            {
                // Bots can't hold and release: fire at once with full range.
                chargeStart -= MaxChargeTime;
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Casting);
                return;
            }
            AddBuff(owner, owner, new Buffs.XerathQCharge(), 1, 1, 3.1f,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
        }

        public override void ChannelingCancelStop()
        {
            SpellBuffRemove(owner, nameof(Buffs.XerathQCharge), owner);
            if (!fired && !IsDead(owner))
            {
                FireBeam(owner, Math.Clamp(level, 1, 5), GetGameTime() - chargeStart, GetCastSpellTargetPos(spell));
                fired = true;
            }
        }

        public override void ChannelingSuccessStop()
        {
            SpellBuffRemove(owner, nameof(Buffs.XerathQCharge), owner);
            if (!fired && !IsDead(owner))
            {
                // Full 3s timeout without releasing: refund 50% mana cost
                int rank = Math.Clamp(level, 1, 5);
                float manaCost = spell.Data.ManaCost[rank] > 0 ? spell.Data.ManaCost[rank] : (70f + 10f * rank);
                IncPAR(owner, manaCost * 0.5f, PrimaryAbilityResourceType.MANA);
                fired = true;
            }
        }

        internal static void FireBeam(ObjAIBase xerath, int rank, float elapsed, Vector3 targetPos)
        {
            var data = xerath.Spells.Q.Data;
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (40f + 40f * rank);
            float damage = baseDmg + GetFlatMagicDamageMod(xerath) * (data.Coefficient > 0 ? data.Coefficient : 0.75f);

            float t = Math.Clamp(elapsed / MaxChargeTime, 0f, 1f);
            float range = MinRange + (MaxRange - MinRange) * t;

            Vector3 start = GetUnitPosition(xerath);
            Vector3 dir = targetPos - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f) dir = xerath.Direction;
            dir = Vector3.Normalize(dir);
            Vector3 end = start + dir * range;
            end.Y = start.Y;
            FaceDirection(xerath, end);

            Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(out _, out _, "Xerath_Base_Q_beam.troy", default, GetTeamID_CS(xerath), 10, 0,
                TeamId.TEAM_UNKNOWN, default, xerath, false, xerath, default, default, default, default, end,
                true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(xerath, start + dir * (range * 0.5f), range * 0.55f + HalfWidth,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit)) continue;
                Vector3 toU = GetUnitPosition(unit) - start;
                toU.Y = 0;
                float proj = Vector3.Dot(toU, dir);
                if (proj < -40f || proj > range + unit.CollisionRadius) continue;
                float perp = (toU - dir * proj).Length();
                if (perp > HalfWidth + unit.CollisionRadius) continue;

                BreakSpellShields(unit);
                ApplyDamage(xerath, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, xerath);
                Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(out _, out _, "Xerath_Base_Q_tar.troy", default, GetTeamID_CS(xerath), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, xerath, false, unit, default, default, unit, default, default,
                    true, false, false, false, false);
            }
        }
    }

    // ExtraSpell1 — Arcanopulse release cast
    public class XerathArcanopulse2 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Casting);
        }
    }

    // W — Eye of Destruction (delayed AoE magic dmg + slow, center sweetspot +50% dmg & heavier slow)
    public class XerathArcaneBarrage2 : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 0.5f);

        private const float MaxRange = 1000f;
        private const float OuterRadius = 250f;
        private const float CenterRadius = 100f;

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
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDmg = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (30f + 30f * rank))
                + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.6f);
            float centerSlow = (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (55f + 5f * rank)) / 100f;
            float slowDur = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 2.5f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            if (delta.Length() > MaxRange)
            {
                targetPos = start + Vector3.Normalize(delta) * MaxRange;
            }
            targetPos.Y = start.Y;
            FaceDirection(owner, targetPos);

            SpellEffectCreate(out var greenWarn, out var redWarn, "Xerath_Base_W_aoe_green.troy", "Xerath_Base_W_aoe_red.troy",
                GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, targetPos,
                default, default, targetPos, false, false, false, false, false);

            var caster = owner;
            CreateTimer(0.5f, () =>
            {
                greenWarn?.SetToRemove();
                redWarn?.SetToRemove();
                SpellEffectCreate(out _, out _, "Xerath_Base_W_aoe_explosion.troy", default, GetTeamID_CS(caster), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, caster, false, default, default, targetPos, default, default, targetPos,
                    true, false, false, false, false);

                foreach (var unit in GetUnitsInArea(caster, targetPos, OuterRadius,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                    default, true))
                {
                    if (IsDead(unit)) continue;
                    BreakSpellShields(unit);
                    bool sweetspot = DistanceBetweenPoints(GetUnitPosition(unit), targetPos) <= CenterRadius + unit.CollisionRadius;
                    float dmg = sweetspot ? baseDmg * 1.5f : baseDmg;
                    ApplyDamage(caster, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, caster);
                    AddBuff(caster, unit, new Buffs.XerathWSlow(sweetspot ? centerSlow : 0.10f, slowDur, sweetspot),
                        1, 1, slowDur, BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                    SpellEffectCreate(out _, out _, "Xerath_Base_W_tar.troy", default, GetTeamID_CS(caster), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, caster, false, unit, default, default, unit, default, default,
                        true, false, false, false, false);
                }
            }, false, false);
        }
    }

    // E — Shocking Orb (distance-scaled stun 0.75-2.0s)
    public class XerathMageSpear : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Speed: 1400, Range: 1050, Radius: 60, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        private const float MaxRange = 1050f;
        private const float MissileSpeed = 1400f;
        private const float HalfWidth = 60f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (50f + 30f * rank))
                + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.45f);

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 dir = targetPos - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f) dir = owner.Direction;
            dir = Vector3.Normalize(dir);
            FaceDirection(owner, start + dir * 200f);

            AttackableUnit? firstHit = null;
            float bestDist = MaxRange;
            foreach (var unit in GetUnitsInArea(owner, start + dir * (MaxRange * 0.5f), MaxRange * 0.55f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit)) continue;
                Vector3 toU = GetUnitPosition(unit) - start;
                toU.Y = 0;
                float proj = Vector3.Dot(toU, dir);
                if (proj < 0 || proj > MaxRange) continue;
                float perp = (toU - dir * proj).Length();
                if (perp <= HalfWidth + unit.CollisionRadius && proj < bestDist)
                {
                    bestDist = proj;
                    firstHit = unit;
                }
            }

            Vector3 endPos = start + dir * bestDist;
            endPos.Y = start.Y;
            float travelTime = Math.Max(0.06f, bestDist / MissileSpeed);

            SpellEffectCreate(out var misFx, out _, "Xerath_Base_E_mis.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, default, default, endPos,
                true, false, false, false, false);

            var caster = owner;
            var hitUnit = firstHit;
            float hitDist = bestDist;
            CreateTimer(travelTime, () =>
            {
                misFx?.SetToRemove();
                if (hitUnit == null || IsDead(hitUnit)) return;

                BreakSpellShields(hitUnit);
                ApplyDamage(caster, hitUnit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                    1, 0, 0, false, false, caster);
                float stunDur = 0.75f + 1.25f * Math.Clamp(hitDist / MaxRange, 0f, 1f);
                ApplyStun(caster, hitUnit, stunDur);
                SpellEffectCreate(out _, out _, "Xerath_Base_E_tar.troy", default, GetTeamID_CS(caster), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, caster, false, hitUnit, default, default, hitUnit, default, default,
                    true, false, false, false, false);
            }, false, false);
        }
    }

    // ExtraSpell6
    public class XerathMageSpearMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // R — Rite of the Arcane (roots self, fires 3 long-range artillery barrages)
    public class XerathLocusOfPower2 : SpellScript
    {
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
            if (Buffs.XerathLocusOfPower2.TryFireBarrage(owner, GetCastSpellTargetPos(spell)))
            {
                return;
            }

            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float duration = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : 10f;
            int shots = data.Effect2Amount[rank] > 0 ? (int)data.Effect2Amount[rank] : 3;
            float damage = (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (135f + 55f * rank))
                + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.43f);
            float range = data.Effect5Amount[rank] > 0 ? data.Effect5Amount[rank] : (2000f + 1200f * rank);

            AddBuff(owner, owner, new Buffs.XerathLocusOfPower2(rank, shots, damage, range), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SetSlotSpellCooldownTimeVer2(0.6f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
        }
    }

    // ExtraSpell4 / ExtraSpell7 — Artillery pulse recast
    public class XerathLocusPulse : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Buffs.XerathLocusOfPower2.TryFireBarrage(owner, GetCastSpellTargetPos(spell));
        }
    }

    public class XerathRMissileWrapper : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
        public override void SelfExecute() => Buffs.XerathLocusOfPower2.TryFireBarrage(owner, GetCastSpellTargetPos(spell));
    }

    public class XerathLocusOfPower2Toggle : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
        public override void SelfExecute() => SpellBuffRemove(owner, nameof(Buffs.XerathLocusOfPower2), owner);
    }
}

namespace Buffs
{
    // Passive — Mana Surge: every 12s next AA restores 30..195 mana (doubled vs champions)
    public class XerathAscended2 : BuffScript
    {
        private float nextReadyTime;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "XerathAscended2",
            BuffTextureName = "Xerath_Passive1.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target == null || owner is not ObjAIBase xerath)
            {
                return;
            }
            if (target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }
            float now = GetGameTime();
            if (now < nextReadyTime) return;
            nextReadyTime = now + 12f;

            int lvl = Math.Clamp(GetLevel(xerath), 1, 18);
            float mana = Math.Min(195f, 30f + (lvl - 1) * 10f);
            if (target is Champion) mana *= 2f;

            IncPAR(xerath, mana, PrimaryAbilityResourceType.MANA);
            SpellEffectCreate(out _, out _, "Xerath_Base_P_ManaRestore.troy", default, GetTeamID_CS(xerath), 10, 0,
                TeamId.TEAM_UNKNOWN, default, xerath, false, xerath, default, default, xerath, default, default,
                true, false, false, false, false);
        }
    }

    public class XerathQCharge : BuffScript
    {
        private float startTime;
        private EffectEmitter? fx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "XerathArcanopulseChargeUp",
            BuffTextureName = "Xerath_Q1.dds",
        };

        public override void OnActivate()
        {
            startTime = GetGameTime();
            SetCanAttack(owner, false);
            SpellEffectCreate(out fx, out _, "Xerath_Base_Q_cas_charge.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            fx?.SetToRemove();
        }

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            float t = Math.Clamp((GetGameTime() - startTime) / 1.5f, 0f, 1f);
            IncPercentMovementSpeedMod(owner, -0.50f * t);
        }
    }

    public class XerathWSlow : BuffScript
    {
        private readonly float slow;
        private readonly float duration;
        private readonly bool decay;
        private float startTime;

        public XerathWSlow(float slow = 0.10f, float duration = 2.5f, bool decay = false)
        {
            this.slow = slow;
            this.duration = duration > 0 ? duration : 2.5f;
            this.decay = decay;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "XerathWSlow",
            BuffTextureName = "Xerath_W1.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnActivate() => startTime = GetGameTime();

        public override void OnUpdateStats()
        {
            float current = slow;
            if (decay)
            {
                float remain = Math.Clamp(1f - (GetGameTime() - startTime) / duration, 0.15f, 1f);
                current = slow * remain;
            }
            IncPercentMovementSpeedMod(owner, -current);
        }
    }

    public class XerathLocusOfPower2 : BuffScript
    {
        private static readonly Dictionary<uint, XerathLocusOfPower2> Active = new();

        private readonly int rank;
        private readonly float damage;
        private readonly float range;
        private int shotsRemaining;
        private int shotsFired;
        private EffectEmitter? auraFx;

        public XerathLocusOfPower2(int rank = 1, int shots = 3, float damage = 190f, float range = 3200f)
        {
            this.rank = rank;
            this.shotsRemaining = shots;
            this.damage = damage;
            this.range = range;
        }

        public static bool TryFireBarrage(ObjAIBase xerath, Vector3 targetPos)
        {
            if (Active.TryGetValue(xerath.NetId, out var state) && state.shotsRemaining > 0)
            {
                state.Fire(xerath, targetPos);
                return true;
            }
            return false;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "XerathLocusOfPower2",
            BuffTextureName = "Xerath_R1.dds",
        };

        public override void OnActivate()
        {
            Active[owner.NetId] = this;
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
            SpellEffectCreate(out auraFx, out _, "Xerath_Base_R_buf.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnUpdateStats()
        {
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (Active.TryGetValue(owner.NetId, out var cur) && cur == this)
            {
                Active.Remove(owner.NetId);
            }
            SetCanMove(owner, true);
            SetCanAttack(owner, true);
            auraFx?.SetToRemove();

            if (owner is ObjAIBase xerath)
            {
                float cd = xerath.Spells.R.Data.Cooldown[rank];
                if (cd <= 0) cd = 145f - 15f * rank;
                float cdr = GetPercentCooldownMod(xerath);
                float finalCd = cd * (1f + cdr);
                if (shotsFired == 0) finalCd *= 0.5f;
                SetSlotSpellCooldownTimeVer2(finalCd, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, xerath, false);
            }
        }

        private void Fire(ObjAIBase xerath, Vector3 targetPos)
        {
            shotsRemaining--;
            shotsFired++;

            Vector3 start = GetUnitPosition(xerath);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            if (delta.Length() > range)
            {
                targetPos = start + Vector3.Normalize(delta) * range;
            }
            targetPos.Y = start.Y;
            FaceDirection(xerath, targetPos);

            SpellEffectCreate(out var greenWarn, out var redWarn, "Xerath_Base_R_aoe_reticle_green.troy",
                "Xerath_Base_R_aoe_reticle_red.troy", GetTeamID_CS(xerath), 10, 0, TeamId.TEAM_UNKNOWN, default,
                xerath, false, default, default, targetPos, default, default, targetPos, false, false, false, false, false);

            float dmg = damage;
            CreateTimer(0.5f, () =>
            {
                greenWarn?.SetToRemove();
                redWarn?.SetToRemove();
                SpellEffectCreate(out _, out _, "Xerath_Base_R_aoe.troy", default, GetTeamID_CS(xerath), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, xerath, false, default, default, targetPos, default, default, targetPos,
                    true, false, false, false, false);

                foreach (var unit in GetUnitsInArea(xerath, targetPos, 200f,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                    default, true))
                {
                    if (IsDead(unit)) continue;
                    BreakSpellShields(unit);
                    ApplyDamage(xerath, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, xerath);
                    SpellEffectCreate(out _, out _, "Xerath_Base_R_tar.troy", default, GetTeamID_CS(xerath), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, xerath, false, unit, default, default, unit, default, default,
                        true, false, false, false, false);
                }
            }, false, false);

            if (shotsRemaining <= 0)
            {
                SpellBuffRemoveCurrent(owner);
            }
            else
            {
                SetSlotSpellCooldownTimeVer2(0.6f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, xerath, false);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptXerath : CharScript
    {
        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.XerathAscended2(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1,
                true, false, false, false, false, false);
        }
    }
}
