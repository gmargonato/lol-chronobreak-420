#nullable enable
using System;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.SpellNS;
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
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rRank = Math.Clamp(level, 1, 4);
            AddBuff(owner, owner, new Buffs.KarmaMantra(rRank), 1, 1, 8f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SpellEffectCreate(out _, out _, "Karma_Base_R_activate.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);
        }
    }

    // Q — Inner Flame / Mantra: Soulflare
    public class KarmaQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Speed: 1700, Range: 950, Radius: 90, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        private const float MaxRange = 950f;
        private const float MissileSpeed = 1700f;
        private const float BlastRadius = 250f;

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
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float baseDmg = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (35f + 45f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.6f);
            float slowPct = (data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 25f) / 100f;

            bool mantra = Buffs.KarmaMantra.Consume(owner, out int rRank);
            float bonusImpactDmg = 0f;
            float zoneDetonateDmg = 0f;
            if (mantra)
            {
                var rData = owner.Spells.R.Data;
                bonusImpactDmg = (rData.Effect1Amount[rRank] > 0 ? rData.Effect1Amount[rRank] : (-25f + 50f * rRank))
                    + ap * 0.3f;
                zoneDetonateDmg = (rData.Effect2Amount[rRank] > 0 ? rData.Effect2Amount[rRank] : (-50f + 100f * rRank))
                    + ap * 0.6f;
            }

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 dir = targetPos - start;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.001f) dir = owner.Direction;
            dir = Vector3.Normalize(dir);
            FaceDirection(owner, start + dir * 200f);

            // Find first enemy along the line (width 70)
            float hitDist = MaxRange;
            foreach (var unit in GetUnitsInArea(owner, start + dir * (MaxRange * 0.5f), MaxRange * 0.55f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit)) continue;
                Vector3 toU = GetUnitPosition(unit) - start;
                toU.Y = 0;
                float proj = Vector3.Dot(toU, dir);
                if (proj < 0 || proj > MaxRange) continue;
                float perp = (toU - dir * proj).Length();
                if (perp <= 70f + unit.CollisionRadius && proj < hitDist)
                {
                    hitDist = proj;
                }
            }

            Vector3 impactPos = start + dir * hitDist;
            impactPos.Y = start.Y;
            float travelTime = Math.Max(0.08f, hitDist / MissileSpeed);

            string misTroy = mantra ? "Karma_Base_Q_Mis_Ult.troy" : "Karma_Base_Q_Mis.troy";
            SpellEffectCreate(out var misFx, out _, misTroy, default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, default, default, impactPos,
                true, false, false, false, false);

            var caster = owner;
            float totalImpact = baseDmg + bonusImpactDmg;
            CreateTimer(travelTime, () =>
            {
                misFx?.SetToRemove();
                SpellEffectCreate(out _, out _, "Karma_Base_Q_impact.troy", default, GetTeamID_CS(caster), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, caster, false, default, default, impactPos, default, default, impactPos,
                    true, false, false, false, false);

                foreach (var unit in GetUnitsInArea(caster, impactPos, BlastRadius,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                    default, true))
                {
                    if (IsDead(unit)) continue;
                    BreakSpellShields(unit);
                    ApplyDamage(caster, unit, totalImpact, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, caster);
                    AddBuff(caster, unit, new Buffs.KarmaQSlow(mantra ? 0.50f : slowPct), 1, 1, 1.5f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                    if (unit is Champion)
                    {
                        Buffs.KarmaPassive.ReduceMantraCooldown(caster, 2f);
                    }
                }

                if (mantra)
                {
                    AddBuff(caster, caster, new Buffs.KarmaQSoulflareZone(impactPos, BlastRadius, zoneDetonateDmg),
                        1, 1, 1.5f, BuffAddType.STACKS_AND_OVERLAPS, BuffType.INTERNAL, 0, true, false, true);
                }
            }, false, false);
        }
    }

    // W — Focused Resolve / Mantra: Renewal
    public class KarmaSpiritBind : SpellScript
    {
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
                if (IsDead(unit)) continue;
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
    public class KarmaQMissile : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class KarmaQMissileMantra : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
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
            if (damageSource == DamageSource.DAMAGE_SOURCE_ATTACK && target is Champion && owner is ObjAIBase karma)
            {
                ReduceMantraCooldown(karma, 1f);
            }
        }
    }

    public class KarmaMantra : BuffScript
    {
        private static readonly System.Collections.Generic.Dictionary<uint, int> ActiveRank = new();
        private readonly int rRank;
        private EffectEmitter? fx;

        public KarmaMantra(int rRank = 1) => this.rRank = Math.Clamp(rRank, 1, 4);

        public static bool Consume(ObjAIBase karma, out int rRank)
        {
            if (ActiveRank.TryGetValue(karma.NetId, out rRank))
            {
                ActiveRank.Remove(karma.NetId);
                SpellBuffRemove(karma, nameof(KarmaMantra), karma);
                return true;
            }
            rRank = Math.Clamp(GetSlotSpellLevel(karma, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 4);
            return false;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KarmaMantra",
            BuffTextureName = "Karma_R.dds",
        };

        public override void OnActivate()
        {
            ActiveRank[owner.NetId] = rRank;
            SpellEffectCreate(out fx, out _, "Karma_Base_R_activate_overhead.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            ActiveRank.Remove(owner.NetId);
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

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, -slow);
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
                if (IsDead(unit)) continue;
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
                if (IsDead(unit)) continue;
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
