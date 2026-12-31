#nullable enable
// Patch 4.20 Gold Standard implementation for Anivia.
// Numbers come from 4.20 spell data (FlashFrost, Crystallize, Frostbite, GlacialStorm).
// EffectNAmount is 1-based (index 0 is Level0).
using System;
using System.Collections.Generic;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class AniviaKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public static readonly float[] RebirthArmorByLevel =
        {
            -40f, -40f, -40f, -40f,
            -25f, -25f, -25f,
            -10f, -10f, -10f, -10f,
            5f, 5f, 5f,
            20f, 20f, 20f, 20f
        };

        public static float GetRebirthArmorMod(ObjAIBase unit)
        {
            int lvl = Math.Clamp(GetLevel(unit), 1, 18);
            return RebirthArmorByLevel[lvl - 1];
        }

        public static bool IsChilled(AttackableUnit target, ObjAIBase anivia) =>
            GetBuffCountFromCaster(target, anivia, nameof(Buffs.AniviaChilled)) > 0;

        public static Vector3 ClampPoint(Vector3 start, Vector3 target, float maxRange)
        {
            Vector3 delta = target - start;
            delta.Y = 0f;
            float len = delta.Length();
            if (len < 1f)
            {
                return start + Vector3.UnitX * maxRange;
            }
            if (len > maxRange)
            {
                Vector3 clamped = start + delta / len * maxRange;
                clamped.Y = start.Y;
                return clamped;
            }
            return target;
        }
    }

    // Passive slot stub — Rebirth logic lives in Buffs.RebirthReady / Buffs.Rebirth.
    public class Rebirth : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            DoesntBreakShields = true,
        };
    }

    // Q — Flash Frost.
    // Pass-through: 60/90/120/150/180 (+0.5 AP) magic damage + 20% slow (Chilled) for 3s.
    // Detonation (recast or max range): 60/90/120/150/180 (+0.5 AP) magic damage + 1s stun + Chilled for 3s.
    public class FlashFrost : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        // Bots: the missile's own wind-up.
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Delay: 0.25f);

        // Bots: shatter the orb the exact tick an enemy champion enters the stun blast radius (and hold while traveling).
        public override bool? BotWantsRecast(AttackableUnit? target)
        {
            if (!HasBuff(owner, nameof(Buffs.FlashFrost))) return null;
            if (Buffs.FlashFrost.OrbNearAnyEnemyChampion(owner)) return true;
            return target is not null and not Champion && Buffs.FlashFrost.OrbNear(owner, target);
        }

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (!HasBuff(owner, nameof(Buffs.FlashFrost))) return null;
            return BotWantsRecast(target);
        }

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
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.FlashFrost)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.FlashFrost), owner, 0);
                return;
            }

            int rank = Math.Clamp(level, 1, 5);
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = AniviaKit.ClampPoint(start, GetCastSpellTargetPos(spell), 1075f);
            FaceDirection(owner, targetPos);

            SetSlotSpellCooldownTime(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0.285f);
            AddBuff(owner, owner, new Buffs.FlashFrost(rank), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            // ExtraSpell1 (slot 0) = FlashFrostSpell
            SpellCast(owner, default, targetPos, targetPos, 0, SpellSlotType.ExtraSlots, rank, true, false, false, false, false, false, default);
        }
    }

    public class FlashFrostSpell : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }

            var data = owner.Spells.Q.Data;
            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            float dmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slow = -(data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : 20f) / 100f;

            BreakSpellShields(target);
            ApplyDamage(owner, target, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            AddBuff(owner, target, new Buffs.AniviaChilled(slow, 0f), 1, 1, 3f,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
        }
    }

    // W — Crystallize.
    // Summons a 400/500/600/700/800 unit wide impassable wall of ice (4/5/6/7/8 blocks) for 5s.
    public class Crystallize : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        private static readonly int[] WallSegments = { 4, 5, 6, 7, 8 };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float duration = data.Effect1Amount[rank] > 0f ? data.Effect1Amount[rank] : 5f;
            float lineWidth = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : (300f + 100f * rank);
            int segments = WallSegments[rank - 1];

            Vector3 ownerPos = GetUnitPosition(owner);
            Vector3 targetPos = AniviaKit.ClampPoint(ownerPos, GetCastSpellTargetPos(spell), 1000f);
            float distance = DistanceBetweenPoints(ownerPos, targetPos);
            TeamId teamID = GetTeamID_CS(owner);

            FaceDirection(owner, targetPos);
            Vector3 facingPoint = GetPointByUnitFacingOffset(owner, 9999f, 0f);

            // The helper starts at one end and stops a step short of the other: shift half a step to centre the wall.
            Vector3 toTarget = Vector3.Normalize(new Vector3(targetPos.X - ownerPos.X, 0, targetPos.Z - ownerPos.Z));
            Vector3 halfStep = new Vector3(-toTarget.Z, 0, toTarget.X) * (lineWidth / segments / 2f);

            foreach (Vector3 point in GetPointsOnLine(ownerPos, targetPos, lineWidth, distance, segments))
            {
                Vector3 pos = point + halfStep;
                Minion block = SpawnMinion("IceBlock", "AniviaIceblock", "idle.lua", pos, teamID,
                    true, true, true, true, false, false, 0, false, false);
                block.IsImmovable = true;
                FaceDirection(block, facingPoint);
                SetGhostProof(block, true);
                AddBuff(owner, block, new Buffs.Crystallize(), 1, 1, duration,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }
    }

    // E — Frostbite.
    // 55/85/115/145/175 (+0.5 AP) magic damage, doubled (2x) vs Chilled targets.
    public class Frostbite : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float dmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            bool chilled = AniviaKit.IsChilled(target, owner);
            if (chilled)
            {
                dmg *= 2f;
            }

            TeamId teamID = GetTeamID_CS(owner);
            string fx = chilled ? "cryo_FrostBite_chilled_tar.troy" : "cryo_FrostBite_tar.troy";
            SpellEffectCreate(out _, out _, fx, default, teamID, 10, 0, TeamId.TEAM_UNKNOWN,
                default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            ApplyDamage(owner, target, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
        }
    }

    // R — Glacial Storm.
    // Toggle AoE (400 radius): 80/120/160 (+0.25 AP) magic DPS, -20% MS/AS Chilled, drains 40/50/60 mana/s.
    // Cancels if out of mana, >1200 units away, or CC'd.
    public class GlacialStorm : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override BotToggle BotToggle => new(HasBuff(owner, nameof(Buffs.GlacialStorm)), 400f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override float AdjustCooldown()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.GlacialStorm)) == 0)
            {
                return 0f;
            }
            return float.NaN;
        }

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.GlacialStorm)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.GlacialStorm), owner, 0);
                return;
            }

            int rank = Math.Clamp(level, 1, 3);
            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = AniviaKit.ClampPoint(start, GetCastSpellTargetPos(spell), 625f);

            AddBuff(owner, owner, new Buffs.GlacialStorm(rank, targetPos), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class GlacialStormSpell : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    public class RebirthMarker : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Rebirth Marker",
            BuffTextureName = "Cryophoenix_Rebirth.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            if (owner is ObjAIBase ai)
            {
                SetBuffToolTipVar(1, Spells.AniviaKit.GetRebirthArmorMod(ai));
            }
        }

        public override void OnLevelUp()
        {
            if (owner is ObjAIBase ai)
            {
                SetBuffToolTipVar(1, Spells.AniviaKit.GetRebirthArmorMod(ai));
            }
        }
    }

    public class RebirthReady : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RebirthReady",
            BuffTextureName = "Cryophoenix_Rebirth.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
            OnPreDamagePriority = 9,
        };

        public override void OnLethalDamage(ObjAIBase attacker, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Rebirth)) > 0 ||
                GetBuffCountFromCaster(owner, owner, nameof(RebirthCooldown)) > 0)
            {
                return;
            }
            if (owner is not ObjAIBase ai)
            {
                return;
            }

            damageAmount = 0f;
            if (GetBuffCountFromCaster(owner, owner, nameof(GlacialStorm)) > 0)
            {
                SpellBuffRemove(owner, nameof(GlacialStorm), ai, 0);
            }

            float armorMod = Spells.AniviaKit.GetRebirthArmorMod(ai);
            AddBuff(ai, owner, new Rebirth(armorMod), 1, 1, 6f,
                BuffAddType.REPLACE_EXISTING, BuffType.AURA, 0, true, false, false);
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class Rebirth : BuffScript
    {
        private readonly float rebirthArmorMod;
        private bool oneFrame;

        public Rebirth(float rebirthArmorMod = -40f)
        {
            this.rebirthArmorMod = rebirthArmorMod;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Rebirth",
            BuffTextureName = "Cryophoenix_Rebirth.dds",
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            oneFrame = true;
            PushCharacterData("AniviaEgg", owner, false);
            IncHealth(owner, GetMaxHealth(owner), owner);

            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);

            SpellBuffRemoveType(owner, BuffType.POISON);
            SpellBuffRemoveType(owner, BuffType.SUPPRESSION);
            SpellBuffRemoveType(owner, BuffType.BLIND);
            SpellBuffRemoveType(owner, BuffType.COMBAT_DEHANCER);
            SpellBuffRemoveType(owner, BuffType.STUN);
            SpellBuffRemoveType(owner, BuffType.INVISIBILITY);
            SpellBuffRemoveType(owner, BuffType.SILENCE);
            SpellBuffRemoveType(owner, BuffType.TAUNT);
            SpellBuffRemoveType(owner, BuffType.POLYMORPH);
            SpellBuffRemoveType(owner, BuffType.SLOW);
            SpellBuffRemoveType(owner, BuffType.SNARE);
            SpellBuffRemoveType(owner, BuffType.DAMAGE);
            SpellBuffRemoveType(owner, BuffType.SLEEP);
            SpellBuffRemoveType(owner, BuffType.FEAR);
            SpellBuffRemoveType(owner, BuffType.CHARM);
        }

        public override void OnDeactivate(bool expired)
        {
            TeamId teamID = GetTeamID_CS(owner);
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            SetCanMove(owner, true);
            PopAllCharacterData(owner);

            if (owner is ObjAIBase ai)
            {
                AddBuff(ai, owner, new RebirthCooldown(), 1, 1, RebirthCooldown.Duration,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
            if (!IsDead(owner))
            {
                SpellEffectCreate(out _, out _, "Rebirth_cas.troy", default, teamID, 10, 0, TeamId.TEAM_UNKNOWN,
                    default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            }
        }

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
            IncFlatArmorMod(owner, rebirthArmorMod);
            IncFlatSpellBlockMod(owner, rebirthArmorMod);
            oneFrame = false;
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (oneFrame)
            {
                damageAmount = 0f;
            }
        }
    }

    public class RebirthCooldown : BuffScript
    {
        // 240 s in 4.20; no ability may exceed 60 s.
        public const float Duration = 60f;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RebirthCooldown",
            BuffTextureName = "Cryophoenix_Rebirth.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnDeactivate(bool expired)
        {
            if (owner is ObjAIBase ai)
            {
                AddBuff(ai, owner, new RebirthReady(), 1, 1, 25000f,
                    BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }
    }

    public class AniviaChilled : BuffScript
    {
        private readonly float msMod;
        private readonly float asMod;

        public AniviaChilled(float msMod = -0.2f, float asMod = 0f)
        {
            this.msMod = msMod;
            this.asMod = asMod;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Chilled",
            BuffTextureName = "Cryophoenix_FrigidOrb.dds",
        };

        public override void OnUpdateStats()
        {
            if (msMod != 0f)
            {
                IncPercentMultiplicativeMovementSpeedMod(owner, msMod);
            }
            if (asMod != 0f)
            {
                IncPercentMultiplicativeAttackSpeedMod(owner, asMod);
            }
        }
    }

    public class FlashFrost : BuffScript
    {
        private readonly int rank;
        private SpellMissile? flashMissileId;
        private bool missileAlive;

        public FlashFrost(int rank = 1)
        {
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Flash Frost",
            BuffTextureName = "Cryophoenix_FrigidOrb.dds",
            SpellToggleSlot = 1,
        };

        public override void OnActivate()
        {
            SetTargetingType(0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, TargetingType.Self, owner);
            missileAlive = false;
            flashMissileId = null;
            Orbs.AddOrUpdate(owner, this);
        }

        /// <summary>Whether the orb is passing close enough to stun this unit if it shattered now.</summary>
        public static bool OrbNear(ObjAIBase anivia, AttackableUnit unit) =>
            Orbs.TryGetValue(anivia, out var orb) && orb.missileAlive && orb.flashMissileId != null
            && Vector2.Distance(orb.flashMissileId.Position, unit.Position) <= 170f + unit.CollisionRadius;

        /// <summary>Whether any living enemy champion is inside the 210u manual-detonation stun radius right now.</summary>
        internal static bool OrbNearAnyEnemyChampion(ObjAIBase anivia)
        {
            if (!Orbs.TryGetValue(anivia, out var orb) || !orb.missileAlive || orb.flashMissileId == null)
            {
                return false;
            }
            Vector3 orbPos = GetMissilePosFromID(orb.flashMissileId);
            foreach (var unit in GetUnitsInArea(anivia, orbPos, 195f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (!IsDead(unit))
                {
                    return true;
                }
            }
            return false;
        }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AttackableUnit, FlashFrost> Orbs = new();

        static FlashFrost()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Orbs.Remove(c);
        }

        public override void OnLaunchMissile(SpellMissile missileId)
        {
            if (flashMissileId == null)
            {
                flashMissileId = missileId;
                missileAlive = true;
            }
        }

        // A wind-up broken by crowd control launches no orb: give the Q back.
        public override void OnUpdateStats()
        {
            // Shattering the orb is free. Set after the first press has paid its cost.
            if (owner is ObjAIBase caster)
            {
                SetPARCostInc(caster, 0, SpellSlotType.SpellSlots, -1000f, PrimaryAbilityResourceType.MANA);
            }
            if (flashMissileId == null && owner is ObjAIBase ai && ai.CastSpell?.SpellName != nameof(Spells.FlashFrostSpell))
            {
                SpellBuffRemove(owner, nameof(FlashFrost), ai, 0);
            }
        }

        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition)
        {
            if (spellName == nameof(Spells.FlashFrostSpell) && missileAlive)
            {
                missileAlive = false;
                Detonate(missileEndPosition, 230f);
                if (owner is ObjAIBase ai)
                {
                    SpellBuffRemove(owner, nameof(FlashFrost), ai, 0);
                }
            }
        }

        public override void OnDeactivate(bool expired)
        {
            SetTargetingType(0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, TargetingType.Location, owner);
            if (missileAlive && flashMissileId != null)
            {
                // Clear first: destroying the missile raises OnMissileEnd, which would detonate a second time.
                missileAlive = false;
                Vector3 pos = GetMissilePosFromID(flashMissileId);
                DestroyMissile(flashMissileId);
                Detonate(pos, 210f);
            }

            if (owner is ObjAIBase ai)
            {
                SetPARCostInc(ai, 0, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
                int r = Math.Clamp(rank, 1, 5);
                float baseCd = ai.Spells.Q.Data.Cooldown[r];
                float cd = baseCd * (1f + GetPercentCooldownMod(ai));
                SetSlotSpellCooldownTime(ai, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, cd);
            }
        }

        private void Detonate(Vector3 pos, float radius)
        {
            if (owner is not ObjAIBase ai)
            {
                return;
            }
            var data = ai.Spells.Q.Data;
            int r = Math.Clamp(rank, 1, 5);
            float dmg = data.Effect1Amount[r] + GetFlatMagicDamageMod(ai) * data.Coefficient;
            float slow = -(data.Effect3Amount[r] > 0f ? data.Effect3Amount[r] : 20f) / 100f;
            float stunDur = data.Effect4Amount[r] > 0f ? data.Effect4Amount[r] : 1f;

            TeamId teamID = GetTeamID_CS(ai);
            SpellEffectCreate(out _, out _, "cryo_FlashFrost_tar.troy", default, teamID, 100, 0, TeamId.TEAM_UNKNOWN,
                default, ai, false, default, default, pos, ai, default, default, true, false, false, false, false);

            foreach (AttackableUnit unit in GetUnitsInArea(ai, pos, radius, Spells.AniviaKit.Enemies, default, true))
            {
                BreakSpellShields(unit);
                ApplyDamage(ai, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, ai);
                ApplyStun(ai, unit, stunDur);
                AddBuff(ai, unit, new AniviaChilled(slow, 0f), 1, 1, 3f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }
    }

    public class Crystallize : BuffScript
    {
        private EffectEmitter? fx;

        public override void OnActivate()
        {
            // The block itself is not rendered: this particle is the ice the players see.
            SpellEffectCreate(out fx, out _, "cryo_Crystalize.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, default, false, default, default, owner.Position3D, default, default, default,
                false, false, false, false, false);

            SetTargetable(owner, false);
            SetInvulnerable(owner, true);
            SetCanAttack(owner, false);
            SetSuppressCallForHelp(owner, true);
            SetIgnoreCallForHelp(owner, true);
            SetCallForHelpSuppresser(owner, true);
            SetCanMove(owner, false);
            SetNoRender(owner, true);
            SetForceRenderParticles(owner, true);

            if (owner is not ObjAIBase blockAi)
            {
                return;
            }
            foreach (AttackableUnit unit in GetUnitsInArea(blockAi, owner.Position3D, 100f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectFriends | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, false))
            {
                // The wall does not push its own blocks apart.
                if (unit == owner || unit.Model == owner.Model)
                {
                    continue;
                }
                float pushDist = unit is Champion ? 120f : 250f;
                Vector3 pushPos = IsBehind(owner, unit)
                    ? GetPointByUnitFacingOffset(owner, pushDist, 180f)
                    : GetPointByUnitFacingOffset(owner, pushDist, 0f);
                if (attacker != null && attacker.Team != unit.Team)
                {
                    ApplyDamage(attacker, unit, 0f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_DEFAULT, 0, 0, 1, false, false, attacker);
                }
                if (!GetGhosted(unit) && attacker != null)
                {
                    AddBuff(attacker, unit, new AniviaWallPush(pushPos), 1, 1, 0.25f,
                        BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                }
            }
        }

        // Half the 100 between blocks along the wall, and half the wall's thickness.
        private const float HalfLength = 50f;
        private const float HalfThickness = 75f;

        // Unit collision alone is a soft push that a walking champion beats, so hold them at the face of the wall.
        // Dashes and blinks still cross it.
        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase blockAi)
            {
                return;
            }
            Vector2 normal = Vector2.Normalize(new Vector2(owner.Direction.X, owner.Direction.Z));
            Vector2 along = new(-normal.Y, normal.X);
            foreach (AttackableUnit unit in GetUnitsInArea(blockAi, owner.Position3D, 250f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectFriends | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, false))
            {
                if (unit.Model == owner.Model || unit.MovementParameters != null || !unit.IsDisplaceable)
                {
                    continue;
                }
                Vector2 offset = unit.Position - owner.Position;
                float depth = Vector2.Dot(offset, normal);
                float reach = HalfThickness + unit.CollisionRadius;
                if (Math.Abs(depth) < reach && Math.Abs(Vector2.Dot(offset, along)) <= HalfLength)
                {
                    unit.SetPosition(unit.Position + normal * ((depth >= 0 ? reach : -reach) - depth), false);
                }
            }
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(fx);
            SetInvulnerable(owner, false);
            if (owner is ObjAIBase blockAi)
            {
                ApplyDamage(blockAi, owner, 10000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 1, 1, false, false, attacker ?? blockAi);
            }
        }

        public override void OnUpdateStats()
        {
            SetTargetable(owner, false);
            SetInvulnerable(owner, true);
            SetCanAttack(owner, false);
            SetCanMove(owner, false);
        }
    }

    public class AniviaWallPush : BuffScript
    {
        private readonly Vector3 targetPos;

        public AniviaWallPush(Vector3 targetPos = default)
        {
            this.targetPos = targetPos;
        }

        public override void OnActivate()
        {
            Move(owner, targetPos, 600f, 0f, 0f, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.POSTPONE_CURRENT_ORDER, 250f, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
        }
    }

    public class GlacialStorm : BuffScript
    {
        private readonly int rank;
        private readonly Vector3 stormPos;
        private EffectEmitter? greenFx;
        private EffectEmitter? redFx;
        private float tickTimer;
        private float checkTimer;
        private readonly HashSet<uint> shieldsBroken = new();

        // Crowd control that stops her casting ends the storm.
        private const StatusFlags Interrupts = StatusFlags.Stunned | StatusFlags.Silenced | StatusFlags.Suppressed
            | StatusFlags.Feared | StatusFlags.Charmed | StatusFlags.Taunted | StatusFlags.Sleep;

        public GlacialStorm(int rank = 1, Vector3 stormPos = default)
        {
            this.rank = rank;
            this.stormPos = stormPos;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "GlacialStorm",
            BuffTextureName = "Cryophoenix_GlacialStorm.dds",
            SpellToggleSlot = 4,
        };

        public override void OnActivate()
        {
            if (owner is ObjAIBase ai)
            {
                SetSlotSpellCooldownTime(ai, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 1f);
            }
            SetTargetingType(3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, TargetingType.Self, owner);
            TeamId teamOfOwner = GetTeamID_CS(owner);
            SpellEffectCreate(out greenFx, out redFx, "cryo_storm_green_team.troy", "cryo_storm_red_team.troy",
                teamOfOwner, 200, 0, TeamId.TEAM_UNKNOWN, default, default, false, default, default, stormPos,
                owner, default, default, false, false, false, false, false);

            ApplyStormTick(true);
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is ObjAIBase ai)
            {
                int r = Math.Clamp(ai.Spells.R.Level, 1, 3);
                float baseCd = ai.Spells.R.Data.Cooldown[r];
                float cd = baseCd * (1f + GetPercentCooldownMod(ai));
                SetSlotSpellCooldownTime(ai, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, cd);
                SetPARCostInc(ai, 3, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
            }
            SetTargetingType(3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, TargetingType.Area, owner);
            if (greenFx != null) SpellEffectRemove(greenFx);
            if (redFx != null) SpellEffectRemove(redFx);
        }

        public override void OnUpdateStats()
        {
            // Turning the storm off is free. Set after the first press has paid its cost.
            if (owner is ObjAIBase ai)
            {
                SetPARCostInc(ai, 3, SpellSlotType.SpellSlots, -1000f, PrimaryAbilityResourceType.MANA);
            }
        }

        public override void OnUpdateActions()
        {
            if (ExecutePeriodically(0.5f, ref tickTimer, false))
            {
                ApplyStormTick(false);
            }

            if (ExecutePeriodically(0.25f, ref checkTimer, false))
            {
                if (IsDead(owner) || !GetCanCast(owner) || (owner.Status & Interrupts) != 0 || DistanceBetweenPoints(GetUnitPosition(owner), stormPos) >= 1200f)
                {
                    SpellBuffRemoveCurrent(owner);
                    return;
                }
                if (owner is ObjAIBase ai)
                {
                    int r = Math.Clamp(rank, 1, 3);
                    float slow = -(ai.Spells.R.Data.Effect4Amount[r] > 0f ? ai.Spells.R.Data.Effect4Amount[r] : 20f) / 100f;
                    foreach (AttackableUnit unit in GetUnitsInArea(ai, stormPos, 400f, Spells.AniviaKit.Enemies, default, true))
                    {
                        AddBuff(ai, unit, new AniviaChilled(slow, slow), 1, 1, 1f,
                            BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                    }
                }
            }
        }

        private void ApplyStormTick(bool initial)
        {
            if (owner is not ObjAIBase ai)
            {
                return;
            }
            var data = ai.Spells.R.Data;
            int r = Math.Clamp(rank, 1, 3);
            if (!initial)
            {
                float manaPerTick = data.Effect2Amount[r] * 0.5f;
                if (GetPAR(ai, PrimaryAbilityResourceType.MANA) < manaPerTick)
                {
                    SpellBuffRemoveCurrent(owner);
                    return;
                }
                IncPAR(ai, -manaPerTick, PrimaryAbilityResourceType.MANA);
            }

            float dmgPerTick = (data.Effect1Amount[r] + GetFlatMagicDamageMod(ai) * data.Coefficient) * 0.5f;
            float slow = -(data.Effect4Amount[r] > 0f ? data.Effect4Amount[r] : 20f) / 100f;

            foreach (AttackableUnit unit in GetUnitsInArea(ai, stormPos, 400f, Spells.AniviaKit.Enemies, default, true))
            {
                // One spell shield per storm and unit, not one per tick.
                if (shieldsBroken.Add(unit.NetId))
                {
                    BreakSpellShields(unit);
                }
                ApplyDamage(ai, unit, dmgPerTick, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, ai);
                // Later ticks leave the slow to the faster 0.25s check above.
                if (initial)
                {
                    AddBuff(ai, unit, new AniviaChilled(slow, slow), 1, 1, 1f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptAnivia : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [0, 3, 2, 1];
        public override int[]? BotSkillOrder => [2, 0, 1];
        public override float BotManaReserve => 0.24f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.36f;

        private float eggKilledTime = float.MinValue;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.RebirthReady(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.RebirthMarker(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        // The dead take no buffs: an egg killed, or a cooldown that ran out, while she is dead is made up for here.
        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie)
        {
            if (!HasBuff(owner, nameof(Buffs.RebirthReady)) && !HasBuff(owner, nameof(Buffs.RebirthCooldown)))
            {
                eggKilledTime = GetGameTime();
            }
        }

        public override void OnResurrect()
        {
            if (HasBuff(owner, nameof(Buffs.RebirthReady)) || HasBuff(owner, nameof(Buffs.RebirthCooldown)))
            {
                return;
            }
            float cooldown = eggKilledTime + Buffs.RebirthCooldown.Duration - GetGameTime();
            if (cooldown > 0f)
            {
                AddBuff(owner, owner, new Buffs.RebirthCooldown(), 1, 1, cooldown,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
            else
            {
                AddBuff(owner, owner, new Buffs.RebirthReady(), 1, 1, 25000f,
                    BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }
    }
}
