using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Katarina
{
    public sealed class KatarinaQChain
    {
        public int Rank;
        public int BounceIndex;
        public HashSet<uint> HitTargets = new();
    }

    public static class KatarinaPackage
    {
        public const float VoracityWindow = 3.0f;
        public const float VoracityReduction = 15.0f;
        public const float QMarkDuration = 4.0f;
        public const float QBounceRange = 400.0f;
        public const int QMaxBounces = 4;

        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public const SpellDataFlags EnemyChampions =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

        private static readonly ConcurrentDictionary<(uint KatId, uint VictimId), float> RecentChampDamage = new();
        private static readonly ConcurrentDictionary<(uint KatId, uint VictimId), float> LastVoracityTrigger = new();
        private static readonly ConcurrentDictionary<uint, KatarinaQChain> ActiveQChains = new();

        static KatarinaPackage()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                ActiveQChains.TryRemove(c.NetId, out _);
                foreach (var key in RecentChampDamage.Keys)
                {
                    if (key.KatId == c.NetId) RecentChampDamage.TryRemove(key, out _);
                }
                foreach (var key in LastVoracityTrigger.Keys)
                {
                    if (key.KatId == c.NetId) LastVoracityTrigger.TryRemove(key, out _);
                }
            };
        }

        public static void RecordChampionDamage(ObjAIBase katarina, AttackableUnit victim)
        {
            RecentChampDamage[(katarina.NetId, victim.NetId)] = GetGameTime();
        }

        public static bool DamagedRecently(ObjAIBase katarina, AttackableUnit victim)
        {
            if (!RecentChampDamage.TryGetValue((katarina.NetId, victim.NetId), out float t))
            {
                return false;
            }
            return (GetGameTime() - t) <= VoracityWindow;
        }

        public static void TriggerVoracity(ObjAIBase katarina, AttackableUnit victim)
        {
            float now = GetGameTime();
            var key = (katarina.NetId, victim.NetId);
            if (LastVoracityTrigger.TryGetValue(key, out float last) && (now - last) < 1.0f)
            {
                return;
            }
            LastVoracityTrigger[key] = now;

            ReduceCooldown(katarina.Spells.Q, VoracityReduction);
            ReduceCooldown(katarina.Spells.W, VoracityReduction);
            ReduceCooldown(katarina.Spells.E, VoracityReduction);
            ReduceCooldown(katarina.Spells.R, VoracityReduction);

            SpellEffectCreate(out _, out _, "katarina_spell_refresh_indicator.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, katarina, false, katarina, default, default, katarina, default, default,
                true, false, false, false, false);
        }

        private static void ReduceCooldown(Spell? spell, float seconds)
        {
            if (spell is null || spell.CurrentCooldown <= 0f)
            {
                return;
            }
            spell.SetCooldown(Math.Max(0f, spell.CurrentCooldown - seconds));
        }

        public static KatarinaQChain StartQChain(ObjAIBase katarina, int rank)
        {
            var chain = new KatarinaQChain
            {
                Rank = Math.Clamp(rank, 1, 5),
                BounceIndex = 0,
            };
            ActiveQChains[katarina.NetId] = chain;
            return chain;
        }

        public static KatarinaQChain? GetQChain(ObjAIBase katarina) =>
            ActiveQChains.TryGetValue(katarina.NetId, out var chain) ? chain : null;

        public static float GetQMarkDamage(ObjAIBase katarina, int rank)
        {
            int r = Math.Clamp(rank, 1, 5);
            return (15f * r) + GetFlatMagicDamageMod(katarina) * 0.15f; // 15/30/45/60/75 + 15% AP
        }

        public static void ApplyQMark(ObjAIBase katarina, AttackableUnit target, int rank)
        {
            float markDamage = GetQMarkDamage(katarina, rank);
            AddBuff(katarina, target, new Buffs.KatarinaQMark(markDamage), 1, 1, QMarkDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
        }

        public static bool ConsumeQMark(ObjAIBase katarina, AttackableUnit target)
        {
            if (target is null || IsDead(target))
            {
                return false;
            }
            if (GetBuffCountFromCaster(target, katarina, nameof(Buffs.KatarinaQMark)) <= 0)
            {
                return false;
            }
            SpellBuffRemove(target, nameof(Buffs.KatarinaQMark), katarina, 0);
            int qRank = Math.Clamp(GetSlotSpellLevel(katarina, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            float bonusDamage = GetQMarkDamage(katarina, qRank);
            ApplyDamage(katarina, target, bonusDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                1, 0, 0, false, false, katarina);
            SpellEffectCreate(out _, out _, "katarina_bouncingBlades_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default,
                true, false, false, false, false);
            return true;
        }

        public static void TryBounceQ(ObjAIBase katarina, AttackableUnit fromUnit, KatarinaQChain chain)
        {
            if (chain.BounceIndex >= QMaxBounces)
            {
                return;
            }

            AttackableUnit? nextTarget = null;
            float bestDistSq = float.MaxValue;
            foreach (var unit in GetUnitsInArea(katarina, fromUnit.Position3D, QBounceRange, Enemies))
            {
                if (unit is null || IsDead(unit) || chain.HitTargets.Contains(unit.NetId))
                {
                    continue;
                }
                float dSq = Vector2.DistanceSquared(fromUnit.Position, unit.Position);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    nextTarget = unit;
                }
            }

            if (nextTarget is null)
            {
                return;
            }

            chain.BounceIndex++;
            katarina.Spells.Extra[2].TryCast(
                nextTarget,
                nextTarget.Position3D,
                nextTarget.Position3D,
                0,
                false,
                true,
                false,
                false,
                false,
                true,
                fromUnit.Position3D
            );
        }
    }
}
