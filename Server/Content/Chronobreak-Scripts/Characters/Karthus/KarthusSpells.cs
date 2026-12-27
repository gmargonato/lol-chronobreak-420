#nullable enable
// Patch 4.20 Gold Standard implementation for Karthus.
// Numbers come from 4.20 spell data (KarthusLayWasteA1, KarthusWallOfPain, KarthusDefile, KarthusFallenOne).
// EffectNAmount is 1-based (index 0 is Level0).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class KarthusKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        public static Vector3 ClampPoint(Vector3 start, Vector3 target, float maxRange)
        {
            Vector3 delta = target - start;
            delta.Y = 0;
            float len = delta.Length();
            if (len > maxRange && len > 1f)
            {
                Vector3 clamped = start + delta / len * maxRange;
                clamped.Y = start.Y;
                return clamped;
            }
            return target;
        }
    }

    // Q — Lay Waste (KarthusLayWasteA1).
    // 0.5s delay, 40/60/80/100/120 + 0.3 AP magic dmg (2x damage if hitting only a single target).
    public class KarthusLayWasteA1 : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 0.5f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseDamage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float radius = data.CastRadius[0] > 0 ? data.CastRadius[0] : 160f;
            Vector3 targetPos = KarthusKit.ClampPoint(GetUnitPosition(owner), GetCastSpellTargetPos(spell), 875f);

            AddPosPerceptionBubble(owner.Team, 200f, targetPos, 1.0f, null, false);

            SpellEffectCreate(out var greenPt, out var redPt,
                "Karthus_Base_Q_Point.troy", "Karthus_Base_Q_Point_red.troy",
                GetTeamID_CS(owner), 160f, 0, TeamId.TEAM_UNKNOWN, default, default, false,
                default, default, targetPos, default, default, targetPos, false, false, false, false, false);
            SpellEffectCreate(out var greenRing, out var redRing,
                "Karthus_Base_Q_Ring.troy", "Karthus_Base_Q_Ring_red.troy",
                GetTeamID_CS(owner), 160f, 0, TeamId.TEAM_UNKNOWN, default, default, false,
                default, default, targetPos, default, default, targetPos, false, false, false, false, false);

            CreateTimer(0.5f, () =>
            {
                if (greenPt != null) SpellEffectRemove(greenPt);
                if (redPt != null) SpellEffectRemove(redPt);
                if (greenRing != null) SpellEffectRemove(greenRing);
                if (redRing != null) SpellEffectRemove(redRing);

                SpellEffectCreate(out _, out _, "Karthus_Base_Q_Explosion.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, default, false, default, default, targetPos, default, default, targetPos, true, false, false, false, false);

                var targets = GetUnitsInArea(owner, targetPos, radius, KarthusKit.Enemies, default, true)
                    .Where(u => !u.Stats.IsDead && !KarthusKit.IsBuilding(u))
                    .ToList();

                bool isolated = targets.Count == 1;
                float damage = isolated ? baseDamage * 2f : baseDamage;
                DamageSource source = isolated ? DamageSource.DAMAGE_SOURCE_SPELL : DamageSource.DAMAGE_SOURCE_SPELLAOE;
                string hitFx = isolated ? "Karthus_Base_Q_Hit_Single.troy" : "Karthus_Base_Q_Hit_Many.troy";

                foreach (AttackableUnit unit in targets)
                {
                    ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, source, 1, 0, 0, false, false, owner);
                    SpellEffectCreate(out _, out _, hitFx, default, TeamId.TEAM_UNKNOWN, 0, 0,
                        TeamId.TEAM_UNKNOWN, default, unit, false, unit, default, default, unit, default, default, true, false, false, false, false);
                }
            }, false, false);
        }
    }

    // ExtraSpell1 — Lay Waste extra slot.
    public class KarthusLayWasteExtra : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // W — Wall of Pain (KarthusWallOfPain).
    // 800/900/1000/1100/1200 width wall lasting 5s; reduces MR by 15% and slows by 40/50/60/70/80% (decaying) for 5s.
    public class KarthusWallOfPain : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float mrShred = data.Effect1Amount[rank] / 100f;
            float wallWidth = data.Effect2Amount[rank];
            float slowPercent = data.Effect3Amount[rank] / 100f;
            float wallDuration = data.Effect4Amount[rank];
            float debuffDuration = data.Effect5Amount[rank];

            Vector3 start = GetUnitPosition(owner);
            Vector3 center = KarthusKit.ClampPoint(start, GetCastSpellTargetPos(spell), 1000f);
            Vector3 forward = center - start;
            forward.Y = 0;
            if (forward.LengthSquared() < 1f)
            {
                forward = Vector3.UnitX;
            }
            else
            {
                forward = Vector3.Normalize(forward);
            }
            Vector3 right = new Vector3(-forward.Z, 0f, forward.X);
            Vector3 leftEnd = center - right * (wallWidth * 0.5f);
            Vector3 rightEnd = center + right * (wallWidth * 0.5f);

            SpellEffectCreate(out _, out _, "Karthus_Base_W_Cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            AddBuff(owner, owner, new Buffs.KarthusWallOfPain(leftEnd, rightEnd, mrShred, slowPercent, debuffDuration),
                1, 1, wallDuration, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // ExtraSpell2 — Wall of Pain extra slot.
    public class KarthusWallOfPainExtra : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // E — Defile (KarthusDefile).
    // Toggle Off: restores 20/27/34/41/48 mana on kill.
    // Toggle On: drains 30/42/54/66/78 mana/s to deal 30/50/70/90/110 + 0.2 AP magic dmg/s in 550 radius.
    public class KarthusDefile : SpellScript
    {
        public override BotToggle BotToggle => new(HasBuff(owner, nameof(Buffs.KarthusDefile)), 550f, Waves: true);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.KarthusDefile)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.KarthusDefile), owner, 0);
            }
            else
            {
                AddBuff(owner, owner, new Buffs.KarthusDefile(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    // ExtraSpell4 — Death Defied buff spell slot.
    public class KarthusDeathDefiedBuff : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // ExtraSpell5 — Defile sound dummy slot.
    public class KarthusDefileSoundDummy2 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // R — Requiem (KarthusFallenOne).
    // 3.0s channel, then deals 250/400/550 + 0.6 AP magic damage globally to all enemy Champions.
    public class KarthusFallenOne : SpellScript
    {
        private EffectEmitter? castFx;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            ChannelDuration = 3f,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void ChannelingStart()
        {
            SpellEffectCreate(out castFx, out _, "Karthus_Base_R_Cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 25000f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (!unit.Stats.IsDead)
                {
                    AddBuff(owner, unit, new Buffs.KarthusFallenOneTarget(), 1, 1, 3.2f,
                        BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
                }
            }
        }

        public override void ChannelingSuccessStop()
        {
            CleanupCastFx();
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 25000f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                SpellBuffRemove(unit, nameof(Buffs.KarthusFallenOneTarget), owner, 0);
                if (unit.Stats.IsDead)
                {
                    continue;
                }
                SpellEffectCreate(out _, out _, "Karthus_Base_R_Explosion.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, unit, false, unit, default, default, unit, default, default, true, false, false, false, false);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            }
        }

        public override void ChannelingCancelStop()
        {
            CleanupCastFx();
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 25000f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                SpellBuffRemove(unit, nameof(Buffs.KarthusFallenOneTarget), owner, 0);
            }
        }

        private void CleanupCastFx()
        {
            if (castFx != null)
            {
                SpellEffectRemove(castFx);
                castFx = null;
            }
        }
    }

    // ExtraSpell3 — Requiem extra slot.
    public class KarthusFallenOneExtra : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    // Permanent passive aura enabling Death Defied zombie state.
    public class DeathDefied : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DeathDefied",
            BuffTextureName = "Karthus_Passive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(KarthusDeathDefiedBuff)) == 0)
            {
                becomeZombie = true;
            }
        }

        public override void OnZombie(ObjAIBase attacker)
        {
            if (owner is ObjAIBase ai)
            {
                AddBuff(ai, ai, new KarthusDeathDefiedBuff(), 1, 1, 7f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    // 7-second zombie state: untargetable, invulnerable, immobile, free spell casts, forced dead on expiry.
    public class KarthusDeathDefiedBuff : BuffScript
    {
        private EffectEmitter? avatarFx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KarthusDeathDefiedBuff",
            BuffTextureName = "Karthus_Passive.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
            SetTargetable(owner, false);
            SetInvulnerable(owner, true);

            if (owner is ObjAIBase ai)
            {
                for (int slot = 0; slot < 4; slot++)
                {
                    SetPARCostInc(ai, slot, SpellSlotType.SpellSlots, -1000f, PrimaryAbilityResourceType.MANA);
                }
            }

            SpellEffectCreate(out avatarFx, out _, "Karthus_Base_P_Avatar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (avatarFx != null)
            {
                SpellEffectRemove(avatarFx);
            }
            if (owner is ObjAIBase ai)
            {
                for (int slot = 0; slot < 4; slot++)
                {
                    SetPARCostInc(ai, slot, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
                }
                SpellBuffRemove(ai, nameof(KarthusDefile), ai, 0);
            }
            SetCanMove(owner, true);
            SetCanAttack(owner, true);
            SetTargetable(owner, true);
            SetInvulnerable(owner, false);
            ForceDead(owner);
        }
    }

    public class KarthusWallOfPain : BuffScript
    {
        private readonly Vector3 leftEnd;
        private readonly Vector3 rightEnd;
        private readonly float mrShred;
        private readonly float slowPercent;
        private readonly float debuffDuration;
        private readonly List<EffectEmitter> effects = new();
        private readonly List<Minion> anchors = new();
        private float lastCheck;

        public KarthusWallOfPain(Vector3 leftEnd = default, Vector3 rightEnd = default, float mrShred = 0.15f, float slowPercent = 0.4f, float debuffDuration = 5f)
        {
            this.leftEnd = leftEnd;
            this.rightEnd = rightEnd;
            this.mrShred = mrShred;
            this.slowPercent = slowPercent;
            this.debuffDuration = debuffDuration;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KarthusWallOfPain",
            BuffTextureName = "Karthus_W.dds",
            // The wall stands for its whole duration even if Karthus dies.
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            TeamId team = GetTeamID_CS(owner);
            SpawnWall(team);
            Vector3 mid = (leftEnd + rightEnd) * 0.5f;
            AddPosPerceptionBubble(team, 350f, leftEnd, 5f, null, false);
            AddPosPerceptionBubble(team, 350f, mid, 5f, null, false);
            AddPosPerceptionBubble(team, 350f, rightEnd, 5f, null, false);
        }

        private void SpawnPost(Minion anchor, TeamId team)
        {
            SpellEffectCreate(out var green, out var red,
                "Karthus_Base_W_Post.troy", "Karthus_Base_W_Post_Red.troy",
                team, 100f, 0, TeamId.TEAM_UNKNOWN, default, default, false,
                anchor, default, default, anchor, default, default, false, false, false, false, false);
            if (green != null) effects.Add(green);
            if (red != null) effects.Add(red);
        }

        // The wall mesh is a beam: it stretches from one hidden unit to the other.
        private void SpawnWall(TeamId team)
        {
            Minion left = SpawnAnchor(leftEnd, team);
            Minion right = SpawnAnchor(rightEnd, team);
            SpawnPost(left, team);
            SpawnPost(right, team);
            SpellEffectCreate(out var green, out var red,
                "Karthus_Base_W_Wall.troy", "Karthus_Base_W_Wall_Red.troy",
                team, 100f, 0, TeamId.TEAM_UNKNOWN, default, default, false,
                left, default, default, right, default, default, false, false, false, false, false);
            if (green != null) effects.Add(green);
            if (red != null) effects.Add(red);
        }

        private Minion SpawnAnchor(Vector3 pos, TeamId team)
        {
            Minion anchor = SpawnMinion("HiddenMinion", "TestCube", "idle.lua", pos, team,
                false, true, false, true, true, true, 0, false, true, (Champion)owner);
            anchors.Add(anchor);
            return anchor;
        }

        public override void OnDeactivate(bool expired)
        {
            foreach (var fx in effects)
            {
                SpellEffectRemove(fx);
            }
            effects.Clear();
            foreach (var anchor in anchors)
            {
                // Removing a unit tells the client nothing: kill it so it is dropped there too.
                SetInvulnerable(anchor, false);
                anchor.Die(new DeathData
                {
                    Unit = anchor,
                    Killer = anchor,
                    DieType = DieType.MINION_DIE,
                    DamageType = DamageType.DAMAGE_TYPE_TRUE,
                    DamageSource = DamageSource.DAMAGE_SOURCE_INTERNALRAW,
                    DeathDuration = 0.1f,
                });
            }
            anchors.Clear();
        }

        public override void OnUpdateActions()
        {
            // The engine pushes a unit out of terrain, which would tilt the wall off its line. Put the ends back every
            // update: this runs after the push and before positions are sent.
            for (int i = 0; i < anchors.Count; i++)
            {
                anchors[i].SetPosition((i == 0 ? leftEnd : rightEnd).ToVector2(), false);
            }

            if (!ExecutePeriodically(0.1f, ref lastCheck, true) || owner is not ObjAIBase ai)
            {
                return;
            }
            Vector3 mid = (leftEnd + rightEnd) * 0.5f;
            float halfLen = Vector3.Distance(leftEnd, rightEnd) * 0.5f + 100f;

            foreach (AttackableUnit unit in GetUnitsInArea(ai, mid, halfLen, Spells.KarthusKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || Spells.KarthusKit.IsBuilding(unit))
                {
                    continue;
                }
                if (DistanceToSegmentXZ(GetUnitPosition(unit), leftEnd, rightEnd) <= 75f + unit.CollisionRadius)
                {
                    AddBuff(ai, unit, new KarthusWallOfPainTarget(mrShred, slowPercent, debuffDuration),
                        1, 1, debuffDuration, BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }

        private static float DistanceToSegmentXZ(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector2 pv = new(p.X, p.Z);
            Vector2 av = new(a.X, a.Z);
            Vector2 bv = new(b.X, b.Z);
            Vector2 ab = bv - av;
            float lenSq = ab.LengthSquared();
            if (lenSq < 1e-4f)
            {
                return Vector2.Distance(pv, av);
            }
            float t = Math.Clamp(Vector2.Dot(pv - av, ab) / lenSq, 0f, 1f);
            Vector2 proj = av + ab * t;
            return Vector2.Distance(pv, proj);
        }
    }

    public class KarthusWallOfPainTarget : BuffScript
    {
        private readonly float mrShred;
        private readonly float initialSlow;
        private readonly float duration;
        private float startTime;

        public KarthusWallOfPainTarget(float mrShred = 0.15f, float initialSlow = 0.4f, float duration = 5f)
        {
            this.mrShred = mrShred;
            this.initialSlow = initialSlow;
            this.duration = Math.Max(0.1f, duration);
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "KarthusWallOfPainTarget",
            BuffTextureName = "Karthus_W.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnActivate()
        {
            startTime = GetTime();
        }

        public override void OnUpdateStats()
        {
            IncPercentSpellBlockMod(owner, -mrShred);
            float elapsed = Math.Clamp(GetTime() - startTime, 0f, duration);
            float remainingRatio = 1f - (elapsed / duration);
            IncPercentMultiplicativeMovementSpeedMod(owner, -initialSlow * remainingRatio);
        }
    }

    public class KarthusDefile : BuffScript
    {
        private EffectEmitter? greenFx;
        private EffectEmitter? redFx;
        private float lastTick;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KarthusDefile",
            BuffTextureName = "Karthus_E.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out greenFx, out redFx,
                "Karthus_Base_E_Defile.troy", "Karthus_Base_E_Defile_Red.troy",
                GetTeamID_CS(owner), 550f, 0, TeamId.TEAM_UNKNOWN, default, owner, false,
                owner, default, default, owner, default, default, false, false, false, false, false);
            Tick();
        }

        public override void OnDeactivate(bool expired)
        {
            if (greenFx != null) SpellEffectRemove(greenFx);
            if (redFx != null) SpellEffectRemove(redFx);
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(0.25f, ref lastTick, false))
            {
                Tick();
            }
        }

        private void Tick()
        {
            if (owner is not ObjAIBase ai)
            {
                return;
            }
            bool isZombie = GetBuffCountFromCaster(ai, ai, nameof(KarthusDeathDefiedBuff)) > 0;
            if (IsDead(ai) && !isZombie)
            {
                SpellBuffRemoveCurrent(ai);
                return;
            }

            int rank = Math.Clamp(GetSlotSpellLevel(ai, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = ai.Spells.E.Data;
            float manaTick = data.ManaCost[rank] * 0.25f;

            if (!isZombie)
            {
                if (GetPAR(ai, PrimaryAbilityResourceType.MANA) < manaTick)
                {
                    SpellBuffRemoveCurrent(ai);
                    return;
                }
                IncPAR(ai, -manaTick, PrimaryAbilityResourceType.MANA);
            }

            float dmgTick = (data.Effect1Amount[rank] + GetFlatMagicDamageMod(ai) * data.Coefficient) * 0.25f;
            foreach (AttackableUnit unit in GetUnitsInArea(ai, ai.Position3D, 550f, Spells.KarthusKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || Spells.KarthusKit.IsBuilding(unit))
                {
                    continue;
                }
                ApplyDamage(ai, unit, dmgTick, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, ai);
            }
        }
    }

    public class KarthusFallenOneTarget : BuffScript
    {
        private EffectEmitter? fx;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KarthusFallenOneTarget",
            BuffTextureName = "Karthus_R.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "Karthus_Base_R_Target.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx != null)
            {
                SpellEffectRemove(fx);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptKarthus : CharScript
    {
        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.DeathDefied(), 1, 1, 30000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnKill(AttackableUnit target)
        {
            // Defile passive: restore 20/27/34/41/48 mana on unit kill when Defile is toggled OFF.
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.KarthusDefile)) > 0)
            {
                return;
            }
            int eRank = GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (eRank < 1)
            {
                return;
            }
            float manaRestore = owner.Spells.E.Data.Effect2Amount[Math.Clamp(eRank, 1, 5)];
            IncPAR(owner, manaRestore, PrimaryAbilityResourceType.MANA);
            SpellEffectCreate(out _, out _, "Karthus_Base_E_Passive_Buff.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }
    }
}
