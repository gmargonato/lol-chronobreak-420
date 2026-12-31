using System;
using GameServerCore;
using GameServerLib.Services;
using Syndra;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public class SyndraW : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDmg = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (40f + 40f * rank);
            float ratio = data.Coefficient > 0 ? data.Coefficient : 0.7f;
            return baseDmg + GetFlatMagicDamageMod(owner) * ratio;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        // Bots: only with a sphere to pick up; an empty grab still costs mana.
        public override bool? BotWantsCast(AttackableUnit target) => SyndraPackage.GetActiveSpheres(owner)
            .Any(s => Vector2.Distance(owner.Position, s.Position) <= GrabRange) ? null : false;

        private const float GrabRange = 925f;
        private const float CursorPickRadius = 250f;
        private const float HoldDuration = 5.0f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector2 cursor = targetPos.ToVector2();

            // 1. Check for a Dark Sphere near cursor first, or enemy minion/neutral monster near cursor,
            //    or fallback to nearest active Dark Sphere within GrabRange of Syndra.
            AttackableUnit? picked = null;
            bool isSphere = false;

            var spheres = SyndraPackage.GetActiveSpheres(owner);
            float bestSphereDistSq = float.MaxValue;
            Minion? cursorSphere = null;
            Minion? nearestSphere = null;
            float bestCursorSphereDistSq = CursorPickRadius * CursorPickRadius;

            foreach (var s in spheres)
            {
                float distToSyndra = Vector2.Distance(owner.Position, s.Position);
                if (distToSyndra > GrabRange)
                {
                    continue;
                }
                float dCursorSq = Vector2.DistanceSquared(cursor, s.Position);
                if (dCursorSq < bestCursorSphereDistSq)
                {
                    bestCursorSphereDistSq = dCursorSq;
                    cursorSphere = s;
                }
                if (dCursorSq < bestSphereDistSq)
                {
                    bestSphereDistSq = dCursorSq;
                    nearestSphere = s;
                }
            }

            if (cursorSphere is not null)
            {
                picked = cursorSphere;
                isSphere = true;
            }
            else
            {
                // Look for an enemy minion or neutral monster near cursor within GrabRange of Syndra.
                float bestUnitDistSq = CursorPickRadius * CursorPickRadius;
                foreach (var unit in GetUnitsInArea(owner, targetPos, CursorPickRadius, SyndraPackage.GrabbableUnits))
                {
                    if (unit is null || IsDead(unit) || unit is Champion || unit is BaseTurret || unit is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
                    {
                        continue;
                    }
                    // Wards and epic monsters can't be picked up.
                    if (!IsValidEnemyTarget(owner, unit) || IsEpicMonster(unit))
                    {
                        continue;
                    }
                    if (Vector2.Distance(owner.Position, unit.Position) > GrabRange)
                    {
                        continue;
                    }
                    float dSq = Vector2.DistanceSquared(cursor, unit.Position);
                    if (dSq < bestUnitDistSq)
                    {
                        bestUnitDistSq = dSq;
                        picked = unit;
                        isSphere = false;
                    }
                }
            }

            if (picked is null && nearestSphere is not null)
            {
                picked = nearestSphere;
                isSphere = true;
            }

            if (picked is null)
            {
                owner.Spells.W.SetCooldown(0.25f);
                return;
            }

            if (isSphere && picked is Minion sphereMinion)
            {
                // Refresh sphere lifetime so it won't expire while held.
                SyndraPackage.RefreshSphereLifetime(owner, sphereMinion, HoldDuration + SyndraPackage.SphereDuration);
            }

            var state = SyndraPackage.GetWState(owner);
            state.HeldUnit = picked;
            state.IsSphere = isSphere;
            state.Rank = rank;
            state.Active = true;
            bool maxCast = rank >= 5;

            AddBuff(owner, picked, new Buffs.SyndraWHeld(owner, isSphere), 1, 1, HoldDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            SpellEffectCreate(out _, out _, maxCast ? "Syndra_Base_W_Lv5_cas.troy" : "Syndra_Base_W_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
            SpellEffectCreate(out _, out _, "syndra_base_w_pull.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, picked, false, picked, default, default, picked, default, default,
                true, false, false, false, false);

            SetSpell(owner, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, "SyndraWCast");
            owner.Spells.W.SetCooldown(0.25f);

        }

        private static bool IsEpicMonster(AttackableUnit unit) =>
            unit is NeutralMinion && (unit.Model.Contains("Dragon") || unit.Model.Contains("Baron") || unit.Model.Contains("Spiderboss"));
    }

    public class SyndraWCast : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            var state = SyndraPackage.GetWState(owner);
            int rank = Math.Clamp(state.Rank > 0 ? state.Rank : level, 1, 5);
            var data = spell.Data;
            float baseDmg = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (40f + 40f * rank);
            float ratio = data.Coefficient > 0 ? data.Coefficient : 0.7f;
            return baseDmg + GetFlatMagicDamageMod(owner) * ratio;
        }
        private const float ThrowRange = 950f;
        private const float ImpactRadius = 210f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            // Breaks spell shields where the throw lands, not at the cast.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            var state = SyndraPackage.GetWState(owner);
            int rank = Math.Clamp(state.Rank > 0 ? state.Rank : level, 1, 5);
            bool maxRank = rank >= 5;
            AttackableUnit? held = state.HeldUnit;
            bool isSphere = state.IsSphere;

            state.Active = false;
            state.HeldUnit = null;
            SyndraPackage.RestoreWSlot(owner, rank);

            if (held is null || IsDead(held))
            {
                return;
            }

            Vector3 startPos = owner.Position3D;
            Vector3 rawTarget = GetCastSpellTargetPos(spell);
            Vector3 delta = rawTarget - startPos;
            delta.Y = 0;
            float dist = delta.Length();
            Vector3 landPos = dist > ThrowRange
                ? startPos + (delta / dist) * ThrowRange
                : rawTarget;
            landPos.Y = startPos.Y;

            owner.FaceDirection(landPos, true, 0);

            SpellEffectCreate(out _, out _, "Syndra_Base_W_throw.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            float travelTime = Math.Clamp(dist / 1600f, 0.20f, 0.45f);
            ObjAIBase syndra = owner;
            var data = spell.Data;
            float damage = data.Effect2Amount[rank] + GetFlatMagicDamageMod(syndra) * data.Coefficient;
            float slowAmount = data.Effect1Amount[rank] / 100f;
            float slowDuration = maxRank ? 2.0f : 1.5f; // Transcendent W rank 5: +33% slow duration (2.0s)

            CreateTimer(travelTime, () =>
            {
                // Held until it lands: a thrown unit can't act, be targeted or be hurt on the way.
                if (!IsDead(held))
                {
                    held.TeleportTo(landPos.ToVector2(), true);
                    SpellBuffRemove(held, nameof(Buffs.SyndraWHeld), syndra, 0);
                }

                string explodeFxName = maxRank ? "Syndra_Base_W_Lv5_aoe_explode.troy" : "syndra_base_w_aoe_explode.troy";
                var explodeFx = new EffectEmitter(
                    "Syndra",
                    explodeFxName,
                    syndra,
                    default,
                    default,
                    "",
                    "",
                    landPos.ToVector2(),
                    syndra.Direction,
                    landPos.ToVector2(),
                    flags: (FXFlags)48);
                SpecialEffectService.SpawnFx([explodeFx], syndra.NetId);

                void Hit(AttackableUnit unit)
                {
                    if (IsDead(unit))
                    {
                        return;
                    }
                    BreakSpellShields(unit);
                    ApplyDamage(syndra, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, syndra);
                    AddBuff(syndra, unit, new Buffs.SyndraWDebuff(slowAmount), 1, 1, slowDuration,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);

                    SpellEffectCreate(out _, out _, "syndra_base_w_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                        TeamId.TEAM_UNKNOWN, default, unit, false, unit, default, default, unit, default, default,
                        true, false, false, false, false);
                }

                foreach (var unit in GetUnitsInArea(syndra, landPos, ImpactRadius, SyndraPackage.Enemies))
                {
                    if (unit is not null && unit != held)
                    {
                        Hit(unit);
                    }
                }
                if (!isSphere)
                {
                    // The thrown unit is hurt too, once its protection from being held is gone.
                    CreateTimer(0.05f, () => Hit(held), false, false);
                }

                if (isSphere && held is Minion sphereMinion && !IsDead(sphereMinion))
                {
                    // Refresh sphere 6s lifetime upon landing.
                    SyndraPackage.RefreshSphereLifetime(syndra, sphereMinion, SyndraPackage.SphereDuration);
                }
            }, false, false);
        }
    }
}

namespace Buffs
{
    public class SyndraWHeld : BuffScript
    {
        private readonly ObjAIBase syndra;
        private readonly bool isSphere;
        private readonly List<EffectEmitter> holdFx = new();

        public SyndraWHeld(ObjAIBase syndra = null!, bool isSphere = false)
        {
            this.syndra = syndra;
            this.isSphere = isSphere;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SyndraWHeld",
            BuffTextureName = "SyndraW.dds",
        };

        public override void OnActivate()
        {
            if (!isSphere)
            {
                SetCanMove(owner, false);
                SetCanAttack(owner, false);
                SetCanCast(owner, false);
                SetTargetable(owner, false);
                SetInvulnerable(owner, true);
            }
            string look = SyndraPackage.IsWMaxRank(syndra) ? "Syndra_Base_W_Lv5" : "Syndra_Base_W";
            Show($"{look}_heldTarget_buf_01.troy", owner, "");
            Show($"{look}_heldTarget_buf_02.troy", owner, "");
            Show($"{look}_tether.troy", syndra, "L_hand");
        }

        private void Show(string effect, AttackableUnit from, string bone)
        {
            SpellEffectCreate(out var shown, out _, effect, default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, from, bone, default, owner, default, default,
                false, false, false, false, false);
            holdFx.Add(shown);
        }

        public override void OnUpdateActions()
        {
            // Once thrown it is no longer "held" and stops following.
            if (syndra is null || IsDead(syndra) || IsDead(owner) || SyndraPackage.GetWState(syndra).HeldUnit != owner)
            {
                return;
            }
            Vector2 dir = new Vector2(syndra.Direction.X, syndra.Direction.Z);
            if (dir.LengthSquared() < 0.001f)
            {
                dir = Vector2.UnitX;
            }
            else
            {
                dir = Vector2.Normalize(dir);
            }
            Vector2 followPos = syndra.Position - dir * 120f;
            owner.TeleportTo(followPos, true);
        }

        public override void OnDeactivate(bool expired)
        {
            if (!isSphere)
            {
                SetCanMove(owner, true);
                SetCanAttack(owner, true);
                SetCanCast(owner, true);
                SetTargetable(owner, true);
                SetInvulnerable(owner, false);
            }
            holdFx.ForEach(SpellEffectRemove);
            holdFx.Clear();
            // The hold ran out or the held unit died: give Syndra her W back.
            if (syndra is not null && SyndraPackage.GetWState(syndra).HeldUnit == owner)
            {
                SyndraPackage.ClearHeld(syndra);
            }
        }
    }

    public class SyndraWDebuff : BuffScript
    {
        private readonly float slowAmount;

        public SyndraWDebuff(float slowAmount = 0.25f)
        {
            this.slowAmount = slowAmount;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "SyndraWDebuff",
            BuffTextureName = "SyndraW.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnActivate()
        {
            ApplyAssistMarker(attacker, owner, 10);
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -slowAmount);
        }
    }
}
