// Patch 4.20 Gold Standard — Rumble
// Passive: Junkyard Titan (Heat 0-100: Danger Zone >=50 grants +50% Q/W/E effects; 100 Heat Overheats 6s silencing self + 20 + 5*lvl + 25% AP magic on-hit)
// Q: Flamespitter (+20 Heat, 3s cone 75/135/195/255/315 + 100% AP magic DoT, half vs minions/monsters, +50% in Danger Zone)
// W: Scrap Shield (+20 Heat, 2s shield 50/80/110/140/170 + 40% AP + 1s 10/15/20/25/30% MS, +50% in Danger Zone)
// E: Electro Harpoon (+20 Heat on 1st cast, up to 2 harpoons within 3s, 45/70/95/120/145 + 40% AP magic dmg + stacking 15/20/25/30/35% slow 3s, +50% in Danger Zone)
// R: The Equalizer (drag-cast 5s rocket line dealing 130/185/240 + 30% AP magic DPS + 35% slow)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using GameServerCore;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    internal static class RumbleKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public sealed class State
        {
            public float LastHeatGainTime;
            public float EFirstCastTime;
            public bool ESecondShotReady;
            public bool LastHarpoonDangerZone;
        }

        private static readonly Dictionary<uint, State> States = new();

        static RumbleKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => States.Remove(c.NetId);
        }

        public static State For(ObjAIBase unit)
        {
            if (!States.TryGetValue(unit.NetId, out var s))
            {
                s = new State();
                States[unit.NetId] = s;
            }
            return s;
        }

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;

        public static float GetHeat(ObjAIBase rumble) => GetPAR(rumble, PrimaryAbilityResourceType.Heat);

        public static bool IsDangerZone(ObjAIBase rumble) => GetHeat(rumble) >= 50f;

        public static bool IsOverheated(ObjAIBase rumble) =>
            GetBuffCountFromCaster(rumble, rumble, nameof(Buffs.RumbleOverheat)) > 0;

        public static bool AddHeat(ObjAIBase rumble, float amount)
        {
            bool dangerZone = IsDangerZone(rumble);
            For(rumble).LastHeatGainTime = GetTime();
            IncPAR(rumble, amount, PrimaryAbilityResourceType.Heat);

            if (GetHeat(rumble) >= 100f && !IsOverheated(rumble))
            {
                AddBuff(rumble, rumble, new Buffs.RumbleOverheat(), 1, 1, 6f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            return dangerZone;
        }

        public static float DistancePointToSegment2D(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.LengthSquared();
            if (lenSq < 0.0001f) return Vector2.Distance(p, a);
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
            return Vector2.Distance(p, a + ab * t);
        }

        public static void Fx(ObjAIBase caster, string fx, AttackableUnit target) =>
            Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(
                out _, out _, fx, default, caster.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, caster,
                false, target, default, default, target, default, default, true, false, false, false, false);

        public static void FxPos(ObjAIBase caster, string fx, Vector3 pos) =>
            Chronobreak.GameServer.Scripting.Lua.Functions.SpellEffectCreate(
                out _, out _, fx, default, caster.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, caster,
                false, default, default, pos, default, default, pos, true, false, false, false, false);
    }

    // ---------------- Q: Flamespitter ----------------
    public class RumbleFlameThrower : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        private static readonly float[] TotalBaseDamage = { 75f, 135f, 195f, 255f, 315f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true, // the flames do
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            bool dangerZone = RumbleKit.AddHeat(owner, 20f);
            float totalDamage = (TotalBaseDamage[rank - 1] + 1.00f * GetFlatMagicDamageMod(owner)) * (dangerZone ? 1.5f : 1f);

            AddBuff(owner, owner, new Buffs.RumbleFlameThrowerBuff(totalDamage, dangerZone), 1, 1, 3f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class RumbleFlameThrowerSpray : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class RumbleFlameThrowerSpraySuper : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    // ---------------- W: Scrap Shield ----------------
    public class RumbleShield : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        private static readonly float[] ShieldBase = { 50f, 80f, 110f, 140f, 170f };
        private static readonly float[] MoveSpeedPct = { 0.10f, 0.15f, 0.20f, 0.25f, 0.30f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            bool dangerZone = RumbleKit.AddHeat(owner, 20f);
            float mult = dangerZone ? 1.5f : 1f;

            float shieldAmt = (ShieldBase[rank - 1] + 0.40f * GetFlatMagicDamageMod(owner)) * mult;
            float msBonus = MoveSpeedPct[rank - 1] * mult;

            AddBuff(owner, owner, new Buffs.RumbleShieldBuff(shieldAmt), 1, 1, 2f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.RumbleShieldSpeed(msBonus), 1, 1, 1f,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }

    // ---------------- E: Electro Harpoon ----------------
    public class RumbleGrenade : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void SelfExecute()
        {
            var st = RumbleKit.For(owner);
            bool isSecondShot = st.ESecondShotReady && GetBuffCountFromCaster(owner, owner, nameof(Buffs.RumbleGrenadeCounter)) > 0;
            bool dangerZone;

            if (!isSecondShot)
            {
                st.EFirstCastTime = GetTime();
                st.ESecondShotReady = true;
                dangerZone = RumbleKit.AddHeat(owner, 20f);
                AddBuff(owner, owner, new Buffs.RumbleGrenadeCounter(), 1, 1, 3f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
                SetSlotSpellCooldownTimeVer2(0.5f, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            }
            else
            {
                st.ESecondShotReady = false;
                // Second harpoon costs 0 Heat and still benefits from Danger Zone if currently >= 50 Heat
                dangerZone = RumbleKit.IsDangerZone(owner);
                SpellBuffRemove(owner, nameof(Buffs.RumbleGrenadeCounter), owner, 0);
                float baseCd = 10f * (1f + GetPercentCooldownMod(owner));
                float remaining = Math.Max(0f, baseCd - (GetTime() - st.EFirstCastTime));
                SetSlotSpellCooldownTimeVer2(remaining, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            }

            st.LastHarpoonDangerZone = dangerZone;
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            RumbleKit.Fx(owner, "rumble_taze_cas.troy", owner);

            // ExtraSpell4 = RumbleGrenadeMissile (slot index 3)
            SpellCast(owner, default, targetPos, targetPos, 3, SpellSlotType.ExtraSlots, level, true, true, false, false, false, false, default);
        }
    }

    // ExtraSpell4 — RumbleGrenadeMissile
    public class RumbleGrenadeMissile : SpellScript
    {
        private static readonly float[] BaseDamage = { 45f, 70f, 95f, 120f, 145f };
        private static readonly float[] SlowPct = { 0.15f, 0.20f, 0.25f, 0.30f, 0.35f };

        private static readonly SpellScriptMetadata Own = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };
        // Urgot's R (custom) flies this missile too, past everything but champions.
        private static readonly SpellScriptMetadata Urgots = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
            OverrideFlags = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes,
        };
        private bool IsUrgots => owner?.Model == "Urgot";
        public override SpellScriptMetadata MetaData => IsUrgots ? Urgots : Own;

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead || RumbleKit.IsBuilding(target)) return;
            if (IsUrgots)
            {
                UrgotHarpoon.Hit(owner, target, missileNetworkID, level);
                return;
            }

            int rank = Math.Clamp(owner.Spells.E.Level, 1, 5);
            bool dangerZone = RumbleKit.For(owner).LastHarpoonDangerZone;
            float mult = dangerZone ? 1.5f : 1f;

            float damage = (BaseDamage[rank - 1] + 0.40f * GetFlatMagicDamageMod(owner)) * mult;
            float slow = SlowPct[rank - 1] * mult;

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, true, owner);
            RumbleKit.Fx(owner, dangerZone ? "rumble_taze_tar_dangerZone.troy" : "rumble_taze_tar.troy", target);

            if (!target.Stats.IsDead)
            {
                // A second harpoon on the same target doubles the slow.
                if (GetBuffCountFromCaster(target, owner, nameof(Buffs.RumbleGrenadeSlow)) > 0)
                {
                    slow *= 2f;
                }
                AddBuff(owner, target, new Buffs.RumbleGrenadeSlow(slow), 1, 1, 3f,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }

            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // ---------------- R: The Equalizer ----------------
    public class RumbleCarpetBomb : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        private static readonly float[] BaseDps = { 130f, 185f, 240f };

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true, // the burning ground does
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            Vector3 ownerPos = GetUnitPosition(owner);
            Vector3 start = GetCastSpellTargetPos(spell);
            Vector3 dragEnd = GetSpellDragEndPos(spell);

            // Clamp start within 1700 range
            Vector3 toStart = start - ownerPos;
            toStart.Y = 0f;
            if (toStart.Length() > 1700f && toStart.Length() > 1f)
            {
                start = ownerPos + Vector3.Normalize(toStart) * 1700f;
                start.Y = ownerPos.Y;
            }

            Vector3 delta = dragEnd - start;
            delta.Y = 0f;
            Vector3 dir = delta.LengthSquared() > 1f
                ? Vector3.Normalize(delta)
                : (toStart.LengthSquared() > 1f ? Vector3.Normalize(toStart) : owner.Direction);
            dir.Y = 0f;
            dir = dir.LengthSquared() > 0.0001f ? Vector3.Normalize(dir) : new Vector3(1, 0, 0);

            Vector3 end = start + dir * 1000f;
            end.Y = start.Y;

            float dps = BaseDps[rank - 1] + 0.30f * GetFlatMagicDamageMod(owner);
            RumbleKit.FxPos(owner, "rumble_ult_cas_lite.troy", ownerPos);

            AddBuff(owner, owner, new Buffs.RumbleCarpetBombBurn(start, end, dps), 5, 1, Buffs.RumbleCarpetBombBurn.Duration,
                BuffAddType.STACKS_AND_OVERLAPS, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    public class RumbleCarpetBombMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class RumbleCarpetBombDummy : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }

    public class RumbleOverheatAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false };
    }
}

namespace Buffs
{
    public class RumbleHeatSystem : BuffScript
    {
        private float _lastTick;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RumbleHeatSystem",
            BuffTextureName = "Rumble_Junkyard Titan1.dds",
            PersistsThroughDeath = true,
        };

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase rumble || rumble.Stats.IsDead) return;
            if (!ExecutePeriodically(0.5f, ref _lastTick, true)) return;
            if (Spells.RumbleKit.IsOverheated(rumble)) return;

            var st = Spells.RumbleKit.For(rumble);
            float idle = GetTime() - st.LastHeatGainTime;
            if (idle >= 4f && Spells.RumbleKit.GetHeat(rumble) > 0f)
            {
                float decay = idle >= 6.5f ? 10f : 5f; // 10/s then 20/s
                IncPAR(rumble, -decay, PrimaryAbilityResourceType.Heat);
            }
        }
    }

    public class RumbleOverheat : BuffScript
    {
        private float _lastTick;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "rumble_overheat.troy", "rumble_overheat_lite.troy" },
            BuffName = "RumbleOverheat",
            BuffTextureName = "Rumble_Junkyard Titan3.dds",
            NonDispellable = true,
        };

        // Sealed rather than silenced: Cleanse cannot end it, and a second harpoon that is
        // still loaded can be fired while overheated.
        private static void Seal(ObjAIBase rumble, int slot, bool state) =>
            SealSpellSlot(slot, SpellSlotType.SpellSlots, rumble, state, SpellbookType.SPELLBOOK_CHAMPION);

        private static bool HarpoonLoaded(ObjAIBase rumble) =>
            GetBuffCountFromCaster(rumble, rumble, nameof(RumbleGrenadeCounter)) > 0;

        public override void OnActivate()
        {
            if (owner is ObjAIBase rumble)
            {
                Seal(rumble, 0, true);
                Seal(rumble, 1, true);
                Seal(rumble, 2, !HarpoonLoaded(rumble));
                Seal(rumble, 3, true);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is ObjAIBase rumble)
            {
                for (int slot = 0; slot < 4; slot++)
                {
                    // An ability that is not learned yet stays sealed.
                    if (rumble.Spells[slot].Level > 0) Seal(rumble, slot, false);
                }
                float cur = Spells.RumbleKit.GetHeat(rumble);
                if (cur > 0f)
                {
                    IncPAR(rumble, -cur, PrimaryAbilityResourceType.Heat);
                }
            }
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase rumble) return;
            Seal(rumble, 2, !HarpoonLoaded(rumble));
            if (!ExecutePeriodically(0.5f, ref _lastTick, true)) return;
            // Drain 100 Heat over 6 seconds (~8.33 per 0.5s)
            IncPAR(rumble, -8.34f, PrimaryAbilityResourceType.Heat);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || Spells.RumbleKit.IsBuilding(target)) return;
            if (hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss) return;
            if (owner is not ObjAIBase rumble) return;

            int lvl = Math.Clamp(GetLevel(rumble), 1, 18);
            float bonusMagic = 20f + 5f * lvl + 0.25f * GetFlatMagicDamageMod(rumble);
            ApplyDamage(rumble, target, bonusMagic, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                1, 0, 0, false, true, rumble);
        }
    }

    public class RumbleFlameThrowerBuff : BuffScript
    {
        private readonly float _totalDamage;
        private readonly bool _dangerZone;
        // Units already burned: a spell shield stops one tick of this cast, not every one.
        private readonly HashSet<AttackableUnit> _struck = new();
        private float _lastTick;
        private EffectEmitter? _flame;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RumbleFlameThrowerBuff",
            BuffTextureName = "Rumble_Flamespitter.dds",
        };

        public RumbleFlameThrowerBuff(float totalDamage = 75f, bool dangerZone = false)
        {
            _totalDamage = totalDamage;
            _dangerZone = dangerZone;
        }

        public override void OnActivate()
        {
            // On the barrel: without a bone the flames point to his side.
            SpellEffectCreate(out _flame, out _, _dangerZone ? "rumble_gun_cas_02.troy" : "rumble_gun_cas.troy", default, owner.Team, 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, "barrel", default, owner, default, default, false, false, false, false, false);
            OverrideAnimation("Run", "Run2", owner);
            OverrideAnimation("Attack1", "Attack3", owner);
            OverrideAnimation("Attack2", "Attack3", owner);
        }

        public override void OnDeactivate(bool expired)
        {
            SpellEffectRemove(_flame);
            ClearOverrideAnimation("Run", owner);
            ClearOverrideAnimation("Attack1", owner);
            ClearOverrideAnimation("Attack2", owner);
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase rumble || rumble.Stats.IsDead) return;
            if (!ExecutePeriodically(0.25f, ref _lastTick, true)) return;

            // 12 ticks over 3 seconds
            float tickDmg = _totalDamage / 12f;
            Vector3 pos = GetUnitPosition(rumble);
            Vector2 fwd = rumble.Direction.ToVector2();
            if (fwd.LengthSquared() < 0.0001f) fwd = new Vector2(1, 0);
            fwd = Vector2.Normalize(fwd);

            foreach (AttackableUnit unit in GetUnitsInArea(rumble, pos, 600f, Spells.RumbleKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead || Spells.RumbleKit.IsBuilding(unit)) continue;
                Vector2 toUnit = unit.Position - rumble.Position;
                if (toUnit.LengthSquared() > 1f)
                {
                    float dot = Vector2.Dot(fwd, Vector2.Normalize(toUnit));
                    if (dot < 0.5f) continue; // ~60-degree half-angle cone
                }

                float finalDmg = unit is Champion ? tickDmg : tickDmg * 0.5f;
                if (_struck.Add(unit)) BreakSpellShields(unit);
                ApplyDamage(rumble, unit, finalDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, rumble);
                Spells.RumbleKit.Fx(rumble, _dangerZone ? "rumble_gun_unit_impact_dangerZone.troy" : "rumble_gun_unit_impact.troy", unit);
            }
        }
    }

    public class RumbleShieldBuff : BuffScript
    {
        private readonly float _amount;
        private Shield _shield;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "rumble_shield_01.troy" },
            BuffName = "RumbleShieldBuff",
            BuffTextureName = "Rumble_Scrap Shield.dds",
        };

        public RumbleShieldBuff(float amount = 50f)
        {
            _amount = amount;
        }

        public override void OnActivate()
        {
            _shield = AddShield((ObjAIBase)owner, owner, _amount, true, true);
        }

        public override void OnDeactivate(bool expired)
        {
            if (_shield != null)
            {
                RemoveShield(owner, _shield);
            }
        }

        public override void OnUpdateActions()
        {
            if (_shield != null && _shield.Amount <= 0f)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class RumbleShieldSpeed : BuffScript
    {
        private readonly float _bonus;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "rumble_shield_speed_buf.troy" },
            BuffName = "RumbleShieldSpeed",
            BuffTextureName = "Rumble_Scrap Shield.dds",
        };

        public RumbleShieldSpeed(float bonus = 0.10f)
        {
            _bonus = bonus;
        }

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, _bonus);
        }
    }

    public class RumbleGrenadeCounter : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RumbleGrenadeCounter",
            BuffTextureName = "Rumble_Electro Harpoon.dds",
        };

        public override void OnDeactivate(bool expired)
        {
            if (expired && owner is ObjAIBase rumble)
            {
                var st = Spells.RumbleKit.For(rumble);
                st.ESecondShotReady = false;
                float baseCd = 10f * (1f + GetPercentCooldownMod(rumble));
                float remaining = Math.Max(0f, baseCd - (GetTime() - st.EFirstCastTime));
                SetSlotSpellCooldownTimeVer2(remaining, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, rumble, false);
            }
        }
    }

    public class RumbleGrenadeSlow : BuffScript
    {
        private readonly float _slow;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RumbleGrenadeSlow",
            BuffTextureName = "Rumble_Electro Harpoon.dds",
        };

        public RumbleGrenadeSlow(float slow = 0.15f)
        {
            _slow = slow;
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -_slow);
        }
    }

    public class RumbleCarpetBombBurn : BuffScript
    {
        private const int Rockets = 5;
        private const float LaunchGap = 0.15f; // from one rocket to the next, along the line
        private const float FallTime = 0.5f;
        private const float BurnTime = 5f;
        public const float Duration = BurnTime + FallTime + LaunchGap * (Rockets - 1);

        private readonly Vector3 _start;
        private readonly Vector3 _end;
        private readonly float _dps;
        private readonly EffectEmitter?[] _flames = new EffectEmitter?[Rockets * 2];
        private float _startTime;
        private int _launched, _landed, _burnedOut;
        // Units already burned: a spell shield stops one tick of this cast, not every one.
        private readonly HashSet<AttackableUnit> _struck = new();
        private float _lastTick;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RumbleCarpetBombBurn",
            PersistsThroughDeath = true,
        };

        public RumbleCarpetBombBurn(Vector3 start = default, Vector3 end = default, float dps = 130f)
        {
            _start = start;
            _end = end;
            _dps = dps;
        }

        public override void OnActivate()
        {
            _startTime = GetTime();
            Advance();
        }

        public override void OnDeactivate(bool expired)
        {
            foreach (var fx in _flames)
            {
                SpellEffectRemove(fx);
            }
        }

        private Vector3 Point(int rocket) => Vector3.Lerp(_start, _end, rocket / (Rockets - 1f));

        /// <summary>The rockets fall one after the other from start to end, and each one burns for BurnTime.</summary>
        private void Advance()
        {
            if (owner is not ObjAIBase rumble) return;
            float time = GetTime() - _startTime;
            string look = rumble.SkinID switch { 1 => "_pineapple", 2 => "_cannon_ball", _ => "" };
            while (_launched < Rockets && time >= _launched * LaunchGap)
            {
                if (_launched is 0 or Rockets - 1)
                {
                    Spells.RumbleKit.FxPos(rumble, _launched == 0 ? "RumbleCarpetBombSoundStart.troy" : "RumbleCarpetBombSoundEnd.troy", Point(_launched));
                }
                Spells.RumbleKit.FxPos(rumble, $"rumble_incoming_mis{look}.troy", Point(_launched++));
            }
            while (_landed < Rockets && time >= _landed * LaunchGap + FallTime)
            {
                Vector3 pt = Point(_landed);
                string ring = look == "" ? "teamID" : "team_ID";
                Spells.RumbleKit.FxPos(rumble, "rumble_ult_impact.troy", pt);
                SpellEffectCreate(out _flames[_landed * 2], out _flames[_landed * 2 + 1],
                    $"rumble_ult_impact_burn{look}_{ring}_green.troy", $"rumble_ult_impact_burn{look}_{ring}_red.troy", rumble.Team, 10, 0,
                    TeamId.TEAM_UNKNOWN, default, rumble, false, default, default, pt, default, default, pt, false, false, false, false, false);
                _landed++;
            }
            while (_burnedOut < _landed && time >= _burnedOut * LaunchGap + FallTime + BurnTime)
            {
                SpellEffectRemove(_flames[_burnedOut * 2]);
                SpellEffectRemove(_flames[_burnedOut * 2 + 1]);
                _burnedOut++;
            }
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase rumble) return;
            Advance();
            if (_landed == _burnedOut) return;
            if (!ExecutePeriodically(0.5f, ref _lastTick, true)) return;

            float tickDmg = _dps * 0.5f;
            Vector3 mid = (_start + _end) * 0.5f;
            // Only the stretch that burns now.
            Vector2 a = Point(_burnedOut).ToVector2();
            Vector2 b = Point(_landed - 1).ToVector2();

            foreach (AttackableUnit unit in GetUnitsInArea(rumble, mid, 650f, Spells.RumbleKit.Enemies, default, true).ToList())
            {
                if (unit.Stats.IsDead || Spells.RumbleKit.IsBuilding(unit)) continue;
                if (Spells.RumbleKit.DistancePointToSegment2D(unit.Position, a, b) > 165f) continue;

                if (_struck.Add(unit)) BreakSpellShields(unit);
                ApplyDamage(rumble, unit, tickDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, rumble);
                Spells.RumbleKit.Fx(rumble, "rumble_ult_impact.troy", unit);

                if (!unit.Stats.IsDead)
                {
                    AddBuff(rumble, unit, new RumbleCarpetBombSlow(), 1, 1, 0.75f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }
    }

    public class RumbleCarpetBombSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RumbleCarpetBombSlow",
            BuffTextureName = "Rumble_The Equalizer.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, -0.35f);
        }
    }
}

namespace CharScripts
{
    public class CharScriptRumble : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [3, 2, 0]; // R -> E -> Q; W (Scrap Shield) omitted from offense
        public override int[]? BotSkillOrder => [0, 2, 1];
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.36f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.RumbleHeatSystem(), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }
}
