using System.Collections.Generic;
using Chronobreak.GameServer.API;
using Chronobreak.GameServer.GameObjects.SpellNS;
// Patch 4.20 Gold Standard implementation for Kassadin (4.4 rework).
// Verified against 4.20 INI data (NullLance.ini, NetherBlade.ini, ForcePulse.ini,
// RiftWalk.ini) and fontconfig_en_US.txt.
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public static class KassadinKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral;

        public const SpellDataFlags AllChamps =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes;
    }

    // Q — Null Sphere. Magic damage + channel interrupt (NO silence) + magic damage shield on cast.
    public class NullLance : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || IsDead(target))
            {
                return;
            }
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float damage = data.Effect1Amount[rank] + ap * data.Coefficient;

            SpellEffectCreate(out _, out _, "Kassadin_Base_Q_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, attacker);

            // 4.4+ Null Sphere interrupts channels (no silence).
            if (target is ObjAIBase ai && !IsDead(ai))
            {
                StopChanneling(ai, ChannelingStopCondition.Cancel, ChannelingStopSource.StunnedOrSilencedOrTaunted);
            }
        }
    }

    // W — Nether Blade. Passive on-hit magic dmg; Active AA reset + bonus magic dmg + % missing mana restore (tripled vs champs).
    public class NetherBlade : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            AddBuff(owner, owner, new Buffs.NetherBladeActive(rank), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            CancelAutoAttack(owner, true);
        }
    }

    // E — Force Pulse. Requires 6 nearby spell casts; cone magic damage + slow.
    public class ForcePulse : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (!Buffs.ForcePulseTracker.TryConsumeCharges(owner.NetId))
            {
                return;
            }

            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            FaceDirection(owner, targetPos);

            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slowPercent = data.Effect2Amount[rank] / 100f;
            float slowDuration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 1f;

            Vector2 forward = new Vector2(targetPos.X - owner.Position.X, targetPos.Z - owner.Position.Y);
            if (forward.LengthSquared() < 0.01f)
            {
                forward = new Vector2(owner.Direction.X, owner.Direction.Z);
            }
            forward = Vector2.Normalize(forward);

            SpellEffectCreate(out _, out _, "Kassadin_Base_E_cas.troy", default, owner.Team, 200, FXFlags.GivenDirection,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, owner.Position3D, default, default, targetPos, true, false, false, false, false, orientTowards: targetPos);

            // 80-degree cone, 600 range.
            const float cosHalfAngle = 0.766f;
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, 600f, KassadinKit.Enemies, default, true))
            {
                if (unit == owner || IsDead(unit))
                {
                    continue;
                }
                Vector2 toUnit = unit.Position - owner.Position;
                if (toUnit.LengthSquared() > 1f)
                {
                    float dot = Vector2.Dot(forward, Vector2.Normalize(toUnit));
                    if (dot < cosHalfAngle)
                    {
                        continue;
                    }
                }
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, attacker);
                if (!IsDead(unit))
                {
                    AddBuff(attacker, unit, new Buffs.ForcePulseSlow(-slowPercent), 1, 1, slowDuration,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }
    }

    // R — Riftwalk. 700-range blink + AoE magic damage scaling with Max Mana & stacks (up to 4); doubles mana cost per stack.
    public class RiftWalk : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            const float maxRange = 700f;
            float dist = DistanceBetweenPoints(owner.Position3D, targetPos);
            if (dist > maxRange)
            {
                Vector3 dir = Vector3.Normalize(targetPos - owner.Position3D);
                targetPos = owner.Position3D + dir * maxRange;
            }

            SpellEffectCreate(out _, out _, "Kassadin_Base_R_vanish.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, owner.Position3D, default, default, default, true, false, false, false, false);

            TeleportToPosition(owner, targetPos);

            SpellEffectCreate(out _, out _, "Kassadin_Base_R_appear.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            int currentStacks = GetBuffCountFromCaster(owner, owner, nameof(Buffs.RiftWalk));
            float maxMana = GetMaxPAR(owner, PrimaryAbilityResourceType.MANA);
            float baseManaRatio = (data.Effect7Amount[rank] > 0 ? data.Effect7Amount[rank] : 2f) / 100f;
            float stackManaRatio = (data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 1f) / 100f;
            float baseDamage = data.Effect1Amount[rank] + maxMana * baseManaRatio;
            float bonusPerStack = data.Effect3Amount[rank] + maxMana * stackManaRatio;
            float totalDamage = baseDamage + currentStacks * bonusPerStack;
            float radius = data.CastRadius[rank] > 0 ? data.CastRadius[rank] : 270f;

            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, radius, KassadinKit.Enemies, default, true))
            {
                if (unit == owner || IsDead(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, totalDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, attacker);
            }

            int maxStacks = data.Effect6Amount[rank] > 0 ? (int)data.Effect6Amount[rank] : 4;
            float stackDuration = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 20f;
            float baseManaCost = data.ManaCost[rank] > 0 ? data.ManaCost[rank] : 75f;
            AddBuff(owner, owner, new Buffs.RiftWalk(baseManaCost), maxStacks, 1, stackDuration,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    public class VoidStone : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    // Passive — Void Stone (15% reduced magic damage + ignores unit collision) + Q shield trigger + W passive on-hit.
    public class VoidStone : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VoidStone",
            BuffTextureName = "Voidwalker_Netherburn.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            SetGhosted(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetGhosted(owner, true);
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType == DamageType.DAMAGE_TYPE_MAGICAL && damageAmount > 0f)
            {
                damageAmount *= 0.85f;
            }
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (owner is not ObjAIBase kass)
            {
                return;
            }
            if (spellName == nameof(Spells.NullLance))
            {
                int qRank = System.Math.Clamp(GetSlotSpellLevel(kass, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
                var data = kass.Spells.Q.Data;
                float shieldAmount = data.Effect3Amount[qRank] + GetFlatMagicDamageMod(kass) * data.Coefficient2;
                float shieldDur = data.Effect4Amount[qRank] > 0 ? data.Effect4Amount[qRank] : 1.5f;
                AddBuff(kass, kass, new NullLanceShield(shieldAmount), 1, 1, shieldDur,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (target == null || IsDead(target) || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            if (target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }
            if (owner is not ObjAIBase kass)
            {
                return;
            }
            int wRank = GetSlotSpellLevel(kass, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (wRank <= 0)
            {
                return;
            }
            wRank = System.Math.Clamp(wRank, 1, 5);
            var wData = kass.Spells.W.Data;
            float ap = GetFlatMagicDamageMod(kass);

            if (GetBuffCountFromCaster(kass, kass, nameof(NetherBladeActive)) > 0)
            {
                SpellBuffRemove(kass, nameof(NetherBladeActive), kass);
                float activeDmg = wData.Effect3Amount[wRank] + ap * wData.Coefficient2;
                ApplyDamage(kass, target, activeDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                    1, 0, 0, false, false, kass);
                SpellEffectCreate(out _, out _, "Kassadin_Base_W_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, kass, false, target, default, default, target, default, default, true, false, false, false, false);

                float missingMana = System.Math.Max(0f, GetMaxPAR(kass, PrimaryAbilityResourceType.MANA) - GetPAR(kass, PrimaryAbilityResourceType.MANA));
                float pct = (target is Champion ? wData.Effect4Amount[wRank] : wData.Effect1Amount[wRank]) / 100f;
                IncPAR(kass, missingMana * pct, PrimaryAbilityResourceType.MANA);
            }
            else
            {
                // Passive Nether Blade on-hit bonus magic damage (20 + 0.10 AP).
                float passiveDmg = wData.Effect2Amount[wRank] + ap * wData.Coefficient;
                ApplyDamage(kass, target, passiveDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC,
                    1, 0, 0, false, false, kass);
            }
        }
    }

    // Q Magic Damage Shield (same OnPreDamage + IncreaseShield pattern as Morgana Black Shield).
    public class NullLanceShield : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Kassadin_Base_Q_Shield.troy" },
            BuffName = "NullLanceShield",
            BuffTextureName = "Kassadin_Q.dds",
            OnPreDamagePriority = 3,
        };

        private float shieldHealth;

        public NullLanceShield(float shieldHealth = 40f)
        {
            this.shieldHealth = shieldHealth;
        }

        public override void OnActivate()
        {
            IncreaseShield(owner, shieldHealth, true, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (shieldHealth > 0f)
            {
                RemoveShield(owner, shieldHealth, true, false);
            }
        }

        public override void OnUpdateActions()
        {
            if (shieldHealth <= 0f)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageType != DamageType.DAMAGE_TYPE_MAGICAL || shieldHealth <= 0f || damageAmount <= 0f)
            {
                return;
            }
            float absorbed = System.Math.Min(shieldHealth, damageAmount);
            shieldHealth -= absorbed;
            damageAmount -= absorbed;
            ReduceShield(owner, absorbed, true, false);
        }
    }

    public class NetherBladeActive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            // The glow is a second blade: it sits on the idle blade's bone (Kassadin.ini, IdleParticles).
            AutoBuffActivateAttachBoneName = new[] { "R_hand" },
            AutoBuffActivateEffect = new[] { "Kassadin_Base_W_buf.troy" },
            BuffName = "NetherBlade",
            BuffTextureName = "Kassadin_W.dds",
        };

        public int Rank { get; }

        public NetherBladeActive(int rank = 1)
        {
            Rank = rank;
        }
    }

    // Tracks 6 nearby spell casts for Force Pulse (E).
    public class ForcePulseTracker : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ForcePulseTracker",
            BuffTextureName = "Kassadin_E.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private static readonly Dictionary<uint, ForcePulseTracker> Instances = new();

        static ForcePulseTracker()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Instances.Remove(c.NetId);
        }
        private int charges;
        private float lastSensorPulse;
        private EffectEmitter? readyFx;

        public override void OnActivate()
        {
            Instances[owner.NetId] = this;
        }

        public override void OnDeactivate(bool expired)
        {
            Instances.Remove(owner.NetId);
            if (readyFx != null)
            {
                SpellEffectRemove(readyFx);
                readyFx = null;
            }
        }

        public static bool TryConsumeCharges(uint netId)
        {
            return Instances.TryGetValue(netId, out var inst) && inst.ConsumeCharges();
        }

        public void AddCharge()
        {
            if (owner is not ObjAIBase kass) return;
            if (GetSlotSpellLevel(kass, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) <= 0) return;
            if (charges >= 6) return;
            charges++;
            UpdateState(kass);
        }

        public bool ConsumeCharges()
        {
            if (charges < 6 || owner is not ObjAIBase kass)
            {
                return false;
            }
            charges = 0;
            UpdateState(kass);
            return true;
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase kass) return;
            int eRank = GetSlotSpellLevel(kass, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (eRank > 0)
            {
                SealSpellSlot(2, SpellSlotType.SpellSlots, kass, charges < 6, SpellbookType.SPELLBOOK_CHAMPION);
            }

            float now = GetGameTime();
            if (now - lastSensorPulse < 0.5f || IsDead(kass))
            {
                return;
            }
            lastSensorPulse = now;

            foreach (var champ in GetUnitsInArea(kass, kass.Position3D, 1800f, Spells.KassadinKit.AllChamps, default, true))
            {
                if (IsDead(champ)) continue;
                AddBuff(kass, champ, new ForcePulseSensor(this), 1, 1, 1.0f,
                    BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }

        private void UpdateState(ObjAIBase kass)
        {
            // The count the player sees: one stack per charge.
            if (charges == 0)
            {
                SpellBuffClear(kass, nameof(ForcePulseCounter));
            }
            else
            {
                AddBuff(kass, kass, new ForcePulseCounter(), 6, 1, 25000, BuffAddType.STACKS_AND_RENEWS, BuffType.AURA, 0, true, false, false);
            }
            SealSpellSlot(2, SpellSlotType.SpellSlots, kass, charges < 6, SpellbookType.SPELLBOOK_CHAMPION);
            if (charges >= 6 && readyFx == null)
            {
                SpellEffectCreate(out readyFx, out _, "Kassadin_Base_E_ready_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, kass, false, kass, default, default, kass, default, default, false, false, false, false, false);
            }
            else if (charges < 6 && readyFx != null)
            {
                SpellEffectRemove(readyFx);
                readyFx = null;
            }
        }
    }

    public class ForcePulseCounter : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ForcePulseCounter",
            BuffTextureName = "Kassadin_ForcePulse_Charging.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class ForcePulseSensor : BuffScript
    {
        private readonly ForcePulseTracker? tracker;

        public ForcePulseSensor(ForcePulseTracker? tracker = null)
        {
            this.tracker = tracker;
        }

        // The engine only raises a unit's cast event for spells that set TriggersSpellCasts, which many champion
        // abilities leave off. Those are heard from the spell itself, when its cast ends.
        private readonly HashSet<Spell> heard = new();

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase champion) return;
            for (int slot = 0; slot < 4; slot++)
            {
                if (champion.Spells[slot] is { } spell && heard.Add(spell))
                {
                    ApiEventManager.OnSpellPostCast.AddListener(this, spell, cast =>
                    {
                        if (!cast.Script.MetaData.TriggersSpellCasts) Count(cast);
                    });
                }
            }
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars) => Count(spell);

        // Any champion's Q, W, E or R; the slot keeps out attacks, items, summoner spells and extra spells.
        private void Count(Spell spell)
        {
            if (spell.Slot > 3 || spell.SpellName == nameof(Spells.ForcePulse))
            {
                return;
            }
            tracker?.AddCharge();
        }
    }

    public class ForcePulseSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "ForcePulse",
            BuffTextureName = "Kassadin_E.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        private readonly float slowMod;

        public ForcePulseSlow(float slowMod = -0.5f)
        {
            this.slowMod = slowMod;
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slowMod);
        }
    }

    // Stacking Riftwalk mana cost multiplier (75 -> 150 -> 300 -> 600 -> 1200).
    public class RiftWalk : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RiftWalk",
            BuffTextureName = "Kassadin_R.dds",
        };

        private readonly float baseManaCost;
        private int lastStacks;

        public RiftWalk(float baseManaCost = 75f)
        {
            this.baseManaCost = baseManaCost;
        }

        public override void OnActivate()
        {
            UpdateManaCost();
        }

        public override void OnUpdateActions()
        {
            int stacks = GetBuffCountFromCaster(owner, attacker, nameof(RiftWalk));
            if (stacks != lastStacks)
            {
                UpdateManaCost();
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is ObjAIBase kass)
            {
                SetPARCostInc(kass, 3, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
            }
        }

        private void UpdateManaCost()
        {
            if (owner is not ObjAIBase kass) return;
            lastStacks = System.Math.Clamp(GetBuffCountFromCaster(kass, attacker, nameof(RiftWalk)), 1, 4);
            // Total mana = base * 2^stacks -> extra inc = base * (2^stacks - 1).
            float extra = baseManaCost * ((1 << lastStacks) - 1);
            SetPARCostInc(kass, 3, SpellSlotType.SpellSlots, extra, PrimaryAbilityResourceType.MANA);
        }
    }
}

namespace CharScripts
{
    public class CharScriptKassadin : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [3, 0, 2, 1]; // R -> Q -> E -> W
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.35f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.VoidStone(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.ForcePulseTracker(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
