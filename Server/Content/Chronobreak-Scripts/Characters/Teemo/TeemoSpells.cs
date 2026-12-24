// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Teemo). Numbers come from spell data.
// EffectNAmount is 1-based (index 0 is level 0).
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using FCS = Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    // Q — Blinding Dart. Missile comes from the spell data.
    public class BlindingDart : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missile, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);
            // Blind lives in CBProject-Converted. The string add reads BuffType.BLIND, which forces attacks to miss.
            ApiFunctionManager.AddBuff("Blind", data.Effect2Amount[rank], 1, spell, target, owner);
        }
    }

    // W — Move Quick. Passive haste is TeemoMoveQuickSpeed; this cast is the active burst.
    public class MoveQuick : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            // Effect1 is the passive percent (10-26). The active is double that and is not a separate effect.
            float active = spell.Data.Effect1Amount[rank] * 2f / 100f;
            SpellBuffRemove(owner, nameof(Buffs.TeemoMoveQuickSpeed), owner);
            AddBuff(owner, owner, new Buffs.MoveQuick(active), 1, 1, 3,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }

    // E — Toxic Shot. Learning it (and casting it) keeps the on-hit aura up.
    public class ToxicShot : SpellScript
    {
        public override bool? BotWantsCast(AttackableUnit target) => false; // passive

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            AddBuff(owner, owner, new Buffs.ToxicShot(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
        }
    }

    // ExtraSpell1. Chronobreak only deals attack damage inside TargetExecute.
    public class ToxicShotAttack : SpellScript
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
            // Base AD plus physicalDamageRatio 1 adds bonus AD once. Poison is ToxicShot.OnHitUnit.
            ApplyDamage(owner, target, GetBaseAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, owner);
        }
    }

    // R — Noxious Trap. Ammo recharge is spell data (MaxAmmo / AmmoRechargeTime); the cast places a mushroom.
    public class BantamTrap : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            CastingBreaksStealth = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            // Effect1 is the whole poison, Coefficient the whole AP ratio. Four ticks share it.
            float tick = (data.Effect1Amount[rank] + ap * data.Coefficient) / 4f;
            float slow = -data.Effect2Amount[rank] / 100f;
            float radius = data.BounceRadius > 0 ? data.BounceRadius : 450f;
            Vector3 landing = spell.CurrentCastInfo?.TargetPosition ?? owner.Position3D;
            Vector2 dir = landing.ToVector2() - owner.Position;
            if (dir.LengthSquared() < 1f)
            {
                dir = owner.Direction.ToVector2();
            }
            if (dir.LengthSquared() < 0.0001f)
            {
                dir = new Vector2(1, 0);
            }
            dir = Vector2.Normalize(dir);

            Minion trap = ApiFunctionManager.AddMinion(owner, "TeemoMushroom", "Noxious Trap", landing.ToVector2(),
                owner.Team, owner.SkinID, false, true, false, true, "", true, 1, 330);
            trap.IsImmovable = true;
            AddBuff(owner, trap, new Buffs.NoxiousTrap(tick, slow, radius, dir), 1, 1, 600,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class MoveQuick : BuffScript
    {
        private readonly float moveSpeedMod;

        public MoveQuick(float moveSpeedMod = 0.2f)
        {
            this.moveSpeedMod = moveSpeedMod;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "spine" },
            AutoBuffActivateEffect = new[] { "MoveQuick_buf2.troy" },
            BuffName = "Move Quick2",
            BuffTextureName = "Teemo_MoveQuick.dds",
            SpellToggleSlot = 2,
        };

        public override void OnDeactivate(bool expired)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(TeemoMoveQuickDebuff)) > 0)
            {
                return;
            }
            int rank = GetSlotSpellLevel((ObjAIBase)owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank > 0)
            {
                AddBuff((ObjAIBase)owner, owner, new TeemoMoveQuickSpeed(), 1, 1, 25000,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
        }

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, moveSpeedMod);
        }
    }

    public class TeemoMoveQuickSpeed : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "spine" },
            AutoBuffActivateEffect = new[] { "MoveQuick_buf.troy" },
            BuffName = "Move Quick",
            BuffTextureName = "Teemo_MoveQuick.dds",
        };

        public override void OnTakeDamage(ObjAIBase source, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (source == null || source.Team == owner.Team || damageAmount <= 0)
            {
                return;
            }
            if (source is not Champion && source is not BaseTurret)
            {
                return;
            }
            SpellBuffRemove(owner, nameof(TeemoMoveQuickSpeed), (ObjAIBase)owner);
            AddBuff((ObjAIBase)owner, owner, new TeemoMoveQuickDebuff(), 1, 1, 5,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }

        public override void OnUpdateStats()
        {
            var teemo = (ObjAIBase)owner;
            int rank = System.Math.Clamp(GetSlotSpellLevel(teemo, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            IncPercentMovementSpeedMod(owner, teemo.Spells.W.Data.Effect1Amount[rank] / 100f);
        }
    }

    // Enemy damage drops the passive haste. The debuff itself has no slow; it only blocks the haste from returning.
    public class TeemoMoveQuickDebuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Move Quick Daze",
            BuffTextureName = "Teemo_MoveQuick.dds",
        };

        public override void OnDeactivate(bool expired)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(MoveQuick)) > 0)
            {
                return;
            }
            var teemo = (ObjAIBase)owner;
            if (GetSlotSpellLevel(teemo, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) > 0)
            {
                AddBuff(teemo, owner, new TeemoMoveQuickSpeed(), 1, 1, 25000,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
        }
    }

    public class ToxicShot : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Toxic Attack",
            BuffTextureName = "Teemo_PoisonedDart.dds",
            SpellToggleSlot = 3,
        };

        public override void OnActivate()
        {
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, 1, false);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, true);
        }

        public override void OnUpdateStats()
        {
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, 1, false);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target is BaseTurret || target.Team == owner.Team)
            {
                return;
            }
            if (hitResult is HitResult.HIT_Miss or HitResult.HIT_Dodge)
            {
                return;
            }
            var teemo = (ObjAIBase)owner;
            int rank = System.Math.Clamp(GetSlotSpellLevel(teemo, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = teemo.Spells.E.Data;
            float ap = GetFlatMagicDamageMod(teemo);
            float onHit = data.Effect3Amount[rank] + ap * data.Coefficient;
            float perTick = data.Effect1Amount[rank] + ap * data.Coefficient2;
            ApplyDamage(teemo, target, onHit, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, teemo);
            AddBuff(teemo, target, new ToxicShotParticle(perTick), 1, 1, 4.1f,
                BuffAddType.RENEW_EXISTING, BuffType.POISON, 0, true, false, false);
        }
    }

    public class ToxicShotParticle : BuffScript
    {
        private readonly float damagePerTick;
        private float tick;

        public ToxicShotParticle(float damagePerTick = 0)
        {
            this.damagePerTick = damagePerTick;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "head" },
            AutoBuffActivateEffect = new[] { "Global_poison.troy" },
            BuffName = "Toxic Shot",
            BuffTextureName = "Teemo_PoisonedDart.dds",
            IsDeathRecapSource = true,
        };

        public override void OnUpdateActions()
        {
            // Four ticks over 4 seconds. Duration is 4.1 so the tick at t = 4 still lands.
            if (FCS.ExecutePeriodically(1, ref tick, false))
            {
                ApplyDamage(attacker, owner, damagePerTick, DamageType.DAMAGE_TYPE_MAGICAL,
                    DamageSource.DAMAGE_SOURCE_PERIODIC, 1, 0, 0, false, false, attacker);
            }
        }
    }

    // Mushroom. Arms after 1s, triggers at 160, poisons everyone in the spell's BounceRadius.
    public class NoxiousTrap : BuffScript
    {
        private const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
        private const SpellDataFlags Friends =
            SpellDataFlags.AffectFriends | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        private readonly float tickDamage;
        private readonly float slow;
        private readonly float explodeRadius;
        private readonly Vector2 travelDir;
        private Fade fade;
        private bool exploded;
        private int bounces;
        private bool bouncing;

        public NoxiousTrap(float tickDamage = 50, float slow = -0.3f, float explodeRadius = 450, Vector2 travelDir = default)
        {
            this.tickDamage = tickDamage;
            this.slow = slow;
            this.explodeRadius = explodeRadius;
            this.travelDir = travelDir;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Noxious Trap",
            BuffTextureName = "Bowmaster_ArchersMark.dds",
        };

        public override void OnActivate()
        {
            SetStealthed(owner, true);
            fade = PushCharacterFade(owner, 0.3f, 1.5f);
            TeamId enemy = owner.Team == TeamId.TEAM_CHAOS ? TeamId.TEAM_ORDER : TeamId.TEAM_CHAOS;
            owner.SetVisibleByTeam(owner.Team, true);
            owner.SetVisibleByTeam(enemy, false);
            ApiFunctionManager.AddUnitPerceptionBubble(owner, 330, 600, owner.Team);
            owner.Stats.ManaPoints.BaseValue = 600;
            owner.Stats.CurrentMana = 600;
            TryBounce();
        }

        public override void OnUpdateStats()
        {
            SetStealthed(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            SetStealthed(owner, false);
            if (fade != null)
            {
                PopCharacterFade(owner, fade);
            }
            if (!IsDead(owner))
            {
                ApplyDamage(attacker, owner, 4000, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_RAW, 1, 0, 0, false, false, attacker);
            }
        }

        public override void OnUpdateActions()
        {
            owner.Stats.CurrentMana = System.Math.Max(0, 600f - lifeTime);
            if (exploded || lifeTime < 1f || bouncing)
            {
                return;
            }
            foreach (var unit in FCS.GetUnitsInArea(attacker, owner.Position3D, 160, Enemies))
            {
                if (unit == owner)
                {
                    continue;
                }
                Explode();
                return;
            }
        }

        public override void OnMoveEnd()
        {
            bouncing = false;
            if (!exploded)
            {
                TryBounce();
            }
        }

        private void TryBounce()
        {
            if (bounces >= 8 || travelDir.LengthSquared() < 0.0001f)
            {
                return;
            }
            bool neighbor = false;
            foreach (var unit in FCS.GetUnitsInArea(attacker, owner.Position3D, 300, Friends, nameof(NoxiousTrap), true))
            {
                if (unit != owner)
                {
                    neighbor = true;
                    break;
                }
            }
            if (!neighbor)
            {
                return;
            }
            Vector2 dest = owner.Position + travelDir * 350f;
            if (!ApiFunctionManager.IsWalkable(dest.X, dest.Y))
            {
                return;
            }
            bounces++;
            bouncing = true;
            owner.DashToLocation(dest, 1000, 50, true, false, ignoreImmovable: true);
        }

        private void Explode()
        {
            if (exploded)
            {
                return;
            }
            exploded = true;
            foreach (var unit in FCS.GetUnitsInArea(attacker, owner.Position3D, explodeRadius, Enemies))
            {
                if (unit == owner)
                {
                    continue;
                }
                AddBuff(attacker, unit, new BantamTrap(tickDamage, slow), 1, 1, 4.1f,
                    BuffAddType.REPLACE_EXISTING, BuffType.POISON, 0, true, false, false);
            }
            SpellBuffRemoveCurrent(owner);
        }
    }

    // Poison and slow left on units the mushroom hits. Class name matches the TestGrounds debuff (BantamTrap).
    public class BantamTrap : BuffScript
    {
        private readonly float tickDamage;
        private readonly float slow;
        private float tick;

        public BantamTrap(float tickDamage = 50, float slow = -0.3f)
        {
            this.tickDamage = tickDamage;
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "" },
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "BantamTrap",
            BuffTextureName = "Teemo_PoisonedDart.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slow);
        }

        public override void OnUpdateActions()
        {
            if (FCS.ExecutePeriodically(1, ref tick, false))
            {
                ApplyDamage(attacker, owner, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL,
                    DamageSource.DAMAGE_SOURCE_PERIODIC, 1, 0, 0, false, false, attacker);
            }
        }
    }

    public class CamouflageBuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CamoflagueBuff",
            BuffTextureName = "BlindMonk_BlindingStrike.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentAttackSpeedMod(owner, 0.4f);
        }
    }

    public class CamouflageStealth : BuffScript
    {
        public static readonly Dictionary<uint, float> BrokeAtByOwner = new();

        private Fade fade;
        private Vector2 lastPosition;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CamouflageStealth",
            BuffTextureName = "Teemo_Camouflage.dds",
        };

        public override void OnActivate()
        {
            SetStealthed(owner, true);
            fade = PushCharacterFade(owner, 0.3f, 0.2f);
            lastPosition = owner.Position;
        }

        public override void OnDeactivate(bool expired)
        {
            BrokeAtByOwner[owner.NetId] = GetTime();
            SetStealthed(owner, false);
            if (fade != null)
            {
                PopCharacterFade(owner, fade);
            }
            AddBuff(attacker, owner, new CamouflageBuff(), 1, 1, 3,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        public override void OnUpdateStats()
        {
            SetStealthed(owner, true);
        }

        public override void OnUpdateActions()
        {
            if (Vector2.DistanceSquared(owner.Position, lastPosition) > 1f)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnLaunchAttack(AttackableUnit target)
        {
            SpellBuffRemoveCurrent(owner);
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellVars != null && spellVars.CastingBreaksStealth)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptTeemo : CharScript
    {
        private Vector2 lastPosition;
        private float stillSince;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            lastPosition = owner.Position;
            stillSince = GetTime();
            LearnPassives();
        }

        public override void OnLevelUpSpell(int slot)
        {
            LearnPassives();
        }

        public override void OnUpdateActions()
        {
            if (IsDead(owner))
            {
                stillSince = GetTime();
                return;
            }
            if (Vector2.DistanceSquared(owner.Position, lastPosition) > 1f)
            {
                lastPosition = owner.Position;
                stillSince = GetTime();
                return;
            }
            float brokeAt = Buffs.CamouflageStealth.BrokeAtByOwner.GetValueOrDefault(owner.NetId, 0f);
            float waited = GetTime() - System.Math.Max(stillSince, brokeAt);
            if (waited < 2f)
            {
                return;
            }
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.CamouflageStealth)) == 0)
            {
                AddBuff(owner, owner, new Buffs.CamouflageStealth(), 1, 1, 25000,
                    BuffAddType.REPLACE_EXISTING, BuffType.INVISIBILITY, 0, true, false, false);
            }
        }

        private void LearnPassives()
        {
            if (GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) > 0
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.TeemoMoveQuickSpeed)) == 0
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.MoveQuick)) == 0
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.TeemoMoveQuickDebuff)) == 0)
            {
                AddBuff(owner, owner, new Buffs.TeemoMoveQuickSpeed(), 1, 1, 25000,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
            if (GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) > 0)
            {
                AddBuff(owner, owner, new Buffs.ToxicShot(), 1, 1, 25000,
                    BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }
    }
}
