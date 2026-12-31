// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba.
// Numbers come from the 4.20 spell data. EffectNAmount is 1-based (index 0 is Level0).
using System;
using GameServerCore;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    public static class AsheKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
        public static readonly Dictionary<uint, HashSet<uint>> VolleyHits = new();

        public static bool TakesFrost(AttackableUnit target) =>
            !ApiFunctionManager.IsStructure(target) && !ApiFunctionManager.IsWard(target);

        public static Vector3 RotateFlat(Vector3 forward, float degrees)
        {
            float rad = degrees * (MathF.PI / 180f);
            float c = MathF.Cos(rad);
            float s = MathF.Sin(rad);
            return new Vector3(forward.X * c - forward.Z * s, 0, forward.X * s + forward.Z * c);
        }
    }

    // Passive slot. Focus ramp lives on the buff.
    public class Focus : SpellScript
    {
    }

    // Q — Frost Shot toggle. ExtraSpell2 is FrostArrow.
    public class FrostShot : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override BotToggle BotToggle => new(HasBuff(owner, nameof(Buffs.FrostShot)), owner.GetTotalAttackRange() + 250f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.FrostShot)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.FrostShot), owner, 0);
                return;
            }
            int rank = Math.Clamp(level, 1, 5);
            AddBuff(owner, owner, new Buffs.FrostShot(spell.Data.Effect3Amount[rank]), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class FrostArrow : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            ApplyDamage(attacker, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, attacker);
            int q = GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (q <= 0 || !AsheKit.TakesFrost(target))
            {
                return;
            }
            var data = owner.Spells.Q.Data;
            int rank = Math.Clamp(q, 1, 5);
            AddBuff(owner, target, new Buffs.FrostArrow(-data.Effect1Amount[rank] / 100f), 1, 1, data.Effect2Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
        }
    }

    // W — Volley. Seven arrows along the clicked direction. ExtraSpell1 is VolleyAttack.
    public class Volley : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Missile: "VolleyAttack", Fan: 21, Radius: 20, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        static readonly float[] Angles = { -21f, -14f, -7f, 0f, 7f, 14f, 21f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            AsheKit.VolleyHits[owner.NetId] = new HashSet<uint>();
            Vector3 start = GetUnitPosition(owner);
            Vector3 click = GetCastSpellTargetPos(spell);
            FaceDirection(owner, click);
            Vector3 forward = click - start;
            forward.Y = 0;
            if (forward.LengthSquared() < 1f)
            {
                forward = new Vector3(1, 0, 0);
            }
            forward = Vector3.Normalize(forward);
            foreach (float angle in Angles)
            {
                Vector3 pos = start + AsheKit.RotateFlat(forward, angle) * 1000f;
                pos.Y = start.Y;
                SpellCast(owner, default, pos, pos, 0, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
            }
        }
    }

    public class VolleyAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (!AsheKit.VolleyHits.TryGetValue(owner.NetId, out HashSet<uint> hit))
            {
                hit = AsheKit.VolleyHits[owner.NetId] = new HashSet<uint>();
            }
            if (!hit.Add(target.NetId))
            {
                if (missileNetworkID != null)
                {
                    DestroyMissile(missileNetworkID);
                }
                return;
            }
            var data = owner.Spells.W.Data;
            int rank = Math.Clamp(owner.Spells.W.Level, 1, 5);
            float damage = data.Effect2Amount[rank] + GetTotalAttackDamage(owner);
            BreakSpellShields(target);
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
            int q = GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (q > 0 && AsheKit.TakesFrost(target))
            {
                var frost = owner.Spells.Q.Data;
                int frostRank = Math.Clamp(q, 1, 5);
                AddBuff(owner, target, new Buffs.FrostArrow(-frost.Effect1Amount[frostRank] / 100f), 1, 1, frost.Effect2Amount[frostRank],
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // E — Hawkshot. The hawk flies from Ashe through the clicked point to the edge of the map (the data's cast range
    // is raised past any map distance). While it flies the slot holds AsheSpiritOfTheHawkCast, which makes it explode.
    public class AsheSpiritOfTheHawk : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Vision;
        sealed class Flight
        {
            public SpellMissile Missile;
            public float Launched;
            public float Seen;
            public float Cooldown;
        }

        static readonly Dictionary<uint, Flight> Flights = new();
        bool aimed;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            aimed = false;
            Flights[owner.NetId] = new Flight { Launched = GetGameTime(), Seen = GetGameTime(), Cooldown = spell.GetCooldown(level) };
            SetSpell(owner, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(AsheSpiritOfTheHawkCast));
            // Keeps a double press from exploding the hawk in her face.
            SetSlotSpellCooldownTimeVer2(0.25f, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
        }

        public override void OnMissileUpdate(SpellMissile missile)
        {
            if (Flights.TryGetValue(owner.NetId, out Flight flight))
            {
                flight.Missile = missile;
                flight.Seen = GetGameTime();
            }
            if (aimed)
            {
                return;
            }
            aimed = true;
            missile.Destination = MapEdge(missile.StartPoint.ToVector2(), missile.EndPoint.ToVector2());
        }

        // Where the line from start through aim leaves the map.
        static Vector2 MapEdge(Vector2 start, Vector2 aim)
        {
            var grid = ApiHandlers.MapNavGrid;
            Vector2 min = grid.MinGridPosition.ToVector2(), max = grid.MaxGridPosition.ToVector2();
            Vector2 dir = Vector2.Normalize(aim - start);
            float x = dir.X > 0 ? (max.X - start.X) / dir.X : dir.X < 0 ? (min.X - start.X) / dir.X : float.MaxValue;
            float y = dir.Y > 0 ? (max.Y - start.Y) / dir.Y : dir.Y < 0 ? (min.Y - start.Y) / dir.Y : float.MaxValue;
            return start + dir * Math.Max(0f, Math.Min(x, y));
        }

        public override void OnMissileEnd(string spellName, Vector3 missileEndPosition) =>
            Explode(owner, missileEndPosition);

        // The end of the flight, early by recast or at the map edge: show it, reveal the area, give E back.
        public static void Explode(ObjAIBase ashe, Vector3 position)
        {
            if (!Flights.Remove(ashe.NetId, out Flight flight))
            {
                return;
            }
            Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(out _, out _, "Ashe_Base_E_tar_explode.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, default, false, default, default, position, default, default, default,
                false, false, false, false, false, caster: ashe);
            AddPosPerceptionBubble(ashe.Team, 1000f, position, 5f, null, false);
            SetSpell(ashe, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(AsheSpiritOfTheHawk));
            // The cooldown has been running since the launch.
            float left = Math.Max(0f, flight.Cooldown - (GetGameTime() - flight.Launched));
            SetSlotSpellCooldownTimeVer2(left, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ashe, false);
        }

        // A missile destroyed by a blocker reports no end: give E back anyway.
        public static void CheckFlight(ObjAIBase ashe)
        {
            if (Flights.TryGetValue(ashe.NetId, out Flight flight) && flight.Missile != null && GetGameTime() - flight.Seen > 0.2f)
            {
                Explode(ashe, flight.Missile.Position3D);
            }
        }

        public static void Recast(ObjAIBase ashe)
        {
            if (Flights.TryGetValue(ashe.NetId, out Flight flight) && flight.Missile != null)
            {
                Vector3 position = flight.Missile.Position3D;
                SpellMissile missile = flight.Missile;
                // Explode first: ending the missile would report the same end again.
                Explode(ashe, position);
                missile.SetToRemove();
            }
        }
    }

    // ExtraSpell3 — the second press of E while the hawk flies.
    public class AsheSpiritOfTheHawkCast : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
            OverrideFlags = SpellDataFlags.InstantCast,
        };

        // Bots would explode the hawk the moment they launched it.
        public override bool? BotWantsCast(AttackableUnit target) => false;

        public override void SelfExecute() => AsheSpiritOfTheHawk.Recast(owner);
    }

    // R — Enchanted Crystal Arrow. Line missile on this spell; the first unit stops it.
    public class EnchantedCrystalArrow : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Range: 2500, Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Champions);

        bool spent;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            spent = false;
            charVars.CastPoint = GetUnitPosition(owner);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (spent || target is not Champion)
            {
                return;
            }
            spent = true;
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float distance = DistanceBetweenObjectAndPoint(target, charVars.CastPoint);
            float stun = Math.Clamp(distance * 0.00125f, 1f, data.Effect2Amount[rank]);
            float full = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slow = -data.Effect3Amount[rank] / 100f;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, target.Position3D, 400f, AsheKit.Enemies, default, true))
            {
                if (ApiFunctionManager.IsWard(unit))
                {
                    continue;
                }
                bool primary = unit == target;
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, primary ? full : full * 0.5f, DamageType.DAMAGE_TYPE_MAGICAL,
                    DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                if (primary)
                {
                    AddBuff(attacker, unit, new Buffs.EnchantedCrystalArrow(), 1, 1, stun,
                        BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
                }
                AddBuff(attacker, unit, new Buffs.EnchantedCrystalArrowSlow(slow), 1, 1, data.Effect4Amount[rank],
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }
}

namespace Buffs
{
    public class Focus : BuffScript
    {
        float tick;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Focus",
            BuffTextureName = "Bowmaster_Bullseye.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions()
        {
            if (GetTime() - charVars.LastCrit < 3f || !ExecutePeriodically(0.25f, ref tick, false))
            {
                return;
            }
            int championLevel = GetLevel(owner);
            float perSecond = championLevel >= 17 ? 8f : championLevel >= 13 ? 7f : championLevel >= 9 ? 6f : championLevel >= 5 ? 5f : 4f;
            charVars.CritPerSecond = Math.Min(100f, charVars.CritPerSecond + perSecond * 0.25f);
            if (charVars.CritPerSecond >= 100f && GetBuffCountFromCaster(owner, owner, nameof(AsheCritChanceReady)) == 0)
            {
                AddBuff((ObjAIBase)owner, owner, new AsheCritChanceReady(), 1, 1, 25000,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }

        public override void OnLaunchAttack(AttackableUnit target) => charVars.LastCrit = GetTime();
    }

    public class AsheCritChance : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Focus",
            BuffTextureName = "Bowmaster_Bullseye.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions() => SetBuffToolTipVar(1, charVars.CritPerSecond);
    }

    public class AsheCritChanceReady : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Focus",
            BuffTextureName = "Bowmaster_Bullseye.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            float current = GetFlatCritChanceMod(owner);
            charVars.PercentOfAttack = current;
            IncFlatCritChanceMod(owner, Math.Max(0f, 1f - current));
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            // Structures and wards cannot be crit, so they leave the guaranteed crit for the next target.
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss
                || !Spells.AsheKit.TakesFrost(target))
            {
                return;
            }
            charVars.CritPerSecond = MathF.Round(charVars.PercentOfAttack * 100f);
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class FrostShot : BuffScript
    {
        readonly float manaCost;

        public FrostShot(float manaCost = 8f)
        {
            this.manaCost = manaCost;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Frost Shot",
            BuffTextureName = "Bowmaster_IceArrow.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
            SpellToggleSlot = 1,
        };

        public override void OnDeactivate(bool expired) => RemoveOverrideAutoAttack(owner, true);

        public override void OnUpdateStats() => OverrideAutoAttack(1, SpellSlotType.ExtraSlots, owner, 1, false);

        public override void OnLaunchMissile(SpellMissile missile)
        {
            if (missile.SpellOrigin.SpellName != nameof(Spells.FrostArrow))
            {
                return;
            }
            var ashe = (ObjAIBase)owner;
            if (GetPAR(ashe, PrimaryAbilityResourceType.MANA) < manaCost)
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            IncPAR(ashe, -manaCost, PrimaryAbilityResourceType.MANA);
        }
    }

    public class FrostArrow : BuffScript
    {
        readonly float slow;

        public FrostArrow(float slow = 0)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Freeze.troy" },
            BuffName = "Frost Arrow",
            BuffTextureName = "3022_Frozen_Heart.dds",
            IsDeathRecapSource = true,
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }

    public class ArchersMark : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Archer's Mark",
            BuffTextureName = "Bowmaster_ArchersMark.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
            SpellToggleSlot = 3,
        };

        public override void OnKill(AttackableUnit target)
        {
            int rank = GetSlotSpellLevel((ObjAIBase)owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank > 0)
            {
                float bonusGold = ((ObjAIBase)owner).Spells.E.Data.Effect1Amount[Math.Clamp(rank, 1, 5)];
                IncGold(owner, bonusGold);
            }
        }
    }

    public class AsheSpiritOfTheHawkCast : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class EnchantedCrystalArrow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { null, "head" },
            AutoBuffActivateEffect = new[] { "", "Stun_glb.troy" },
            BuffName = "Enchanted Crystal Arrow",
            BuffTextureName = "Bowmaster_EnchantedArrow.dds",
            PopupMessage = new[] { "game_floatingtext_Stunned" },
        };

        public override void OnActivate()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            SetCanMove(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
        }
    }

    public class EnchantedCrystalArrowSlow : BuffScript
    {
        readonly float slow;

        public EnchantedCrystalArrowSlow(float slow = -0.5f)
        {
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            BuffName = "Enchanted Crystal Arrow",
            BuffTextureName = "Bowmaster_EnchantedArrow.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, slow);
    }
}

namespace CharScripts
{
    public class CharScriptAshe : CharScript
    {
        public override string? BotCombatStyle => "Marksman";
        public override int[]? BotOffenseOrder => [1, 3, 0]; // W -> R -> Q; E (Hawkshot) omitted from offense
        public override int[]? BotSkillOrder => [1, 0, 2];   // Max W -> Q -> E
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        public override void OnActivate()
        {
            charVars.CritPerSecond = 100f;
            charVars.LastCrit = GetTime();
            charVars.PercentOfAttack = GetFlatCritChanceMod(owner);
            AddBuff(owner, owner, new Buffs.Focus(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.AsheCritChance(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.AsheCritChanceReady(), 1, 1, 25000, BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            TryMark();
        }

        public override void OnUpdateActions() => Spells.AsheSpiritOfTheHawk.CheckFlight(owner);

        public override void OnLevelUpSpell(int slot)
        {
            if (slot == 2)
            {
                TryMark();
            }
        }

        void TryMark()
        {
            if (GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) > 0
                && GetBuffCountFromCaster(owner, owner, nameof(Buffs.ArchersMark)) == 0)
            {
                AddBuff(owner, owner, new Buffs.ArchersMark(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }
    }
}
