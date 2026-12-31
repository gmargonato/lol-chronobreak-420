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
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override float BotRange => 1300f;

        private const float MinRange = 750f;
        private const float MaxRange = 1400f;
        private const float MaxChargeTime = 1.5f;
        private const float HalfWidth = 90f;

        private float chargeStart;
        private bool fired;
        private Vector3? releaseAim;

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
            releaseAim = null;
            spell.SpellChargePosition = default;
            if (owner.IsBot)
            {
                // Bots can't hold and release: fire at once with full range.
                chargeStart -= MaxChargeTime;
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Casting);
                return;
            }
            AddBuff(owner, owner, new Buffs.XerathQCharge(), 1, 1, 3.1f,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            ApiEventManager.OnSpellPreCast.AddListener(this, spell, Release);
        }

        // The second press releases the beam at its aim. Ending the channel here puts Q on cooldown
        // before the press is handled, so it can't start (and charge mana for) a new Q.
        private void Release(Spell q, AttackableUnit target, Vector2 aim, Vector2 end)
        {
            releaseAim = new Vector3(aim.X, owner.Position3D.Y, aim.Y);
            StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.Casting);
        }

        public override void ChannelingStop() => ApiEventManager.OnSpellPreCast.RemoveListener(this);

        public override void ChannelingCancelStop()
        {
            SpellBuffRemove(owner, nameof(Buffs.XerathQCharge), owner);
            if (fired || IsDead(owner)) return;
            fired = true;
            if (IsInterrupted())
            {
                RefundHalfCost();
                return;
            }
            Vector3 aim = releaseAim
                ?? (spell.SpellChargePosition != default ? spell.SpellChargePosition : GetCastSpellTargetPos(spell));
            FireBeam(owner, Math.Clamp(level, 1, 5), GetGameTime() - chargeStart, aim);
        }

        private bool IsInterrupted()
        {
            const StatusFlags interrupting = StatusFlags.Stunned | StatusFlags.Silenced | StatusFlags.Suppressed
                | StatusFlags.Taunted | StatusFlags.Feared | StatusFlags.Charmed | StatusFlags.Sleep;
            return (owner.Status & interrupting) != 0 || owner.MovementParameters != null;
        }

        private void RefundHalfCost() =>
            IncPAR(owner, (spell.CurrentCastInfo?.ManaCost ?? 0f) * 0.5f, PrimaryAbilityResourceType.MANA);

        public override void ChannelingSuccessStop()
        {
            SpellBuffRemove(owner, nameof(Buffs.XerathQCharge), owner);
            if (!fired && !IsDead(owner))
            {
                // Full 3s timeout without releasing: refund 50% mana cost
                RefundHalfCost();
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
                if (!IsValidEnemyTarget(xerath, unit)) continue;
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
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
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
                    if (!IsValidEnemyTarget(caster, unit)) continue;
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
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Speed: 1400, Range: 1050, Radius: 60, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        private const float MaxRange = 1050f;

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
            Vector3 start = GetUnitPosition(owner);
            Vector3 dir = GetCastSpellTargetPos(spell) - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f) dir = owner.Direction;
            dir = Vector3.Normalize(dir);
            FaceDirection(owner, start + dir * 200f);

            // E has already played its wind-up, so the orb leaves at once.
            Vector3 end = start + dir * MaxRange;
            SpellCast(owner, default, end, end, 5, SpellSlotType.ExtraSlots, Math.Clamp(level, 1, 5),
                true, true, false, false, false, false);
        }
    }

    // ExtraSpell6 — the orb. It hits the first enemy in its path and stuns longer the farther it flew.
    public class XerathMageSpearMissile : SpellScript
    {
        private const float MaxRange = 1050f;
        private SpellMissile? spentOrb;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile? missile, ref HitResult hitResult)
        {
            if (missile == null || missile == spentOrb || !IsValidEnemyTarget(owner, target)) return;
            spentOrb = missile;
            missile.SetToRemove();

            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            var data = owner.Spells.E.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float flown = DistanceBetweenPoints(missile.CastInfo.SpellCastLaunchPosition, GetUnitPosition(target));

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);
            ApplyStun(owner, target, 0.75f + 1.25f * Math.Clamp(flown / MaxRange, 0f, 1f));
            SpellEffectCreate(out _, out _, "Xerath_Base_E_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default,
                true, false, false, false, false);
        }
    }

    // R — Rite of the Arcane (roots self, fires 3 long-range artillery barrages)
    public class XerathLocusOfPower2 : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        private Buffs.XerathLocusOfPower2? rite;

        // The rite lasts as long as the channel: it starts after the windup and ends on a move order, CC or death.
        public override void ChannelingStart()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float duration = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : 10f;
            int shots = data.Effect2Amount[rank] > 0 ? (int)data.Effect2Amount[rank] : 3;
            float damage = (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (135f + 55f * rank))
                + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 0.43f);
            float range = data.Effect5Amount[rank] > 0 ? data.Effect5Amount[rank] : (2000f + 1200f * rank);

            rite = new Buffs.XerathLocusOfPower2(rank, shots, damage, range);
            AddBuff(owner, owner, rite, 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public override void ChannelingCancelStop() => SpellBuffRemove(owner, nameof(Buffs.XerathLocusOfPower2), owner);

        public override void ChannelingSuccessStop() => SpellBuffRemove(owner, nameof(Buffs.XerathLocusOfPower2), owner);

        // The channel cools down the spell that was swapped out of the slot, so it must match what the buff set.
        public override float AdjustCooldown() => rite?.FullCooldown(owner) ?? float.NaN;
    }

    // ExtraSpell4 / ExtraSpell7 — Artillery pulse recast
    public class XerathLocusPulse : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // The barrage breaks spell shields when it lands.
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
            // Instant, so firing a shot does not cancel the Rite's channel.
            OverrideFlags = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions
                | SpellDataFlags.AffectHeroes | SpellDataFlags.InstantCast,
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
        private static readonly float[] ManaByLevel =
            { 30, 33, 36, 42, 48, 54, 63, 72, 81, 90, 102, 114, 126, 138, 150, 165, 180, 195 };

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
            if (IsStructure(target) || IsWard(target) || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            float now = GetGameTime();
            if (now < nextReadyTime) return;
            nextReadyTime = now + 12f;

            int lvl = Math.Clamp(GetLevel(xerath), 1, 18);
            float mana = ManaByLevel[lvl - 1];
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
            SealOtherSpells(true);
            SpellEffectCreate(out fx, out _, "Xerath_Base_Q_cas_charge.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SealOtherSpells(false);
            fx?.SetToRemove();
        }

        private void SealOtherSpells(bool state)
        {
            if (owner is not ObjAIBase xerath) return;
            for (int slot = 1; slot <= 3; slot++)
            {
                // Unlearned slots are sealed by the engine and must stay so.
                if (xerath.Spells[slot].Level == 0) continue;
                SealSpellSlot(slot, SpellSlotType.SpellSlots, xerath, state, SpellbookType.SPELLBOOK_CHAMPION);
            }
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

        static XerathLocusOfPower2()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Active.Remove(c.NetId);
        }

        private readonly int rank;
        private readonly float damage;
        private readonly float range;
        private int shotsRemaining;
        private int shotsFired;
        private bool ended;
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
            if (Active.TryGetValue(xerath.NetId, out var state) && state.shotsRemaining > 0 && !state.ended)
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
            if (owner is ObjAIBase xerath)
            {
                // Shots go through the free, ground-targeted pulse; Q, W and E are locked meanwhile.
                SetSpell(xerath, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.XerathLocusPulse));
                SealBasicSpells(xerath, true);
            }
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
            auraFx?.SetToRemove();
            ended = true;

            if (owner is ObjAIBase xerath)
            {
                SealBasicSpells(xerath, false);
                SetSpell(xerath, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.XerathLocusOfPower2));
                // Ends the channel when the last shot ended the rite.
                StopChanneling(xerath, ChannelingStopCondition.Cancel, ChannelingStopSource.Casting);
                SetSlotSpellCooldownTimeVer2(FullCooldown(xerath), 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, xerath, false);
            }
        }

        // 130/115/100s, held to the 60s limit on abilities, and halved when no shot was fired.
        public float FullCooldown(ObjAIBase xerath)
        {
            float cd = Math.Min(145f - 15f * rank, Spell.MaxAbilityCooldown) * (1f + GetPercentCooldownMod(xerath));
            return shotsFired == 0 ? cd * 0.5f : cd;
        }

        private static void SealBasicSpells(ObjAIBase xerath, bool state)
        {
            for (int slot = 0; slot <= 2; slot++)
            {
                // Unlearned slots are sealed by the engine and must stay so.
                if (xerath.Spells[slot].Level == 0) continue;
                SealSpellSlot(slot, SpellSlotType.SpellSlots, xerath, state, SpellbookType.SPELLBOOK_CHAMPION);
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
                    if (!IsValidEnemyTarget(xerath, unit)) continue;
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
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [2, 1, 0, 3];
        public override int[]? BotSkillOrder => [0, 1, 2];
        public override float BotManaReserve => 0.22f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.40f;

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
