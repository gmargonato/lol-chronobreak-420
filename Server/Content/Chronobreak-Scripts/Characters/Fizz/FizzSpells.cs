// Patch 4.20 Gold Standard implementation for Fizz.
// Numbers come from 4.20 spell data (Fizz.ini, FizzPiercingStrike.ini, FizzSeastonePassive.ini,
// FizzJump.ini, FizzJumpTwo.ini, FizzMarinerDoom.ini). EffectNAmount is 1-indexed ([1..5]).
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
    internal static class FizzKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public const SpellDataFlags EnemyChampions =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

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

        public static void DetonateShark(ObjAIBase fizz, Vector3 center, AttackableUnit attachedTarget, int rank)
        {
            var data = fizz.Spells.R.Data;
            int r = Math.Clamp(rank, 1, 3);
            float damage = data.Effect1Amount[r] + GetFlatMagicDamageMod(fizz) * data.Coefficient;
            float slow = -data.Effect2Amount[r] / 100f;
            float radius = data.CastRadius[r] > 0 ? data.CastRadius[r] : 350f;

            SpellEffectCreate(out _, out _, "Fizz_SharkSplash.troy", default, GetTeamID_CS(fizz), 10, 0,
                TeamId.TEAM_UNKNOWN, default, fizz, false, default, default, center, default, default, center, true);
            SpellEffectCreate(out _, out _, "Fizz_SharkSplash_Ground.troy", default, GetTeamID_CS(fizz), 10, 0,
                TeamId.TEAM_UNKNOWN, default, fizz, false, default, default, center, default, default, center, true);

            foreach (AttackableUnit unit in GetUnitsInArea(fizz, center, radius, Enemies, default, true))
            {
                if (unit.Stats.IsDead || IsBuilding(unit) || IsWard(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(fizz, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, fizz);
                AddBuff(fizz, unit, new Buffs.FizzMarinerDoomSlow(slow), 1, 1, 1.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);

                if (unit == attachedTarget)
                {
                    AddBuff(fizz, unit, new Buffs.FizzMarinerDoomKnockup(), 1, 1, 1.0f,
                        BuffAddType.REPLACE_EXISTING, BuffType.KNOCKUP, 0, true, false, false);
                }
                else
                {
                    MoveAway(unit, center, 600f, 15f, 225f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                        ForceMovementOrdersType.CANCEL_ORDER, 225f);
                }
            }
        }
    }

    // Passive spell slot placeholder (Nimble Fighter handled in CharScriptFizz).
    public class FizzPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Urchin Strike: Fixed 550-unit dash through target, dealing basic attack damage + magic damage and on-hits.
    public class FizzPiercingStrike : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float physDmg = GetTotalAttackDamage(owner);
            float magicDmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            return physDmg + magicDmg;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            // Breaks spell shields when the dash arrives, not at the cast.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetUnitPosition(target);
            Vector3 dir = targetPos - start;
            dir.Y = 0;
            float len = dir.Length();
            Vector3 dest = len > 1f ? start + (dir / len) * 550f : start;
            dest.Y = start.Y;

            FaceDirection(owner, dest);
            SpellEffectCreate(out _, out _, "Fizz_PiercingStrike.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);
            owner.DashToLocation(dest.ToVector2(), 1450f, 0, false, false);

            // The hit lands when Fizz reaches the target, not on the key press.
            ObjAIBase fizz = owner;
            CreateTimer(Math.Min(len, 550f) / 1450f, () =>
            {
                if (fizz.Stats.IsDead || target.Stats.IsDead)
                {
                    return;
                }
                float physDmg = GetTotalAttackDamage(fizz);
                float magicDmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(fizz) * data.Coefficient;

                SpellEffectCreate(out _, out _, "Fizz_PiercingStrike_tar.troy", default, GetTeamID_CS(fizz), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, fizz, false, target, default, default, target, default, default, true);

                BreakSpellShields(target);
                // Physical portion triggers on-hit effects (including Seastone Trident passive/active).
                ApplyDamage(fizz, target, physDmg, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK,
                    1, 0, 0, false, true, fizz);
                ApplyDamage(fizz, target, magicDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                    1, 0, 0, false, false, fizz);
            }, false, false);
        }
    }

    // W — Seastone Trident: Passive DoT handled in CharScriptFizz.OnHitUnit; Active grants bonus on-hit magic damage + Grievous Wounds for 5s.
    public class FizzSeastonePassive : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float activeBonus = data.Effect5Amount[rank] + ap * data.Coefficient2;
            float flatDot = data.Effect1Amount[rank] + ap * data.Coefficient;
            float missingPct = data.Effect2Amount[rank] / 100f;
            float missingHp = target?.Stats != null
                ? Math.Max(0f, target.Stats.HealthPoints.Total - target.Stats.CurrentHealth)
                : 0f;
            float dotTotal = flatDot + missingHp * missingPct;
            if (target != null && target is not Champion)
            {
                dotTotal = Math.Min(dotTotal, 300f);
            }
            // Active on-hit (~2 strikes in combo) + 3s missing-HP bleed.
            return activeBonus * 2f + dotTotal;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float duration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 5f;
            float bonusOnHit = data.Effect5Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient2;

            AddBuff(owner, owner, new Buffs.FizzSeastoneActive(bonusOnHit), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // E1 — Playful: Hop onto trident (untargetable for 0.75s), swap E to FizzJumpTwo; slam + slow if not recasted.
    public class FizzJump : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            return spell.Data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Peel | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Untargetable;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            // The slam breaks spell shields when it lands, not at the cast.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 start = GetUnitPosition(owner);
            Vector3 dest = FizzKit.ClampPoint(start, GetCastSpellTargetPos(spell), 400f);

            FaceDirection(owner, dest);
            SpellEffectCreate(out _, out _, "Fizz_Jump_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true);
            // The data's Idle3 is a standing idle; each phase of Playful has its own Spell3 clip.
            PlayAnimation("Spell3a", 0.75f, owner, false, true, false);

            owner.DashToLocation(dest.ToVector2(), 1100f, 0, false, false);

            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slow = -data.Effect2Amount[rank] / 100f;
            float cooldown = data.Cooldown[rank] * (1f + GetPercentCooldownMod(owner));

            AddBuff(owner, owner, new Buffs.FizzJump(damage, slow, cooldown), 1, 1, 0.75f,
                BuffAddType.REPLACE_EXISTING, BuffType.INVULNERABILITY, 0, true, false, false);
        }
    }

    // E2 — Trickster: Recast while on trident to hop again (400 range), dealing damage in smaller 270 radius (no slow).
    public class FizzJumpTwo : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            var eData = owner.Spells.E.Data;
            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            // Use FizzJump's 4.20 tooltip values (70/120/170/220/270 + 0.75 AP).
            float[] baseDmg = { 0f, 70f, 120f, 170f, 220f, 270f };
            float damage = baseDmg[rank] + GetFlatMagicDamageMod(owner) * 0.75f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 dest = FizzKit.ClampPoint(start, GetCastSpellTargetPos(spell), 400f);
            Vector3 delta = dest - start;
            delta.Y = 0;
            float dist = delta.Length();

            float travelTime = Math.Max(0.15f, dist / 1200f);
            // The hop keeps Fizz untargetable until he lands; ending Playful early skips its slam.
            AddBuff(owner, owner, new Buffs.FizzJumpHop(dest, damage), 1, 1, travelTime,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            SpellBuffRemove(owner, nameof(Buffs.FizzJump), owner, 0);
            PlayAnimation("Spell3d", 1f, owner, false, true, false);

            FaceDirection(owner, dest);
            if (dist > 1f)
            {
                owner.DashToLocation(dest.ToVector2(), 1200f, 0, false, false);
            }
        }
    }

    // ExtraSpell2 & ExtraSpell3 — TrickSlam slot placeholder (no CBProject-Converted fallback).
    public class FizzTrickSlam : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };
    }

    // R — Chum the Waters: Fires ExtraSpell5 (slot 4) FizzMarinerDoomMissile.
    public class FizzMarinerDoom : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 3);
            return spell.Data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "FizzMarinerDoomMissile", Range: 1275, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Champions);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 end = FizzKit.ClampPoint(start, GetCastSpellTargetPos(spell), 1275f);
            FaceDirection(owner, end);
            SpellCast(owner, default, end, end, 4, SpellSlotType.ExtraSlots, level,
                true, true, false, false, false, false, default);
        }
    }

    // ExtraSpell5 — Chum the Waters missile: attaches to first enemy champion or drops fish on ground for 1.5s.
    public class FizzMarinerDoomMissile : SpellScript
    {
        private bool attached;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            attached = false;
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (attached || target is not Champion || target.Team == owner.Team || target.Stats.IsDead)
            {
                return;
            }
            attached = true;
            var rData = owner.Spells.R.Data;
            int rank = Math.Clamp(owner.Spells.R.Level, 1, 3);
            float slow = -rData.Effect2Amount[rank] / 100f;
            float delay = rData.Effect3Amount[rank] > 0 ? rData.Effect3Amount[rank] : 1.5f;

            AddBuff(owner, target, new Buffs.FizzMarinerDoomBomb(rank, slow, delay), 1, 1, delay,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);

            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }

        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition)
        {
            if (attached)
            {
                return;
            }
            var rData = owner.Spells.R.Data;
            int rank = Math.Clamp(owner.Spells.R.Level, 1, 3);
            float slow = -rData.Effect2Amount[rank] / 100f;
            float delay = rData.Effect3Amount[rank] > 0 ? rData.Effect3Amount[rank] : 1.5f;

            AddBuff(owner, owner, new Buffs.FizzMarinerDoomGround(missileEndPosition, rank, slow, delay), 1, 1, delay,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class FizzPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FizzPassive",
            BuffTextureName = "FizzPassive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public static float GetDamageReduction(ObjAIBase fizz)
        {
            int lvl = Math.Clamp(GetLevel(fizz), 1, 18);
            return 4f + 2f * ((lvl - 1) / 3); // 4/6/8/10/12/14 at levels 1/4/7/10/13/16
        }

        public override void OnActivate() => SetGhosted(owner, true);

        public override void OnUpdateStats()
        {
            SetGhosted(owner, true);
            SetBuffToolTipVar(1, GetDamageReduction((ObjAIBase)owner));
        }

        public override void OnBeingHit(ObjAIBase attacker, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, HitResult hitResult)
        {
            if (damageSource == DamageSource.DAMAGE_SOURCE_ATTACK && damageType == DamageType.DAMAGE_TYPE_PHYSICAL)
            {
                float dr = GetDamageReduction((ObjAIBase)owner);
                damageAmount = Math.Max(0f, damageAmount - dr);
            }
        }
    }

    public class FizzSeastoneActive : BuffScript
    {
        private readonly float bonusOnHit;
        private EffectEmitter weaponFx;

        public FizzSeastoneActive(float bonusOnHit = 0f)
        {
            this.bonusOnHit = bonusOnHit;
        }

        public float BonusOnHit => bonusOnHit;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Fizz_SeastoneTrident.troy" },
            BuffName = "FizzSeastoneActive",
            BuffTextureName = "FizzSeastoneActive.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out weaponFx, out _, "Fizz_SeastonePassive_Weapon.troy", default, GetTeamID_CS(owner),
                10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "weapon", default, owner, default, default, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (weaponFx != null)
            {
                SpellEffectRemove(weaponFx);
            }
        }
    }

    public class FizzSeastoneDot : BuffScript
    {
        private readonly float flatTotal;
        private readonly float missingHpPct;
        private float nextTick;

        public FizzSeastoneDot(float flatTotal = 30f, float missingHpPct = 0.04f)
        {
            this.flatTotal = flatTotal;
            this.missingHpPct = missingHpPct;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Fizz_SeastonePassive.troy" },
            BuffName = "FizzSeastonePassive",
            BuffTextureName = "FizzSeastonePassive.dds",
        };

        public override void OnActivate()
        {
            nextTick = GetTime() + 0.5f;
        }

        public override void OnUpdateActions()
        {
            if (GetTime() < nextTick)
            {
                return;
            }
            nextTick += 0.5f;
            Tick();
        }

        public override void OnDeactivate(bool expired)
        {
            // The sixth tick falls due on the frame the bleed ends.
            if (expired && !owner.Stats.IsDead && GetTime() >= nextTick - 0.05f)
            {
                Tick();
            }
        }

        private void Tick()
        {
            float missingHp = Math.Max(0f, GetMaxHealth(owner) - owner.Stats.CurrentHealth);
            float total = flatTotal + missingHp * missingHpPct;
            if (owner is not Champion)
            {
                total = Math.Min(total, 300f);
            }
            float tickDmg = total / 6f;
            ApplyDamage(attacker, owner, tickDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PERIODIC,
                1, 0, 0, false, false, attacker);
        }
    }

    public class FizzGrievousWounds : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FizzGrievousWounds",
            BuffTextureName = "FizzSeastoneActive.dds",
            PopupMessage = new[] { "game_floatingtext_GrievousWounds" },
        };

        public override float OnHeal(float health) => health > 0 ? health * 0.5f : health;
    }

    public class FizzJump : BuffScript
    {
        private readonly float damage;
        private readonly float slow;
        private readonly float cooldown;

        public FizzJump(float damage = 70f, float slow = -0.4f, float cooldown = 16f)
        {
            this.damage = damage;
            this.slow = slow;
            this.cooldown = cooldown;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FizzJump",
            BuffTextureName = "FizzJump.dds",
        };

        public override void OnActivate()
        {
            // Untargetable, not invulnerable: damage already on Fizz (Ignite, poisons) keeps ticking.
            SetTargetable(owner, false);
            SetCanAttack(owner, false);
            SetCanMove(owner, false);
            SetGhosted(owner, true);
            // Perched on the trident once the hop's clip runs out.
            OverrideAnimation("Idle1", "Spell3b", owner);
            SetSpell((ObjAIBase)owner, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.FizzJumpTwo));
            SetSlotSpellCooldownTimeVer2(0.05f, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, (ObjAIBase)owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            var fizz = (ObjAIBase)owner;
            ClearOverrideAnimation("Idle1", owner);
            SetSpell(fizz, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.FizzJump));
            SetSlotSpellCooldownTimeVer2(Math.Max(0.5f, cooldown), 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, fizz, false);

            if (expired && !owner.Stats.IsDead)
            {
                Vector3 pos = GetUnitPosition(owner);
                PlayAnimation("Spell3c", 0, owner, false, false, false);
                SpellEffectCreate(out _, out _, "Fizz_TrickSlam.troy", default, GetTeamID_CS(fizz), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, fizz, false, default, default, pos, default, default, pos, true);
                foreach (AttackableUnit unit in GetUnitsInArea(fizz, pos, 330f, Spells.FizzKit.Enemies, default, true))
                {
                    if (unit.Stats.IsDead || Spells.FizzKit.IsBuilding(unit) || IsWard(unit))
                    {
                        continue;
                    }
                    BreakSpellShields(unit);
                    ApplyDamage(fizz, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, fizz);
                    AddBuff(fizz, unit, new FizzJumpSlow(slow), 1, 1, 2f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                    SpellEffectCreate(out _, out _, "Fizz_TrickSlam_tar.troy", default, GetTeamID_CS(fizz), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, fizz, false, unit, default, default, unit, default, default, true);
                }
            }
        }
    }

    // The second hop (Trickster): untargetable until landing, then the small slam.
    public class FizzJumpHop : BuffScript
    {
        private readonly Vector3 landPos;
        private readonly float damage;

        public FizzJumpHop(Vector3 landPos = default, float damage = 70f)
        {
            this.landPos = landPos;
            this.damage = damage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FizzJumpHop",
        };

        public override void OnActivate()
        {
            SetTargetable(owner, false);
            SetCanAttack(owner, false);
            SetCanMove(owner, false);
            SetGhosted(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            if (!expired || owner.Stats.IsDead || owner is not ObjAIBase fizz)
            {
                return;
            }
            SpellEffectCreate(out _, out _, "Fizz_TrickSlamTwo.troy", default, GetTeamID_CS(fizz), 10, 0,
                TeamId.TEAM_UNKNOWN, default, fizz, false, default, default, landPos, default, default, landPos, true);
            foreach (AttackableUnit unit in GetUnitsInArea(fizz, landPos, 270f, Spells.FizzKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || Spells.FizzKit.IsBuilding(unit) || IsWard(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(fizz, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, fizz);
                SpellEffectCreate(out _, out _, "Fizz_TrickSlam_tar.troy", default, GetTeamID_CS(fizz), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, fizz, false, unit, default, default, unit, default, default, true);
            }
        }
    }

    public class FizzJumpSlow : BuffScript
    {
        private readonly float slow;

        public FizzJumpSlow(float slow = -0.4f) => this.slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "FizzJumpSlow",
            BuffTextureName = "FizzJump.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }

    // Chum the Waters attached fish — shark erupts in OnDeactivate!
    public class FizzMarinerDoomBomb : BuffScript
    {
        private readonly int rank;
        private readonly float slow;
        private EffectEmitter ringFx;
        private float startTime;
        private readonly float fuse;

        public FizzMarinerDoomBomb(int rank = 1, float slow = -0.5f, float fuse = 1.5f)
        {
            this.fuse = fuse;
            this.rank = rank;
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Fizz_UltimateMissile_Orbit.troy" },
            BuffName = "FizzMarinerDoom",
            BuffTextureName = "FizzMarinerDoom.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnActivate()
        {
            startTime = GetTime();
            SpellEffectCreate(out ringFx, out _, "Fizz_Ring_Red.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, attacker, false, owner, default, default, owner, default, default, false);
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slow);
        }

        public override void OnDeactivate(bool expired)
        {
            if (ringFx != null)
            {
                SpellEffectRemove(ringFx);
            }
            if (attacker == null)
            {
                return;
            }
            if (expired)
            {
                Spells.FizzKit.DetonateShark(attacker, GetUnitPosition(owner), owner, rank);
                return;
            }
            // Cleansed, or the host died: the fish drops where they stand and the shark still comes on time.
            float remaining = Math.Max(0.1f, fuse - (GetTime() - startTime));
            AddBuff(attacker, attacker, new FizzMarinerDoomGround(GetUnitPosition(owner), rank, slow, remaining, owner), 1, 1, remaining,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // Chum the Waters missed fish resting on ground: latches onto any enemy champion stepping over it, otherwise erupts at expiry.
    public class FizzMarinerDoomGround : BuffScript
    {
        private readonly Vector3 pos;
        private readonly int rank;
        private readonly float slow;
        private EffectEmitter fishFx;
        private EffectEmitter ringFx;
        private bool latched;
        private float startTime;
        private readonly AttackableUnit droppedBy;
        private readonly float fuse;

        public FizzMarinerDoomGround(Vector3 pos = default, int rank = 1, float slow = -0.5f, float fuse = 1.5f,
            AttackableUnit droppedBy = null)
        {
            this.fuse = fuse;
            this.droppedBy = droppedBy;
            this.pos = pos;
            this.rank = rank;
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FizzMarinerDoomGround",
            NonDispellable = true,
            // It lies on the ground: Fizz dying does not set it off.
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            startTime = GetTime();
            SpellEffectCreate(out fishFx, out _, "Fizz_UltimateMissile.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos, default, default, pos, false);
            SpellEffectCreate(out ringFx, out _, "Fizz_Ring_Green.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos, default, default, pos, false);
        }

        public override void OnUpdateActions()
        {
            if (latched)
            {
                return;
            }
            foreach (AttackableUnit unit in GetUnitsInArea((ObjAIBase)owner, pos, 150f, Spells.FizzKit.EnemyChampions, default, true))
            {
                if (unit.Stats.IsDead || unit == droppedBy)
                {
                    continue;
                }
                latched = true;
                float remaining = Math.Max(0.1f, fuse - (GetTime() - startTime));
                AddBuff((ObjAIBase)owner, unit, new FizzMarinerDoomBomb(rank, slow, remaining), 1, 1, remaining,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                SpellBuffRemoveCurrent(owner);
                return;
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (fishFx != null) SpellEffectRemove(fishFx);
            if (ringFx != null) SpellEffectRemove(ringFx);
            if (!latched)
            {
                Spells.FizzKit.DetonateShark((ObjAIBase)owner, pos, null, rank);
            }
        }
    }

    public class FizzMarinerDoomSlow : BuffScript
    {
        private readonly float slow;

        public FizzMarinerDoomSlow(float slow = -0.5f) => this.slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "FizzMarinerDoomSlow",
            BuffTextureName = "FizzMarinerDoom.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }

    public class FizzMarinerDoomKnockup : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "FizzMarinerDoomKnockup",
            BuffTextureName = "FizzMarinerDoom.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup" },
        };

        public override void OnActivate()
        {
            // A short hop timed to the knock-up: with no distance to cover the movement, and the lift, would end at once.
            Vector3 pos = GetRandomPointInAreaUnit(owner, 10, 10);
            Move(owner, pos, 10f / Buff.Duration, 35f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 10f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
            SetStunned(owner, true);
            ApplyAssistMarker(attacker, owner, 10f);
        }

        public override void OnDeactivate(bool expired)
        {
            SetStunned(owner, false);
        }
    }
}

namespace CharScripts
{
    public class CharScriptFizz : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [3, 0, 1, 2]; // R -> Q -> W -> E (E reserved unless lethal/defence)
        public override int[]? BotSkillOrder => [2, 1, 0];      // Max E -> W -> Q
        public override float BotManaReserve => 0.15f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.35f;
        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.FizzPassive(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || Spells.FizzKit.IsBuilding(target) || IsWard(target))
            {
                return;
            }
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }

            int wLevel = owner.Spells.W.Level;
            if (wLevel > 0)
            {
                var wData = owner.Spells.W.Data;
                int rank = Math.Clamp(wLevel, 1, 5);
                float flatTotal = wData.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * wData.Coefficient;
                float missingPct = wData.Effect2Amount[rank] / 100f;
                float dotDur = wData.Effect4Amount[rank] > 0 ? wData.Effect4Amount[rank] : 3f;

                // Renewed, not replaced: replacing restarts the tick timer and starves the bleed at high attack speed.
                AddBuff(owner, target, new Buffs.FizzSeastoneDot(flatTotal, missingPct), 1, 1, dotDur,
                    BuffAddType.RENEW_EXISTING, BuffType.DAMAGE, 0, true, false, false);

                if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.FizzSeastoneActive)) > 0)
                {
                    float activeBonus = wData.Effect5Amount[rank] + GetFlatMagicDamageMod(owner) * wData.Coefficient2;
                    ApplyDamage(owner, target, activeBonus, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                        1, 0, 0, false, true, owner);
                    AddBuff(owner, target, new Buffs.FizzGrievousWounds(), 1, 1, 3f,
                        BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                }
            }
        }
    }
}
