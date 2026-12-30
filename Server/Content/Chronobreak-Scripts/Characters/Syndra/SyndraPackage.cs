using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using GameServerCore;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Syndra
{
    public sealed class SyndraWState
    {
        public AttackableUnit? HeldUnit;
        public bool IsSphere;
        public int Rank;
        public bool Active;
    }

    public static class SyndraPackage
    {
        public const float SphereDuration = 6.0f;
        public const int MaxUltSpheres = 7;
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public const SpellDataFlags GrabbableUnits =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions;

        private static readonly ConcurrentDictionary<uint, List<Minion>> ActiveSpheres = new();
        private static readonly ConcurrentDictionary<uint, SyndraWState> WStates = new();

        static SyndraPackage()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                ActiveSpheres.TryRemove(c.NetId, out _);
                WStates.TryRemove(c.NetId, out _);
            };
        }

        public static bool IsQMaxRank(ObjAIBase syndra) =>
            GetSlotSpellLevel(syndra, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) >= 5;

        public static bool IsWMaxRank(ObjAIBase syndra) =>
            GetSlotSpellLevel(syndra, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) >= 5;

        public static bool IsEMaxRank(ObjAIBase syndra) =>
            GetSlotSpellLevel(syndra, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) >= 5;

        public static bool IsRMaxRank(ObjAIBase syndra) =>
            GetSlotSpellLevel(syndra, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) >= 3;

        public static Minion SpawnSphere(ObjAIBase syndra, Vector2 position, float duration = SphereDuration)
        {
            Minion sphere = ApiFunctionManager.AddMinion(
                syndra,
                "SyndraSphere",
                "SyndraSphere",
                position,
                syndra.Team,
                syndra.SkinID,
                true,
                false,
                false,
                true,
                "",
                true);

            // The client slides a new unit from its owner to its place, unless it is told to teleport. Straight there, also into walls.
            sphere.TeleportTo(position);
            sphere.SetPosition(position, false);
            sphere.SetCollisionRadius(0);
            sphere.SetIsTargetableToTeam(TeamId.TEAM_ORDER, false);
            sphere.SetIsTargetableToTeam(TeamId.TEAM_CHAOS, false);
            sphere.SetIsTargetableToTeam(TeamId.TEAM_NEUTRAL, false);

            AddBuff(syndra, sphere, new Buffs.SyndraSphere(IsQMaxRank(syndra)), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            var list = ActiveSpheres.GetOrAdd(syndra.NetId, _ => new List<Minion>());
            lock (list)
            {
                list.RemoveAll(s => s is null || IsDead(s));
                list.Add(sphere);
            }

            return sphere;
        }

        public static void UnregisterSphere(ObjAIBase syndra, AttackableUnit sphere)
        {
            if (ActiveSpheres.TryGetValue(syndra.NetId, out var list))
            {
                lock (list)
                {
                    list.RemoveAll(s => s is null || s.NetId == sphere.NetId || IsDead(s));
                }
            }
        }

        public static void RefreshSphereLifetime(ObjAIBase syndra, Minion sphere, float duration = SphereDuration)
        {
            if (sphere is null || IsDead(sphere))
            {
                return;
            }
            AddBuff(syndra, sphere, new Buffs.SyndraSphere(IsQMaxRank(syndra)), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }

        public static List<Minion> GetActiveSpheres(ObjAIBase syndra, AttackableUnit? exclude = null)
        {
            var result = new List<Minion>();
            if (!ActiveSpheres.TryGetValue(syndra.NetId, out var list))
            {
                return result;
            }
            lock (list)
            {
                list.RemoveAll(s => s is null || IsDead(s));
                foreach (var s in list)
                {
                    if (exclude is not null && s.NetId == exclude.NetId)
                    {
                        continue;
                    }
                    result.Add(s);
                }
            }
            return result;
        }

        public static void RemoveSphere(ObjAIBase syndra, Minion sphere)
        {
            UnregisterSphere(syndra, sphere);
            if (sphere is not null && !IsDead(sphere))
            {
                SpellBuffRemove(sphere, nameof(Buffs.SyndraSphere), syndra, 0);
                ApplyDamage(syndra, sphere, 10000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_RAW,
                    1, 0, 0, false, false, syndra);
            }
        }

        public static SyndraWState GetWState(ObjAIBase syndra) =>
            WStates.GetOrAdd(syndra.NetId, _ => new SyndraWState());

        public static void ClearHeld(ObjAIBase syndra)
        {
            if (!WStates.TryGetValue(syndra.NetId, out var state) || !state.Active)
            {
                return;
            }
            state.Active = false;
            AttackableUnit? held = state.HeldUnit;
            state.HeldUnit = null;
            if (held is not null && !IsDead(held))
            {
                if (state.IsSphere && held is Minion sphere)
                {
                    // A dropped sphere gets a fresh lifetime.
                    RefreshSphereLifetime(syndra, sphere);
                }
                SpellBuffRemove(held, nameof(Buffs.SyndraWHeld), syndra, 0);
            }
            RestoreWSlot(syndra, state.Rank);
        }

        public static void RestoreWSlot(ObjAIBase syndra, int rank)
        {
            if (GetSlotSpellName(syndra, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) == "SyndraWCast")
            {
                SetSpell(syndra, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, "SyndraW");
                int r = Math.Clamp(rank, 1, 5);
                float baseCd = 13f - r; // 12 / 11 / 10 / 9 / 8s
                float cd = Math.Max(0.5f, baseCd * (1f + GetPercentCooldownMod(syndra)));
                syndra.Spells.W.SetCooldown(cd);
            }
        }

        /// <summary>Whether the target's spell shield is stopping the hit: a breaking shield refuses the mark.</summary>
        public static bool IsBlocked(ObjAIBase syndra, AttackableUnit target)
        {
            AddBuff(syndra, target, new Buffs.SyndraHit(), 1, 1, 0.1f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            return GetBuffCountFromCaster(target, syndra, nameof(Buffs.SyndraHit)) == 0;
        }

        public static float PointToSegmentDistanceSq(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.LengthSquared();
            if (lenSq < 0.0001f)
            {
                return Vector2.DistanceSquared(p, a);
            }
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
            Vector2 closest = a + ab * t;
            return Vector2.DistanceSquared(p, closest);
        }
    }
}
