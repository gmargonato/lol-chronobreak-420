#nullable enable
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.AttackableUnits.AI;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using GameServerCore;
using GameServerLib.Services;
using ValkyrieScripts.Characters.Azir;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

// Azir custom kit:
// - Fast, synced laser basic attacks (BA1, BA2, Crit).
// - W: Autonomous Sand Servants (smart last-hit > champion poke > waveclear), no timer, vanish > 1250u, cap 2/2/3/3/4.
// - Q/E: Reposition Servants & dash to Servant (terrain-safe).
// - R: 5/6/7 phalanx wall (60/50/40s CD), terrain-safe formation & cliff-safe knockback.
// - Passive: Will of the Emperor (CDR -> AS) + Sand Tower with no timer (decays only when Azir > 1500u or dead).
namespace Azir
{
    internal sealed class Soldier
    {
        internal Minion Unit = null!;
        internal EffectEmitter[] Effects = [];
        internal EffectEmitter[] LinkFx = [];              // Azir-only tether beam
        internal float LinkSpawnTime;                      // refreshed before 80s particle lifetime expires
        internal EffectEmitter? TurretWarnFx;              // warning FX while inside enemy turret range
        internal bool InEnemyTurret;                       // true while inside enemy turret range (<= 775u)
        internal float TurretRemaining = Kit.TurretDangerDuration; // 2.5s countdown inside enemy turret range
        internal bool Warned;                              // true between ServantWarnRange and ServantLeashRange
        internal bool Marching;                            // moving because of Q
        internal float AttackCooldown;                     // seconds until next autonomous stab
        internal float WindupRemaining;                    // active stab wind-up timer
        internal AttackableUnit? PendingTarget;            // locked target during the 0.15s stab wind-up
        internal readonly HashSet<uint> QHits = new();     // enemies this soldier already hit during the current Q
        internal Vector2 Pos => Unit.Position;
    }

    internal sealed class Wall
    {
        internal readonly List<Minion> Units = new();
        internal readonly List<EffectEmitter> Capes = new();
        internal Vector2 Start, Dir, Side;
        internal float HalfWidth, Travel, Elapsed, StandTime, Damage;
        internal readonly HashSet<uint> Hit = new();
        internal readonly Dictionary<uint, float> LastPushTime = new();
        internal float ChargeDuration => Travel / Kit.WallSpeed;
        internal bool Charging => Elapsed < ChargeDuration;
    }

    internal sealed class State
    {
        internal readonly List<Soldier> Soldiers = new();
        internal readonly HashSet<uint> QDamaged = new();  // enemies damaged by the current Q (damage once, slow stacks)
        internal readonly Dictionary<uint, int> QSlowStacks = new();
        internal float QDamage;
        internal bool Dashing;                             // E
        internal float DashTimeout;
        internal float EDamage, EShield;
        internal readonly HashSet<uint> EHits = new();
        internal Wall? Wall;                               // R
        internal uint LastAttackedTargetId;                // helps autonomous Servants focus Azir's target
        internal float LastAttackedTime;
        internal readonly Dictionary<uint, (float Time, int Count)> RecentStabHits = new();
        internal int StabSoundIndex;
        internal float LastUpdate;

        // Passive: Disc of the Sun
        internal readonly List<LaneTurret> TrackedTurrets = new();
        internal readonly HashSet<uint> TrackedTurretIds = new();
        internal readonly List<Vector2> Ruins = new();
        internal readonly List<Minion> Clickers = new();
        internal readonly List<EffectEmitter> ClickerFx = new();
        internal Minion? SunDisc;
        internal Minion? SunDiscGunner;                    // invisible TestCube that fires missiles so SunDisc never tilts
        internal Vector2 SunDiscAnchor;
        internal readonly List<EffectEmitter> SunDiscFx = new();
        internal AttackableUnit? SunDiscTarget;
        internal float SunDiscAttackCooldown;
        internal float NextSunDiscTime;
        internal float NextTurretScanTime;
    }

    internal static class Kit
    {
        // Passive: Shurima's Legacy
        internal const float WillOfEmperorASPerCDR = 1.25f; // +1.25% AS per 1% CDR
        internal const float SunDiscCooldown = 60f;         // max 60s per CHAMPIONS.md
        internal const float SunDiscUnattendedLife = 45f;   // seconds to crumble while Azir is far away or dead
        internal const float SunDiscLeashRange = 1250f;     // zero decay while Azir is alive within this distance
        internal const float SunDiscActivateRange = 625f;   // AzirTowerClickChannel CastRange
        internal const float SunDiscAPRatio = 0.40f;        // buffed AP scaling
        internal const float SunDiscGuardResist = 40f;      // +40 Armor / +40 MR while Azir is nearby
        internal const float SunDiscAttackRange = 750f;     // full turret attack range
        internal const float SunDiscAttackPeriod = 1.20f;   // ~0.833 attacks/sec (outer turret cadence)

        // W / Autonomous Servants
        private static readonly int[] WMaxCharges = { 2, 2, 3, 3, 4 };
        internal static readonly float[] WAmmoRecharge = { 12f, 11f, 10f, 9f, 8f };
        internal const float SummonRange = 450f;            // W CastRangeDisplayOverride
        internal const float StabRange = 325f;              // servant attack reach
        internal const float StabHalfWidth = 55f;           // half width of the servant's stab line
        internal const float StabWindup = 0.15f;            // brief wind-up so Attack1 visually aligns with hit
        internal const float ServantWarnRange = 850f;       // servants pause & show grey warning link past this range
        internal const float ServantLeashRange = 950f;      // servants vanish past this range
        internal const float TurretDangerRange = 775f;      // enemy turret attack range where servants crumble quickly
        internal const float TurretDangerDuration = 2.5f;   // seconds a servant survives inside enemy turret range
        // Patch 4.20 soldier attack damage by Azir level (1-18)
        internal static readonly float[] SoldierDamage =
            { 50, 55, 60, 65, 70, 75, 80, 85, 90, 100, 110, 120, 130, 140, 150, 160, 170, 180 };
        internal const float SoldierAPRatio = 0.6f;
        internal const float ExtraSoldierPercent = 0.50f;   // follow-up stabs within 0.25s deal 50%
        internal const float OverlapWindow = 0.25f;
        // Patch 4.20 W cast-on-turret damage: 90 + 15*level + 0.6 AP
        internal const float WTurretBaseDamage = 90f;
        internal const float WTurretDamagePerLevel = 15f;
        internal const float WTurretAPRatio = 0.6f;

        // Q
        internal const float QRange = 800f;
        internal const float QSoldierSpeed = 1000f;
        internal const float QHitRadius = 80f;
        internal const float QSpacing = 100f;
        internal const float QSlowPerStack = 0.25f;
        internal const float QSlowDuration = 1f;

        // E
        internal const float ERange = 1100f;
        internal const float EDashSpeed = 1700f;
        internal const float EHitRadius = 100f;
        internal const float EKnockup = 0.5f;
        internal const float EShieldDuration = 4f;

        // R
        internal const float WallSpeed = 1400f;
        internal const float WallBehind = 200f;
        internal const float WallTravel = 550f;
        internal const float WallSpacing = 125f;            // 5/6/7 soldiers -> 625/750/875 width
        internal const float WallHalfThickness = 70f;
        internal const float WallHaste = 0.20f;
        internal const float WallStandPushCooldown = 0.35f; // prevents infinite cliff-pin bounce loops

        internal const SpellDataFlags Enemies = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral
            | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
        internal const SpellDataFlags EnemyTurrets = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets;
        internal const SpellDataFlags AllyHeroes = SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes;

        private static readonly Dictionary<uint, State> States = new();

        static Kit()
        {
            ApiEventManager.OnAnyChampionSwap += c =>
            {
                lock (States)
                {
                    if (States.TryGetValue(c.NetId, out var old))
                    {
                        foreach (var fx in old.SunDiscFx) fx.SetToRemove();
                        old.SunDiscFx.Clear();
                        ClearClickers(old);
                    }
                    States.Remove(c.NetId);
                }
            };
        }

        internal static State For(AttackableUnit unit)
        {
            lock (States)
            {
                if (!States.TryGetValue(unit.NetId, out var s))
                {
                    States[unit.NetId] = s = new State();
                }
                return s;
            }
        }

        internal static float Now => Time.GameTime / 1000f;
        internal static float AP(ObjAIBase owner) => GetFlatMagicDamageMod(owner);
        internal static float CDR(AttackableUnit unit) => System.Math.Clamp(-GetPercentCooldownMod(unit), 0f, 0.40f);
        internal static Vector3 V3(Vector2 v) => new(v.X, 0, v.Y);

        internal static float AttackSpeed(ObjAIBase owner) =>
            System.Math.Max(0.4f, owner.Stats.AttackSpeedFlat * owner.Stats.AttackSpeedMultiplier.Total);

        internal static float MagicMitigation(float mr) =>
            mr >= 0f ? 100f / (100f + mr) : 2f - 100f / (100f - mr);

        internal static float WRechargeSeconds(ObjAIBase owner, int rankOverride = 0)
        {
            int rank = rankOverride > 0
                ? System.Math.Clamp(rankOverride, 1, 5)
                : System.Math.Clamp(GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            float seconds = WAmmoRecharge[rank - 1] * (1f - CDR(owner));
            return System.Math.Max(0.5f, seconds);
        }

        internal static int WMaxAmmo(ObjAIBase owner) => WMaxCharges[System.Math.Clamp(
            GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5) - 1];

        internal static float TurretDamage(ObjAIBase owner)
        {
            int level = System.Math.Clamp(GetLevel(owner), 1, 18);
            return WTurretBaseDamage + WTurretDamagePerLevel * level + WTurretAPRatio * AP(owner);
        }

        internal static EffectEmitter Fx(ObjAIBase owner, string effect, AttackableUnit? bindTo = null,
            Vector2? at = null, float lifetime = 1f, string bone = "")
        {
            EffectEmitter fx = bindTo is not null
                ? new EffectEmitter("Azir", effect, owner, bindTo, bindTo, boneName: bone, lifetime: lifetime, flags: FXFlags.BindDirection)
                : new EffectEmitter("Azir", effect, owner, position: at ?? owner.Position, lifetime: lifetime, flags: FXFlags.BindDirection);
            SpecialEffectService.SpawnFx([fx], owner.NetId);
            return fx;
        }

        internal static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len2 = ab.LengthSquared();
            float t = len2 <= 0 ? 0 : System.Math.Clamp(Vector2.Dot(p - a, ab) / len2, 0, 1);
            return Vector2.Distance(p, a + ab * t);
        }

        internal static Vector2 Direction(Vector2 from, Vector2 to, Vector2 fallback)
        {
            Vector2 d = to - from;
            return d.LengthSquared() < 1f ? fallback : Vector2.Normalize(d);
        }

        internal static Vector2 Facing(AttackableUnit unit)
        {
            Vector3 d = unit.Direction;
            Vector2 v = new(d.X, d.Z);
            return v.LengthSquared() < 0.001f ? Vector2.UnitX : Vector2.Normalize(v);
        }

        internal static Vector2 SnapWalkable(Vector2 pos, float radius = 15f)
        {
            if (ApiFunctionManager.IsWalkable(pos.X, pos.Y, radius))
            {
                return pos;
            }
            const int spokes = 12;
            for (float dist = 25f; dist <= 350f; dist += 25f)
            {
                for (int i = 0; i < spokes; i++)
                {
                    float angle = (float)(i * (2.0 * System.Math.PI / spokes));
                    Vector2 candidate = new(pos.X + (float)System.Math.Cos(angle) * dist, pos.Y + (float)System.Math.Sin(angle) * dist);
                    if (ApiFunctionManager.IsWalkable(candidate.X, candidate.Y, radius))
                    {
                        return candidate;
                    }
                }
            }
            return pos;
        }

        /// Finds the safest walkable point along a straight ray from <paramref name="from"/> to <paramref name="to"/>.
        /// If <paramref name="to"/> itself is walkable (including crossing a thin wall), returns <paramref name="to"/>.
        /// If <paramref name="to"/> lands inside a thick cliff, stops at the furthest walkable point along the ray.
        internal static Vector2 ResolveRayWalkableDest(Vector2 from, Vector2 to, float radius)
        {
            if (ApiFunctionManager.IsWalkable(to.X, to.Y, radius))
            {
                return to;
            }
            Vector2 delta = to - from;
            float dist = delta.Length();
            if (dist < 1f)
            {
                return from;
            }
            Vector2 dir = delta / dist;
            Vector2 best = from;
            const float step = 20f;
            for (float d = step; d < dist; d += step)
            {
                Vector2 probe = from + dir * d;
                if (ApiFunctionManager.IsWalkable(probe.X, probe.Y, radius))
                {
                    best = probe;
                }
            }
            return best;
        }

        // ---------------- Basic Attacks ----------------

        /// Fires Azir's laser beam, hit VFX, and damage synchronously at wind-up completion.
        internal static void FireBasicAttack(ObjAIBase owner, ObjAIBase attacker, AttackableUnit target)
        {
            if (target is null || target.Stats.IsDead) return;

            var beam = new EffectEmitter(
                "Azir",
                "Azir_Base_BA_Beam.troy",
                owner,
                target,
                owner,
                "C_Buffbone_Glb_Chest_Loc",
                "R_Buffbone_Glb_Hand_Loc",
                owner.Position,
                owner.Direction,
                target.Position,
                lifetime: 0.22f,
                team: owner.Team);

            var tar = new EffectEmitter(
                "Azir",
                "Azir_base_BA_tar.troy",
                owner,
                target,
                target,
                "",
                "C_Buffbone_Glb_Chest_Loc",
                owner.Position,
                owner.Direction,
                target.Position,
                lifetime: 0.45f,
                flags: (FXFlags)416,
                team: owner.Team);

            SpecialEffectService.SpawnFx([[beam], [tar]], owner.NetId);

            var s = For(owner);
            s.LastAttackedTargetId = target.NetId;
            s.LastAttackedTime = Now;

            ApplyDamage(attacker, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
        }

        // ---------------- Passive: Disc of the Sun ----------------

        internal static bool IsValidSunDiscRuin(ObjAIBase owner, LaneTurret turret)
        {
            if (turret.TurretIndex == 0 || turret.Name.Contains("Shrine")) return false;
            // Enemy Inhibitor (1) and Nexus (4, 5) turrets are immune.
            if (turret.Team != owner.Team && turret.TurretIndex is 1 or 4 or 5) return false;
            return true;
        }

        internal static Minion SpawnClicker(ObjAIBase owner, Vector2 pos)
        {
            var clicker = AddMinion(owner, "AzirTowerClicker", "TowerClicker", pos, owner.Team, owner.SkinID,
                true, true, false, true, "", true, 1, 0, null, (SpellDataFlags)33554432, owner);
            var idle = new EffectEmitter("Azir", "Azir_Base_P_Idle.troy", clicker, clicker, clicker,
                targetBoneName: "C_Buffbone_Glb_Chest_Loc", boneName: "Root", position: clicker.Position,
                orientation: clicker.Direction, team: clicker.Team);
            SpecialEffectService.SpawnFx([idle]);
            For(owner).ClickerFx.Add(idle);
            return clicker;
        }

        internal static void ClearClickers(State s)
        {
            foreach (var c in s.Clickers)
            {
                if (!c.Stats.IsDead)
                {
                    ApplyDamage(c, c, 99999, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true);
                }
            }
            s.Clickers.Clear();
            foreach (var fx in s.ClickerFx) fx.SetToRemove();
            s.ClickerFx.Clear();
        }

        internal static void ClearSunDiscFx(State s)
        {
            foreach (var fx in s.SunDiscFx) fx.SetToRemove();
            s.SunDiscFx.Clear();
            if (s.SunDiscGunner is { } g && !g.Stats.IsDead)
            {
                ApplyDamage(g, g, 99999, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true);
            }
            s.SunDiscGunner = null;
        }

        internal static bool InEnemyTurretRange(ObjAIBase owner, Vector2 pos, float margin = 0f)
        {
            foreach (var u in ApiFunctionManager.GetUnitsInRange(owner, 1800f, true))
            {
                if (u is BaseTurret t && t.Team != owner.Team && !t.Stats.IsDead
                    && Vector2.Distance(pos, t.Position) <= TurretDangerRange + margin)
                {
                    return true;
                }
            }
            return false;
        }

        internal static Vector2 EscapeDirection(ObjAIBase owner)
        {
            Champion? nearest = null;
            float bestD2 = 1200f * 1200f;
            foreach (var u in ApiFunctionManager.GetUnitsInRange(owner, 1200f, true))
            {
                if (u is Champion e && e.Team != owner.Team && !e.Stats.IsDead)
                {
                    float d2 = Vector2.DistanceSquared(owner.Position, e.Position);
                    if (d2 < bestD2) { bestD2 = d2; nearest = e; }
                }
            }
            Vector2 away = nearest is not null
                ? owner.Position - nearest.Position
                : (owner is Champion ch ? ch.GetSpawnPosition() - owner.Position : -Facing(owner));
            return away.LengthSquared() > 1f ? Vector2.Normalize(away) : Vector2.UnitX;
        }

        internal static Soldier? BestEscapeSoldier(ObjAIBase owner)
        {
            var s = For(owner);
            Champion? nearest = null;
            float threatD2 = 1100f * 1100f;
            foreach (var u in ApiFunctionManager.GetUnitsInRange(owner, 1100f, true))
            {
                if (u is Champion e && e.Team != owner.Team && !e.Stats.IsDead)
                {
                    float d2 = Vector2.DistanceSquared(owner.Position, e.Position);
                    if (d2 < threatD2) { threatD2 = d2; nearest = e; }
                }
            }
            if (nearest is null) return null;

            float myDist = Vector2.Distance(owner.Position, nearest.Position);
            Soldier? best = null;
            float bestScore = float.MinValue;
            foreach (var soldier in s.Soldiers)
            {
                if (soldier.Unit.Stats.IsDead) continue;
                float distToSoldier = Vector2.Distance(owner.Position, soldier.Pos);
                if (distToSoldier < 200f || distToSoldier > ERange) continue;
                if (InEnemyTurretRange(owner, soldier.Pos, 50f)) continue;
                float soldierThreatDist = Vector2.Distance(soldier.Pos, nearest.Position);
                if (soldierThreatDist < myDist + 150f) continue;
                if (soldierThreatDist > bestScore)
                {
                    bestScore = soldierThreatDist;
                    best = soldier;
                }
            }
            return best;
        }

        internal static void RaiseSunDisc(ObjAIBase owner, AttackableUnit clicker)
        {
            var s = For(owner);
            if (owner.Stats.IsDead || s.SunDisc is not null || Now < s.NextSunDiscTime) return;
            if (!s.Clickers.Any(c => c.NetId == clicker.NetId)) return;
            if (Vector2.Distance(owner.Position, clicker.Position) > SunDiscActivateRange + clicker.CollisionRadius) return;

            Vector2 pos = clicker.Position;
            ClearClickers(s);
            SpellBuffRemove(owner, nameof(Buffs.AzirPassiveAvailable), owner, 0);

            // Spawn AzirSunDisc purely as the stationary tower body (it never casts spells, so the client never turns/tilts it).
            var disc = AddMinion(owner, "AzirSunDisc", "AzirSunDisc", pos, owner.Team, owner.SkinID,
                true, true, false, true, "", true, 1, 800);
            float minutes = Now / 60f;
            float bonusAd = 18f * minutes + SunDiscAPRatio * AP(owner);
            if (bonusAd > 0)
            {
                disc.Stats.AttackDamage.IncFlatBonusPerm(bonusAd);
            }
            disc.IsImmovable = true;
            SetCanMove(disc, false);
            disc.UpdateMoveOrder(OrderType.Stop);
            FaceDirection(disc, V3(pos + new Vector2(-100f, -100f)));

            // Invisible untargetable TestCube parked at the same crater coordinates fires the turret missiles.
            var gunner = AddMinion(owner, "TestCube", "AzirSunDiscGunner", pos, owner.Team, 0,
                true, false, false, false, "", true, 1, 0);
            SetTargetable(gunner, false);
            SetInvulnerable(gunner, true);
            SetNoRender(gunner, true);
            SetCanMove(gunner, false);
            gunner.IsImmovable = true;
            gunner.Stats.AttackDamage.BaseValue = disc.Stats.AttackDamage.Total;
            SetSpell(gunner, 0, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, "AzirSunDiscBasicAttack");

            s.SunDisc = disc;
            s.SunDiscGunner = gunner;
            s.SunDiscAnchor = pos;
            s.SunDiscTarget = null;
            s.SunDiscAttackCooldown = 0.5f;

            AddBuff(owner, disc, new Buffs.AzirSunDiscGuard(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);

            Fx(owner, "Azir_Base_P_SunDisc_Cas.troy", at: pos, lifetime: 2f);
            Fx(owner, "Azir_Base_P_SunDisc_ChannelComplete.troy", disc, lifetime: 2f);
            s.SunDiscFx.Add(Fx(owner, "Azir_Base_P_SundDisc_Idle.troy", disc, lifetime: 25000f));
            s.SunDiscFx.Add(Fx(owner, "Azir_Base_P_SunDisc_Attach01.troy", disc, lifetime: 25000f));
            if (AzirFunctions.CreateSunDiscRangeRing(owner, disc, SunDiscLeashRange) is { } ring)
            {
                s.SunDiscFx.Add(ring);
            }
        }

        /// Picks the Sand Tower's next target within 750 range:
        /// keeps current target if still valid/in range; otherwise prefers lane minions (Cannon > Melee > Caster),
        /// then enemy champions (or Azir's focused champion).
        internal static AttackableUnit? PickSunDiscTarget(ObjAIBase owner, State s, Minion disc, float now)
        {
            if (s.SunDiscTarget is { } cur
                && ApiFunctionManager.IsValidEnemyTarget(owner, cur)
                && Vector2.Distance(disc.Position, cur.Position) <= SunDiscAttackRange + cur.CollisionRadius)
            {
                return cur;
            }

            AttackableUnit? bestMinion = null;
            float bestMinionMaxHp = -1f;
            float bestMinionDist = float.MaxValue;

            AttackableUnit? bestChamp = null;
            bool bestChampFocused = false;
            float bestChampDist = float.MaxValue;
            bool hasRecentFocus = now - s.LastAttackedTime <= 4f && s.LastAttackedTargetId != 0;

            foreach (var unit in GetUnitsInArea(owner, V3(disc.Position), SunDiscAttackRange + 100f, Enemies))
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(owner, unit)) continue;
                float dist = Vector2.Distance(disc.Position, unit.Position);
                if (dist > SunDiscAttackRange + unit.CollisionRadius) continue;

                if (unit is Champion)
                {
                    bool focused = hasRecentFocus && unit.NetId == s.LastAttackedTargetId;
                    if (bestChamp is null || (focused && !bestChampFocused)
                        || (focused == bestChampFocused && dist < bestChampDist))
                    {
                        bestChamp = unit;
                        bestChampFocused = focused;
                        bestChampDist = dist;
                    }
                }
                else
                {
                    float maxHp = unit.Stats.HealthPoints.Total;
                    if (bestMinion is null || maxHp > bestMinionMaxHp + 1f
                        || (System.Math.Abs(maxHp - bestMinionMaxHp) <= 1f && dist < bestMinionDist))
                    {
                        bestMinion = unit;
                        bestMinionMaxHp = maxHp;
                        bestMinionDist = dist;
                    }
                }
            }

            // If Azir is actively hitting an enemy champion in range, focus them; otherwise standard turret minion-first priority.
            if (bestChamp is not null && bestChampFocused) return bestChamp;
            return bestMinion ?? bestChamp;
        }

        // ---------------- Autonomous Servants ----------------

        internal static Soldier SpawnSoldier(ObjAIBase owner, Vector2 pos)
        {
            var s = For(owner);
            int maxActive = WMaxAmmo(owner);
            while (s.Soldiers.Count >= maxActive)
            {
                KillSoldier(owner, s.Soldiers[0]);
            }

            pos = SnapWalkable(pos, 15f);
            var unit = AddMinion(owner, "AzirSoldier", "AzirSoldier", pos, owner.Team, owner.SkinID,
                true, false, false, true, "", true, 1, 0, null, (SpellDataFlags)33554432);
            unit.UpdateMoveOrder(OrderType.Stop);
            FaceDirection(unit, V3(pos + Facing(owner) * 100));
            var effects = AzirFunctions.SoldierSpawnFX(owner, unit, ServantLeashRange);
            var link = AzirFunctions.CreateSoldierLink(owner, unit, warned: false);
            var soldier = new Soldier
            {
                Unit = unit,
                Effects = effects,
                LinkFx = link,
                LinkSpawnTime = Now,
                AttackCooldown = 0.25f,
            };
            s.Soldiers.Add(soldier);
            return soldier;
        }

        internal static bool NearEnemyTurret(ObjAIBase owner, Vector2 pos, float range) =>
            GetUnitsInArea(owner, V3(pos), range, EnemyTurrets).Any(u => u is BaseTurret && !u.Stats.IsDead);

        internal static void KillSoldier(ObjAIBase owner, Soldier soldier)
        {
            For(owner).Soldiers.Remove(soldier);
            foreach (var fx in soldier.Effects) fx.SetToRemove();
            foreach (var fx in soldier.LinkFx) fx.SetToRemove();
            soldier.LinkFx = [];
            soldier.TurretWarnFx?.SetToRemove();
            soldier.TurretWarnFx = null;
            if (soldier.Unit.Stats.IsDead) return;
            AzirFunctions.SoldierDeathFX(owner, soldier.Unit);
            ApplyDamage(soldier.Unit, soldier.Unit, 99999, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true);
        }

        internal static float StrikeDamage(ObjAIBase owner)
        {
            int level = System.Math.Clamp(GetLevel(owner), 1, 18);
            return SoldierDamage[level - 1] + SoldierAPRatio * AP(owner);
        }

        /// Smart target priority for an autonomous Servant:
        /// 1. Lethal last-hit on lane minions (Cannon/Super > Melee > Caster > lowest HP)
        /// 2. Enemy champions (Azir's recent target > lowest HP% > closest)
        /// 3. Waveclear / neutral monsters (Azir's recent target > lowest HP > closest)
        internal static AttackableUnit? PickServantTarget(ObjAIBase owner, State s, Soldier soldier, float now)
        {
            float rawDmg = StrikeDamage(owner);
            bool hasRecentFocus = now - s.LastAttackedTime <= 4f && s.LastAttackedTargetId != 0;

            AttackableUnit? bestLastHit = null;
            float bestLastHitMaxHp = -1f;
            float bestLastHitHp = float.MaxValue;

            AttackableUnit? bestChamp = null;
            bool bestChampFocused = false;
            float bestChampHpPct = float.MaxValue;
            float bestChampDist = float.MaxValue;

            AttackableUnit? bestOther = null;
            bool bestOtherFocused = false;
            float bestOtherHp = float.MaxValue;
            float bestOtherDist = float.MaxValue;

            foreach (var unit in GetUnitsInArea(owner, V3(soldier.Pos), StabRange + 100f, Enemies))
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(owner, unit)) continue;
                float dist = Vector2.Distance(soldier.Pos, unit.Position);
                if (dist > StabRange + unit.CollisionRadius) continue;

                float curHp = unit.Stats.CurrentHealth;
                float maxHp = System.Math.Max(1f, unit.Stats.HealthPoints.Total);

                // Tier 1: Lethal last-hit lane minion
                if (unit is Minion && unit.Team != TeamId.TEAM_NEUTRAL)
                {
                    float predicted = rawDmg * MagicMitigation(unit.Stats.MagicResist.Total);
                    if (curHp <= predicted * 1.02f)
                    {
                        if (maxHp > bestLastHitMaxHp || (System.Math.Abs(maxHp - bestLastHitMaxHp) < 1f && curHp < bestLastHitHp))
                        {
                            bestLastHit = unit;
                            bestLastHitMaxHp = maxHp;
                            bestLastHitHp = curHp;
                        }
                        continue;
                    }
                }

                bool focused = hasRecentFocus && unit.NetId == s.LastAttackedTargetId;

                // Tier 2: Enemy champion
                if (unit is Champion)
                {
                    float hpPct = curHp / maxHp;
                    bool better = bestChamp is null
                        || (focused && !bestChampFocused)
                        || (focused == bestChampFocused && (hpPct < bestChampHpPct - 0.01f
                            || (System.Math.Abs(hpPct - bestChampHpPct) <= 0.01f && dist < bestChampDist)));
                    if (better)
                    {
                        bestChamp = unit;
                        bestChampFocused = focused;
                        bestChampHpPct = hpPct;
                        bestChampDist = dist;
                    }
                    continue;
                }

                // Tier 3: Minions & neutral monsters
                bool betterOther = bestOther is null
                    || (focused && !bestOtherFocused)
                    || (focused == bestOtherFocused && (curHp < bestOtherHp - 1f
                        || (System.Math.Abs(curHp - bestOtherHp) <= 1f && dist < bestOtherDist)));
                if (betterOther)
                {
                    bestOther = unit;
                    bestOtherFocused = focused;
                    bestOtherHp = curHp;
                    bestOtherDist = dist;
                }
            }

            return bestLastHit ?? bestChamp ?? bestOther;
        }

        internal static void ExecuteSoldierStab(ObjAIBase owner, State s, Soldier soldier, AttackableUnit target, float now)
        {
            float damage = StrikeDamage(owner);
            Vector2 from = soldier.Pos;
            Vector2 dir = Direction(from, target.Position, Facing(soldier.Unit));
            Vector2 to = from + dir * (StabRange + 75f);
            Vector2 mid = (from + to) / 2f;
            int soundIdx = (s.StabSoundIndex++ % 3) + 1;
            Fx(owner, $"Azir_Base_Soldier_Cast{soundIdx}_Sound.troy.troy", soldier.Unit, lifetime: 0.8f);
            Fx(owner, "Azir_base_W_Weapon_trail_tar.troy", at: from + dir * 165f, lifetime: 0.35f);

            foreach (var unit in GetUnitsInArea(owner, V3(mid), Vector2.Distance(from, to) / 2f + 100f, Enemies).ToList())
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(owner, unit)) continue;
                if (DistToSegment(unit.Position, from, to) > StabHalfWidth + unit.CollisionRadius) continue;

                int hitIndex = 0;
                if (s.RecentStabHits.TryGetValue(unit.NetId, out var prev) && now - prev.Time <= OverlapWindow)
                {
                    hitIndex = prev.Count;
                }
                s.RecentStabHits[unit.NetId] = (now, hitIndex + 1);
                float pct = hitIndex == 0 ? 1f : ExtraSoldierPercent;

                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    pct, 0, 0, false, true, owner);
                Fx(owner, "Azir_base_W_SoldierBA1_Tar.troy", unit);
                Fx(owner, unit is Champion ? "Azir_base_Q_Tar01.troy" : "Azir_base_Q_Tar02.troy", unit, lifetime: 0.6f);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptAzir : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [1, 0, 3]; // W (summon) -> Q (aggressive reposition) -> R (wall); E reserved for escape
        public override int[]? BotSkillOrder => [1, 0, 2];   // Unlock W at lvl 1, max W -> Q -> E
        public override float BotManaReserve => 0.22f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        public override Vector2? BotDesiredStep(AttackableUnit? target)
        {
            var s = Azir.Kit.For(owner);
            float now = Azir.Kit.Now;
            float hpPct = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;

            // Step into Sun Disc activation range (625u) when a turret ruin is right nearby and Azir is healthy.
            if (hpPct >= 0.50f && s.SunDisc is null && now >= s.NextSunDiscTime && s.Clickers.Count > 0)
            {
                var clicker = s.Clickers
                    .Where(c => !c.Stats.IsDead)
                    .OrderBy(c => Vector2.DistanceSquared(owner.Position, c.Position))
                    .FirstOrDefault();
                if (clicker is not null)
                {
                    float d = Vector2.Distance(owner.Position, clicker.Position);
                    if (d > Azir.Kit.SunDiscActivateRange - 40f && d <= 750f
                        && !Azir.Kit.InEnemyTurretRange(owner, clicker.Position, 50f))
                    {
                        return clicker.Position;
                    }
                }
            }

            // Stay inside the 850u warning leash of active Sand Servants while fighting so they don't despawn at 950u.
            if (target is not null && !target.Stats.IsDead)
            {
                var nearestSoldier = s.Soldiers
                    .Where(x => !x.Unit.Stats.IsDead)
                    .OrderBy(x => Vector2.DistanceSquared(owner.Position, x.Pos))
                    .FirstOrDefault();
                if (nearestSoldier is not null)
                {
                    float d = Vector2.Distance(owner.Position, nearestSoldier.Pos);
                    if (d > Azir.Kit.ServantWarnRange - 60f && d <= Azir.Kit.ServantLeashRange)
                    {
                        Vector2 pull = Vector2.Lerp(owner.Position, nearestSoldier.Pos, 0.35f);
                        if (!Azir.Kit.InEnemyTurretRange(owner, pull, 50f))
                        {
                            return pull;
                        }
                    }
                }
            }

            // Stay near an active Sun Disc when pressured by an enemy champion.
            if (s.SunDisc is { Stats.IsDead: false } disc)
            {
                float dDisc = Vector2.Distance(owner.Position, disc.Position);
                if (dDisc > 450f && dDisc <= Azir.Kit.SunDiscLeashRange)
                {
                    foreach (var u in ApiFunctionManager.GetUnitsInRange(owner, 700f, true))
                    {
                        if (u is Champion e && e.Team != owner.Team && !e.Stats.IsDead)
                        {
                            Vector2 towardDisc = Vector2.Lerp(owner.Position, disc.Position, 0.5f);
                            if (!Azir.Kit.InEnemyTurretRange(owner, towardDisc, 50f))
                            {
                                return towardDisc;
                            }
                            break;
                        }
                    }
                }
            }

            return null;
        }

        public override void OnActivate()
        {
            var s = Azir.Kit.For(owner);
            s.LastUpdate = Azir.Kit.Now;

            AddBuff(owner, owner, new Buffs.AzirPassive(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.AzirPassiveAvailable(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            DiscoverTurrets(s);
        }

        private void DiscoverTurrets(Azir.State s)
        {
            TeamId[] teams = [TeamId.TEAM_ORDER, TeamId.TEAM_CHAOS];
            Lane[] lanes = [Lane.LANE_L, Lane.LANE_C, Lane.LANE_R];
            foreach (var team in teams)
            {
                foreach (var lane in lanes)
                {
                    for (int idx = 1; idx <= 5; idx++)
                    {
                        var turret = LaneTurret.GetTurret(team, lane, idx);
                        if (turret is null || !Azir.Kit.IsValidSunDiscRuin(owner, turret)) continue;
                        if (!s.TrackedTurretIds.Add(turret.NetId)) continue;
                        s.TrackedTurrets.Add(turret);
                        Vector2 ruinPos = turret.Position;
                        if (turret.Stats.IsDead || turret.Stats.CurrentHealth <= 0f)
                        {
                            if (!s.Ruins.Any(r => Vector2.Distance(r, ruinPos) < 50f))
                                s.Ruins.Add(ruinPos);
                        }
                        else
                        {
                            ApiEventManager.OnDeath.AddListener(this, turret, _ =>
                            {
                                if (!s.Ruins.Any(r => Vector2.Distance(r, ruinPos) < 50f))
                                    s.Ruins.Add(ruinPos);
                            }, true);
                        }
                    }
                }
            }
        }

        public override void OnLevelUpSpell(int slot)
        {
        }

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie)
        {
            var s = Azir.Kit.For(owner);
            foreach (var soldier in s.Soldiers.ToList()) Azir.Kit.KillSoldier(owner, soldier);
            s.Dashing = false;
        }

        public override void OnUpdateActions()
        {
            var s = Azir.Kit.For(owner);
            float now = Azir.Kit.Now;
            float dt = System.Math.Clamp(now - s.LastUpdate, 0, 0.5f);
            s.LastUpdate = now;

            UpdateSoldiers(s, now, dt);
            UpdateDash(s, now);
            UpdateWall(s, now, dt);
            UpdateSunDisc(s, now, dt);
            if (owner is Champion { IsBot: true } && !owner.Stats.IsDead && s.SunDisc is null && now >= s.NextSunDiscTime && s.Clickers.Count > 0)
            {
                var clicker = s.Clickers.FirstOrDefault(c => !c.Stats.IsDead
                    && Vector2.Distance(owner.Position, c.Position) <= Azir.Kit.SunDiscActivateRange + c.CollisionRadius);
                if (clicker is not null)
                {
                    Azir.Kit.RaiseSunDisc(owner, clicker);
                }
            }
            UpdateTooltips();
        }

        private void UpdateTooltips()
        {
            int level = System.Math.Clamp(GetLevel(owner), 1, 18);
            int wRank = System.Math.Clamp(GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            int nextWRank = System.Math.Min(5, wRank + 1);
            SetSpellToolTipVar(Azir.Kit.WRechargeSeconds(owner, wRank), 1, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            SetSpellToolTipVar(Azir.Kit.SoldierDamage[level - 1], 2, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            SetSpellToolTipVar(Azir.Kit.WRechargeSeconds(owner, nextWRank), 3, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
            SetSpellToolTipVar(Azir.Kit.WTurretBaseDamage + Azir.Kit.WTurretDamagePerLevel * level, 4, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);

            float baseHealth = owner.CharData.BaseHp + owner.Stats.HealthPerLevel * (level - 1);
            float bonusHealth = System.Math.Max(0f, owner.Stats.HealthPoints.Total - baseHealth);
            SetSpellToolTipVar(0.15f * bonusHealth, 1, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner);
        }

        private void UpdateSunDisc(Azir.State s, float now, float dt)
        {
            // Map 11 spawns LaneTurrets after Champion.OnActivate(), so discover them lazily and poll dead state.
            if (now >= s.NextTurretScanTime && s.TrackedTurrets.Count < 16)
            {
                s.NextTurretScanTime = now + 2f;
                DiscoverTurrets(s);
            }
            foreach (var turret in s.TrackedTurrets)
            {
                if ((turret.Stats.IsDead || turret.Stats.CurrentHealth <= 0f)
                    && !s.Ruins.Any(r => Vector2.Distance(r, turret.Position) < 50f))
                {
                    s.Ruins.Add(turret.Position);
                }
            }

            // No timer decay: the Sand Tower only decays while Azir is far away (> 1250u) or dead.
            // Cooldown (60s) starts ONLY when the Sand Tower is destroyed or melts.
            if (s.SunDisc is { } disc)
            {
                if (disc.Stats.IsDead)
                {
                    Azir.Kit.ClearSunDiscFx(s);
                    s.SunDiscTarget = null;
                    Azir.Kit.Fx(owner, "Azir_Base_P_Sundisc_Death.troy", at: disc.Position, lifetime: 2f);
                    s.SunDisc = null;
                    s.NextSunDiscTime = now + Azir.Kit.SunDiscCooldown;
                    AddBuff(owner, owner, new Buffs.AzirPassiveCooldown(), 1, 1, Azir.Kit.SunDiscCooldown,
                        BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                }
                else
                {
                    // Keep the Sand Tower locked dead-center on the turret crater.
                    if (Vector2.DistanceSquared(disc.Position, s.SunDiscAnchor) > 1f)
                    {
                        disc.SetPosition(s.SunDiscAnchor, false);
                    }

                    bool guarded = !owner.Stats.IsDead
                        && Vector2.Distance(owner.Position, disc.Position) <= Azir.Kit.SunDiscLeashRange;

                    if (guarded)
                    {
                        if (GetBuffCountFromAll(disc, nameof(Buffs.AzirSunDiscGuard)) == 0)
                        {
                            AddBuff(owner, disc, new Buffs.AzirSunDiscGuard(), 1, 1, 25000,
                                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
                        }
                    }
                    else
                    {
                        if (GetBuffCountFromAll(disc, nameof(Buffs.AzirSunDiscGuard)) > 0)
                        {
                            SpellBuffRemove(disc, nameof(Buffs.AzirSunDiscGuard), owner, 0);
                        }

                        float decayPerSec = disc.Stats.HealthPoints.Total / Azir.Kit.SunDiscUnattendedLife;
                        float decay = decayPerSec * dt;
                        if (disc.Stats.CurrentHealth <= decay)
                        {
                            Azir.Kit.ClearSunDiscFx(s);
                            s.SunDiscTarget = null;
                            Azir.Kit.Fx(owner, "Azir_Base_P_Sundisc_Death.troy", at: disc.Position, lifetime: 2f);
                            ApplyDamage(disc, disc, 99999, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true);
                            s.SunDisc = null;
                            s.NextSunDiscTime = now + Azir.Kit.SunDiscCooldown;
                            AddBuff(owner, owner, new Buffs.AzirPassiveCooldown(), 1, 1, Azir.Kit.SunDiscCooldown,
                                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                            goto ClickerSection;
                        }
                        else
                        {
                            IncHealth(disc, -decay, disc);
                        }
                    }

                    // C#-driven turret targeting & missile firing via invisible TestCube gunner so AzirSunDisc never tilts.
                    s.SunDiscAttackCooldown -= dt;
                    if (s.SunDiscAttackCooldown <= 0f)
                    {
                        var target = Azir.Kit.PickSunDiscTarget(owner, s, disc, now);
                        s.SunDiscTarget = target;
                        if (target is not null && s.SunDiscGunner is { } gunner && !gunner.Stats.IsDead)
                        {
                            s.SunDiscAttackCooldown = Azir.Kit.SunDiscAttackPeriod;
                            gunner.SetPosition(s.SunDiscAnchor, false);
                            gunner.Stats.AttackDamage.BaseValue = disc.Stats.AttackDamage.Total;
                            gunner.Spells[(int)SpellSlotType.ExtraSlots].TryCast(
                                target, target.Position3D, target.Position3D, 1, true, true);
                        }
                        else
                        {
                            s.SunDiscAttackCooldown = 0.20f;
                        }
                    }
                }
            }

            ClickerSection:

            // Ready ONLY when no Sand Tower is active AND post-destruction cooldown has expired.
            bool ready = s.SunDisc is null && now >= s.NextSunDiscTime;
            if (ready && GetBuffCountFromAll(owner, nameof(Buffs.AzirPassiveAvailable)) == 0)
            {
                AddBuff(owner, owner, new Buffs.AzirPassiveAvailable(), 1, 1, 25000,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }

            if (!ready || owner.Stats.IsDead)
            {
                if (s.Clickers.Count > 0) Azir.Kit.ClearClickers(s);
                return;
            }

            s.Clickers.RemoveAll(c => c.Stats.IsDead);
            foreach (var ruinPos in s.Ruins)
            {
                if (s.SunDisc is not null && Vector2.Distance(s.SunDisc.Position, ruinPos) < 100f) continue;
                if (s.Clickers.Any(c => Vector2.Distance(c.Position, ruinPos) < 50f)) continue;
                s.Clickers.Add(Azir.Kit.SpawnClicker(owner, ruinPos));
            }
        }

        private void UpdateSoldiers(Azir.State s, float now, float dt)
        {
            foreach (var soldier in s.Soldiers.ToList())
            {
                if (soldier.Unit.Stats.IsDead || owner.Stats.IsDead)
                {
                    Azir.Kit.KillSoldier(owner, soldier);
                    continue;
                }

                // Distance leash check (outside enemy turret range, Servants have no expiration timer).
                float distToOwner = Vector2.Distance(owner.Position, soldier.Pos);
                if (distToOwner > Azir.Kit.ServantLeashRange)
                {
                    Azir.Kit.KillSoldier(owner, soldier);
                    continue;
                }

                // Enemy turret danger timer: Servants inside enemy turret range (<= 775u) crumble after 2.5s.
                // Pulling them back out with Q clears the warning and resets the timer.
                bool inTurret = Azir.Kit.NearEnemyTurret(owner, soldier.Pos, Azir.Kit.TurretDangerRange);
                if (inTurret)
                {
                    if (!soldier.InEnemyTurret)
                    {
                        soldier.InEnemyTurret = true;
                        soldier.TurretWarnFx = Azir.Kit.Fx(owner, "Azir_Base_W_Tower_Warning.troy",
                            soldier.Unit, lifetime: soldier.TurretRemaining + 0.5f);
                    }
                    soldier.TurretRemaining -= dt;
                    if (soldier.TurretRemaining <= 0f)
                    {
                        Azir.Kit.KillSoldier(owner, soldier);
                        continue;
                    }
                }
                else if (soldier.InEnemyTurret)
                {
                    soldier.InEnemyTurret = false;
                    soldier.TurretRemaining = Azir.Kit.TurretDangerDuration;
                    soldier.TurretWarnFx?.SetToRemove();
                    soldier.TurretWarnFx = null;
                }

                // Q march: damage and slow everything the soldier walks through.
                if (soldier.Marching)
                {
                    soldier.WindupRemaining = 0f;
                    soldier.PendingTarget = null;
                    foreach (var unit in GetUnitsInArea(owner, Azir.Kit.V3(soldier.Pos), Azir.Kit.QHitRadius + 65f, Azir.Kit.Enemies).ToList())
                    {
                        if (!ApiFunctionManager.IsValidEnemyTarget(owner, unit)) continue;
                        if (Vector2.Distance(unit.Position, soldier.Pos) > Azir.Kit.QHitRadius + unit.CollisionRadius) continue;
                        if (!soldier.QHits.Add(unit.NetId)) continue;
                        if (s.QDamaged.Add(unit.NetId))
                        {
                            ApplyDamage(owner, unit, s.QDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                                1, 0, 0, false, true, owner);
                            Azir.Kit.Fx(owner, "Azir_base_Q_Tar.troy", unit);
                        }
                        s.QSlowStacks.TryGetValue(unit.NetId, out int stacks);
                        s.QSlowStacks[unit.NetId] = ++stacks;
                        if (!unit.Stats.IsDead)
                        {
                            float slow = System.Math.Min(0.99f, Azir.Kit.QSlowPerStack * stacks);
                            AddBuff(owner, unit, new Buffs.AzirQSlow(slow), 1, 1, Azir.Kit.QSlowDuration,
                                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                        }
                    }
                    if (soldier.Unit.MovementParameters == null)
                    {
                        soldier.Marching = false;
                        AzirFunctions.SoldierMoveEnd(soldier.Unit);
                        // Ready to stab immediately upon reaching Q destination.
                        soldier.AttackCooldown = System.Math.Min(soldier.AttackCooldown, 0.15f);
                    }
                    continue;
                }

                // Boundary warning pose between 1150u and 1250u before vanishing, plus tether refresh (< 80s life).
                bool warned = distToOwner > Azir.Kit.ServantWarnRange;
                if (warned != soldier.Warned)
                {
                    soldier.Warned = warned;
                    soldier.WindupRemaining = 0f;
                    soldier.PendingTarget = null;
                    soldier.Unit.PlayAnimation(warned ? "Inactive" : "Reactivate", 1f, flags: AnimationFlags.Override);
                    foreach (var fx in soldier.LinkFx) fx.SetToRemove();
                    soldier.LinkFx = AzirFunctions.CreateSoldierLink(owner, soldier.Unit, warned);
                    soldier.LinkSpawnTime = now;
                }
                else if (now - soldier.LinkSpawnTime >= 65f)
                {
                    foreach (var fx in soldier.LinkFx) fx.SetToRemove();
                    soldier.LinkFx = AzirFunctions.CreateSoldierLink(owner, soldier.Unit, soldier.Warned);
                    soldier.LinkSpawnTime = now;
                }
                if (warned) continue;

                // Autonomous stab wind-up completion.
                if (soldier.PendingTarget is { } pending)
                {
                    soldier.WindupRemaining -= dt;
                    if (soldier.WindupRemaining <= 0f)
                    {
                        soldier.PendingTarget = null;
                        if (ApiFunctionManager.IsValidEnemyTarget(owner, pending)
                            && Vector2.Distance(soldier.Pos, pending.Position) <= Azir.Kit.StabRange + pending.CollisionRadius + 40f)
                        {
                            Azir.Kit.ExecuteSoldierStab(owner, s, soldier, pending, now);
                            float attackPeriod = System.Math.Clamp(1f / Azir.Kit.AttackSpeed(owner), 0.35f, 1.50f);
                            soldier.AttackCooldown = System.Math.Max(0.15f, attackPeriod - Azir.Kit.StabWindup);
                        }
                        else
                        {
                            soldier.AttackCooldown = 0.10f;
                        }
                    }
                    continue;
                }

                // Cooldown tick and smart target acquisition.
                if (soldier.AttackCooldown > 0f)
                {
                    soldier.AttackCooldown -= dt;
                    continue;
                }

                var target = Azir.Kit.PickServantTarget(owner, s, soldier, now);
                if (target is not null)
                {
                    FaceDirection(soldier.Unit, Azir.Kit.V3(target.Position));
                    soldier.Unit.PlayAnimation("Attack1", 1f, flags: AnimationFlags.Override);
                    soldier.PendingTarget = target;
                    soldier.WindupRemaining = Azir.Kit.StabWindup;
                }
            }
        }

        // E: knock up everything on the way; stop and shield on the first enemy champion.
        private void UpdateDash(Azir.State s, float now)
        {
            if (!s.Dashing) return;
            bool stop = false;
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, Azir.Kit.EHitRadius + 65f, Azir.Kit.Enemies).ToList())
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(owner, unit)) continue;
                if (Vector2.Distance(unit.Position, owner.Position) > Azir.Kit.EHitRadius + unit.CollisionRadius) continue;
                if (!s.EHits.Add(unit.NetId)) continue;
                ApplyDamage(owner, unit, s.EDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, true, owner);
                Azir.Kit.Fx(owner, "Azir_base_E_hit.troy", unit);
                if (!unit.Stats.IsDead)
                {
                    AddBuff(owner, unit, new Buffs.AzirEKnockup(), 1, 1, Azir.Kit.EKnockup,
                        BuffAddType.REPLACE_EXISTING, BuffType.KNOCKUP, 0, true, false, false);
                }
                if (unit is Champion) stop = true;
            }

            if (stop)
            {
                CancelDash(owner);
                AddBuff(owner, owner, new Buffs.AzirEShield(s.EShield), 1, 1, Azir.Kit.EShieldDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            if (stop || owner.MovementParameters == null || now > s.DashTimeout)
            {
                s.Dashing = false;
                owner.StopAnimation("Spell3_Dash", false, true, true);
                owner.PlayAnimation("Spell3_Dash_Exit", 1f, flags: AnimationFlags.Override);
            }
        }

        // R: per-soldier terrain-safe wall collision, cliff-safe knockback, and ally haste.
        private void UpdateWall(Azir.State s, float now, float dt)
        {
            var wall = s.Wall;
            if (wall is null) return;

            bool wasCharging = wall.Charging;
            wall.Elapsed += dt;

            var liveUnits = wall.Units.Where(u => !u.Stats.IsDead).ToList();
            if (liveUnits.Count > 0)
            {
                // Compute bounding center of actual soldier positions.
                Vector2 avg = Vector2.Zero;
                foreach (var u in liveUnits) avg += u.Position;
                avg /= liveUnits.Count;

                float searchRadius = wall.HalfWidth + Azir.Kit.WallTravel + 250f;

                foreach (var unit in GetUnitsInArea(owner, Azir.Kit.V3(avg), searchRadius, Azir.Kit.Enemies).ToList())
                {
                    if (!ApiFunctionManager.IsValidEnemyTarget(owner, unit)) continue;
                    float r = unit.CollisionRadius;
                    if (!IsTouchingPhalanx(unit.Position, r, liveUnits, out Vector2 nearestPoint)) continue;

                    if (wasCharging)
                    {
                        if (wall.Hit.Add(unit.NetId))
                        {
                            ApplyDamage(owner, unit, wall.Damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                                1, 0, 0, false, true, owner);
                            Azir.Kit.Fx(owner, "Azirbase_R_Tar.troy", unit);
                        }
                        if (!unit.Stats.IsDead && unit.IsDisplaceable
                            && !(unit.MovementParameters != null && HasBuff(unit, "AzirRBump")))
                        {
                            float remaining = System.Math.Max(0f, wall.Travel - Azir.Kit.WallSpeed * wall.Elapsed);
                            Vector2 desired = unit.Position + wall.Dir * (remaining + Azir.Kit.WallHalfThickness + r + 35f);
                            Vector2 safe = Azir.Kit.ResolveRayWalkableDest(unit.Position, desired, unit.PathfindingRadius + 2f);
                            Push(unit, safe, wall, now);
                        }
                    }
                    else
                    {
                        if (!unit.IsDisplaceable) continue;
                        if (wall.LastPushTime.TryGetValue(unit.NetId, out float lastPush)
                            && now - lastPush < Azir.Kit.WallStandPushCooldown)
                        {
                            continue;
                        }
                        if (unit.MovementParameters != null && HasBuff(unit, "AzirRBump")) continue;

                        float along = Vector2.Dot(unit.Position - nearestPoint, wall.Dir);
                        float side = along >= 0f ? 1f : -1f;
                        Vector2 desired = nearestPoint + wall.Dir * (side * (Azir.Kit.WallHalfThickness + r + 30f));
                        Vector2 safe = Azir.Kit.ResolveRayWalkableDest(unit.Position, desired, unit.PathfindingRadius + 2f);
                        Push(unit, safe, wall, now);
                    }
                }

                if (!wall.Charging)
                {
                    foreach (var ally in GetUnitsInArea(owner, Azir.Kit.V3(avg), searchRadius, Azir.Kit.AllyHeroes).ToList())
                    {
                        if (ally.Stats.IsDead) continue;
                        if (!IsTouchingPhalanx(ally.Position, ally.CollisionRadius, liveUnits, out _)) continue;
                        AddBuff(owner, ally, new Buffs.AzirRHaste(), 1, 1, 1f, BuffAddType.REPLACE_EXISTING,
                            BuffType.HASTE, 0, true, false, false);
                    }
                    if (wasCharging)
                    {
                        foreach (var u in liveUnits)
                        {
                            u.StopAnimation("Run", false, true);
                            u.PlayAnimation("Idle1", 1f);
                        }
                    }
                }
            }

            if (wall.Elapsed >= wall.ChargeDuration + wall.StandTime)
            {
                foreach (var fx in wall.Capes) fx?.SetToRemove();
                foreach (var u in wall.Units)
                {
                    if (u.Stats.IsDead) continue;
                    Azir.Kit.Fx(owner, "Azir_Base_R_Soldier_Dissipate.troy", at: u.Position, lifetime: 1.5f);
                    ApplyDamage(u, u, 99999, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true);
                }
                s.Wall = null;
            }
        }

        private static bool IsTouchingPhalanx(Vector2 pos, float unitRadius, List<Minion> soldiers, out Vector2 nearest)
        {
            float threshold = Azir.Kit.WallHalfThickness + unitRadius;
            float bestDist = float.MaxValue;
            nearest = soldiers[0].Position;

            for (int i = 0; i < soldiers.Count; i++)
            {
                Vector2 a = soldiers[i].Position;
                float d = Vector2.Distance(pos, a);
                if (d < bestDist)
                {
                    bestDist = d;
                    nearest = a;
                }
                if (i + 1 < soldiers.Count)
                {
                    Vector2 b = soldiers[i + 1].Position;
                    if (Vector2.Distance(a, b) <= Azir.Kit.WallSpacing * 1.8f)
                    {
                        float sd = Azir.Kit.DistToSegment(pos, a, b);
                        if (sd < bestDist)
                        {
                            bestDist = sd;
                            Vector2 ab = b - a;
                            float len2 = ab.LengthSquared();
                            float t = len2 <= 0 ? 0 : System.Math.Clamp(Vector2.Dot(pos - a, ab) / len2, 0, 1);
                            nearest = a + ab * t;
                        }
                    }
                }
            }
            return bestDist <= threshold;
        }

        private void Push(AttackableUnit unit, Vector2 dest, Azir.Wall wall, float now)
        {
            wall.LastPushTime[unit.NetId] = now;
            float dist = Vector2.Distance(unit.Position, dest);
            if (dist < 15f)
            {
                // Pinned against terrain: apply a brief knockback hold without vibrating into the wall.
                AddBuff(owner, unit, new Buffs.AzirRBump(), 1, 1, 0.25f,
                    BuffAddType.REPLACE_EXISTING, BuffType.KNOCKBACK, 0, true, false, false);
                return;
            }
            AddBuff(owner, unit, new Buffs.AzirRBump(), 1, 1, dist / Azir.Kit.WallSpeed + 0.08f,
                BuffAddType.REPLACE_EXISTING, BuffType.KNOCKBACK, 0, true, false, false);
            Move(unit, Azir.Kit.V3(dest), Azir.Kit.WallSpeed, 0, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, dist, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
        }
    }
}
