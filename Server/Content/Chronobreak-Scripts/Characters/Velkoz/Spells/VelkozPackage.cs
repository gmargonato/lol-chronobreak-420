using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using GameServerCore;
using GameServerLib.Services;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace VelKoz
{
    public sealed class VelkozQState
    {
        public int CastId;
        public int Rank;
        public float ReadyAt;
        public bool SplitDone;
        public SpellMissile? ActiveMissile;
        public Vector3 StartPos;
        public Vector3 Direction;
        public float CastTime;
        public HashSet<uint> HitTargets = new();
    }

    public static class VelkozPackage
    {
        public const float ResearchDuration = 7.0f;
        public const int WMaxAmmo = 2;
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        private static readonly ConcurrentDictionary<uint, VelkozQState> ActiveQ = new();
        private static int _nextQCastId;

        public static void ApplyResearchStack(ObjAIBase velkoz, AttackableUnit target)
        {
            if (velkoz is null || target is null || IsDead(target) || target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }

            int current = GetBuffCountFromCaster(target, velkoz, nameof(Buffs.VelkozResearchStack));
            if (current >= 2)
            {
                SpellBuffRemoveStacks(target, velkoz, nameof(Buffs.VelkozResearchStack), 0);
                int lvl = Math.Clamp(GetLevel(velkoz), 1, 18);
                float trueDamage = 25f + 10f * lvl;
                ApplyDamage(velkoz, target, trueDamage, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_PROC,
                    1, 0, 0, false, false, velkoz);
                SpellEffectCreate(out _, out _, "Velkoz_Base_P_ResearchProc_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default,
                    true, false, false, false, false);
                SpellEffectCreate(out _, out _, "Velkoz_Base_P_Research3.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default,
                    true, false, false, false, false);
                return;
            }

            AddBuff(velkoz, target, new Buffs.VelkozResearchStack(), 3, 1, ResearchDuration,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }

        public static int WCharges(AttackableUnit unit) =>
            GetBuffCountFromAll(unit, nameof(Buffs.VelkozW));

        public static float WRechargeSeconds(ObjAIBase velkoz)
        {
            int rank = Math.Clamp(GetSlotSpellLevel(velkoz, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            float baseTime = 19f - rank; // 18 / 17 / 16 / 15 / 14s
            float seconds = baseTime * (1f + GetPercentCooldownMod(velkoz));
            return Math.Max(0.5f, seconds);
        }

        public static VelkozQState BeginQ(ObjAIBase velkoz, int rank, Vector3 startPos, Vector3 direction)
        {
            float baseCd = velkoz.Spells.Q.Data.Cooldown[Math.Clamp(rank, 1, 5)];
            if (baseCd <= 0f)
            {
                baseCd = 7f;
            }
            float cd = Math.Max(0.5f, baseCd * (1f + GetPercentCooldownMod(velkoz)));
            var state = new VelkozQState
            {
                CastId = System.Threading.Interlocked.Increment(ref _nextQCastId),
                Rank = Math.Clamp(rank, 1, 5),
                ReadyAt = GetGameTime() + cd,
                SplitDone = false,
                StartPos = startPos,
                Direction = direction.Normalized(),
                CastTime = GetGameTime(),
            };
            ActiveQ[velkoz.NetId] = state;

            SetSpell(velkoz, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, "VelkozQSplitActivate");
            velkoz.Spells.Q.SetCooldown(0.15f);
            return state;
        }

        public static VelkozQState? GetQState(ObjAIBase velkoz) =>
            ActiveQ.TryGetValue(velkoz.NetId, out var state) ? state : null;

        public static void RegisterQMissile(ObjAIBase velkoz, SpellMissile missile)
        {
            if (ActiveQ.TryGetValue(velkoz.NetId, out var state) && !state.SplitDone)
            {
                state.ActiveMissile = missile;
            }
        }

        public static void RestoreQSlot(ObjAIBase velkoz, VelkozQState? state)
        {
            if (GetSlotSpellName(velkoz, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) == "VelkozQSplitActivate")
            {
                SetSpell(velkoz, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, "VelkozQ");
                float remaining = state is not null ? Math.Max(0f, state.ReadyAt - GetGameTime()) : 7f;
                velkoz.Spells.Q.SetCooldown(remaining);
            }
        }

        public static void TriggerQSplit(ObjAIBase velkoz, SpellMissile? missile, Vector3 splitPos, Vector3 direction, bool explodedOnTarget)
        {
            if (!ActiveQ.TryGetValue(velkoz.NetId, out var state) || state.SplitDone)
            {
                return;
            }
            state.SplitDone = true;
            state.ActiveMissile = null;

            if (missile is not null)
            {
                ApiHandlers.PacketNotifier.NotifyDestroyClientMissile(missile);
            }

            RestoreQSlot(velkoz, state);

            string splitFx = explodedOnTarget ? "Velkoz_Base_Q_SplitImplosion.troy" : "velkoz_base_q_splitexplosion.troy";
            var fx = new EffectEmitter(
                "Velkoz",
                splitFx,
                velkoz,
                default,
                default,
                "",
                "",
                splitPos.ToVector2(),
                direction,
                splitPos.ToVector2(),
                flags: (FXFlags)48);
            SpecialEffectService.SpawnFx([fx], velkoz.NetId);

            CastQSplitMissiles(velkoz, direction, splitPos);
        }

        public static void ApplyQDamageAndSlow(ObjAIBase velkoz, AttackableUnit target)
        {
            if (target is null || IsDead(target))
            {
                return;
            }
            var state = GetQState(velkoz);
            if (state is not null && !state.HitTargets.Add(target.NetId))
            {
                return;
            }

            int rank = state?.Rank ?? Math.Clamp(GetSlotSpellLevel(velkoz, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            float baseDamage = 40f + 40f * rank; // 80 / 120 / 160 / 200 / 240
            float ap = GetFlatMagicDamageMod(velkoz);
            float damage = baseDamage + ap * 0.6f;
            float slowDuration = 0.75f + 0.25f * rank; // 1.0 / 1.25 / 1.5 / 1.75 / 2.0

            ApplyDamage(velkoz, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, velkoz);
            AddBuff(velkoz, target, new Buffs.VelkozQSlow(0.70f, slowDuration), 1, 1, slowDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            ApplyResearchStack(velkoz, target);

            SpellEffectCreate(out _, out _, "Velkoz_Base_Q_Missile_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, target, false, target, default, default, target, default, default,
                true, false, false, false, false);
        }

        public static void CastQSplitMissiles(ObjAIBase velkoz, Vector3 direction, Vector3 castPos)
        {
            Vector3 dir = direction.LengthSquared() > 0.0001f ? direction.Normalized() : velkoz.Direction.Normalized();
            Vector3 split1 = GetOffset(castPos, dir, 900f, 90f);
            Vector3 split2 = GetOffset(castPos, dir, 900f, -90f);

            velkoz.Spells.Extra[5].TryCast(
                default,
                split1,
                split1,
                0,
                false,
                true,
                false,
                false,
                false,
                true,
                castPos
            );

            velkoz.Spells.Extra[5].TryCast(
                default,
                split2,
                split2,
                0,
                false,
                true,
                false,
                false,
                false,
                true,
                castPos
            );
        }

        public static Vector3 GetOffset(Vector3 pos, Vector3 direction, float distance, float offsetAngle)
        {
            Vector3 dir = direction.Normalized();
            offsetAngle %= 360f;
            if (offsetAngle > 180f)
            {
                offsetAngle -= 360f;
            }
            return pos + (dir.Rotated(offsetAngle) * distance);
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
