// Patch 4.20 Sejuani (3.6 rework): Frost Armor passive, Arctic Assault Q, Flail of the Northern Winds W,
// Permafrost E, Glacial Prison R + ExtraSpells.
// Numbers verified from 4.20 Sejuani .ini spell data and fontconfig_en_US.txt.
using System;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    static class SejuaniKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static readonly Dictionary<uint, float> FrostArmorEnd = new();
        public static readonly HashSet<uint> DetonatedUltMissiles = new();

        public static void Fx(ObjAIBase caster, string fx, AttackableUnit target) =>
            SpellEffectCreate(out _, out _, fx, default, bindObject: target, caster: caster);

        public static void FxPos(ObjAIBase caster, string fx, Vector3 pos) =>
            SpellEffectCreate(out _, out _, fx, default, pos: pos, caster: caster);

        public static void ApplyFrost(ObjAIBase sejuani, AttackableUnit target)
        {
            if (target == null || target.Stats.IsDead || target is BaseTurret || target is ObjBuilding)
            {
                return;
            }
            AddBuff(sejuani, target, new Buffs.SejuaniFrost(), 1, 1, 4f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }

        public static void GrantFrostArmor(ObjAIBase sejuani)
        {
            if (sejuani.Stats.IsDead)
            {
                return;
            }
            float now = GetTime();
            float currentEnd = FrostArmorEnd.TryGetValue(sejuani.NetId, out float end) && end > now ? end : now;
            float newDuration = Math.Min(8f, (currentEnd - now) + 2f);
            FrostArmorEnd[sejuani.NetId] = now + newDuration;
            AddBuff(sejuani, sejuani, new Buffs.SejuaniPassiveMS(), 1, 1, newDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public static void DetonateGlacialPrison(ObjAIBase sejuani, Vector3 center, int rank, bool stun)
        {
            var data = sejuani.Spells.R.Data;
            float baseDmg = data.Effect1Amount[rank] > 0f ? data.Effect1Amount[rank] : (50f + 100f * rank);
            float apRatio = data.Coefficient > 0f ? data.Coefficient : 0.8f;
            float duration = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : (1f + 0.25f * rank);
            float damage = baseDmg + GetFlatMagicDamageMod(sejuani) * apRatio;

            FxPos(sejuani, stun ? "Sejuani_R_tar_Stun.troy" : "Sejuani_R_tar_Slow.troy", center);

            foreach (AttackableUnit unit in GetUnitsInArea(sejuani, center, 400f, Enemies, default, true))
            {
                if (unit.Stats.IsDead || unit is BaseTurret || unit is ObjBuilding)
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(sejuani, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, sejuani);
                ApplyFrost(sejuani, unit);
                if (stun)
                {
                    ApplyStun(sejuani, unit, duration);
                    AddBuff(sejuani, unit, new Buffs.SejuaniGlacialPrison(), 1, 1, duration,
                        BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
                }
                else
                {
                    AddBuff(sejuani, unit, new Buffs.SejuaniGlacialPrisonSlow(), 1, 1, duration,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }
    }

    // Q — Arctic Assault. Dashes 650 units, knocking up and dealing flat + % max HP magic damage. Stops on champion hit.
    public class SejuaniArcticAssault : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            float dist = Math.Min(650f, delta.Length());
            Vector3 dir = delta.LengthSquared() > 1f ? Vector3.Normalize(delta) : owner.Direction;
            Vector3 dest = start + dir * Math.Max(dist, 150f);
            dest.Y = start.Y;

            FaceDirection(owner, dest);
            SejuaniKit.Fx(owner, "Sejuani_Q_cas.troy", owner);
            AddBuff(owner, owner, new Buffs.SejuaniArcticAssault(rank, dest), 1, 1, 1.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // W — Flail of the Northern Winds. Empowers next AA (ExtraSpell5 SejuaniBasicAttackW), then spins flail for 4s AoE.
    public class SejuaniNorthernWinds : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.SejuaniNorthernWindsEnrage)) > 0)
            {
                // Reactivating W immediately begins spinning the flail.
                SpellBuffRemove(owner, nameof(Buffs.SejuaniNorthernWindsEnrage), owner, 0);
                AddBuff(owner, owner, new Buffs.SejuaniNorthernWinds(rank), 1, 1, 4f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                return;
            }

            CancelAutoAttack(owner, true);
            AddBuff(owner, owner, new Buffs.SejuaniNorthernWindsEnrage(rank), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell5 — Empowered W basic attack dealing bonus AoE magic damage and starting the 4s flail spin.
    public class SejuaniBasicAttackW : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            // A dodged or missed attack keeps the empowerment.
            if (target == null || target.Stats.IsDead || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            int rank = Math.Clamp(owner.Spells.W.Level, 1, 5);
            var wData = owner.Spells.W.Data;

            // Normal attack physical damage
            ApplyDamage(owner, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, owner);

            // Bonus AoE magic damage: 40/60/80/100/120 (+0.3 AP)
            float baseBonus = wData.Effect3Amount[rank] > 0f ? wData.Effect3Amount[rank] : (20f + 20f * rank);
            float bonusDmg = baseBonus + GetFlatMagicDamageMod(owner) * 0.3f;
            SejuaniKit.Fx(owner, "Sejuani_W_basicattack_tar.troy", target);

            foreach (AttackableUnit unit in GetUnitsInArea(owner, target.Position3D, 225f, SejuaniKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || unit is BaseTurret || unit is ObjBuilding)
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, bonusDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                SejuaniKit.ApplyFrost(owner, unit);
            }

            SpellBuffRemove(owner, nameof(Buffs.SejuaniNorthernWindsEnrage), owner, 0);
            AddBuff(owner, owner, new Buffs.SejuaniNorthernWinds(rank), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // E (and ExtraSpell2) — Permafrost. Bursts and heavily slows all nearby Frosted enemies.
    public class SejuaniWintersClaw : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // Only frosted enemies are hit, so the area itself must not break spell shields.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast()
        {
            foreach (AttackableUnit unit in GetUnitsInArea(owner, GetUnitPosition(owner), 1000f, SejuaniKit.Enemies, default, true))
            {
                if (!unit.Stats.IsDead && GetBuffCountFromCaster(unit, owner, nameof(Buffs.SejuaniFrost)) > 0)
                {
                    return true;
                }
            }
            return false;
        }

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            // Damage: 60/110/160/210/260 (+0.5 AP), Slow: 50/55/60/65/70%, Duration: 1.5/1.75/2.0/2.25/2.5s
            float baseDmg = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : (10f + 50f * rank);
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * 0.5f;
            float slowAmount = data.Effect1Amount[rank] < 0f ? data.Effect1Amount[rank] : -(0.45f + 0.05f * rank);
            float slowDuration = data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : (1.25f + 0.25f * rank);

            SejuaniKit.Fx(owner, "Sejuani_E_cas.troy", owner);
            foreach (AttackableUnit unit in GetUnitsInArea(owner, GetUnitPosition(owner), 1000f, SejuaniKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || GetBuffCountFromCaster(unit, owner, nameof(Buffs.SejuaniFrost)) <= 0)
                {
                    continue;
                }
                SpellBuffRemove(unit, nameof(Buffs.SejuaniFrost), owner, 0);
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                SejuaniKit.Fx(owner, "Sejuani_E_tar.troy", unit);
                AddBuff(owner, unit, new Buffs.SejuaniFrostArctic(slowAmount), 1, 1, slowDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }

    // R — Glacial Prison Start. Fires the True Ice bola (ExtraSpell4 SejuaniGlacialPrison).
    public class SejuaniGlacialPrisonStart : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "SejuaniGlacialPrison", Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Champions);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            Vector3 dir = delta.LengthSquared() > 1f ? Vector3.Normalize(delta) : owner.Direction;
            Vector3 end = start + dir * 1175f;
            end.Y = start.Y;

            FaceDirection(owner, end);
            SejuaniKit.Fx(owner, "Sejuani_R_cas.troy", owner);
            // ExtraSpell4 = SejuaniGlacialPrison (slot index 3)
            SpellCast(owner, default, end, end, 3, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
        }
    }

    // ExtraSpell4 — Glacial Prison linear skillshot missile. Stuns on champion hit; slows at max range.
    public class SejuaniGlacialPrison : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target is not Champion || target.Stats.IsDead)
            {
                return;
            }
            if (missileNetworkID != null && !SejuaniKit.DetonatedUltMissiles.Add(missileNetworkID.NetId))
            {
                return;
            }
            int rank = Math.Clamp(owner.Spells.R.Level, 1, 3);
            SejuaniKit.DetonateGlacialPrison(owner, target.Position3D, rank, stun: true);
            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }

        public override void OnMissileEnd(SpellMissile missile)
        {
            if (missile == null || !SejuaniKit.DetonatedUltMissiles.Add(missile.NetId))
            {
                return;
            }
            int rank = Math.Clamp(owner.Spells.R.Level, 1, 3);
            SejuaniKit.DetonateGlacialPrison(owner, missile.Position3D, rank, stun: false);
        }
    }

    // ExtraSpell3 — SejuaniGlacialPrisonCast
    public class SejuaniGlacialPrisonCast : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // ExtraSpell1 — SejuaniGlacialPrisonDetonate
    public class SejuaniGlacialPrisonDetonate : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };
    }

    // ExtraSpell6 — SejuaniBasicAttackBoar
    public class SejuaniBasicAttackBoar : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    public class SejuaniPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SejuaniPassive",
            BuffTextureName = "Sejuani_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    // Frost Armor: +10/15/20/25 Armor (levels 1/7/12/17) and 10/15/20/25% slow reduction.
    public class SejuaniPassiveMS : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Sejuani_Passive_self.troy" },
            BuffName = "SejuaniPassiveMS",
            BuffTextureName = "Sejuani_Passive.dds",
        };

        public override void OnUpdateStats()
        {
            int lvl = GetLevel(owner);
            float bonus = lvl >= 17 ? 25f : lvl >= 12 ? 20f : lvl >= 7 ? 15f : 10f;
            IncFlatArmorMod(owner, bonus);

            // 10/15/20/25% slow resistance.
            ((ObjAIBase)owner).Stats.MoveSpeed.IncSlowResist(bonus / 100f);
        }
    }

    public class SejuaniFrost : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Sejuani_Frost.troy" },
            BuffName = "SejuaniFrost",
            BuffTextureName = "Sejuani_Passive.dds",
        };
    }

    public class SejuaniFrostArctic : BuffScript
    {
        readonly float slow;

        public SejuaniFrostArctic(float slow = -0.5f)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Sejuani_Frost_Arctic.troy" },
            BuffName = "SejuaniFrostArctic",
            BuffTextureName = "Sejuani_E_bright.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }

    public class SejuaniArcticAssault : BuffScript
    {
        readonly int rank;
        readonly Vector3 destination;
        readonly HashSet<uint> hitUnits = new();
        OwnDash dash;

        public SejuaniArcticAssault(int rank = 1, Vector3 destination = default)
        {
            this.rank = Math.Clamp(rank, 1, 5);
            this.destination = destination;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Sejuani_Q_Dash.troy" },
            BuffName = "SejuaniArcticAssault",
            BuffTextureName = "Sejuani_Q.dds",
        };

        public override void OnActivate() => dash = new OwnDash((ObjAIBase)owner, destination, 850f);

        public override void OnUpdateActions()
        {
            ObjAIBase ai = (ObjAIBase)owner;
            bool flying = dash.Flying();
            if (!flying && !dash.Arrived)
            {
                SpellBuffRemoveCurrent(ai);
                return;
            }
            var data = ai.Spells.Q.Data;
            float baseDmg = data.Effect1Amount[rank] > 0f ? data.Effect1Amount[rank] : (10f + 30f * rank);
            float maxHpPct = (data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : (2f + 2f * rank)) / 100f;
            float monsterCap = data.Effect4Amount[rank] > 0f ? data.Effect4Amount[rank] : 300f;
            float apDmg = GetFlatMagicDamageMod(ai) * 0.4f;

            foreach (AttackableUnit unit in GetUnitsInArea(ai, GetUnitPosition(ai), 140f, Spells.SejuaniKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || unit is BaseTurret || unit is ObjBuilding || !hitUnits.Add(unit.NetId))
                {
                    continue;
                }
                float pctDmg = unit.Stats.HealthPoints.Total * maxHpPct;
                if (unit is not Champion)
                {
                    pctDmg = Math.Min(pctDmg, monsterCap);
                }
                float totalDmg = baseDmg + apDmg + pctDmg;

                BreakSpellShields(unit);
                ApplyDamage(ai, unit, totalDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, ai);
                Spells.SejuaniKit.ApplyFrost(ai, unit);
                ApplyStun(ai, unit, 0.5f);
                Move(unit, unit.Position3D, 100f, 20f, 0);
                Spells.SejuaniKit.Fx(ai, "Sejuani_Q_tar.troy", unit);

                if (unit is Champion)
                {
                    Spells.SejuaniKit.FxPos(ai, "Sejuani_Q_Impact.troy", unit.Position3D);
                    StopMove(ai);
                    SpellBuffRemoveCurrent(ai);
                    return;
                }
            }
            if (!flying)
            {
                SpellBuffRemoveCurrent(ai);
            }
        }
    }

    public class SejuaniNorthernWindsEnrage : BuffScript
    {
        readonly int rank;

        public SejuaniNorthernWindsEnrage(int rank = 1)
        {
            this.rank = Math.Clamp(rank, 1, 5);
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Sejuani_W_buf.troy" },
            BuffName = "SejuaniNorthernWindsEnrage",
            BuffTextureName = "Sejuani_W2.dds",
        };

        public override void OnActivate()
        {
            // ExtraSpell5 = SejuaniBasicAttackW (slot index 4)
            OverrideAutoAttack(4, SpellSlotType.ExtraSlots, owner, rank, true);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, false);
        }
    }

    public class SejuaniNorthernWinds : BuffScript
    {
        readonly int rank;
        float lastTick;

        public SejuaniNorthernWinds(int rank = 1)
        {
            this.rank = Math.Clamp(rank, 1, 5);
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Sejuani_NorthernWinds_aura.troy" },
            BuffName = "SejuaniNorthernWinds",
            BuffTextureName = "Sejuani_W.dds",
        };

        public override void OnActivate()
        {
            lastTick = GetTime();
            Pulse();
        }

        public override void OnUpdateActions()
        {
            float now = GetTime();
            if (now - lastTick >= 1f)
            {
                lastTick = now;
                Pulse();
            }
        }

        void Pulse()
        {
            if (owner.Stats.IsDead)
            {
                return;
            }
            ObjAIBase ai = (ObjAIBase)owner;
            var wData = ai.Spells.W.Data;
            // Over 4s: 80/120/160/200/240 (+0.6 AP) (+10% bonus HP) -> 1/4 per tick
            float baseTotal = wData.Effect5Amount[rank] > 0f ? wData.Effect5Amount[rank] : (40f + 40f * rank);
            float bonusHp = ai.Stats.HealthPoints.FlatBonus;
            float tickDmg = (baseTotal + GetFlatMagicDamageMod(ai) * 0.6f + bonusHp * 0.10f) * 0.25f;

            Spells.SejuaniKit.Fx(ai, "Sejuani_W_Pulse.troy", ai);
            foreach (AttackableUnit unit in GetUnitsInArea(ai, GetUnitPosition(ai), 350f, Spells.SejuaniKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || unit is BaseTurret || unit is ObjBuilding)
                {
                    continue;
                }
                ApplyDamage(ai, unit, tickDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, ai);
                Spells.SejuaniKit.ApplyFrost(ai, unit);
                Spells.SejuaniKit.Fx(ai, "Sejuani_W_tar.troy", unit);
            }
        }
    }

    public class SejuaniGlacialPrison : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Sejuani_R_freeze.troy" },
            BuffName = "SejuaniGlacialPrison",
            BuffTextureName = "Sejuani_R.dds",
            PopupMessage = new[] { "game_floatingtext_Stunned" },
        };
    }

    public class SejuaniGlacialPrisonSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Sejuani_R_tar_Slow.troy" },
            BuffName = "SejuaniGlacialPrisonSlow",
            BuffTextureName = "Sejuani_R.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, -0.90f);
    }
}

namespace CharScripts
{
    public class CharScriptSejuani : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [3, 0, 1, 2]; // R -> Q -> W -> E
        public override int[]? BotSkillOrder => [1, 2, 0];      // Max W -> E -> Q
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.26f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.SejuaniPassive(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            if (target is BaseTurret || target is ObjBuilding)
            {
                return;
            }
            Spells.SejuaniKit.ApplyFrost(owner, target);
            Spells.SejuaniKit.GrantFrostArmor(owner);
        }

        public override void OnDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageAmount > 0f && target is not BaseTurret && target is not ObjBuilding)
            {
                Spells.SejuaniKit.GrantFrostArmor(owner);
            }
        }
    }
}
