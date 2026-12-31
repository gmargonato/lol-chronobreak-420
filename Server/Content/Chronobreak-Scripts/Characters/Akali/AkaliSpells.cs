// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba.
// Numbers come from the 4.20 spell data. EffectNAmount is 1-based (index 0 is Level0).
using System;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    static class AkaliKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static float RechargeSeconds(ObjAIBase unit)
        {
            int rank = Math.Clamp(GetSlotSpellLevel(unit, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            float seconds = unit.Spells.R.Data.Effect3Amount[rank] * (1f + GetPercentCooldownMod(unit));
            return Math.Max(0.5f, seconds);
        }
    }

    // Passive slot. The disciplines themselves live on the buff added by CharScriptAkali.
    public class AkaliTwinDisciplines : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Mark of the Assassin. The spell data already launches the missile.
    public class AkaliMota : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float hitDamage = data.Effect5Amount[rank] + ap * data.Coefficient;
            float markDamage = data.Effect1Amount[rank] + ap * data.Coefficient2;
            return hitDamage + markDamage;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float hitDamage = data.Effect5Amount[rank] + ap * data.Coefficient;
            float markDamage = data.Effect1Amount[rank] + ap * data.Coefficient2;
            float energy = data.Effect2Amount[rank];
            ApplyDamage(attacker, target, hitDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            AddBuff(attacker, target, new Buffs.AkaliMota(markDamage, energy), 1, 1, data.Effect4Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
        }
    }

    // W — Twilight Shroud. Area cast: the zone buff ticks, so units are not also hit here.
    public class AkaliSmokeBomb : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape;

        public override System.Numerics.Vector2? BotAim(AttackableUnit target) => owner.Position;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.AkaliSmokeBomb)) > 0)
            {
                return false;
            }
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            int nearbyEnemies = 0;
            foreach (var u in GetUnitsInArea(owner, owner.Position3D, 600f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (!u.Stats.IsDead) nearbyEnemies++;
            }
            if (target == owner)
            {
                return nearbyEnemies > 0 && (myHp < 0.60f || nearbyEnemies >= 2);
            }
            return target is Champion && nearbyEnemies > 0 && (myHp < 0.50f || nearbyEnemies >= 2);
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            // The slow of the shroud neither breaks nor is blocked by spell shields.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 center = GetCastSpellTargetPos(spell);
            AddBuff(owner, owner, new Buffs.AkaliSmokeBomb(center, data.CastRadius[0], data.Effect2Amount[rank] / 100f, data.Effect3Amount[rank] / 100f),
                1, 1, data.Effect1Amount[rank], BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // E — Crescent Slash. SelfAOE already selects units, so this must not search again.
    public class AkaliShadowSwipe : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_PHYSICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float damage = data.Effect1Amount[rank] + GetTotalAttackDamage(owner) * (data.Effect3Amount[rank] / 100f) + ap * data.Coefficient;
            if (target != null && owner.Spells.Q.Level > 0 && GetBuffCountFromCaster(target, owner, nameof(Buffs.AkaliMota)) > 0)
            {
                var mark = owner.Spells.Q.Data;
                int markRank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
                damage += mark.Effect1Amount[markRank] + ap * mark.Coefficient2;
            }
            return damage;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            // Effect3 is 60: 60% of total attack damage. Coefficient is the AP ratio.
            float damage = data.Effect1Amount[rank] + GetTotalAttackDamage(owner) * (data.Effect3Amount[rank] / 100f) + ap * data.Coefficient;
            bool marked = GetBuffCountFromCaster(target, owner, nameof(Buffs.AkaliMota)) > 0;
            if (marked)
            {
                SpellBuffRemove(target, nameof(Buffs.AkaliMota), owner, 0);
            }
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
            if (!marked)
            {
                return;
            }
            var mark = owner.Spells.Q.Data;
            int markRank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float markDamage = mark.Effect1Amount[markRank] + ap * mark.Coefficient2;
            ApplyDamage(attacker, target, markDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            IncPAR(owner, mark.Effect2Amount[markRank], PrimaryAbilityResourceType.Energy);
        }
    }

    // R — Shadow Dance (3 charges via engine ammo system; starts at 2 when first learned).
    public class AkaliShadowDance : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 3);
            float perCast = spell.Data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
            int charges = Math.Clamp(spell.CurrentAmmo, 1, 3);
            return perCast * charges;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.25f && targetHp > 0.25f) return false;
            foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && System.Numerics.Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.65f || targetHp > 0.30f) return false;
                }
            }
            return null;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            // Akali still dashes at a spell-shielded target: the strike breaks the shield.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
        };

        public override void OnActivate()
        {
            spell.ConfigureAmmo(initialAmmo: 2);
        }

        public override bool CanCast() => GetCanMove(owner) && GetCanCast(owner);

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 3);
            float damage = spell.Data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
            Vector3 start = GetUnitPosition(owner);
            Vector3 destination = LandShort(start, GetUnitPosition(target), 75f);
            Vector3 flat = destination - start;
            flat.Y = 0;
            float speed = GetMovementSpeed(owner) + 1600f;
            AddBuff(owner, owner, new Buffs.AkaliShadowDanceKick(target, destination, speed, damage), 1, 1, flat.Length() / speed + 0.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }

        static Vector3 LandShort(Vector3 from, Vector3 to, float stopShort)
        {
            Vector3 delta = to - from;
            delta.Y = 0;
            float length = delta.Length();
            if (length <= stopShort || length < 1f)
            {
                return from;
            }
            Vector3 land = from + delta / length * (length - stopShort);
            land.Y = from.Y;
            return land;
        }
    }
}

namespace Buffs
{
    public class AkaliMota : BuffScript
    {
        readonly float motaDamage;
        readonly float energyReturn;
        EffectEmitter mark;
        EffectEmitter mark2;
        bool spent;

        public AkaliMota(float motaDamage = 0, float energyReturn = 0)
        {
            this.motaDamage = motaDamage;
            this.energyReturn = energyReturn;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AkaliMota",
            BuffTextureName = "AkaliMota.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out mark, out _, "akali_markOftheAssasin_marker_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, default, default, false, false);
            SpellEffectCreate(out mark2, out _, "akali_markOftheAssasin_marker_tar_02.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, default, default, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(mark);
            SpellEffectRemove(mark2);
        }

        public override void OnBeingHit(ObjAIBase hitter, ref float damageAmount, DamageType damageType, DamageSource damageSource, HitResult hitResult)
        {
            if (spent || hitter != GetBuffCasterUnit() || damageSource != DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                return;
            }
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            spent = true;
            ApplyDamage(hitter, owner, motaDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, hitter);
            IncPAR(hitter, energyReturn, PrimaryAbilityResourceType.Energy);
            SpellBuffRemove(owner, nameof(AkaliMota), hitter, 0);
        }
    }

    public class AkaliSmokeBomb : BuffScript
    {
        readonly Vector3 center;
        readonly float radius;
        readonly float speedBurst;
        readonly float slow;
        Region bubble;
        EffectEmitter green;
        EffectEmitter? red;
        bool wasInside;

        public AkaliSmokeBomb(Vector3 center = default, float radius = 390f, float speedBurst = 0.2f, float slow = 0)
        {
            this.center = center;
            this.radius = radius;
            this.speedBurst = speedBurst;
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AkaliSmokeBomb",
            BuffTextureName = "AkaliTwilightShroud.dds",
            // The shroud stays on the ground if Akali dies.
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            bubble = AddPosPerceptionBubble(GetTeamID_CS(owner), radius, center, 8f, null, true);
            SpellEffectCreate(out green, out red, "akali_smoke_bomb_tar_team_green.troy", "akali_smoke_bomb_tar_team_red.troy", GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, default, default, center, owner, default, default, false, default, default, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (bubble != null)
            {
                RemovePerceptionBubble(bubble);
            }
            SpellEffectRemove(green);
            SpellEffectRemove(red);
            SpellBuffRemove(owner, nameof(AkaliWStealth), (ObjAIBase)owner, 0);
        }

        public override void OnUpdateActions()
        {
            var akali = (ObjAIBase)owner;
            bool inside = !akali.Stats.IsDead && DistanceBetweenObjectAndPoint(owner, center) <= radius;
            if (inside && !wasInside && GetBuffCountFromCaster(owner, owner, nameof(AkaliWBuff)) == 0)
            {
                AddBuff(akali, owner, new AkaliWBuff(speedBurst), 1, 1, 1f, BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
            wasInside = inside;
            if (inside && GetBuffCountFromCaster(owner, owner, nameof(AkaliWStealthBreak)) == 0)
            {
                if (GetBuffCountFromCaster(owner, owner, nameof(AkaliWStealth)) == 0)
                {
                    AddBuff(akali, owner, new AkaliWStealth(), 1, 1, Math.Max(0.1f, Buff.RemainingDuration), BuffAddType.RENEW_EXISTING, BuffType.INVISIBILITY, 0, true, false, false);
                }
            }
            else if (!inside)
            {
                SpellBuffRemove(owner, nameof(AkaliWStealth), akali, 0);
            }

            foreach (AttackableUnit unit in GetUnitsInArea(akali, center, radius, Spells.AkaliKit.Enemies, default, true))
            {
                AddBuff(akali, unit, new AkaliWDebuff(-slow), 1, 1, 0.5f, BuffAddType.RENEW_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }

    public class AkaliWStealth : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AkaliTwilightShroud",
            BuffTextureName = "AkaliTwilightShroud.dds",
        };

        public override void OnActivate()
        {
            SetStealthed(owner, true);
            SetGhosted(owner, true);
            PushCharacterFade(owner, 0.2f, 0);
        }

        public override void OnDeactivate(bool expired)
        {
            SetStealthed(owner, false);
            SetGhosted(owner, false);
            PushCharacterFade(owner, 1f, 0);
        }

        public override void OnUpdateStats()
        {
            SetStealthed(owner, true);
            SetGhosted(owner, true);
        }

        public override void OnLaunchAttack(AttackableUnit target) => Break();

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellName is "AkaliSmokeBomb" || spellName.Contains("BasicAttack"))
            {
                return;
            }
            Break();
        }

        void Break()
        {
            var akali = (ObjAIBase)owner;
            AddBuff(akali, owner, new AkaliWStealthBreak(), 1, 1, 0.65f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, true);
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class AkaliWStealthBreak : BuffScript
    {
    }

    public class AkaliWBuff : BuffScript
    {
        readonly float initial;

        public AkaliWBuff(float initial = 0)
        {
            this.initial = initial;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AkaliTwilightShroudBuff",
            BuffTextureName = "AkaliTwilightShroud.dds",
        };

        public override void OnUpdateStats()
        {
            float remain = Math.Clamp(1f - lifeTime, 0f, 1f);
            IncPercentMovementSpeedMod(owner, initial * remain);
        }
    }

    public class AkaliWDebuff : BuffScript
    {
        readonly float slow;

        public AkaliWDebuff(float slow = 0)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "AkaliTwilightShroudDebuff",
            BuffTextureName = "AkaliTwilightShroud.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }

    // The dash. It strikes on arrival, not when Akali died or was knocked away on the way.
    public class AkaliShadowDanceKick : BuffScript
    {
        readonly AttackableUnit victim;
        readonly Vector3 destination;
        readonly float speed;
        readonly float damage;
        OwnDash dash;
        EffectEmitter trail;

        public AkaliShadowDanceKick(AttackableUnit victim = null, Vector3 destination = default, float speed = 0, float damage = 0)
        {
            this.victim = victim;
            this.destination = destination;
            this.speed = speed;
            this.damage = damage;
        }

        public override void OnActivate()
        {
            dash = new OwnDash((ObjAIBase)owner, destination, speed, 0, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
            PlayAnimation("Spell4", 0, owner, true, false, true);
            SpellEffectCreate(out trail, out _, "akali_shadowDance_mis.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, victim, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            UnlockAnimation(owner, true);
            SpellEffectRemove(trail);
        }

        public override void OnUpdateActions()
        {
            if (!dash.Flying())
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnMoveSuccess()
        {
            if (!dash.Arrived)
            {
                return;
            }
            var akali = (ObjAIBase)owner;
            if (!victim.Stats.IsDead)
            {
                BreakSpellShields(victim);
                ApplyDamage(akali, victim, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, akali);
                if (victim is Champion)
                {
                    dash.Attack(victim);
                }
            }
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class AkaliTwinDisciplines : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AkaliTwinDisciplines",
            BuffTextureName = "AkaliTwinDisciplines.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions()
        {
            var akali = (ObjAIBase)owner;
            float ap = GetFlatMagicDamageMod(owner);
            float bonusAd = GetFlatPhysicalDamageMod(owner);
            float forcePercent = 100f * (0.06f + ap / 600f);
            float mightPercent = 100f * (0.06f + bonusAd / 600f);
            SetBuffToolTipVar(1, forcePercent);
            SetBuffToolTipVar(2, mightPercent);
            AddBuff(akali, owner, new AkaliTwinAp(), 1, 1, 1.1f, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(akali, owner, new AkaliTwinDmg(), 1, 1, 1.1f, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);

            int eRank = GetSlotSpellLevel(akali, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (eRank > 0)
            {
                float adRatio = akali.Spells.E.Data.Effect3Amount[Math.Clamp(eRank, 1, 5)] / 100f;
                SetSpellToolTipVar(GetTotalAttackDamage(akali) * adRatio, 1, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, akali);
            }
            int rRank = GetSlotSpellLevel(akali, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rRank > 0)
            {
                SetSpellToolTipVar(Spells.AkaliKit.RechargeSeconds(akali), 1, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, akali);
            }
        }
    }

    public class AkaliTwinAp : BuffScript
    {
        float multiplier = 0.06f;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "", "R_hand" },
            AutoBuffActivateEffect = new[] { "", "akali_twinDisciplines_AP_buf.troy" },
            BuffName = "AkaliTwinAP",
            BuffTextureName = "AkaliTwinDisciplines.dds",
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions()
        {
            float ap = GetFlatMagicDamageMod(owner);
            multiplier = 0.06f + ap / 600f;
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            float bonus = GetTotalAttackDamage(attacker) * multiplier;
            ApplyDamage(attacker, target, bonus, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, attacker);
        }
    }

    public class AkaliTwinDmg : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "L_hand" },
            AutoBuffActivateEffect = new[] { "akali_twinDisciplines_DMG_buf.troy" },
            BuffName = "AkaliTwinDmg",
            BuffTextureName = "AkaliTwinDisciplines.dds",
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions()
        {
            float bonusAd = GetFlatPhysicalDamageMod(owner);
            charVars.VampPercent = 0.06f + bonusAd / 600f;
        }

        public override void OnUpdateStats() => IncPercentSpellVampMod(owner, charVars.VampPercent);
    }
}

namespace CharScripts
{
    public class CharScriptAkali : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [0, 3, 2];    // Q -> R -> E; exclude W
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.35f;

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.AkaliTwinDisciplines(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("IsNinja", 25000, 1, null, owner, owner);
            charVars.VampPercent = 0;
        }

        public override void OnKill(AttackableUnit target) => RestoreCharge(target);

        public override void OnAssist(ObjAIBase killer, AttackableUnit target) => RestoreCharge(target);

        void RestoreCharge(AttackableUnit target)
        {
            if (target is Champion)
            {
                owner.Spells.R.AddAmmo(1);
            }
        }
    }
}
