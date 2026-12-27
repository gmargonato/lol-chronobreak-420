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

// Azir, patch 4.20 ("Emperor of the Sands" kit).
// Numbers come from Riot's 4.20 spell data and tooltips unless marked "tunable".
namespace Azir
{
    internal sealed class Soldier
    {
        internal Minion Unit = null!;
        internal float Remaining;                          // seconds of life left
        internal EffectEmitter[] Effects = [];
        internal bool Active = true;                       // false while Azir is too far away
        internal bool Marching;                            // moving because of Q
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
        internal float Progress => System.Math.Min(Travel, Kit.WallSpeed * Elapsed);
        internal bool Charging => Progress < Travel;
        internal Vector2 Center => Start + Dir * Progress;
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
        internal bool AttackOverridden;
        internal EffectEmitter? Beam;                      // basic attack laser of an attack still winding up
        internal Spell? BeamSpell;
        internal float LastUpdate;

        // Passive: Disc of the Sun
        internal readonly List<Vector2> Ruins = new();
        internal readonly List<Minion> Clickers = new();
        internal readonly List<EffectEmitter> ClickerFx = new();
        internal Minion? SunDisc;
        internal float SunDiscElapsed;
        internal float NextSunDiscTime;
    }

    internal static class Kit
    {
        // Passive: Shurima's Legacy
        internal const float WillOfEmperorASPerCDR = 1.25f; // tooltip: 1.25% AS per 1% CDR
        internal const float SunDiscCooldown = 60f;         // 180 s in 4.20; no ability may exceed 60 s
        internal const float SunDiscDuration = 60f;         // tooltip: disintegrates over 1 minute
        internal const float SunDiscActivateRange = 625f;   // AzirTowerClickChannel CastRange
        internal const float SunDiscBaseHP = 1300f;         // AzirSunDisc.ini BaseHP
        internal const float SunDiscAPRatio = 0.15f;        // Patch 4.20 Sun Disc AP scaling

        // W / soldiers
        private static readonly int[] WMaxCharges = { 2, 2, 3, 3, 4 };
        internal static readonly float[] WAmmoRecharge = { 12f, 11f, 10f, 9f, 8f }; // AzirW.ini AmmoRechargeTime1..5
        internal const float SoldierDuration = 9f;          // W effect1
        internal const float SummonRange = 450f;            // W CastRangeDisplayOverride
        internal const float StabRange = 325f;              // tunable: soldier attack reach (from the soldier)
        internal const float StabHalfWidth = 50f;           // tunable: half width of the soldier's stab line
        internal const float CommandRange = 950f;           // tunable: soldiers farther than this from Azir go inactive
        internal const float TurretDangerRange = 850f;      // tunable: soldiers this close to an enemy turret expire twice as fast
        internal const float TurretSummonRadius = 300f;     // tunable: W cast this close to an enemy turret hits the turret
        // Patch 4.20 soldier attack damage by Azir level (1-18)
        internal static readonly float[] SoldierDamage =
            { 50, 55, 60, 65, 70, 75, 80, 85, 90, 100, 110, 120, 130, 140, 150, 160, 170, 180 };
        internal const float SoldierAPRatio = 0.6f;         // AzirW.ini Coefficient
        internal const float ExtraSoldierPercent = 0.25f;   // tooltip: each soldier after the first deals 25%
        // Patch 4.20 W cast-on-turret damage: 90 + 15*level + 0.6 AP (AzirW.ini Coefficient2=0.6)
        internal const float WTurretBaseDamage = 90f;
        internal const float WTurretDamagePerLevel = 15f;
        internal const float WTurretAPRatio = 0.6f;

        // Q
        internal const float QRange = 800f;                 // AzirQ.ini CastRange
        internal const float QSoldierSpeed = 1000f;         // AzirSoldierMissile MissileSpeed
        internal const float QHitRadius = 80f;              // tunable (AzirSoldierMissile LineWidth 70)
        internal const float QSpacing = 100f;               // tunable: gap between soldiers arriving together
        internal const float QSlowPerStack = 0.25f;         // AzirQ.ini Effect2 (-0.25)
        internal const float QSlowDuration = 1f;            // tooltip: 1 second

        // E
        internal const float ERange = 1100f;                // AzirE.ini CastRange
        internal const float EDashSpeed = 1700f;            // tunable
        internal const float EHitRadius = 100f;             // tunable
        internal const float EKnockup = 0.5f;               // AzirE.ini Effect1
        internal const float EShieldDuration = 4f;          // AzirE.ini Effect6

        // R
        internal const float WallSpeed = 1400f;             // tunable
        internal const float WallBehind = 250f;             // tunable: soldiers appear this far behind Azir
        internal const float WallTravel = 600f;             // tunable: how far the wall charges
        internal const float WallSpacing = 135f;            // matches AzirR.ini Length1/2/3 = 580/690/800
        internal const float WallHalfThickness = 70f;       // AzirR.ini Thickness=140
        internal const float WallHaste = 0.20f;             // AzirR.ini Effect5 (20%)

        internal const SpellDataFlags Enemies = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral
            | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
        internal const SpellDataFlags EnemyTurrets = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets;
        internal const SpellDataFlags AllyHeroes = SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes;

        private static readonly Dictionary<uint, State> States = new();

        static Kit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                lock (States)
                {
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

        internal static int WCharges(AttackableUnit unit) => GetBuffCountFromAll(unit, nameof(Buffs.AzirW));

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

        internal static bool IsLiveEnemy(ObjAIBase owner, AttackableUnit? unit) =>
            unit is not null && !unit.Stats.IsDead && unit.Team != owner.Team;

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

        internal static void RaiseSunDisc(ObjAIBase owner, AttackableUnit clicker)
        {
            var s = For(owner);
            if (owner.Stats.IsDead || Now < s.NextSunDiscTime) return;
            if (!s.Clickers.Any(c => c.NetId == clicker.NetId)) return;
            if (Vector2.Distance(owner.Position, clicker.Position) > SunDiscActivateRange + clicker.CollisionRadius) return;

            Vector2 pos = clicker.Position;
            ClearClickers(s);

            if (s.SunDisc is { } oldDisc && !oldDisc.Stats.IsDead)
            {
                ApplyDamage(oldDisc, oldDisc, 99999, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true);
            }

            s.NextSunDiscTime = Now + SunDiscCooldown;
            SpellBuffRemove(owner, nameof(Buffs.AzirPassiveAvailable), owner, 0);

            var disc = AddMinion(owner, "AzirSunDisc", "AzirSunDisc", pos, owner.Team, owner.SkinID,
                false, true, false, true, "Turret.lua", false, 1, 800);
            float minutes = Now / 60f;
            float bonusAd = 18f * minutes + SunDiscAPRatio * AP(owner);
            if (bonusAd > 0)
            {
                disc.Stats.AttackDamage.IncFlatBonusPerm(bonusAd);
            }
            disc.IsImmovable = true;
            s.SunDisc = disc;
            s.SunDiscElapsed = 0f;

            Fx(owner, "Azir_Base_P_SunDisc_Cas.troy", at: pos, lifetime: 2f);
            Fx(owner, "Azir_Base_P_SunDisc_ChannelComplete.troy", disc, lifetime: 2f);
        }

        // ---------------- Soldiers ----------------

        internal static Soldier SpawnSoldier(ObjAIBase owner, Vector2 pos)
        {
            var unit = AddMinion(owner, "AzirSoldier", "AzirSoldier", pos, owner.Team, owner.SkinID,
                true, false, false, true, "", true, 1, 0, null, (SpellDataFlags)33554432);
            unit.UpdateMoveOrder(OrderType.Stop);
            FaceDirection(unit, V3(pos + Facing(owner) * 100));
            var effects = AzirFunctions.SoldierSpawnFX(owner, unit);
            var soldier = new Soldier { Unit = unit, Remaining = SoldierDuration, Effects = effects };
            For(owner).Soldiers.Add(soldier);
            return soldier;
        }

        internal static void KillSoldier(ObjAIBase owner, Soldier soldier)
        {
            For(owner).Soldiers.Remove(soldier);
            foreach (var fx in soldier.Effects) fx.SetToRemove();
            if (soldier.Unit.Stats.IsDead) return;
            AzirFunctions.SoldierDeathFX(owner, soldier.Unit);
            ApplyDamage(soldier.Unit, soldier.Unit, 99999, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true);
        }

        internal static bool NearEnemyTurret(ObjAIBase owner, Vector2 pos, float range) =>
            GetUnitsInArea(owner, V3(pos), range, EnemyTurrets).Any(u => u is BaseTurret);

        /// Soldiers that can stab this target right now.
        internal static List<Soldier> Strikers(ObjAIBase owner, AttackableUnit target)
        {
            var list = new List<Soldier>();
            foreach (var s in For(owner).Soldiers)
            {
                if (!s.Active || s.Marching || s.Unit.Stats.IsDead) continue;
                if (Vector2.Distance(s.Pos, target.Position) <= StabRange + target.CollisionRadius)
                    list.Add(s);
            }
            return list;
        }

        internal static float StrikeDamage(ObjAIBase owner)
        {
            int level = System.Math.Clamp(GetLevel(owner), 1, 18);
            return SoldierDamage[level - 1] + SoldierAPRatio * AP(owner);
        }

        /// Azir's attack, carried out by his soldiers: each one stabs in a line through the target.
        internal static void Strike(ObjAIBase owner, AttackableUnit target)
        {
            var strikers = Strikers(owner, target);
            if (strikers.Count == 0)
            {
                // The soldier vanished during the wind-up: fall back to a normal attack.
                ApplyDamage(owner, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL,
                    DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, owner);
                return;
            }
            float damage = StrikeDamage(owner);
            var hits = new Dictionary<uint, int>();
            foreach (var s in strikers)
            {
                Vector2 from = s.Pos;
                Vector2 dir = Direction(from, target.Position, Facing(s.Unit));
                Vector2 to = from + dir * (StabRange + 75f);
                FaceDirection(s.Unit, V3(target.Position));
                s.Unit.PlayAnimation("Attack1", 1f, flags: AnimationFlags.Override);
                Vector2 mid = (from + to) / 2;
                foreach (var unit in GetUnitsInArea(owner, V3(mid), Vector2.Distance(from, to) / 2 + 100f, Enemies).ToList())
                {
                    if (DistToSegment(unit.Position, from, to) > StabHalfWidth + unit.CollisionRadius) continue;
                    hits.TryGetValue(unit.NetId, out int n);
                    hits[unit.NetId] = n + 1;
                    float pct = n == 0 ? 1f : ExtraSoldierPercent;
                    ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        pct, 0, 0, false, true, owner);
                    Fx(owner, "Azir_base_W_SoldierBA1_Tar.troy", unit);
                }
            }
        }

        /// Whether Azir's current attack target should be handled by soldiers (never structures).
        internal static bool CanRedirect(ObjAIBase owner, out AttackableUnit? target)
        {
            target = owner.TargetUnit;
            return IsLiveEnemy(owner, target)
                && target is not BaseTurret and not ObjBuilding
                && Strikers(owner, target!).Count > 0;
        }
    }
}

namespace CharScripts
{
    public class CharScriptAzir : CharScript
    {
        private const int SoldierAttackSlot = 0; // extra slot holding AzirBasicAttackSoldier

        public override void OnActivate()
        {
            SetSpell(owner, SoldierAttackSlot, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, "AzirBasicAttackSoldier");
            var s = Azir.Kit.For(owner);
            s.LastUpdate = Azir.Kit.Now;

            AddBuff(owner, owner, new Buffs.AzirPassive(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.AzirPassiveAvailable(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            // Track valid turret ruins for Disc of the Sun.
            foreach (var turret in GetUnitsInArea(owner, owner.Position3D, 25000f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectFriends | SpellDataFlags.AffectTurrets).OfType<LaneTurret>())
            {
                if (!Azir.Kit.IsValidSunDiscRuin(owner, turret)) continue;
                Vector2 ruinPos = turret.Position;
                if (turret.Stats.IsDead)
                {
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

            GrantOpeningWCharge();
            ApiEventManager.OnUnitSpellCast.AddListener(this, owner, ShowAttackBeam);
        }

        public override void OnLevelUpSpell(int slot)
        {
            if (slot == 1)
            {
                GrantOpeningWCharge();
                // Ranks 3 and 5 make room for another charge.
                ResumeWRecharge();
            }
        }

        // The laser leaves as the attack starts; the damage still lands at the end of the wind-up.
        private void ShowAttackBeam(Spell attack)
        {
            if (attack.SpellName is not ("AzirBasicAttack" or "AzirBasicAttack2")
                || attack.CurrentCastInfo?.Targets.FirstOrDefault()?.Unit is not { } target)
            {
                return;
            }
            var s = Azir.Kit.For(owner);
            s.Beam?.SetToRemove();
            s.BeamSpell = attack;
            s.Beam = new EffectEmitter("Azir", "Azir_Base_BA_Beam.troy", owner, target, owner,
                "C_Buffbone_Glb_Chest_Loc", "R_Buffbone_Glb_Hand_Loc", owner.Position, owner.Direction, target.Position,
                lifetime: 0.35f, team: owner.Team);
            SpecialEffectService.SpawnFx([s.Beam], owner.NetId);
        }

        public override void OnResurrect() => ResumeWRecharge();

        private void ResumeWRecharge()
        {
            int rank = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank > 0 && Azir.Kit.WCharges(owner) < Azir.Kit.WMaxAmmo(owner)
                && GetBuffCountFromAll(owner, nameof(Buffs.AzirWRecharge)) == 0)
            {
                AddBuff(owner, owner, new Buffs.AzirWRecharge(), 1, 1, Azir.Kit.WRechargeSeconds(owner),
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
            }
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

            // A cancelled attack takes its laser with it.
            if (s.Beam is not null && s.BeamSpell?.State != SpellState.CASTING)
            {
                s.Beam.SetToRemove();
                s.Beam = null;
            }

            UpdateSoldiers(s, dt);
            UpdateDash(s, now);
            UpdateWall(s, dt);
            UpdateSunDisc(s, now, dt);
            UpdateTooltips();

            // Swap the next basic attack to the soldier version while a soldier can reach the target.
            bool redirect = !owner.Stats.IsDead && Azir.Kit.CanRedirect(owner, out _);
            if (redirect && !s.AttackOverridden)
            {
                OverrideAutoAttack(SoldierAttackSlot, SpellSlotType.ExtraSlots, owner, 1, false);
                s.AttackOverridden = true;
            }
            else if (!redirect && s.AttackOverridden)
            {
                owner.ResetAutoAttackSpell(false);
                s.AttackOverridden = false;
            }
        }

        // Lets Azir attack targets near a soldier even when they are outside his own range.
        public override void OnUpdateStats()
        {
            if (owner.Stats.IsDead || !Azir.Kit.CanRedirect(owner, out var target) || target is null) return;
            float needed = Vector2.Distance(owner.Position, target.Position) - owner.CollisionRadius
                - (owner.Stats.Range.Total - owner.Stats.Range.TotalBonus) + 10f;
            if (needed > 0) IncFlatAttackRangeMod(owner, needed);
        }

        private void GrantOpeningWCharge()
        {
            int rank = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank <= 0 || Azir.Kit.WCharges(owner) > 0 || GetBuffCountFromAll(owner, nameof(Buffs.AzirWRecharge)) > 0)
            {
                return;
            }
            AddBuff(owner, owner, new Buffs.AzirW(), Azir.Kit.WMaxAmmo(owner), 1, 25000,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.AzirWRecharge(), 1, 1, Azir.Kit.WRechargeSeconds(owner),
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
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
            // Decay active Sun Disc over 60 seconds.
            if (s.SunDisc is { } disc)
            {
                if (disc.Stats.IsDead)
                {
                    Azir.Kit.Fx(owner, "Azir_Base_P_Sundisc_Death.troy", at: disc.Position, lifetime: 2f);
                    s.SunDisc = null;
                }
                else
                {
                    s.SunDiscElapsed += dt;
                    float decayPerSec = Azir.Kit.SunDiscBaseHP / Azir.Kit.SunDiscDuration;
                    float decay = decayPerSec * dt;
                    if (s.SunDiscElapsed >= Azir.Kit.SunDiscDuration || disc.Stats.CurrentHealth <= decay)
                    {
                        Azir.Kit.Fx(owner, "Azir_Base_P_Sundisc_Death.troy", at: disc.Position, lifetime: 2f);
                        ApplyDamage(disc, disc, 99999, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true);
                        s.SunDisc = null;
                    }
                    else
                    {
                        IncHealth(disc, -decay, disc);
                    }
                }
            }

            // Manage Disc of the Sun availability buff and clickable ruin markers.
            bool ready = now >= s.NextSunDiscTime;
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

        private void UpdateSoldiers(Azir.State s, float dt)
        {
            foreach (var soldier in s.Soldiers.ToList())
            {
                if (soldier.Unit.Stats.IsDead)
                {
                    Azir.Kit.KillSoldier(owner, soldier);
                    continue;
                }

                // Lifetime: twice as fast near an enemy turret.
                bool turret = Azir.Kit.NearEnemyTurret(owner, soldier.Pos, Azir.Kit.TurretDangerRange);
                soldier.Remaining -= dt * (turret ? 2f : 1f);
                if (soldier.Remaining <= 0)
                {
                    Azir.Kit.KillSoldier(owner, soldier);
                    continue;
                }

                // Q march: damage and slow everything the soldier walks through.
                if (soldier.Marching)
                {
                    foreach (var unit in GetUnitsInArea(owner, Azir.Kit.V3(soldier.Pos), Azir.Kit.QHitRadius + 65f, Azir.Kit.Enemies).ToList())
                    {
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
                    }
                }

                // Soldiers go dormant while Azir is too far away.
                bool active = Vector2.Distance(owner.Position, soldier.Pos) <= Azir.Kit.CommandRange && !owner.Stats.IsDead;
                if (active != soldier.Active)
                {
                    soldier.Active = active;
                    if (!soldier.Marching)
                        soldier.Unit.PlayAnimation(active ? "Reactivate" : "Inactive", 1f, flags: AnimationFlags.Override);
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

        // R: the wall charges (damage + knock back), then stands blocking enemies and speeding up allies.
        private void UpdateWall(Azir.State s, float dt)
        {
            var wall = s.Wall;
            if (wall is null) return;
            bool wasCharging = wall.Charging;
            wall.Elapsed += dt;
            Vector2 c = wall.Center;

            foreach (var unit in GetUnitsInArea(owner, Azir.Kit.V3(c), wall.HalfWidth + 200f, Azir.Kit.Enemies).ToList())
            {
                float along = Vector2.Dot(unit.Position - c, wall.Dir);
                float lateral = Vector2.Dot(unit.Position - c, wall.Side);
                float r = unit.CollisionRadius;
                if (System.Math.Abs(along) > Azir.Kit.WallHalfThickness + r || System.Math.Abs(lateral) > wall.HalfWidth + r) continue;
                if (unit.MovementParameters != null && HasBuff(unit, "AzirRBump")) continue; // already being pushed

                if (wasCharging)
                {
                    // Pushed along with the wall to where it stops.
                    float remaining = wall.Travel - wall.Progress;
                    Vector2 dest = unit.Position + wall.Dir * (remaining + Azir.Kit.WallHalfThickness + r + 25f - along);
                    if (wall.Hit.Add(unit.NetId))
                    {
                        ApplyDamage(owner, unit, wall.Damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                            1, 0, 0, false, true, owner);
                        Azir.Kit.Fx(owner, "Azirbase_R_Tar.troy", unit);
                    }
                    Push(unit, dest);
                }
                else
                {
                    // Standing wall: shove enemies back out on the side they came from.
                    float side = along >= 0 ? 1f : -1f;
                    Vector2 dest = unit.Position + wall.Dir * (side * (Azir.Kit.WallHalfThickness + r + 20f) - along);
                    Push(unit, dest);
                }
            }

            if (!wall.Charging)
            {
                // Allied champions (Azir included) that walk through the wall gain movement speed.
                foreach (var ally in GetUnitsInArea(owner, Azir.Kit.V3(c), wall.HalfWidth + 200f, Azir.Kit.AllyHeroes).ToList())
                {
                    float along = Vector2.Dot(ally.Position - c, wall.Dir);
                    float lateral = Vector2.Dot(ally.Position - c, wall.Side);
                    if (System.Math.Abs(along) > Azir.Kit.WallHalfThickness + ally.CollisionRadius
                        || System.Math.Abs(lateral) > wall.HalfWidth + ally.CollisionRadius) continue;
                    AddBuff(owner, ally, new Buffs.AzirRHaste(), 1, 1, 1f, BuffAddType.REPLACE_EXISTING,
                        BuffType.HASTE, 0, true, false, false);
                }
                if (wasCharging)
                {
                    foreach (var u in wall.Units) u.PlayAnimation("Idle1", 1f);
                }
            }

            if (wall.Elapsed >= wall.Travel / Azir.Kit.WallSpeed + wall.StandTime)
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

        private void Push(AttackableUnit unit, Vector2 dest)
        {
            float dist = Vector2.Distance(unit.Position, dest);
            if (dist < 5f) return;
            AddBuff(owner, unit, new Buffs.AzirRBump(), 1, 1, dist / Azir.Kit.WallSpeed + 0.05f,
                BuffAddType.REPLACE_EXISTING, BuffType.KNOCKBACK, 0, true, false, false);
            Move(unit, Azir.Kit.V3(dest), Azir.Kit.WallSpeed, 0, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, dist, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
        }
    }
}
