#nullable enable
using System;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.SpellNS;
using Chronobreak.GameServer.GameObjects;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Patch 4.20 Karma (3.5 rework) — Gathering Fire, Inner Flame, Focused Resolve, Inspire, Mantra.
    public class KarmaPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // R — Mantra (empowers next Q/W/E within 8 seconds)
    public class KarmaMantra : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            AddBuff(owner, owner, new Buffs.KarmaMantra(), 1, 1, 8f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SpellEffectCreate(out _, out _, "Karma_Base_R_activate.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
        }
    }

    // Q — Inner Flame / Mantra: Soulflare
    public class KarmaQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Speed: 1700, Range: 950, Radius: 60, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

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
            bool mantra = Buffs.KarmaMantra.Consume(owner, out _);

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 dir = targetPos - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f) dir = owner.Direction;
            targetPos = start + Vector3.Normalize(dir) * 200f;
            FaceDirection(owner, targetPos);

            // ExtraSpell3 (slot 2) = KarmaQMissile, ExtraSpell4 (slot 3) = KarmaQMissileMantra
            SpellCast(owner, default, targetPos, targetPos, mantra ? 3 : 2, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false);
        }
    }

    // W — Focused Resolve / Mantra: Renewal
    public class KarmaSpiritBind : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || IsDead(target)) return;
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float totalDmg = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (10f + 50f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.6f);
            float rootDur = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (0.75f + 0.25f * rank);

            bool mantra = Buffs.KarmaMantra.Consume(owner, out int rRank);
            if (mantra)
            {
                var rData = owner.Spells.R.Data;
                totalDmg += (rData.Effect3Amount[rRank] > 0 ? rData.Effect3Amount[rRank] : (75f * rRank)) + ap * 0.6f;
                float missingHp = Math.Max(0f, GetMaxHealth(owner) - GetHealth(owner));
                float healPct = 0.20f + (ap / 100f) * 0.01f;
                IncHealth(owner, missingHp * healPct, owner);
            }

            BreakSpellShields(target);
            AddBuff(owner, target, new Buffs.KarmaSpiritBind(totalDmg / 3f, rootDur, mantra), 1, 1, 2f,
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
        }
    }

    // E — Inspire / Mantra: Defiance
    public class KarmaSolKimShield : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        private const float DefianceRadius = 600f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            var ally = target ?? owner;
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float shieldAmt = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (40f + 40f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.5f);
            float msPct = (data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (35f + 5f * rank)) / 100f;
            float msDur = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 1.5f;
            float shieldDur = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 4f;

            bool mantra = Buffs.KarmaMantra.Consume(owner, out int rRank);
            AddBuff(owner, ally, new Buffs.KarmaShield(shieldAmt), 1, 1, shieldDur,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, ally, new Buffs.KarmaSpeed(mantra ? 0.60f : msPct), 1, 1, msDur,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            ApplyAssistMarker(owner, ally, 10f);

            if (!mantra) return;

            var rData = owner.Spells.R.Data;
            float defianceDmg = (rData.Effect4Amount[rRank] > 0 ? rData.Effect4Amount[rRank] : (-20f + 80f * rRank))
                + ap * 0.6f;
            float aoeShield = defianceDmg * 0.5f;
            Vector3 center = GetUnitPosition(ally);

            SpellEffectCreate(out _, out _, "Karma_Base_E_shield_R_01.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, ally, default, default, ally, default, default,
                true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(owner, center, DefianceRadius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(owner, unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, defianceDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
                if (unit is Champion)
                {
                    Buffs.KarmaPassive.ReduceMantraCooldown(owner, 2f);
                }
            }

            foreach (var nearbyAlly in GetUnitsInArea(owner, center, DefianceRadius,
                SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes, default, true))
            {
                if (IsDead(nearbyAlly) || nearbyAlly == ally) continue;
                AddBuff(owner, nearbyAlly, new Buffs.KarmaShield(aoeShield), 1, 1, shieldDur,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                AddBuff(owner, nearbyAlly, new Buffs.KarmaSpeed(0.60f), 1, 1, msDur,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
                ApplyAssistMarker(owner, nearbyAlly, 10f);
            }
        }
    }

    // ExtraSpells
    public class KarmaWNonMantra : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class KarmaWMantra : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    // Inner Flame missile: detonates on the first enemy it meets, or where it ends.
    public class KarmaQMissile : SpellScript
    {
        private const float BlastRadius = 250f;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SpellMissile, object> Detonated = new();

        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false, IsDamagingSpell = true };

        protected virtual bool Mantra => false;

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (missile != null && ApiFunctionManager.IsValidEnemyTarget(owner, target))
            {
                Detonate(missile);
            }
        }

        public override void OnMissileEnd(SpellMissile missile) => Detonate(missile);

        private void Detonate(SpellMissile missile)
        {
            if (!Detonated.TryAdd(missile, Detonated)) return;
            DestroyMissile(missile);

            var data = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float ap = GetFlatMagicDamageMod(owner);
            float damage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (35f + 45f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.6f);
            float slowPct = Mantra ? 0.50f : (data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 25f) / 100f;

            float zoneDamage = 0f;
            if (Mantra)
            {
                var rData = owner.Spells.R.Data;
                int rRank = Math.Clamp(owner.Spells.R.Level, 1, 4);
                damage += (rData.Effect1Amount[rRank] > 0 ? rData.Effect1Amount[rRank] : (-25f + 50f * rRank))
                    + ap * 0.3f;
                zoneDamage = (rData.Effect2Amount[rRank] > 0 ? rData.Effect2Amount[rRank] : (-50f + 100f * rRank))
                    + ap * 0.6f;
            }

            Vector3 impactPos = missile.Position3D;
            SpellEffectCreate(out _, out _, "Karma_Base_Q_impact.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, impactPos, default, default, impactPos,
                true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(owner, impactPos, BlastRadius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(owner, unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
                AddBuff(owner, unit, new Buffs.KarmaQSlow(slowPct), 1, 1, 1.5f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                if (unit is Champion)
                {
                    Buffs.KarmaPassive.ReduceMantraCooldown(owner, 2f);
                }
            }

            if (Mantra)
            {
                AddBuff(owner, owner, new Buffs.KarmaQSoulflareZone(impactPos, BlastRadius, zoneDamage),
                    1, 1, 1.5f, BuffAddType.STACKS_AND_OVERLAPS, BuffType.INTERNAL, 0, true, false, true);
            }
        }
    }

    public class KarmaQMissileMantra : KarmaQMissile
    {
        protected override bool Mantra => true;
    }
}

namespace Buffs
{
    // Passive — Gathering Fire: -2s Mantra CD per spell hit on enemy champions, -1s per AA on enemy champions
    public class KarmaPassive : BuffScript
    {
        public static void ReduceMantraCooldown(ObjAIBase karma, float seconds)
        {
            float rem = GetSlotSpellCooldownTime(karma, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rem > 0f)
            {
                SetSlotSpellCooldownTimeVer2(Math.Max(0f, rem - seconds), 3, SpellSlotType.SpellSlots,
                    SpellbookType.SPELLBOOK_CHAMPION, karma, false);
            }
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KarmaPassive",
            BuffTextureName = "Karma_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource == DamageSource.DAMAGE_SOURCE_ATTACK && hitResult is not (HitResult.HIT_Dodge or HitResult.HIT_Miss)
                && target is Champion && owner is ObjAIBase karma)
            {
                ReduceMantraCooldown(karma, 1f);
            }
        }
    }

    public class KarmaMantra : BuffScript
    {
        private EffectEmitter? fx;

        public static bool Consume(ObjAIBase karma, out int rRank)
        {
            rRank = Math.Clamp(GetSlotSpellLevel(karma, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 4);
            if (!ApiFunctionManager.HasBuff(karma, nameof(KarmaMantra))) return false;
            SpellBuffRemove(karma, nameof(KarmaMantra), karma);
            return true;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KarmaMantra",
            BuffTextureName = "Karma_R.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "Karma_Base_R_activate_overhead.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
        }
    }

    public class KarmaQSlow : BuffScript
    {
        private readonly float slow;

        public KarmaQSlow(float slow = 0.25f) => this.slow = slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KarmaQSlow",
            BuffTextureName = "Karma_Q.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, -slow);
    }

    public class KarmaQSoulflareZone : BuffScript
    {
        private readonly Vector3 center;
        private readonly float radius;
        private readonly float detonateDamage;
        private EffectEmitter? zoneFx;

        public KarmaQSoulflareZone(Vector3 center = default, float radius = 250f, float detonateDamage = 50f)
        {
            this.center = center;
            this.radius = radius;
            this.detonateDamage = detonateDamage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KarmaQSoulflareZone",
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out zoneFx, out _, "Karma_Base_Q_impact_red_R_01.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, center, default, default, center,
                false, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase karma) return;
            foreach (var unit in GetUnitsInArea(karma, center, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(karma, unit)) continue;
                AddBuff(karma, unit, new KarmaQSlow(0.50f), 1, 1, 0.35f,
                    BuffAddType.RENEW_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            zoneFx?.SetToRemove();
            if (!expired || owner is not ObjAIBase karma) return;

            SpellEffectCreate(out _, out _, "Karma_Base_Q_impact_R_02.troy", default, GetTeamID_CS(karma), 10, 0,
                TeamId.TEAM_UNKNOWN, default, karma, false, default, default, center, default, default, center,
                true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(karma, center, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(karma, unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(karma, unit, detonateDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, karma);
                if (unit is Champion)
                {
                    KarmaPassive.ReduceMantraCooldown(karma, 2f);
                }
            }
        }
    }

    public class KarmaSpiritBind : BuffScript
    {
        private const float BreakRange = 1000f;
        private readonly float tickDamage;
        private readonly float rootDur;
        private readonly bool mantra;
        private float nextTick;
        private int ticksDone;
        private bool broken;
        private EffectEmitter? beamFx;
        private Region? reveal;

        public KarmaSpiritBind(float tickDamage = 20f, float rootDur = 1f, bool mantra = false)
        {
            this.tickDamage = tickDamage;
            this.rootDur = rootDur;
            this.mantra = mantra;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KarmaSpiritBind",
            BuffTextureName = "Karma_W.dds",
        };

        public override void OnActivate()
        {
            string troy = mantra ? "Karma_Base_W_beam_R.troy" : "Karma_Base_W_beam.troy";
            SpellEffectCreate(out beamFx, out _, troy, default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, attacker, false, attacker, "spine", default, owner, "spine", default,
                false, false, false, false, false);
            reveal = AddUnitPerceptionBubble(GetTeamID_CS(attacker), 50f, owner, 2f, default, default, true);
            DealTick();
            nextTick = GetGameTime() + 1f;
        }

        public override void OnUpdateActions()
        {
            if (IsDead(attacker) || IsDead(owner) || DistanceBetweenObjects(attacker, owner) > BreakRange)
            {
                broken = true;
                SpellBuffRemoveCurrent(owner);
                return;
            }
            if (ticksDone < 2 && GetGameTime() >= nextTick)
            {
                DealTick();
                nextTick = GetGameTime() + 1f;
            }
        }

        public override void OnDeactivate(bool expired)
        {
            beamFx?.SetToRemove();
            reveal?.SetToRemove();
            if (!expired || broken || IsDead(attacker) || IsDead(owner)) return;

            DealTick();
            ApplyRoot(attacker, owner, rootDur);
            if (mantra)
            {
                float missingHp = Math.Max(0f, GetMaxHealth(attacker) - GetHealth(attacker));
                float healPct = 0.20f + (GetFlatMagicDamageMod(attacker) / 100f) * 0.01f;
                IncHealth(attacker, missingHp * healPct, attacker);
            }
        }

        private void DealTick()
        {
            ticksDone++;
            ApplyDamage(attacker, owner, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST,
                1, 0, 0, false, false, attacker);
            if (owner is Champion)
            {
                KarmaPassive.ReduceMantraCooldown(attacker, 2f);
            }
        }
    }

    public class KarmaShield : BuffScript
    {
        private readonly float amount;
        private Shield? shield;

        public KarmaShield(float amount = 80f) => this.amount = amount;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KarmaSolKimShield",
            BuffTextureName = "Karma_E.dds",
        };

        public override void OnActivate() => shield = AddShield(attacker, owner, amount, true, true);

        public override void OnDeactivate(bool expired)
        {
            if (shield != null) RemoveShield(owner, shield);
        }

        public override void OnUpdateActions()
        {
            if (shield != null && shield.Amount <= 0f) SpellBuffRemoveCurrent(owner);
        }
    }

    public class KarmaSpeed : BuffScript
    {
        private readonly float ms;
        private EffectEmitter? fx;

        public KarmaSpeed(float ms = 0.40f) => this.ms = ms;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KarmaSpeed",
            BuffTextureName = "Karma_E.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out fx, out _, "Karma_Base_E_speed_buf.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired) => fx?.SetToRemove();

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, ms);
    }
}

namespace CharScripts
{
    public class CharScriptKarma : CharScript
    {
        public override string? BotCombatStyle => "Enchanter";
        public override int[]? BotOffenseOrder => [3, 0, 1];    // R (Mantra) -> Q -> W; exclude E
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.25f;
        public override int BotSpikeLevel => 3;
        public override float BotEscapeHealth => 0.40f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.KarmaPassive(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1,
                true, false, false, false, false, false);
        }
    }
}
