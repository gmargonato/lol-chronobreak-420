// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Trundle). Numbers come from spell data.
// EffectNAmount and Cooldown are 1-based (index 0 is level 0).
using GameServerCore;
using FCS = Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    // Q — Chomp. The next attack is ExtraSpell1 (TrundleQ).
    public class TrundleTrollSmash : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            AddBuff(owner, owner, new Buffs.TrundleTrollSmash(), 1, 1, 8,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class TrundleQ : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            if (hitResult is HitResult.HIT_Miss or HitResult.HIT_Dodge)
            {
                return;
            }
            int rank = System.Math.Clamp(owner.Spells.Q.Level, 1, 5);
            var data = owner.Spells.Q.Data;
            float totalAd = GetTotalAttackDamage(owner);
            // Effect3 is the percent of total AD the bite deals. Effect1 is bonus damage. Ratios stay 0 so AD is not added twice.
            float damage = data.Effect1Amount[rank] + totalAd * (data.Effect3Amount[rank] / 100f);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, owner);

            float stolen = data.Effect2Amount[rank];
            AddBuff(owner, owner, new Buffs.TrundleQ(stolen), 1, 1, 8,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, target, new Buffs.TrundleQDebuff(stolen / 2f), 1, 1, 8,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            SpellBuffRemove(owner, nameof(Buffs.TrundleTrollSmash), owner);
        }
    }

    // W — Contaminate. The class name matches Spell2 in Trundle.ini.
    public class trundledesecrate : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 750f, Radius: 750f, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant);

        public override System.Numerics.Vector2? BotAim(AttackableUnit target)
        {
            // Place the domain between Trundle and the target so Trundle is immediately inside and stays inside while chasing.
            System.Numerics.Vector2 mid = System.Numerics.Vector2.Lerp(owner.Position, target.Position, 0.45f);
            System.Numerics.Vector2 delta = mid - owner.Position;
            if (delta.Length() > 650f)
            {
                mid = owner.Position + System.Numerics.Vector2.Normalize(delta) * 650f;
            }
            return mid;
        }

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.TrundleDesecrateBuffs)) > 0) return false;
            if (target == owner || target is LaneMinion) return false;
            if (target is Champion c) return System.Numerics.Vector2.Distance(owner.Position, c.Position) <= 950f;
            return null;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float duration = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 8f;
            float radius = data.CastRadius[rank] > 0 ? data.CastRadius[rank] : 750f;
            Vector2 center = (spell.CurrentCastInfo?.TargetPosition ?? owner.Position3D).ToVector2();
            AddBuff(owner, owner, new Buffs.TrundleDesecrateBuffs(
                    data.Effect1Amount[rank] / 100f,
                    data.Effect2Amount[rank] / 100f,
                    data.Effect3Amount[rank] / 100f,
                    radius, center),
                1, 1, duration, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // E — Pillar of Ice.
    public class TrundleCircle : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 1000f, Radius: 180f, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 0.25f);

        public override System.Numerics.Vector2? BotAim(AttackableUnit target)
        {
            // Place the pillar slightly behind the target to block escape and knock them back toward Trundle.
            System.Numerics.Vector2 delta = target.Position - owner.Position;
            float dist = delta.Length();
            if (dist < 1f) return target.Position;
            System.Numerics.Vector2 dir = delta / dist;
            System.Numerics.Vector2 aim = target.Position + dir * 110f;
            System.Numerics.Vector2 fromOwner = aim - owner.Position;
            if (fromOwner.Length() > 950f)
            {
                aim = owner.Position + System.Numerics.Vector2.Normalize(fromOwner) * 950f;
            }
            return aim;
        }

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c || c == owner) return false;
            float dist = System.Numerics.Vector2.Distance(owner.Position, c.Position);
            return dist >= 180f && dist <= 980f ? null : false;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float duration = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : 6f;
            float slow = -data.Effect2Amount[rank] / 100f;
            float body = data.CastRadius[rank] > 0 ? data.CastRadius[rank] : 125f;
            float aura = data.CastRadiusSecondary[rank] > 0 ? data.CastRadiusSecondary[rank] : 340f;
            Vector2 pos = (spell.CurrentCastInfo?.TargetPosition ?? owner.Position3D).ToVector2();
            Minion pillar = ApiFunctionManager.AddMinion(owner, "TrundleWall", "PlagueBlock", pos, owner.Team,
                owner.SkinID, false, false, false, true, "", true);
            pillar.IsImmovable = true;
            AddBuff(owner, pillar, new Buffs.TrundleCircle(slow, body, aura), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // R — Subjugate. Instant on the target; the heal missiles are visuals.
    public class TrundlePain : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c || c == owner) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.40f) return true;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            float targetResists = c.Stats.Armor.Total + c.Stats.MagicResist.Total;
            // Prefer draining a tankier enemy champion if one is in range, unless current target is low enough to finish.
            if (targetHp > 0.35f)
            {
                foreach (var obj in FCS.GetUnitsInArea(owner, owner.Position3D, 650f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes))
                {
                    if (obj is Champion other && other != c && !other.Stats.IsDead)
                    {
                        if (other.Stats.Armor.Total + other.Stats.MagicResist.Total > targetResists + 40f)
                        {
                            return false;
                        }
                    }
                }
            }
            if (myHp > 0.75f && targetHp > 0.80f && c.Stats.Armor.Total < 70f) return false;
            return null;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float percent = (data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient) / 100f;
            float drain = GetMaxHealth(target) * percent;
            float steal = data.Effect2Amount[rank] / 100f;
            float armor = target.Stats.Armor.Total * steal;
            float resist = target.Stats.MagicResist.Total * steal;
            float drainTime = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 4f;
            float linger = data.Effect4Amount[rank];
            AddBuff(owner, target, new Buffs.TrundlePainShred(armor, resist, drain, drainTime), 1, 1, drainTime + linger,
                BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.TrundlePainBuff(armor, resist, drainTime), 1, 1, drainTime + linger,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class TrundlePainHeal : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = false,
        };
    }

    public class TrundlePainHealBig : TrundlePainHeal
    {
    }
}

namespace Buffs
{
    public class TrundleTrollSmash : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "C_Mouth" },
            AutoBuffActivateEffect = new[] { "Trundle_TrollSmash_buf.troy" },
            BuffName = "TrundleTrollSmash",
            BuffTextureName = "Trundle_Bite.dds",
        };

        public override void OnActivate()
        {
            var troll = (ObjAIBase)owner;
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, 1, false);
            SealSpellSlot(0, SpellSlotType.SpellSlots, troll, true, SpellbookType.SPELLBOOK_CHAMPION);
            troll.Spells.Q.SetCooldown(0);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, true);
            var troll = (ObjAIBase)owner;
            SealSpellSlot(0, SpellSlotType.SpellSlots, troll, false, SpellbookType.SPELLBOOK_CHAMPION);
            int rank = System.Math.Clamp(troll.Spells.Q.Level, 1, 5);
            troll.Spells.Q.SetCooldown(troll.Spells.Q.Data.Cooldown[rank] * (1f + GetPercentCooldownMod(troll)));
        }

        public override void OnUpdateStats()
        {
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, 1, false);
        }
    }

    public class TrundleQ : BuffScript
    {
        private readonly float bonusAd;

        public TrundleQ(float bonusAd = 0)
        {
            this.bonusAd = bonusAd;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TrundleQ",
            BuffTextureName = "Trundle_Bite.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatPhysicalDamageMod(owner, bonusAd);
        }
    }

    public class TrundleQDebuff : BuffScript
    {
        private readonly float stolenAd;

        public TrundleQDebuff(float stolenAd = 0)
        {
            this.stolenAd = stolenAd;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TrundleQDebuff",
            BuffTextureName = "Trundle_Bite.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncFlatPhysicalDamageMod(owner, -stolenAd);
            // TestGrounds applied a generic Slow. That buff cannot carry a percent, so the 75% bite slow lives here for 0.1s.
            if (lifeTime < 0.1f)
            {
                IncPercentMultiplicativeMovementSpeedMod(owner, -0.75f);
            }
        }
    }

    // Stats apply only while Trundle is inside the cast circle. The icon stays for the whole duration.
    public class TrundleDesecrateBuffs : BuffScript
    {
        private readonly float moveSpeed;
        private readonly float attackSpeed;
        private readonly float healAmp;
        private readonly float radius;
        private readonly Vector2 center;
        private bool inside;
        private EffectEmitter ground, ring, ringRed;

        public TrundleDesecrateBuffs(float moveSpeed = 0.2f, float attackSpeed = 0.2f, float healAmp = 0.08f, float radius = 750f, Vector2 center = default)
        {
            this.moveSpeed = moveSpeed;
            this.attackSpeed = attackSpeed;
            this.healAmp = healAmp;
            this.radius = radius;
            this.center = center;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Trundle_W_Speed_buff.troy" },
            BuffName = "TrundleDesecrateBuffs",
            BuffTextureName = "Trundle_Contaminate.dds",
        };

        public override void OnActivate()
        {
            Refresh();
            Vector3 pos = new(center.X, owner.Position3D.Y, center.Y);
            SpellEffectCreate(out ground, out _, "Trundle_W_ground.troy", default, owner.Team, radius, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos, default, default, pos, false, false, false, false, false);
            SpellEffectCreate(out ring, out ringRed, "Trundle_W_Green_Ring.troy", "Trundle_W_Red_Ring.troy", owner.Team, radius, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos, default, default, pos, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(ground);
            SpellEffectRemove(ring);
            SpellEffectRemove(ringRed);
        }

        public override void OnUpdateActions()
        {
            Refresh();
        }

        public override void OnUpdateStats()
        {
            if (!inside)
            {
                return;
            }
            IncPercentMovementSpeedMod(owner, moveSpeed);
            IncPercentAttackSpeedMod(owner, attackSpeed);
        }

        public override float OnHeal(float health)
        {
            if (!inside || health <= 0)
            {
                return health;
            }
            return health * (1f + healAmp);
        }

        private void Refresh()
        {
            inside = Vector2.Distance(owner.Position, center) <= radius;
        }
    }

    public class TrundleCircle : BuffScript
    {
        private const SpellDataFlags EnemyUnits =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        private readonly float slow;
        private readonly float bodyRadius;
        private readonly float slowRadius;
        private EffectEmitter ice, ring, ringRed;

        public TrundleCircle(float slow = -0.25f, float bodyRadius = 125f, float slowRadius = 340f)
        {
            this.slow = slow;
            this.bodyRadius = bodyRadius;
            this.slowRadius = slowRadius;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TrundleCircle",
            BuffTextureName = "XinZhao_CrescentSweep.dds",
        };

        public override void OnActivate()
        {
            SetInvulnerable(owner, true);
            SetRooted(owner, true);
            SetTargetable(owner, false);
            // The pillar unit has no look of its own: the ice is an effect.
            Vector3 pos = owner.Position3D;
            SpellEffectCreate(out ice, out _, "Trundle_Base_E_PlagueBlock.troy", default, owner.Team, slowRadius, 0,
                TeamId.TEAM_UNKNOWN, default, attacker, false, default, default, pos, default, default, pos, false, false, false, false, false);
            SpellEffectCreate(out ring, out ringRed, "Trundle_E_green.troy", "Trundle_E_red.troy", owner.Team, slowRadius, 0,
                TeamId.TEAM_UNKNOWN, default, attacker, false, default, default, pos, default, default, pos, false, false, false, false, false);
            foreach (var unit in FCS.GetUnitsInArea(attacker, owner.Position3D, bodyRadius, EnemyUnits))
            {
                if (unit == owner)
                {
                    continue;
                }
                Vector2 away = unit.Position - owner.Position;
                if (away.LengthSquared() < 1f)
                {
                    away = new Vector2(1, 0);
                }
                away = Vector2.Normalize(away);
                unit.DashToLocation(unit.Position + away * 225f, 600, 0, true, true);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            SetInvulnerable(owner, false);
            SetRooted(owner, false);
            SpellEffectRemove(ice);
            SpellEffectRemove(ring);
            SpellEffectRemove(ringRed);
            foreach (var unit in FCS.GetUnitsInArea(attacker, owner.Position3D, slowRadius + 50f, EnemyUnits))
            {
                SpellBuffRemove(unit, nameof(TrundleCircleSlow), attacker);
            }
            if (!IsDead(owner))
            {
                AddBuff(attacker, owner, new PillarExpirationTimer(), 1, 1, 0.25f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }

        public override void OnUpdateStats()
        {
            SetInvulnerable(owner, true);
            SetRooted(owner, true);
            SetTargetable(owner, false);
        }

        public override void OnUpdateActions()
        {
            foreach (var unit in FCS.GetUnitsInArea(attacker, owner.Position3D, slowRadius, EnemyUnits))
            {
                if (unit == owner)
                {
                    continue;
                }
                AddBuff(attacker, unit, new TrundleCircleSlow(slow), 1, 1, 0.3f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }

    public class TrundleCircleSlow : BuffScript
    {
        private readonly float slow;

        public TrundleCircleSlow(float slow = -0.25f)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "TrundleCircleSlow",
            BuffTextureName = "XinZhao_CrescentSweep.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slow);
        }
    }

    public class PillarExpirationTimer : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "PillarExpirationTimer",
            BuffTextureName = "XinZhao_CrescentSweep.dds",
        };

        public override void OnActivate()
        {
            SetNoRender(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            if (!IsDead(owner))
            {
                ApplyDamage(attacker, owner, 4000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_RAW, 1, 0, 0, false, false, attacker);
            }
        }
    }

    public class TrundlePainShred : BuffScript
    {
        private readonly float armor;
        private readonly float resist;
        private readonly float drain;
        private readonly float drainSeconds;
        private float tick;
        private int ticks;

        public TrundlePainShred(float armor = 0, float resist = 0, float drain = 0, float drainSeconds = 4)
        {
            this.armor = armor;
            this.resist = resist;
            this.drain = drain;
            this.drainSeconds = drainSeconds <= 0 ? 4f : drainSeconds;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "TrundleUltParticle.troy" },
            BuffName = "TrundlePainShred",
            BuffTextureName = "Trundle_Agony.dds",
            IsDeathRecapSource = true,
        };

        public override void OnActivate()
        {
            float half = drain / 2f;
            ApplyDamage(attacker, owner, half, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            IncHealth(attacker, half, attacker);
            SpellCast(attacker, owner, owner.Position3D, owner.Position3D, 2, SpellSlotType.ExtraSlots,
                1, true, false, false, true, false, false, default);
        }

        public override void OnUpdateActions()
        {
            if (ticks >= 4)
            {
                return;
            }
            if (!FCS.ExecutePeriodically(1, ref tick, false))
            {
                return;
            }
            ticks++;
            float part = drain / 8f;
            ApplyDamage(attacker, owner, part, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PERIODIC, 1, 0, 0, false, false, attacker);
            IncHealth(attacker, part, attacker);
            SpellCast(attacker, owner, owner.Position3D, owner.Position3D, 1, SpellSlotType.ExtraSlots,
                1, true, false, false, true, false, false, default);
        }

        public override void OnUpdateStats()
        {
            float portion = Portion();
            IncFlatArmorMod(owner, -armor * portion);
            IncFlatSpellBlockMod(owner, -resist * portion);
        }

        private float Portion()
        {
            return 0.5f + 0.5f * System.Math.Clamp(lifeTime / drainSeconds, 0f, 1f);
        }
    }

    public class TrundlePainBuff : BuffScript
    {
        private readonly float armor;
        private readonly float resist;
        private readonly float drainSeconds;

        public TrundlePainBuff(float armor = 0, float resist = 0, float drainSeconds = 4)
        {
            this.armor = armor;
            this.resist = resist;
            this.drainSeconds = drainSeconds <= 0 ? 4f : drainSeconds;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "C_BUFFBONE_GLB_HEAD_LOC" },
            AutoBuffActivateEffect = new[] { "Trundle_R_Glowy_Eyes.troy" },
            BuffName = "TrundlePainBuff",
            BuffTextureName = "Trundle_Agony.dds",
        };

        public override void OnUpdateStats()
        {
            float portion = 0.5f + 0.5f * System.Math.Clamp(lifeTime / drainSeconds, 0f, 1f);
            IncFlatArmorMod(owner, armor * portion);
            IncFlatSpellBlockMod(owner, resist * portion);
        }
    }

    public class TrundleDiseaseOverseer : BuffScript
    {
        private const SpellDataFlags EnemyUnits =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        private readonly HashSet<uint> listening = new();

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TrundleDiseaseOverseer",
            BuffTextureName = "Trundle_Contaminate.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions()
        {
            foreach (var unit in FCS.GetUnitsInArea(owner, owner.Position3D, 1000, EnemyUnits))
            {
                if (unit == owner || unit is BaseTurret || !listening.Add(unit.NetId))
                {
                    continue;
                }
                ApiEventManager.OnDeath.AddListener(this, unit, OnUnitDied);
            }
        }

        private void OnUnitDied(DeathData data)
        {
            if (data?.Unit == null || data.Unit == owner || IsDead(owner))
            {
                return;
            }
            if (Vector2.Distance(data.Unit.Position, owner.Position) > 1000f)
            {
                return;
            }
            int lvl = System.Math.Clamp(GetLevel(owner), 1, 18);
            float percent = lvl >= 15 ? 0.06f : lvl >= 12 ? 0.05f : lvl >= 9 ? 0.04f : lvl >= 5 ? 0.03f : 0.02f;
            IncHealth(owner, GetMaxHealth(data.Unit) * percent, owner);
        }
    }
}

namespace CharScripts
{
    public class CharScriptTrundle : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [2, 1, 0, 3]; // E -> W -> Q -> R
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.28f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.TrundleDiseaseOverseer(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }
    }
}
