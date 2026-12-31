// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba.
// Numbers come from the 4.20 spell data. EffectNAmount is 1-based (index 0 is Level0).
// DianaArcThrow is a circle missile: the engine never calls TargetExecute for CastType 4,
// so the crescent hit is a proximity test on the missile while it sweeps.
using System;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    static class DianaKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
        public static readonly Dictionary<uint, HashSet<uint>> ArcHits = new();
        public static readonly Dictionary<uint, int> OrbsPopped = new();
        public static readonly Dictionary<uint, float> ShieldBase = new();
        public static readonly Dictionary<uint, Shield> Shields = new();
        public static readonly HashSet<uint> PoppedMissiles = new();

        static DianaKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                ArcHits.Remove(c.NetId);
                OrbsPopped.Remove(c.NetId);
                ShieldBase.Remove(c.NetId);
                Shields.Remove(c.NetId);
            };
        }

        // The trails that draw the crescent, and the extra slot each is cast from (only Outer is in Diana.ini).
        public static readonly (int Slot, string Spell)[] ArcTrails =
        {
            (4, nameof(DianaArcThrowInner)), (5, nameof(DianaArcThrowInner2)), (7, nameof(DianaArcThrowInner3)),
            (8, nameof(DianaArcThrowInner4)), (9, nameof(DianaArcThrowInner5)), (6, nameof(DianaArcThrowOuter)),
            (10, nameof(DianaArcThrowOuter2)), (11, nameof(DianaArcThrowOuter3)),
        };

        static float SpinOf(ObjAIBase diana, int extraSlot) =>
            diana.Spells[(int)SpellSlotType.ExtraSlots + extraSlot].Data.CircleMissileAngularVelocity;

        // How far round its circle a trail goes: in proportion to its spin, so all reach the cursor with the bolt.
        public static float ArcAngle(ObjAIBase diana, int extraSlot) =>
            DianaArc.SweepAngle * SpinOf(diana, extraSlot) / SpinOf(diana, 0);

        /// <summary>An effect that plays once on a unit.</summary>
        public static void Show(string effect, ObjAIBase diana, AttackableUnit unit, FXFlags flags = 0) =>
            SpellEffectCreate(out _, out _, effect, default, TeamId.TEAM_UNKNOWN, 0, flags,
                TeamId.TEAM_UNKNOWN, default, diana, false, unit, default, default, unit, default, default, true);

        /// <summary>An effect that stays on a unit until its buff removes it.</summary>
        public static EffectEmitter Hold(string effect, ObjAIBase diana, AttackableUnit unit, FXFlags flags = 0)
        {
            SpellEffectCreate(out EffectEmitter fx, out _, effect, default, TeamId.TEAM_UNKNOWN, 0, flags,
                TeamId.TEAM_UNKNOWN, default, diana, false, unit, default, default, unit);
            return fx;
        }

        public static float ArcTime(ObjAIBase diana) => DianaArc.SweepAngle / SpinOf(diana, 0);
    }

    public class DianaPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // ExtraSpell2 & ExtraSpell3 — basic attack animation slots (passive cleave is handled in CharScriptDiana.OnHitUnit).
    public class DianaBasicAttack2 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    public class DianaBasicAttack3 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Crescent Strike. ExtraSpell1 is the sweeping bolt, the only one that hits. The Inner and Outer trails
    // start and end with it but bulge less and more, which fills out the crescent.
    public class DianaArc : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Range: 850f, Radius: 150f, Speed: 1600f, Delay: 0.25f);
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            DianaKit.ArcHits[owner.NetId] = new HashSet<uint>();
            Vector3 start = GetUnitPosition(owner);
            Vector3 end = GetCastSpellTargetPos(spell);
            Vector3 delta = end - start;
            delta.Y = 0;
            const float reach = 900f;
            if (delta.Length() > reach && delta.Length() > 1f)
            {
                end = start + Vector3.Normalize(delta) * reach;
                end.Y = start.Y;
            }
            FaceDirection(owner, end);

            Vector3 chord = end - start;
            Throw(0, SweepAngle);
            foreach ((int slot, _) in DianaKit.ArcTrails)
            {
                Throw(slot, DianaKit.ArcAngle(owner, slot));
            }

            // A circle missile orbits the point it is cast at, so aim it at the centre of the circle that runs
            // through Diana and the cursor. The centre lies left of the line: the bolt bulges out to her right.
            void Throw(int slot, float angle)
            {
                float height = 0.5f / MathF.Tan(angle / 2f);
                Vector3 centre = start + chord * 0.5f + new Vector3(-chord.Z, 0f, chord.X) * height;
                SpellCast(owner, default, centre, centre, slot, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
            }
        }

        // How far round the circle the bolt travels before it reaches the cursor.
        public const float SweepAngle = 2f * MathF.PI / 3f;

        public static bool SweepDone(ObjAIBase diana, SpellMissile missile) =>
            missile.TimeSinceCreation >= DianaKit.ArcTime(diana);
    }

    public class DianaArcThrow : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void OnMissileUpdate(SpellMissile missile)
        {
            if (!DianaKit.ArcHits.TryGetValue(owner.NetId, out HashSet<uint> hit))
            {
                hit = DianaKit.ArcHits[owner.NetId] = new HashSet<uint>();
            }
            var data = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, missile.Position3D, 160f, DianaKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || ApiFunctionManager.IsWard(unit) || !hit.Add(unit.NetId))
                {
                    continue;
                }
                BreakSpellShields(unit);
                DianaKit.Show("Diana_Base_Q_Tar.troy", owner, unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                AddBuff(owner, unit, new Buffs.DianaMoonlight(), 1, 1, data.Effect4Amount[rank],
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
            if (DianaArc.SweepDone(owner, missile))
            {
                DestroyMissile(missile);
            }
        }

        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition)
        {
            SpellEffectCreate(out _, out _, "Diana_Base_Q_End.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, default, false, default, default, missileEndPosition, default, default,
                missileEndPosition, true);
            AddPosPerceptionBubble(owner.Team, 400f, missileEndPosition, 2f, null, false);
        }
    }

    public abstract class DianaArcTrail : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };

        public override void OnMissileUpdate(SpellMissile missile)
        {
            if (DianaArc.SweepDone(owner, missile))
            {
                DestroyMissile(missile);
            }
        }
    }

    public class DianaArcThrowInner : DianaArcTrail { }
    public class DianaArcThrowInner2 : DianaArcTrail { }
    public class DianaArcThrowInner3 : DianaArcTrail { }
    public class DianaArcThrowInner4 : DianaArcTrail { }
    public class DianaArcThrowInner5 : DianaArcTrail { }
    public class DianaArcThrowOuter : DianaArcTrail { }
    public class DianaArcThrowOuter2 : DianaArcTrail { }
    public class DianaArcThrowOuter3 : DianaArcTrail { }

    // W — Pale Cascade. Three orbs are circle missiles parked around Diana.
    public class DianaOrbs : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float shield = data.Effect3Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient2;
            DianaKit.OrbsPopped[owner.NetId] = 0;
            DianaKit.ShieldBase[owner.NetId] = shield;
            AddBuff(owner, owner, new Buffs.DianaOrbs(), 1, 1, data.Effect1Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.DianaShield(shield), 1, 1, data.Effect1Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SpellEffectCreate(out _, out _, "Diana_Base_W_Cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);
            for (int i = 0; i < 3; i++)
            {
                // Launched from its place on the ring, orbiting Diana.
                Vector3 pos = GetPointByUnitFacingOffset(owner, 150f, i * 120f);
                SpellCast(owner, owner, owner.Position3D, owner.Position3D, 3, SpellSlotType.ExtraSlots, level, true, true, false, false, false, true, pos);
            }
        }
    }

    public class DianaOrbsMissile : SpellScript
    {
        public override void OnMissileUpdate(SpellMissile missile)
        {
            // The orbs go with Diana when she dies.
            if (owner.Stats.IsDead)
            {
                DestroyMissile(missile);
                return;
            }
            if (missile.TimeSinceCreation < 0.4f || !DianaKit.PoppedMissiles.Add(missile.NetId))
            {
                return;
            }
            bool armed = false;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, missile.Position3D, 150f, DianaKit.Enemies, default, true))
            {
                if (!unit.Stats.IsDead && !ApiFunctionManager.IsWard(unit))
                {
                    armed = true;
                    break;
                }
            }
            if (!armed)
            {
                DianaKit.PoppedMissiles.Remove(missile.NetId);
                return;
            }
            var data = owner.Spells.W.Data;
            int rank = Math.Clamp(owner.Spells.W.Level, 1, 5);
            float damage = data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, missile.Position3D, 175f, DianaKit.Enemies, default, true))
            {
                if (!unit.Stats.IsDead && !ApiFunctionManager.IsWard(unit))
                {
                    BreakSpellShields(unit);
                    DianaKit.Show("Diana_Base_W_Tar.troy", owner, unit);
                    ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                }
            }
            SpellEffectCreate(out _, out _, "Diana_Base_W_Orb_End.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, missile.Position3D, default, default, missile.Position3D, true);
            DestroyMissile(missile);
            int popped = DianaKit.OrbsPopped.TryGetValue(owner.NetId, out int n) ? n + 1 : 1;
            DianaKit.OrbsPopped[owner.NetId] = popped;
            if (popped < 3 || !DianaKit.ShieldBase.TryGetValue(owner.NetId, out float shield))
            {
                return;
            }
            // The third orb adds a second shield on top of what is left of the first and refreshes its duration.
            float remaining = GetBuffCountFromCaster(owner, owner, nameof(Buffs.DianaShield)) > 0 &&
                DianaKit.Shields.TryGetValue(owner.NetId, out Shield current) ? current.Amount : 0f;
            SpellBuffRemove(owner, nameof(Buffs.DianaShield), owner, 0);
            SpellEffectCreate(out _, out _, "Diana_Base_W_Refreshed.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);
            AddBuff(owner, owner, new Buffs.DianaShield(remaining + shield), 1, 1, data.Effect1Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public override void OnMissileEnd(SpellMissile missile) => DianaKit.PoppedMissiles.Remove(missile.NetId);
    }

    // E — Moonfall. Pull, then the ini slow. The old 0.5s stun is not stacked on top of that.
    public class DianaVortex : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override float BotRange => 420f;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            return System.Numerics.Vector2.Distance(owner.Position, c.Position) <= 420f ? true : false;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float duration = data.Effect2Amount[rank];
            Vector3 to = GetUnitPosition(owner);
            SpellEffectCreate(out _, out _, "Diana_Base_E_Cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);
            foreach (AttackableUnit target in GetUnitsInArea(owner, to, data.CastRadius[0], DianaKit.Enemies, default, true))
            {
                if (target.Stats.IsDead || ApiFunctionManager.IsWard(target))
                {
                    continue;
                }
                BreakSpellShields(target);
                SpellEffectCreate(out _, out _, "Diana_Base_E_Tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true);
                Vector3 from = GetUnitPosition(target);
                Vector3 delta = to - from;
                delta.Y = 0;
                float length = delta.Length();
                AddBuff(owner, target, new Buffs.DianaVortexStun(-data.Effect1Amount[rank] / 100f), 1, 1, duration,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                // A spell shield refuses the slow, and with it the pull.
                if (length > 100f && GetBuffCountFromCaster(target, owner, nameof(Buffs.DianaVortexStun)) > 0)
                {
                    Vector3 land = from + delta / length * (length - 100f);
                    land.Y = from.Y;
                    target.DashToLocation(land.ToVector2(), 1200f, 0, false, false);
                }
                ApiFunctionManager.AddUnitPerceptionBubble(target, 100f, duration, owner.Team);
            }
        }
    }

    // R — Lunar Rush.
    public class DianaTeleport : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.25f && targetHp > 0.25f) return false;

            foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && System.Numerics.Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.65f || targetHp > 0.30f) return false;
                }
            }

            bool marked = GetBuffCountFromCaster(c, owner, nameof(Buffs.DianaMoonlight)) > 0;
            if (marked) return true;

            int qLevel = GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            float qCd = qLevel > 0 ? GetSlotSpellCooldownTime(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) : 99f;
            if (qLevel > 0 && qCd <= 1.2f && targetHp > 0.35f)
            {
                return false; // throw Q first for the Moonlight reset
            }
            return null;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            // The strike lands, and breaks the shield, when the dash arrives.
            DoesntBreakShields = true,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 3);
            float damage = spell.Data.Effect2Amount[rank] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
            bool marked = GetBuffCountFromCaster(target, owner, nameof(Buffs.DianaMoonlight)) > 0;
            Vector3 start = GetUnitPosition(owner);
            Vector3 destination = LandShort(start, GetUnitPosition(target), 75f);
            Vector3 flat = destination - start;
            flat.Y = 0;
            float distance = flat.Length();
            if (distance > 1f)
            {
                owner.DashToLocation(destination.ToVector2(), 2500f, 0, false, false);
            }
            // The data's cast animation is a basic attack.
            owner.PlayAnimation("Spell4", 0, speedScale: 1);
            // It makes her transparent and draws a figure of light in her place, for longer than the dash takes.
            EffectEmitter flight = DianaKit.Hold("Diana_Base_R_Cas.troy", owner, owner, FXFlags.BindDirection);
            AttackableUnit victim = target;
            Spell rush = spell;
            CreateTimer(Math.Max(0.05f, distance / 2500f), () =>
            {
                SpellEffectRemove(flight);
                // Dying on the way there cancels the strike and the reset.
                if (owner.Stats.IsDead)
                {
                    return;
                }
                // The clip is far longer than the dash: she would stay in her flying pose after landing.
                owner.StopAnimation("Spell4", fade: true);
                DianaKit.Show("Diana_Base_R_End.troy", owner, owner);
                if (!victim.Stats.IsDead)
                {
                    DianaKit.Show("Diana_Base_R_Tar.troy", owner, victim);
                    BreakSpellShields(victim);
                    ApplyDamage(owner, victim, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
                }
                if (marked)
                {
                    DianaKit.Show("Diana_Base_R_Teleport_Success.troy", owner, owner);
                    rush.SetCooldown(0);
                }
                foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 2500f, DianaKit.Enemies, default, true))
                {
                    if (GetBuffCountFromCaster(unit, owner, nameof(Buffs.DianaMoonlight)) > 0)
                    {
                        SpellBuffRemove(unit, nameof(Buffs.DianaMoonlight), owner, 0);
                    }
                }
            }, false, false);
        }

        static Vector3 LandShort(Vector3 from, Vector3 to, float stopShort)
        {
            Vector3 delta = to - from;
            delta.Y = 0;
            float length = delta.Length();
            if (length <= stopShort || length < 1f)
            {
                return from;
            }
            Vector3 land = from + delta / length * (length - stopShort);
            land.Y = from.Y;
            return land;
        }
    }
}

namespace Buffs
{
    public class DianaPassive : BuffScript
    {
        private static readonly float[] CleaveBaseDamage =
        {
            20, 25, 30, 35, 40, 50, 60, 70, 80, 90, 105, 120, 135, 155, 175, 200, 225, 250
        };

        public static float GetCleaveDamage(ObjAIBase diana)
        {
            int championLevel = Math.Clamp(GetLevel(diana), 1, 18);
            return CleaveBaseDamage[championLevel - 1] + GetFlatMagicDamageMod(diana) * 0.8f;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DianaPassive",
            BuffTextureName = "Diana_Passive_LunarBlade.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, 0.2f);
        }

        public override void OnUpdateActions()
        {
            SetBuffToolTipVar(1, GetCleaveDamage((ObjAIBase)owner));
        }
    }

    public class DianaCombatBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DianaCombatBuff",
            BuffTextureName = "Diana_Passive_LunarBlade.dds",
            NonDispellable = true,
        };

        EffectEmitter fx;

        // The charged blade.
        public override void OnActivate() => fx = Spells.DianaKit.Hold("Diana_Base_P_Buf.troy", (ObjAIBase)owner, owner);

        public override void OnDeactivate(bool expired) => SpellEffectRemove(fx);
    }

    public class DianaMoonlight : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DianaMoonlight",
            BuffTextureName = "Diana_Q_MoonsEdge.dds",
        };

        EffectEmitter fx;

        // Moonlight shows its target to Diana's team.
        public override void OnActivate()
        {
            ApiFunctionManager.AddUnitPerceptionBubble(owner, 100f, Buff.Duration, attacker.Team);
            fx = Spells.DianaKit.Hold(owner is Champion ? "Diana_Base_Q_Moonlight_Champ.troy" : "Diana_Base_Q_Moonlight.troy", (ObjAIBase)attacker, owner);
        }

        public override void OnDeactivate(bool expired) => SpellEffectRemove(fx);
    }

    public class DianaOrbs : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DianaOrbs",
            BuffTextureName = "Diana_W_LunarShower.dds",
        };
    }

    public class DianaShield : BuffScript
    {
        readonly float amount;
        Shield shield;
        EffectEmitter fx;

        public DianaShield(float amount = 0)
        {
            this.amount = amount;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DianaShield",
            BuffTextureName = "Diana_W_LunarShower.dds",
        };

        public override void OnActivate()
        {
            shield = AddShield((ObjAIBase)owner, owner, amount, true, true);
            Spells.DianaKit.Shields[owner.NetId] = shield;
            fx = Spells.DianaKit.Hold("Diana_Base_W_Shield.troy", (ObjAIBase)owner, owner);
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(fx);
            if (shield != null)
            {
                RemoveShield(owner, shield);
            }
        }

        public override void OnUpdateActions()
        {
            if (shield != null && shield.Amount <= 0f)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class DianaVortexStun : BuffScript
    {
        readonly float slow;

        public DianaVortexStun(float slow = 0)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "DianaVortex",
            BuffTextureName = "Diana_E_MoonFall.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }
}

namespace CharScripts
{
    public class CharScriptDiana : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [0, 3, 1, 2]; // Q -> R -> W -> E
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.32f;

        int hits;
        float lastHitTime;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.DianaPassive(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            foreach ((int slot, string spell) in Spells.DianaKit.ArcTrails)
            {
                SetSpell(owner, slot, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, spell);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            float now = GetTime();
            if (now - lastHitTime > 3.5f)
            {
                hits = 0;
            }
            lastHitTime = now;
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.DianaCombatBuff)) > 0)
            {
                float bonus = Buffs.DianaPassive.GetCleaveDamage(owner);
                Spells.DianaKit.Show("Diana_Base_P.troy", owner, target);
                ApplyDamage(owner, target, bonus, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, true, owner);
                foreach (AttackableUnit unit in GetUnitsInArea(owner, target.Position3D, 200f, Spells.DianaKit.Enemies, default, true))
                {
                    if (unit != target && !ApiFunctionManager.IsStructure(unit) && !ApiFunctionManager.IsWard(unit) && !unit.Stats.IsDead)
                    {
                        ApplyDamage(owner, unit, bonus, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, true, owner);
                    }
                }
                SpellBuffRemove(owner, nameof(Buffs.DianaCombatBuff), owner, 0);
                hits = 0;
                return;
            }
            hits++;
            if (hits >= 2)
            {
                AddBuff(owner, owner, new Buffs.DianaCombatBuff(), 1, 1, 3.5f, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }
}
