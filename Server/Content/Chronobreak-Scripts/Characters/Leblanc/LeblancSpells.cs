// Patch 4.20 Gold Standard implementation for LeBlanc.
// Numbers come from 4.20 spell data (Leblanc.ini, LeblancChaosOrb.ini, LeblancSlide.ini,
// LeblancSoulShackle.ini, LeblancMimic.ini). EffectNAmount is 1-indexed ([1..5]).
using System;
using System.Collections.Generic;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class LeblancKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static readonly Dictionary<uint, string> LastMimicSpell = new();
        public static readonly Dictionary<uint, Vector3> WReturnPos = new();
        public static readonly Dictionary<uint, Vector3> RWReturnPos = new();

        static LeblancKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                LastMimicSpell.Remove(c.NetId);
                WReturnPos.Remove(c.NetId);
                RWReturnPos.Remove(c.NetId);
            };
        }

        public static bool IsBuilding(AttackableUnit unit) =>
            unit is BaseTurret || unit is ObjBuilding;

        public static Vector3 ClampPoint(Vector3 start, Vector3 end, float maxDist)
        {
            Vector3 delta = end - start;
            delta.Y = 0;
            float len = delta.Length();
            if (len > maxDist && len > 1f)
            {
                end = start + (delta / len) * maxDist;
            }
            end.Y = start.Y;
            return end;
        }

        public static void SetMimicSpell(ObjAIBase leblanc, string mimicSpellName)
        {
            LastMimicSpell[leblanc.NetId] = mimicSpellName;
            if (leblanc.Spells.R.Level <= 0)
            {
                return;
            }
            // Do not overwrite R while Mimic: Distortion Return is active.
            if (GetBuffCountFromCaster(leblanc, leblanc, nameof(Buffs.LeblancSlideM)) > 0)
            {
                return;
            }
            float cd = GetSlotSpellCooldownTime(leblanc, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            SetSpell(leblanc, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, mimicSpellName);
            if (cd > 0f)
            {
                SetSlotSpellCooldownTimeVer2(cd, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, leblanc, false);
            }
        }

        // Consumes any active Sigil of Malice (Q) or Mimic: Sigil of Malice (RQ) mark on target.
        public static void TriggerMarks(ObjAIBase leblanc, AttackableUnit target)
        {
            if (target.Stats.IsDead)
            {
                return;
            }
            if (GetBuffCountFromCaster(target, leblanc, nameof(Buffs.LeblancChaosOrb)) > 0)
            {
                SpellBuffRemove(target, nameof(Buffs.LeblancChaosOrb), leblanc, 0);
                var qData = leblanc.Spells.Q.Data;
                int rank = Math.Clamp(leblanc.Spells.Q.Level, 1, 5);
                float dmg = qData.Effect2Amount[rank] + GetFlatMagicDamageMod(leblanc) * qData.Coefficient2;
                ApplyDamage(leblanc, target, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                    1, 0, 0, false, false, leblanc);
                SpellEffectCreate(out _, out _, "LeBlanc_Base_Q_tar.troy", default, GetTeamID_CS(leblanc), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, leblanc, false, target, default, default, target, default, default, true);
            }
            if (GetBuffCountFromCaster(target, leblanc, nameof(Buffs.LeblancChaosOrbM)) > 0)
            {
                SpellBuffRemove(target, nameof(Buffs.LeblancChaosOrbM), leblanc, 0);
                float dmg = GetMimicQE(leblanc);
                ApplyDamage(leblanc, target, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                    1, 0, 0, false, false, leblanc);
                SpellEffectCreate(out _, out _, "LeBlanc_Base_RQ_tar.troy", default, GetTeamID_CS(leblanc), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, leblanc, false, target, default, default, target, default, default, true);
            }
        }

        public static void DistortionBlast(ObjAIBase leblanc, float damage, string fx)
        {
            Vector3 land = GetUnitPosition(leblanc);
            SpellEffectCreate(out _, out _, fx, default, GetTeamID_CS(leblanc), 10, 0,
                TeamId.TEAM_UNKNOWN, default, leblanc, false, default, default, land, default, default, land, true);
            foreach (AttackableUnit unit in GetUnitsInArea(leblanc, land, 250f, Enemies, default, true))
            {
                if (unit.Stats.IsDead || ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                TriggerMarks(leblanc, unit);
                ApplyDamage(leblanc, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, leblanc);
            }
        }

        public static float GetMimicQE(ObjAIBase leblanc)
        {
            int rRank = Math.Clamp(leblanc.Spells.R.Level, 1, 3);
            float[] baseDmg = { 0f, 100f, 200f, 300f };
            return baseDmg[rRank] + GetFlatMagicDamageMod(leblanc) * 0.65f;
        }

        public static float GetMimicW(ObjAIBase leblanc)
        {
            int rRank = Math.Clamp(leblanc.Spells.R.Level, 1, 3);
            float[] baseDmg = { 0f, 150f, 300f, 450f };
            return baseDmg[rRank] + GetFlatMagicDamageMod(leblanc) * 0.975f;
        }

        public static float GetMimicCooldown(ObjAIBase leblanc)
        {
            int rRank = Math.Clamp(leblanc.Spells.R.Level, 1, 3);
            float[] cds = { 40f, 40f, 32f, 24f };
            return Math.Max(1f, cds[rRank] * (1f + GetPercentCooldownMod(leblanc)));
        }

        internal static bool WantsReturn(ObjAIBase lb, bool isMimic, AttackableUnit? target)
        {
            var dict = isMimic ? RWReturnPos : WReturnPos;
            if (!dict.TryGetValue(lb.NetId, out Vector3 pad))
            {
                return false;
            }
            // Don't cancel Distortion mid-dash before the landing blast lands.
            if (GetBuffCountFromCaster(lb, lb, nameof(Buffs.LeblancSlideMove)) > 0)
            {
                return false;
            }

            Vector2 lbPos = lb.Position;
            Vector2 padPos = pad.ToVector2();
            float hp = GetHealthPercent(lb);

            int enemiesNearMe = 0;
            int enemiesInMelee = 0;
            float closestToMe = float.MaxValue;
            foreach (var u in GetUnitsInArea(lb, lb.Position3D, 450f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (u.Stats.IsDead) continue;
                enemiesNearMe++;
                float d = Vector2.Distance(lbPos, u.Position);
                if (d < closestToMe) closestToMe = d;
                if (d <= 325f) enemiesInMelee++;
            }

            int enemiesNearPad = 0;
            float closestToPad = float.MaxValue;
            foreach (var u in GetUnitsInArea(lb, pad, 450f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (u.Stats.IsDead) continue;
                enemiesNearPad++;
                float d = Vector2.Distance(padPos, u.Position);
                if (d < closestToPad) closestToPad = d;
            }

            bool underEnemyTurret = false;
            foreach (var t in GetUnitsInArea(lb, lb.Position3D, 800f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (!t.Stats.IsDead) { underEnemyTurret = true; break; }
            }
            bool padUnderTurret = false;
            foreach (var t in GetUnitsInArea(lb, pad, 800f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (!t.Stats.IsDead) { padUnderTurret = true; break; }
            }

            bool padSafer = !padUnderTurret
                && (enemiesNearPad < enemiesNearMe || (enemiesNearPad == enemiesNearMe && closestToPad > closestToMe + 120f));

            if (hp < 0.40f && padSafer)
            {
                return true;
            }
            if (underEnemyTurret && !padUnderTurret)
            {
                return true;
            }
            if (enemiesNearMe >= 2 && padSafer)
            {
                return true;
            }

            bool qOnCd = lb.Spells.Q.Level == 0 || lb.Spells.Q.CurrentCooldown > 0.25f;
            bool eOnCd = lb.Spells.E.Level == 0 || lb.Spells.E.CurrentCooldown > 0.25f;
            if (qOnCd && eOnCd && enemiesInMelee > 0 && padSafer)
            {
                return true;
            }

            return false;
        }
    }

    // Passive spell slot placeholder (Mirror Image handled in CharScriptLeblanc).
    public class LeblancPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // Q — Sigil of Malice: Deals magic damage and marks target for 3.5s.
    public class LeblancChaosOrb : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            return data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void SelfExecute()
        {
            LeblancKit.SetMimicSpell(owner, nameof(LeblancChaosOrbM));
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            BreakSpellShields(target);
            LeblancKit.TriggerMarks(owner, target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);
            AddBuff(owner, target, new Buffs.LeblancChaosOrb(), 1, 1, 3.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            SpellEffectCreate(out _, out _, "LeBlanc_Base_Q_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true);
        }
    }

    // W — Distortion: Dashes up to 600 units, deals AoE magic damage, allows recast within 4s to return.
    public class LeblancSlide : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            return data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void SelfExecute()
        {
            LeblancKit.SetMimicSpell(owner, nameof(LeblancSlideM));

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float cooldown = data.Cooldown[rank] * (1f + GetPercentCooldownMod(owner));

            Vector3 start = GetUnitPosition(owner);
            Vector3 dest = LeblancKit.ClampPoint(start, GetCastSpellTargetPos(spell), 600f);
            Vector3 delta = dest - start;
            delta.Y = 0;
            float dist = delta.Length();

            LeblancKit.WReturnPos[owner.NetId] = start;
            AddBuff(owner, owner, new Buffs.LeblancSlide(start, cooldown), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            FaceDirection(owner, dest);
            SpellEffectCreate(out _, out _, "LeBlanc_Base_W_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, start, default, default, start, true);
            // The landing blast waits for the dash to arrive; an interrupted dash deals nothing.
            var landing = new Buffs.LeblancSlideMove(damage, "LeBlanc_Base_W_aoe_impact.troy");
            if (dist > 1f)
            {
                AddBuff(owner, owner, landing, 1, 1, 1f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                // consideredCC: a spell cast in flight would end the dash early and lose the blast.
                owner.DashToLocation(dest.ToVector2(), 1600f, 0, false, consideredCC: true);
            }
            else
            {
                LeblancKit.DistortionBlast(owner, damage, "LeBlanc_Base_W_aoe_impact.troy");
            }
        }
    }

    // W Recast — Distortion Return: Teleports back to saved W pad.
    public class LeblancSlideReturn : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape;
        public override bool? BotWantsRecast(AttackableUnit? target) =>
            LeblancKit.WantsReturn(owner, false, target);
        public override bool? BotWantsCast(AttackableUnit target) =>
            BotWantsRecast(target == owner ? null : target);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void SelfExecute()
        {
            if (LeblancKit.WReturnPos.TryGetValue(owner.NetId, out Vector3 ret))
            {
                SpellEffectCreate(out _, out _, "LeBlanc_Base_W_return_activation.troy", default, GetTeamID_CS(owner),
                    10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, GetUnitPosition(owner), default, default, GetUnitPosition(owner), true);
                TeleportToPosition(owner, ret);
            }
            SpellBuffRemove(owner, nameof(Buffs.LeblancSlide), owner, 0);
        }
    }

    // E — Ethereal Chains: Line missile that tethers, slows by 25%, and roots + deals 2nd damage after 1.5s.
    public class LeblancSoulShackle : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            return data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void SelfExecute()
        {
            LeblancKit.SetMimicSpell(owner, nameof(LeblancSoulShackleM));
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || LeblancKit.IsBuilding(target))
            {
                return;
            }
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float duration = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 1.5f;

            BreakSpellShields(target);
            LeblancKit.TriggerMarks(owner, target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);
            AddBuff(owner, target, new Buffs.LeblancSoulShackle(damage, duration, false), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            SpellEffectCreate(out _, out _, "LeBlanc_Base_E_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true);

            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // R — Mimic: Base slot before a basic ability is cast; dynamically swapped to ChaosOrbM / SlideM / SoulShackleM.
    public class LeblancMimic : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target) =>
            LeblancKit.LastMimicSpell.TryGetValue(owner.NetId, out string mimic) && mimic == nameof(LeblancSlideM)
                ? LeblancKit.GetMimicW(owner)
                : LeblancKit.GetMimicQE(owner);
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => LeblancKit.LastMimicSpell.ContainsKey(owner.NetId);

        public override void SelfExecute()
        {
            if (LeblancKit.LastMimicSpell.TryGetValue(owner.NetId, out string mimic))
            {
                LeblancKit.SetMimicSpell(owner, mimic);
            }
        }
    }

    // ExtraSpell1 — Mimic: Sigil of Malice (100/200/300 + 0.65 AP per instance).
    public class LeblancChaosOrbM : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target) => LeblancKit.GetMimicQE(owner);
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            float damage = LeblancKit.GetMimicQE(owner);
            BreakSpellShields(target);
            LeblancKit.TriggerMarks(owner, target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);
            AddBuff(owner, target, new Buffs.LeblancChaosOrbM(), 1, 1, 3.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            SpellEffectCreate(out _, out _, "LeBlanc_Base_RQ_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true);
        }
    }

    // ExtraSpell2 — Mimic: Distortion (150/300/450 + 0.975 AP, swaps R to LeblancSlideReturnM for 4s).
    public class LeblancSlideM : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target) => LeblancKit.GetMimicW(owner);
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void SelfExecute()
        {
            float damage = LeblancKit.GetMimicW(owner);
            float cooldown = LeblancKit.GetMimicCooldown(owner);

            Vector3 start = GetUnitPosition(owner);
            Vector3 dest = LeblancKit.ClampPoint(start, GetCastSpellTargetPos(spell), 600f);
            Vector3 delta = dest - start;
            delta.Y = 0;
            float dist = delta.Length();

            LeblancKit.RWReturnPos[owner.NetId] = start;
            AddBuff(owner, owner, new Buffs.LeblancSlideM(start, cooldown), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            FaceDirection(owner, dest);
            SpellEffectCreate(out _, out _, "LeBlanc_Base_RW_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, start, default, default, start, true);
            // The landing blast waits for the dash to arrive; an interrupted dash deals nothing.
            var landing = new Buffs.LeblancSlideMove(damage, "LeBlanc_Base_RW_aoe_impact.troy");
            if (dist > 1f)
            {
                AddBuff(owner, owner, landing, 1, 1, 1f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                // consideredCC: a spell cast in flight would end the dash early and lose the blast.
                owner.DashToLocation(dest.ToVector2(), 1600f, 0, false, consideredCC: true);
            }
            else
            {
                LeblancKit.DistortionBlast(owner, damage, "LeBlanc_Base_RW_aoe_impact.troy");
            }
        }
    }

    // R Recast — Mimic: Distortion Return.
    public class LeblancSlideReturnM : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape;
        public override bool? BotWantsRecast(AttackableUnit? target) =>
            LeblancKit.WantsReturn(owner, true, target);
        public override bool? BotWantsCast(AttackableUnit target) =>
            BotWantsRecast(target == owner ? null : target);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void SelfExecute()
        {
            if (LeblancKit.RWReturnPos.TryGetValue(owner.NetId, out Vector3 ret))
            {
                SpellEffectCreate(out _, out _, "LeBlanc_Base_W_return_activation.troy", default, GetTeamID_CS(owner),
                    10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, GetUnitPosition(owner), default, default, GetUnitPosition(owner), true);
                TeleportToPosition(owner, ret);
            }
            SpellBuffRemove(owner, nameof(Buffs.LeblancSlideM), owner, 0);
        }
    }

    // ExtraSpell3 — Mimic: Ethereal Chains (100/200/300 + 0.65 AP per instance, 1.5s root).
    public class LeblancSoulShackleM : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target) => LeblancKit.GetMimicQE(owner);
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || LeblancKit.IsBuilding(target))
            {
                return;
            }
            float damage = LeblancKit.GetMimicQE(owner);
            BreakSpellShields(target);
            LeblancKit.TriggerMarks(owner, target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);
            AddBuff(owner, target, new Buffs.LeblancSoulShackleM(damage), 1, 1, 1.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            SpellEffectCreate(out _, out _, "LeBlanc_Base_RE_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true);

            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }
}

namespace Buffs
{
    public class LeblancPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeblancPassive",
            BuffTextureName = "LeblancMirrorImage.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class LeblancPassiveCooldown : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeblancPassiveCooldown",
            BuffTextureName = "LeblancMirrorImage.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class LeblancPassiveStealth : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeblancPassiveStealth",
            BuffTextureName = "LeblancMirrorImage.dds",
        };

        public override void OnActivate() => SetStealthed(owner, true);
        public override void OnUpdateStats() => SetStealthed(owner, true);
        public override void OnDeactivate(bool expired) => SetStealthed(owner, false);
    }

    public class LeblancMI : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeblancMI",
            BuffTextureName = "LeblancMirrorImage.dds",
        };

        private EffectEmitter image;

        // Only her own team may see which one is the copy.
        public override void OnActivate()
        {
            SpellEffectCreate(out image, out _, "LeBlanc_Base_P_Image.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, GetTeamID_CS(owner), default,
                owner, false, owner, default, default, owner, default, default, false);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            // Mirror Image deals no damage.
            damageAmount = 0f;
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(image);
            Vector3 pos = GetUnitPosition(owner);
            SpellEffectCreate(out _, out _, "LeBlanc_Base_P_imageDeath.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos, default, default, pos, true);
        }
    }

    public class LeblancChaosOrb : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "LeBlanc_Base_Q_tar.troy" },
            BuffName = "LeblancChaosOrb",
            BuffTextureName = "LeblancMarkOfSilence.dds",
        };
    }

    public class LeblancChaosOrbM : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "LeBlanc_Base_RQ_tar.troy" },
            BuffName = "LeblancChaosOrbM",
            BuffTextureName = "LeblancMarkOfSilenceM.dds",
        };
    }

    public class LeblancSlideMove : BuffScript
    {
        private readonly float damage;
        private readonly string impactFx;

        public LeblancSlideMove(float damage = 0f, string impactFx = "")
        {
            this.damage = damage;
            this.impactFx = impactFx;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeblancSlideMove",
        };

        public override void OnMoveSuccess()
        {
            if (!owner.Stats.IsDead)
            {
                Spells.LeblancKit.DistortionBlast((ObjAIBase)owner, damage, impactFx);
            }
        }

        public override void OnMoveEnd() => SpellBuffRemoveCurrent(owner);
    }

    public class LeblancSlide : BuffScript
    {
        private readonly Vector3 padPos;
        private readonly float cooldown;
        private EffectEmitter padFx;
        private float startTime;

        public LeblancSlide(Vector3 padPos = default, float cooldown = 18f)
        {
            this.padPos = padPos;
            this.cooldown = cooldown;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeblancSlide",
            BuffTextureName = "LeblancDisplacement.dds",
        };

        public override void OnActivate()
        {
            startTime = GetTime();
            SpellEffectCreate(out padFx, out _, "LeBlanc_Base_W_return_indicator.troy", default, GetTeamID_CS(owner),
                10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, padPos, default, default, padPos, false);
            SetSpell((ObjAIBase)owner, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.LeblancSlideReturn));
            SetSlotSpellCooldownTimeVer2(0.2f, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, (ObjAIBase)owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (padFx != null) SpellEffectRemove(padFx);
            var lb = (ObjAIBase)owner;
            float elapsed = GetTime() - startTime;
            float remainingCd = Math.Max(0.25f, cooldown - elapsed);
            SetSpell(lb, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.LeblancSlide));
            SetSlotSpellCooldownTimeVer2(remainingCd, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, lb, false);
        }
    }

    public class LeblancSlideM : BuffScript
    {
        private readonly Vector3 padPos;
        private readonly float cooldown;
        private EffectEmitter padFx;
        private float startTime;

        public LeblancSlideM(Vector3 padPos = default, float cooldown = 40f)
        {
            this.padPos = padPos;
            this.cooldown = cooldown;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "LeblancSlideM",
            BuffTextureName = "LeblancDisplacementM.dds",
        };

        public override void OnActivate()
        {
            startTime = GetTime();
            SpellEffectCreate(out padFx, out _, "LeBlanc_Base_RW_return_indicator.troy", default, GetTeamID_CS(owner),
                10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, padPos, default, default, padPos, false);
            SetSpell((ObjAIBase)owner, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.LeblancSlideReturnM));
            SetSlotSpellCooldownTimeVer2(0.2f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, (ObjAIBase)owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (padFx != null) SpellEffectRemove(padFx);
            var lb = (ObjAIBase)owner;
            float elapsed = GetTime() - startTime;
            float remainingCd = Math.Max(0.25f, cooldown - elapsed);
            string restoreSpell = Spells.LeblancKit.LastMimicSpell.TryGetValue(lb.NetId, out string s)
                ? s : nameof(Spells.LeblancSlideM);
            SetSpell(lb, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, restoreSpell);
            SetSlotSpellCooldownTimeVer2(remainingCd, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, lb, false);
        }
    }

    public class LeblancSoulShackle : BuffScript
    {
        private readonly float secondDamage;
        private readonly float rootDuration;
        private readonly bool isMimic;
        private bool broken;

        public LeblancSoulShackle(float secondDamage = 40f, float rootDuration = 1.5f, bool isMimic = false)
        {
            this.secondDamage = secondDamage;
            this.rootDuration = rootDuration;
            this.isMimic = isMimic;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "LeBlanc_Base_E_buf.troy" },
            BuffName = "LeblancSoulShackle",
            BuffTextureName = "LeblancConjureChains.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        private EffectEmitter tether;

        public override void OnActivate()
        {
            string fx = isMimic ? "LeBlanc_Base_RE_chain.troy" : "LeBlanc_Base_E_chain.troy";
            SpellEffectCreate(out tether, out _, fx, default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default,
                owner, false, attacker, "root", default, owner, "spine", default, false);
        }

        public override void OnUpdateStats()
        {
            // The two chains' slows do not stack.
            if (!isMimic || !owner.HasBuff(nameof(LeblancSoulShackle)))
            {
                IncPercentMultiplicativeMovementSpeedMod(owner, -0.25f);
            }
        }

        public override void OnUpdateActions()
        {
            if (attacker == null || attacker.Stats.IsDead || owner.Stats.IsDead)
            {
                broken = true;
                SpellBuffRemoveCurrent(owner);
                return;
            }
            if (DistanceBetweenObjects(attacker, owner) > 1000f)
            {
                broken = true;
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(tether);
            if (!expired || broken || attacker == null || attacker.Stats.IsDead || owner.Stats.IsDead)
            {
                return;
            }
            BreakSpellShields(owner);
            Spells.LeblancKit.TriggerMarks(attacker, owner);
            ApplyDamage(attacker, owner, secondDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, attacker);
            AddBuff(attacker, owner, new LeblancSoulShackleNet(isMimic), 1, 1, rootDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.SNARE, 0, true, false, false);
        }
    }

    public class LeblancSoulShackleM : LeblancSoulShackle
    {
        public LeblancSoulShackleM(float secondDamage = 100f) : base(secondDamage, 1.5f, true) { }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "LeBlanc_Base_E_buf.troy" },
            BuffName = "LeblancSoulShackleM",
            BuffTextureName = "LeblancConjureChains.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };
    }

    public class LeblancSoulShackleNet : BuffScript
    {
        private readonly bool isMimic;

        public LeblancSoulShackleNet(bool isMimic = false) => this.isMimic = isMimic;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "LeBlanc_Base_E_indicator.troy" },
            BuffName = "LeblancSoulShackleNet",
            BuffTextureName = "LeblancConjureChains.dds",
            PopupMessage = new[] { "game_floatingtext_Snared" },
        };

        public override void OnActivate()
        {
            SetCanMove(owner, false);
            SetRooted(owner, true);
            string fx = isMimic ? "LeBlanc_Base_RE_tar_02.troy" : "LeBlanc_Base_E_tar_02.troy";
            SpellEffectCreate(out _, out _, fx, default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, attacker, false, owner, default, default, owner, default, default, true);
        }

        public override void OnUpdateStats()
        {
            SetCanMove(owner, false);
            SetRooted(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
            SetRooted(owner, false);
        }
    }
}

namespace CharScripts
{
    public class CharScriptLeblanc : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [0, 1, 2, 3]; // Q -> W -> E -> R
        public override int[]? BotSkillOrder => [1, 0, 2];      // Max W -> Q -> E
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.LeblancPassive(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnLevelUpSpell(int slot)
        {
            // When R is first leveled, if LeBlanc has already cast a basic spell, swap R immediately.
            if (slot == 3 && Spells.LeblancKit.LastMimicSpell.TryGetValue(owner.NetId, out string mimic))
            {
                Spells.LeblancKit.SetMimicSpell(owner, mimic);
            }
        }

        public override void OnTakeDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource)
        {
            if (owner is Pet || owner.Stats.IsDead || GetBuffCountFromCaster(owner, owner, nameof(Buffs.LeblancPassiveCooldown)) > 0)
            {
                return;
            }
            float maxHp = GetMaxHealth(owner);
            if (maxHp <= 0f)
            {
                return;
            }
            // The damage is already gone from her health here.
            float hpAfter = owner.Stats.CurrentHealth;
            if (hpAfter > 0f && (hpAfter / maxHp) < 0.4f)
            {
                AddBuff(owner, owner, new Buffs.LeblancPassiveCooldown(), 1, 1, 60f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                AddBuff(owner, owner, new Buffs.LeblancPassiveStealth(), 1, 1, 1f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INVISIBILITY, 0, true, false, false);

                Vector3 pos = GetUnitPosition(owner);
                SpellEffectCreate(out _, out _, "LeBlanc_Base_P_poof.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos, default, default, pos, true);
                Vector3 clonePos = GetPointByUnitFacingOffset(owner, 75f, 90f);
                Pet clone = CloneUnitPet(owner, nameof(Buffs.LeblancMI), 8f, clonePos, 0, 0, true);
                if (clone != null)
                {
                    // Full health would give the copy away.
                    IncHealth(clone, hpAfter / maxHp * GetMaxHealth(clone) - GetHealth(clone), clone);
                }
            }
        }
    }
}
