// Patch 4.20 Gold Standard implementation for Heimerdinger (3.13 rework).
// Verified against 4.20 INI data (HeimerdingerQ/W/E/R + ExtraSpells) and fontconfig_en_US.txt.
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects.SpellNS.Missile;
using System.Runtime.CompilerServices;
using Chronobreak.GameServer.API;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public static class HeimerdingerKit
    {
        // Free extra slots that the turret beams are cast from.
        public const int BeamSlot = 10;
        public const int ApexBeamSlot = 11;

        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral;

        public const SpellDataFlags Allies =
            SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions;

        // Tracks active H-28G Evolution Turrets per Heimerdinger (max 3).
        private static readonly Dictionary<uint, List<Minion>> ActiveTurrets = new();

        static HeimerdingerKit()
        {
            ApiEventManager.OnAnyChampionSwap += c =>
            {
                ActiveTurrets.Remove(c.NetId);
                RocketHits.Remove(c);
            };
        }

        public static void RegisterTurret(ObjAIBase heimer, Minion turret)
        {
            if (!ActiveTurrets.TryGetValue(heimer.NetId, out var list))
            {
                list = new List<Minion>();
                ActiveTurrets[heimer.NetId] = list;
            }
            list.RemoveAll(t => t == null || IsDead(t));
            while (list.Count >= 3)
            {
                var oldest = list[0];
                list.RemoveAt(0);
                KillUnit(oldest, heimer);
            }
            list.Add(turret);
        }

        public static bool ConsumeUpgrade(ObjAIBase heimer, out int rRank)
        {
            rRank = System.Math.Clamp(GetSlotSpellLevel(heimer, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            if (GetBuffCountFromCaster(heimer, heimer, nameof(Buffs.HeimerdingerR)) <= 0)
            {
                return false;
            }
            Buffs.HeimerdingerR.MarkConsumed(heimer.NetId);
            SpellBuffRemove(heimer, nameof(Buffs.HeimerdingerR), heimer);
            return true;
        }

        // Rocket hits of the latest W cast, per target.
        private static readonly ConditionalWeakTable<ObjAIBase, Dictionary<uint, int>> RocketHits = new();

        // Rockets that already exploded but are not removed yet.
        private static readonly ConditionalWeakTable<SpellMissile, object> SpentRockets = new();

        public static void ResetRocketHits(ObjAIBase heimer) => RocketHits.GetOrCreateValue(heimer).Clear();

        public static void FireMicroRocketWave(ObjAIBase heimer, Vector3 targetPos, int rank, bool upgraded)
        {
            Vector2 origin = heimer.Position;
            Vector2 target2D = new Vector2(targetPos.X, targetPos.Z);
            Vector2 toTarget = target2D - origin;
            float dist = toTarget.Length();
            Vector2 forward = dist > 1f ? Vector2.Normalize(toTarget) : new Vector2(heimer.Direction.X, heimer.Direction.Z);
            if (forward.LengthSquared() < 0.001f)
            {
                forward = new Vector2(1, 0);
            }
            else
            {
                forward = Vector2.Normalize(forward);
            }
            Vector2 right = new Vector2(-forward.Y, forward.X);

            // Converge near cursor (clamped between 250 and 1100), then fan past it up to 1325.
            float convergeDist = System.Math.Clamp(dist, 250f, 1100f);
            Vector2 convergePoint = origin + forward * convergeDist;

            // 5 rockets with lateral offsets along Heimer's perpendicular axis.
            float[] offsets = { -90f, -45f, 0f, 45f, 90f };
            int slot = upgraded ? 6 : 3; // HeimerdingerWAttack2Ult / HeimerdingerWAttack2

            for (int i = 0; i < offsets.Length; i++)
            {
                Vector2 spawn2D = origin + right * offsets[i];
                Vector2 dir2D = convergePoint - spawn2D;
                dir2D = dir2D.LengthSquared() > 0.01f ? Vector2.Normalize(dir2D) : forward;
                Vector2 end2D = spawn2D + dir2D * 1325f;
                Vector3 spawnPos = new Vector3(spawn2D.X, heimer.Position3D.Y, spawn2D.Y);
                Vector3 endPos = new Vector3(end2D.X, heimer.Position3D.Y, end2D.Y);

                SpellCast(heimer, default, endPos, endPos, slot, SpellSlotType.ExtraSlots,
                    rank, true, true, false, false, false, true, spawnPos);
            }
        }

        public static void RocketHit(ObjAIBase heimer, AttackableUnit unit, SpellMissile missile, bool upgraded)
        {
            // Rockets stop on the first enemy unit and fly through everything else.
            if (missile == null || SpentRockets.TryGetValue(missile, out _) || !ApiFunctionManager.IsValidEnemyTarget(heimer, unit))
            {
                return;
            }
            SpentRockets.Add(missile, null);
            missile.SetToRemove();

            int rank = System.Math.Clamp(GetSlotSpellLevel(heimer, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            int rRank = System.Math.Clamp(GetSlotSpellLevel(heimer, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            float ap = GetFlatMagicDamageMod(heimer);
            var wData = heimer.Spells.W.Data;
            var rData = heimer.Spells.R.Data;
            float firstDmg = upgraded
                ? rData.Effect8Amount[rRank] + ap * 0.45f
                : wData.Effect1Amount[rank] + ap * wData.Coefficient;
            float repeatChampDmg = upgraded
                ? (rRank == 1 ? 28f : rRank == 2 ? 39f : 49f) + ap * 0.12f
                : wData.Effect2Amount[rank] + ap * wData.Coefficient2;
            float maxChampDmg = upgraded
                ? rData.Effect5Amount[rRank] + ap * 1.83f
                : wData.Effect6Amount[rank] + ap * 0.93f;

            var hitCounts = RocketHits.GetOrCreateValue(heimer);
            hitCounts.TryGetValue(unit.NetId, out int hits);
            hitCounts[unit.NetId] = hits + 1;

            float dmg = firstDmg;
            if (hits > 0)
            {
                // Champions and large monsters share the capped repeat damage; minions take 60%.
                if (unit is Champion || unit.Team == TeamId.TEAM_NEUTRAL)
                {
                    float prevTotal = firstDmg + (hits - 1) * repeatChampDmg;
                    dmg = System.Math.Max(0f, System.Math.Min(repeatChampDmg, maxChampDmg - prevTotal));
                }
                else
                {
                    dmg = firstDmg * 0.60f;
                }
            }

            if (dmg > 0f)
            {
                if (hits == 0) BreakSpellShields(unit);
                ApplyDamage(heimer, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, heimer);
            }
            SpellEffectCreate(out _, out _, "HeimerHitconfirm.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, heimer, false, unit, default, default, unit, default, default, true, false, false, false, false);
        }

        private sealed record Grenade(int Rank, bool Upgraded, int RRank, Vector3 Dir, int Bounces, Dictionary<uint, bool> AlreadyDamaged);

        // Grenades in the air, keyed by the invisible unit marking where each one lands.
        private static readonly ConditionalWeakTable<AttackableUnit, Grenade> Grenades = new();

        public static void LobGrenade(ObjAIBase heimer, Vector3 from, Vector3 to, int rank, bool upgraded, int rRank,
            Vector3 dir, int bounces, Dictionary<uint, bool> alreadyDamaged)
        {
            Minion marker = SpawnMinion("HiddenMinion", "TestCube", "idle.lua", to, heimer.Team,
                false, true, false, true, true, true, 0f, false, true, heimer as Champion);
            SetTargetable(marker, false);
            SetInvulnerable(marker, true);
            SetNoRender(marker, true);
            Grenades.AddOrUpdate(marker, new Grenade(rank, upgraded, rRank, dir, bounces, alreadyDamaged));
            // Removes the marker if the grenade never arrives.
            AddBuff(heimer, marker, new Buffs.HeimerdingerEGrenadeFlight(), 1, 1, 3f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            SpellCast(heimer, marker, marker.Position3D, marker.Position3D, 0, SpellSlotType.ExtraSlots,
                rank, true, true, false, false, false, true, from);
        }

        public static void GrenadeLanded(ObjAIBase heimer, AttackableUnit marker)
        {
            if (!Grenades.TryGetValue(marker, out var g))
            {
                return;
            }
            Grenades.Remove(marker);
            Vector3 impactPos = marker.Position3D;
            DetonateGrenade(heimer, impactPos, g.Rank, g.Upgraded, g.RRank, g.AlreadyDamaged);
            if (g.Upgraded && g.Bounces > 1)
            {
                LobGrenade(heimer, impactPos, impactPos + g.Dir * 300f, g.Rank, true, g.RRank, g.Dir, g.Bounces - 1, g.AlreadyDamaged);
            }
            KillUnit(marker, heimer);
        }

        /// <param name="alreadyDamaged">Units an earlier bounce hit, and whether a spell shield blocked it.</param>
        public static void DetonateGrenade(ObjAIBase heimer, Vector3 pos, int rank, bool upgraded, int rRank, Dictionary<uint, bool>? alreadyDamaged = null)
        {
            float ap = GetFlatMagicDamageMod(heimer);
            var eData = heimer.Spells.E.Data;
            var rData = heimer.Spells.R.Data;

            float damage = upgraded
                ? (rRank == 1 ? 150f : rRank == 2 ? 200f : 250f) + ap * 0.60f
                : eData.Effect1Amount[rank] + ap * eData.Coefficient;
            float slowDuration = eData.Effect2Amount[rank] > 0 ? eData.Effect2Amount[rank] : 2f;
            float slowPercent = upgraded
                ? (rData.Effect2Amount[rRank] > 0 ? rData.Effect2Amount[rRank] : 80f) / 100f
                : (eData.Effect3Amount[rank] > 0 ? eData.Effect3Amount[rank] : 35f) / 100f;
            float stunDuration = eData.Effect4Amount[rank] > 0 ? eData.Effect4Amount[rank] : 1.25f;
            float outerRadius = upgraded ? 300f : 210f;
            float innerRadius = upgraded ? 150f : 100f;

            SpellEffectCreate(out _, out _, "Heimerdinger_Base_E_Tar.troy", default, heimer.Team, outerRadius, 0,
                TeamId.TEAM_UNKNOWN, default, heimer, false, default, default, pos, default, default, default, true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(heimer, pos, outerRadius, Enemies, default, true))
            {
                if (unit == heimer || IsDead(unit))
                {
                    continue;
                }
                if (alreadyDamaged == null || !alreadyDamaged.TryGetValue(unit.NetId, out bool shielded))
                {
                    BreakSpellShields(unit);
                    // A spell shield refuses the marker. It then blocks the later bounces too.
                    shielded = !HasBuff(unit, "SpellShieldMarker");
                    if (alreadyDamaged != null) alreadyDamaged[unit.NetId] = shielded;
                    ApplyDamage(heimer, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, heimer);
                }
                if (shielded || IsDead(unit))
                {
                    continue;
                }
                float d = DistanceBetweenPoints(pos, unit.Position3D);
                if (d <= innerRadius)
                {
                    ApplyStun(heimer, unit, stunDuration);
                }
                AddBuff(heimer, unit, new Buffs.HeimerdingerESlow(-slowPercent), 1, 1, slowDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }

        public static void KillUnit(AttackableUnit unit, ObjAIBase killer)
        {
            if (unit == null || IsDead(unit))
            {
                return;
            }
            SetInvulnerable(unit, false);
            SetTargetable(unit, true);
            unit.Die(new DeathData
            {
                Unit = unit,
                Killer = killer,
                DieType = DieType.MINION_DIE,
                DamageType = DamageType.DAMAGE_TYPE_TRUE,
                DamageSource = DamageSource.DAMAGE_SOURCE_INTERNALRAW,
                DeathDuration = 0.1f,
            });
        }
    }

    // Q — H-28G Evolution Turret (or UPGRADE!!! H-28Q Apex Turret).
    public class HeimerdingerQ : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        // Without a turret kit the key does nothing, unless UPGRADE!!! supplies the Apex Turret.
        public override bool CanCast() =>
            GetBuffCountFromCaster(owner, owner, nameof(Buffs.HeimerdingerR)) > 0
            || Buffs.HeimerdingerQAmmo.HasKit(owner.NetId);

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            bool upgraded = HeimerdingerKit.ConsumeUpgrade(owner, out int rRank);

            if (!upgraded && !Buffs.HeimerdingerQAmmo.TryConsumeKit(owner.NetId))
            {
                return;
            }

            Vector3 targetPos = GetCastSpellTargetPos(spell);
            float range = upgraded ? 450f : 350f;
            float dist = DistanceBetweenPoints(owner.Position3D, targetPos);
            if (dist > range)
            {
                Vector3 dir = Vector3.Normalize(targetPos - owner.Position3D);
                targetPos = owner.Position3D + dir * range;
            }

            string model = upgraded ? "HeimerTBlue" : "HeimerTYellow";
            string name = upgraded ? "H-28Q Apex Turret" : "H-28G Evolution Turret";
            Minion turret = SpawnMinion(
                name,
                model,
                "idle.lua",
                targetPos,
                owner.Team,
                false,
                false,
                false,
                false,
                false,
                false,
                0f,
                false,
                false,
                owner as Champion);

            turret.IsImmovable = true;

            float ap = GetFlatMagicDamageMod(owner);
            int champLvl = System.Math.Max(1, GetLevel(owner));
            float maxHp = upgraded
                ? 450f + champLvl * 50f + ap * 0.50f
                : 150f + champLvl * 25f + ap * 0.50f;
            // The turret models come with 10000 health: set the real amount.
            IncPermanentFlatHPPoolMod(turret, maxHp - GetMaxHealth(turret, PrimaryAbilityResourceType.MANA));
            IncHealth(turret, maxHp, turret);

            if (!upgraded)
            {
                HeimerdingerKit.RegisterTurret(owner, turret);
            }

            float duration = upgraded ? 8f : 25000f;
            AddBuff(owner, turret, new Buffs.HeimerdingerTurretAI(rank, upgraded, rRank), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // W — Hextech Micro-Rockets (or UPGRADE!!! Hextech Rocket Swarm: 4 waves of 5 rockets).
    public class HeimerdingerW : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true, // the rockets do when landing
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            FaceDirection(owner, targetPos);
            bool upgraded = HeimerdingerKit.ConsumeUpgrade(owner, out int rRank);

            HeimerdingerKit.ResetRocketHits(owner);
            if (!upgraded)
            {
                HeimerdingerKit.FireMicroRocketWave(owner, targetPos, rank, false);
            }
            else
            {
                // Fire 4 waves of 5 rockets over 0.6s (at 0s, 0.2s, 0.4s, 0.6s).
                AddBuff(owner, owner, new Buffs.HeimerdingerWUltBarrage(targetPos, rank),
                    1, 1, 0.75f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }
    }

    // E — CH-2 Electron Storm Grenade (or UPGRADE!!! CH-3X Lightning Grenade: 3 bounces).
    public class HeimerdingerE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: 1200);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true, // the grenade does when landing
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            float range = spell.Data.CastRange[rank] > 0 ? spell.Data.CastRange[rank] : 925f;
            Vector3 delta = targetPos - owner.Position3D;
            delta.Y = 0;
            float dist = delta.Length();
            Vector3 dir = dist > 1f ? Vector3.Normalize(delta) : owner.Direction;
            if (dist > range)
            {
                targetPos = owner.Position3D + dir * range;
                dist = range;
            }

            bool upgraded = HeimerdingerKit.ConsumeUpgrade(owner, out int rRank);
            HeimerdingerKit.LobGrenade(owner, owner.Position3D, targetPos, rank, upgraded, rRank, dir,
                upgraded ? 3 : 1, new Dictionary<uint, bool>());
        }
    }

    // R — UPGRADE!!! Empowers next Q, W, or E (free mana); recast to cancel.
    public class HeimerdingerR : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.HeimerdingerR)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.HeimerdingerR), owner);
                SetSlotSpellCooldownTime(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 3f);
                return;
            }

            int rank = System.Math.Clamp(level, 1, 3);
            AddBuff(owner, owner, new Buffs.HeimerdingerR(rank), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SetSlotSpellCooldownTime(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0.5f);
        }
    }

    // ExtraSpells & Dummy Spells referenced in Heimerdinger.ini (override CBProject fallbacks).
    public class HeimerdingerPassive : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    // ExtraSpell1: the lobbed grenade.
    public class HeimerdingerESpell : SpellScript
    {
        // The landing marker cannot be targeted, so say the grenade may still hit it.
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            OverrideFlags = SpellDataFlags.InstantCast | SpellDataFlags.AffectFriends | SpellDataFlags.AffectMinions
                | SpellDataFlags.AffectUntargetable,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
            => HeimerdingerKit.GrenadeLanded(owner, target);
    }

    public class HeimerdingerESpellSlow : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerESpellFast : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerESpell_ult : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerESpell_ult2 : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerESpell_ult3 : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerWAttack : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    // ExtraSpell4 / ExtraSpell7: one micro-rocket.
    public class HeimerdingerWAttack2 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false, IsDamagingSpell = true };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
            => HeimerdingerKit.RocketHit(owner, target, missile, upgraded: false);
    }
    public class HeimerdingerWAttack_Ult : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerWAttack2Ult : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false, IsDamagingSpell = true };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
            => HeimerdingerKit.RocketHit(owner, target, missile, upgraded: true);
    }
    // Turret cannon shots. The turret casts them; Heimerdinger is credited with the damage.
    public class HeimerTYellowBasicAttack : SpellScript
    {
        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (owner is not Minion { Owner: ObjAIBase heimer } turret)
            {
                return;
            }
            SpellEffectCreate(out _, out _, "Heimerdinger_Base_Q_Turret_Tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, turret, false, target, default, default, target, default, default, true, false, false, false, false);
            int rank = System.Math.Clamp(GetSlotSpellLevel(heimer, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = heimer.Spells.Q.Data;
            ApplyDamage(heimer, target, data.Effect1Amount[rank] + GetFlatMagicDamageMod(heimer) * data.Coefficient,
                DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, heimer);
        }
    }

    // The Apex Turret's shots splash and slow.
    public class HeimerTBlueBasicAttack : SpellScript
    {
        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (owner is not Minion { Owner: ObjAIBase heimer } turret)
            {
                return;
            }
            SpellEffectCreate(out _, out _, "Heimerdinger_Base_Q_Turret_Tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, turret, false, target, default, default, target, default, default, true, false, false, false, false);
            int rRank = System.Math.Clamp(GetSlotSpellLevel(heimer, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            var data = heimer.Spells.R.Data;
            float dmg = data.Effect7Amount[rRank] + GetFlatMagicDamageMod(heimer) * data.Coefficient2;
            foreach (var unit in GetUnitsInArea(heimer, target.Position3D, 175f, HeimerdingerKit.Enemies, default, true))
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(heimer, unit)) continue;
                ApplyDamage(heimer, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, heimer);
                AddBuff(heimer, unit, new Buffs.HeimerdingerESlow(-0.25f), 1, 1, 2f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }

    // The turrets' charged beam, a line that passes through everything.
    public class HeimerdingerTurretEnergyBlast : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false, IsDamagingSpell = true };

        protected virtual bool Apex => false;

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (!ApiFunctionManager.IsValidEnemyTarget(owner, target))
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, Apex ? 3 : 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, Apex ? 3 : 5);
            float ap = GetFlatMagicDamageMod(owner);
            float dmg = Apex
                ? owner.Spells.R.Data.Effect1Amount[rank] + ap * owner.Spells.R.Data.Coefficient
                : owner.Spells.Q.Data.Effect2Amount[rank] + ap * owner.Spells.Q.Data.Coefficient2;
            ApplyDamage(owner, target, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, owner);
            string hitFx = Apex ? "Heimerdinger_Base_R_MegaTurret_Charged_Tar.troy" : "Heimerdinger_Base_Q_Turret_Charged_Tar.troy";
            SpellEffectCreate(out _, out _, hitFx, default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }

    public class HeimerdingerTurretBigEnergyBlast : HeimerdingerTurretEnergyBlast
    {
        protected override bool Apex => true;
    }

    public class HeimerdingerUltQDummySpell : HeimerdingerQ { }
    public class HeimerdingerUltWDummySpell : HeimerdingerW { }
    public class HeimerdingerUltEDummySpell : HeimerdingerE { }
}

namespace Buffs
{
    // Passive — Techmaturgical Repair Bots (HP5 aura to nearby allied champions & turrets).
    public class HeimerdingerPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HeimerdingerPassive",
            BuffTextureName = "Heimerdinger_Passive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private float lastPulse;

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase heimer || IsDead(heimer))
            {
                return;
            }
            int qRank = GetSlotSpellLevel(heimer, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (qRank > 0 && GetBuffCountFromCaster(heimer, heimer, nameof(HeimerdingerQAmmo)) == 0)
            {
                AddBuff(heimer, heimer, new HeimerdingerQAmmo(), 1, 1, 25000f,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }

            float now = GetGameTime();
            if (now - lastPulse < 0.5f)
            {
                return;
            }
            lastPulse = now;

            int lvl = GetLevel(heimer);
            float hp5 = lvl >= 16 ? 30f : lvl >= 11 ? 25f : lvl >= 6 ? 20f : 15f;
            foreach (var ally in GetUnitsInArea(heimer, heimer.Position3D, 1000f, Spells.HeimerdingerKit.Allies, default, true))
            {
                if (IsDead(ally))
                {
                    continue;
                }
                if (ally is Champion || (ally is Minion m && (m.Model == "HeimerTBlue" || m.Model == "HeimerTYellow")))
                {
                    AddBuff(heimer, ally, new TechmaturgicalRepairBots(hp5 / 5f), 1, 1, 1.0f,
                        BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
                }
            }
        }
    }

    public class TechmaturgicalRepairBots : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TechmaturgicalRepairBots",
            BuffTextureName = "Heimerdinger_Passive.dds",
        };

        private readonly float hpRegenPerSec;

        public TechmaturgicalRepairBots(float hpRegenPerSec = 3f)
        {
            this.hpRegenPerSec = hpRegenPerSec;
        }

        public override void OnUpdateStats()
        {
            IncFlatHPRegenMod(owner, hpRegenPerSec);
        }
    }

    // 3-charge Turret Kit ammo system for H-28G Evolution Turret.
    public class HeimerdingerQAmmo : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HeimerdingerQAmmo",
            BuffTextureName = "Heimerdinger_Q1.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private static readonly Dictionary<uint, HeimerdingerQAmmo> Instances = new();

        static HeimerdingerQAmmo()
        {
            ApiEventManager.OnAnyChampionSwap += c => Instances.Remove(c.NetId);
        }
        private int kits = 1;
        private float lastRecharge;

        public static bool HasKit(uint netId)
        {
            return Instances.TryGetValue(netId, out var inst) && inst.kits > 0;
        }

        public static bool TryConsumeKit(uint netId)
        {
            return Instances.TryGetValue(netId, out var inst) && inst.ConsumeKit();
        }

        public override void OnActivate()
        {
            Instances[owner.NetId] = this;
            kits = GetMaxKits();
            lastRecharge = GetGameTime();
        }

        public override void OnDeactivate(bool expired)
        {
            Instances.Remove(owner.NetId);
        }

        private int GetMaxKits()
        {
            if (owner is not ObjAIBase heimer)
            {
                return 1;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(heimer, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            int max = (int)heimer.Spells.Q.Data.Effect3Amount[rank];
            return System.Math.Clamp(max > 0 ? max : 3, 1, 3);
        }

        public bool ConsumeKit()
        {
            if (kits <= 0)
            {
                return false;
            }
            if (kits >= GetMaxKits())
            {
                lastRecharge = GetGameTime();
            }
            kits--;
            return true;
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase heimer)
            {
                return;
            }
            int maxKits = GetMaxKits();
            if (kits >= maxKits)
            {
                lastRecharge = GetGameTime();
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(heimer, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            float baseRecharge = 25f - rank; // 24 / 23 / 22 / 21 / 20s
            float cdr = System.Math.Clamp(-GetPercentCooldownMod(heimer), 0f, 0.4f);
            float rechargeTime = baseRecharge * (1f - cdr);
            float now = GetGameTime();
            if (now - lastRecharge >= rechargeTime)
            {
                lastRecharge = now;
                kits = System.Math.Min(maxKits, kits + 1);
            }
        }
    }

    // AI for both H-28G Evolution Turret and H-28Q Apex Turret.
    public class HeimerdingerTurretAI : BuffScript
    {
        private readonly int qRank;
        private readonly bool upgraded;
        private readonly int rRank;
        private float lastAttack;
        private float beamCharge;
        private float lastBeamChargeTick;
        private float outOfRangeTime;

        public HeimerdingerTurretAI(int qRank = 1, bool upgraded = false, int rRank = 1)
        {
            this.qRank = qRank;
            this.upgraded = upgraded;
            this.rRank = rRank;
        }

        public override bool OnAllowAdd(ObjAIBase source, BuffType type, string name, int stacks, ref float duration)
        {
            // H-28Q Apex Turret is immune to disables.
            if (upgraded && type is BuffType.STUN or BuffType.SNARE or BuffType.SILENCE or BuffType.TAUNT or BuffType.FEAR or BuffType.CHARM or BuffType.SUPPRESSION or BuffType.KNOCKUP or BuffType.KNOCKBACK)
            {
                return false;
            }
            return true;
        }

        public override void OnActivate()
        {
            lastAttack = GetGameTime();
            lastBeamChargeTick = lastAttack;
            beamCharge = upgraded ? 50f : 0f;
            string fx = upgraded ? "Heimerdinger_Base_R_MegaTurret_Cas.troy" : "Heimerdinger_Base_Q_Turret_Spawn.troy";
            SpellEffectCreate(out _, out _, fx, default, attacker.Team, 150, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            if (IsDead(owner) || attacker == null)
            {
                return;
            }

            float now = GetGameTime();
            // Non-upgraded turrets shut down if Heimerdinger is > 1000 units away for 8s.
            if (!upgraded)
            {
                if (IsDead(attacker) || DistanceBetweenObjects(owner, attacker) > 1000f)
                {
                    if (outOfRangeTime <= 0f) outOfRangeTime = now;
                    if (now - outOfRangeTime >= 8f)
                    {
                        Spells.HeimerdingerKit.KillUnit(owner, attacker);
                        return;
                    }
                    return;
                }
                outOfRangeTime = 0f;
            }

            // Passive beam charge: +6.25%/s for normal turret (16s), +20%/s for Apex Turret.
            float dt = now - lastBeamChargeTick;
            if (dt >= 0.25f)
            {
                lastBeamChargeTick = now;
                beamCharge = System.Math.Min(100f, beamCharge + dt * (upgraded ? 20f : 6.25f));
            }

            // Fire beam when charged >= 100% and an enemy is within 1000 units.
            if (beamCharge >= 100f)
            {
                AttackableUnit? beamTarget = FindTarget(1000f);
                if (beamTarget != null)
                {
                    beamCharge = 0f;
                    FireBeam(beamTarget.Position3D);
                    return;
                }
            }

            // Cannon auto-attack every 0.57s (~1.75 AS) within 525 range.
            if (now - lastAttack < 0.57f)
            {
                return;
            }
            AttackableUnit? cannonTarget = FindTarget(525f);
            if (cannonTarget == null)
            {
                return;
            }
            lastAttack = now;
            FaceDirection(owner, cannonTarget.Position3D);

            if (owner is ObjAIBase turret)
            {
                turret.Spells[(int)SpellSlotType.BasicAttackNormalSlots].TryCast(cannonTarget, cannonTarget.Position3D,
                    cannonTarget.Position3D, 1, true, true);
            }
            beamCharge = System.Math.Min(100f, beamCharge + (upgraded ? 20f : qRank));
        }

        public override void OnDeactivate(bool expired)
        {
            if (upgraded && !IsDead(owner))
            {
                SpellEffectCreate(out _, out _, "Heimerdinger_Base_R_MegaTurret_Die.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
                Spells.HeimerdingerKit.KillUnit(owner, attacker);
            }
        }

        private AttackableUnit? FindTarget(float range)
        {
            // Whatever Heimerdinger is attacking comes first, then champions, then the nearest unit.
            AttackableUnit? preferred = attacker.TargetUnit;
            if (preferred != null && ApiFunctionManager.IsValidEnemyTarget(attacker, preferred)
                && DistanceBetweenObjects(owner, preferred) <= range)
            {
                return preferred;
            }

            AttackableUnit? best = null;
            float bestDist = float.MaxValue;
            foreach (var unit in GetUnitsInArea(attacker, owner.Position3D, range, Spells.HeimerdingerKit.Enemies, default, true))
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(attacker, unit)) continue;
                float d = DistanceBetweenObjects(owner, unit);
                // Prioritize champions over minions.
                if ((unit is Champion && best is not Champion) || (unit is Champion == best is Champion && d < bestDist))
                {
                    best = unit;
                    bestDist = d;
                }
            }
            return best;
        }

        private void FireBeam(Vector3 targetPos)
        {
            FaceDirection(owner, targetPos);
            Vector2 start = owner.Position;
            Vector2 dir = new Vector2(targetPos.X - start.X, targetPos.Z - start.Y);
            if (dir.LengthSquared() < 0.01f) return;
            Vector2 end2D = start + Vector2.Normalize(dir) * 1000f;
            Vector3 end = new Vector3(end2D.X, owner.Position3D.Y, end2D.Y);
            // Cast through Heimerdinger: the turret's own spell slots are never ticked, so they stay disabled.
            int slot = upgraded ? Spells.HeimerdingerKit.ApexBeamSlot : Spells.HeimerdingerKit.BeamSlot;
            SpellCast(attacker, default, end, end, slot, SpellSlotType.ExtraSlots, 1, true, true, false, false, false, true, owner.Position3D);
        }
    }

    public class HeimerdingerWUltBarrage : BuffScript
    {
        private readonly Vector3 targetPos;
        private readonly int rank;
        private int wavesFired;
        private float lastWave;

        public HeimerdingerWUltBarrage(Vector3 targetPos, int rank)
        {
            this.targetPos = targetPos;
            this.rank = rank;
        }

        public override void OnActivate()
        {
            wavesFired = 0;
            lastWave = GetGameTime() - 0.2f;
            FireNext();
        }

        public override void OnUpdateActions()
        {
            float now = GetGameTime();
            if (wavesFired < 4 && now - lastWave >= 0.18f)
            {
                FireNext();
            }
        }

        private void FireNext()
        {
            if (owner is not ObjAIBase heimer || IsDead(heimer)) return;
            lastWave = GetGameTime();
            wavesFired++;
            Spells.HeimerdingerKit.FireMicroRocketWave(heimer, targetPos, rank, true);
        }
    }

    public class HeimerdingerEGrenadeFlight : BuffScript
    {
        public override void OnDeactivate(bool expired) => Spells.HeimerdingerKit.KillUnit(owner, attacker);
    }

    public class HeimerdingerESlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HeimerdingerESlow",
            BuffTextureName = "Heimerdinger_E1.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        private readonly float slowMod;

        public HeimerdingerESlow(float slowMod = -0.35f)
        {
            this.slowMod = slowMod;
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slowMod);
        }
    }

    public class HeimerdingerR : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Heimerdinger_Base_R_Antenna_Glow.troy" },
            BuffName = "HeimerdingerR",
            BuffTextureName = "Heimerdinger_R.dds",
        };

        private static readonly Dictionary<uint, HeimerdingerR> Instances = new();

        static HeimerdingerR()
        {
            ApiEventManager.OnAnyChampionSwap += c => Instances.Remove(c.NetId);
        }
        private readonly int rank;
        public bool ConsumedBySpell;

        public HeimerdingerR(int rank = 1)
        {
            this.rank = rank;
        }

        public static void MarkConsumed(uint netId)
        {
            if (Instances.TryGetValue(netId, out var inst))
            {
                inst.ConsumedBySpell = true;
            }
        }

        public override void OnActivate()
        {
            Instances[owner.NetId] = this;
            if (owner is not ObjAIBase heimer) return;
            SpellEffectCreate(out _, out _, "Heimerdinger_Base_R_Cast.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, heimer, false, heimer, default, default, heimer, default, default, true, false, false, false, false);
            // Make Q, W, and E free while UPGRADE!!! is active.
            SetPARCostInc(heimer, 0, SpellSlotType.SpellSlots, -100f, PrimaryAbilityResourceType.MANA);
            SetPARCostInc(heimer, 1, SpellSlotType.SpellSlots, -120f, PrimaryAbilityResourceType.MANA);
            SetPARCostInc(heimer, 2, SpellSlotType.SpellSlots, -100f, PrimaryAbilityResourceType.MANA);
        }

        public override void OnDeactivate(bool expired)
        {
            Instances.Remove(owner.NetId);
            if (owner is not ObjAIBase heimer) return;
            SetPARCostInc(heimer, 0, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
            SetPARCostInc(heimer, 1, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
            SetPARCostInc(heimer, 2, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);

            if (ConsumedBySpell)
            {
                int r = System.Math.Clamp(rank, 1, 3);
                float baseCd = heimer.Spells.R.Data.Cooldown[r] > 0 ? heimer.Spells.R.Data.Cooldown[r] : (100f - (r - 1) * 15f);
                float cdr = System.Math.Clamp(-GetPercentCooldownMod(heimer), 0f, 0.4f);
                SetSlotSpellCooldownTime(heimer, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, baseCd * (1f - cdr));
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptHeimerdinger : CharScript
    {
        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            SetSpell(owner, Spells.HeimerdingerKit.BeamSlot, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, "HeimerdingerTurretEnergyBlast");
            SetSpell(owner, Spells.HeimerdingerKit.ApexBeamSlot, SpellSlotType.ExtraSlots, SpellbookType.SPELLBOOK_CHAMPION, "HeimerdingerTurretBigEnergyBlast");
            AddBuff(owner, owner, new Buffs.HeimerdingerPassive(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
