// Patch 4.20 Gold Standard implementation for Heimerdinger (3.13 rework).
// Verified against 4.20 INI data (HeimerdingerQ/W/E/R + ExtraSpells) and fontconfig_en_US.txt.
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public static class HeimerdingerKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral;

        public const SpellDataFlags Allies =
            SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions;

        // Tracks active H-28G Evolution Turrets per Heimerdinger (max 3).
        private static readonly Dictionary<uint, List<Minion>> ActiveTurrets = new();

        public static void RegisterTurret(ObjAIBase heimer, Minion turret)
        {
            if (!ActiveTurrets.TryGetValue(heimer.NetId, out var list))
            {
                list = new List<Minion>();
                ActiveTurrets[heimer.NetId] = list;
            }
            list.RemoveAll(t => t == null || IsDead(t));
            while (list.Count >= 3)
            {
                var oldest = list[0];
                list.RemoveAt(0);
                KillUnit(oldest, heimer);
            }
            list.Add(turret);
        }

        public static bool ConsumeUpgrade(ObjAIBase heimer, out int rRank)
        {
            rRank = System.Math.Clamp(GetSlotSpellLevel(heimer, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            if (GetBuffCountFromCaster(heimer, heimer, nameof(Buffs.HeimerdingerR)) <= 0)
            {
                return false;
            }
            Buffs.HeimerdingerR.MarkConsumed(heimer.NetId);
            SpellBuffRemove(heimer, nameof(Buffs.HeimerdingerR), heimer);
            return true;
        }

        public static void FireMicroRocketWave(ObjAIBase heimer, Vector3 targetPos, int rank, bool upgraded, int rRank, Dictionary<uint, int> hitCounts)
        {
            Vector2 origin = heimer.Position;
            Vector2 target2D = new Vector2(targetPos.X, targetPos.Z);
            Vector2 toTarget = target2D - origin;
            float dist = toTarget.Length();
            Vector2 forward = dist > 1f ? Vector2.Normalize(toTarget) : new Vector2(heimer.Direction.X, heimer.Direction.Z);
            if (forward.LengthSquared() < 0.001f)
            {
                forward = new Vector2(1, 0);
            }
            else
            {
                forward = Vector2.Normalize(forward);
            }
            Vector2 right = new Vector2(-forward.Y, forward.X);

            // Converge near cursor (clamped between 250 and 1100), then fan past it up to 1325.
            float convergeDist = System.Math.Clamp(dist, 250f, 1100f);
            Vector2 convergePoint = origin + forward * convergeDist;

            // 5 rockets with lateral offsets along Heimer's perpendicular axis.
            float[] offsets = { -90f, -45f, 0f, 45f, 90f };
            float ap = GetFlatMagicDamageMod(heimer);

            var wData = heimer.Spells.W.Data;
            var rData = heimer.Spells.R.Data;
            float firstDmg = upgraded
                ? rData.Effect8Amount[rRank] + ap * 0.45f
                : wData.Effect1Amount[rank] + ap * wData.Coefficient;
            float repeatChampDmg = upgraded
                ? (rRank == 1 ? 28f : rRank == 2 ? 39f : 49f) + ap * 0.12f
                : wData.Effect2Amount[rank] + ap * wData.Coefficient2;
            float maxChampDmg = upgraded
                ? rData.Effect5Amount[rRank] + ap * 1.83f
                : wData.Effect6Amount[rank] + ap * 0.93f;
            float repeatMinionDmg = firstDmg * 0.60f;

            // Spawn 5 rocket projectiles using invisible flying dummies so each rocket stops on first enemy hit.
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector2 spawn2D = origin + right * offsets[i];
                Vector2 dir2D = convergePoint - spawn2D;
                dir2D = dir2D.LengthSquared() > 0.01f ? Vector2.Normalize(dir2D) : forward;
                Vector3 spawnPos = new Vector3(spawn2D.X, heimer.Position3D.Y, spawn2D.Y);
                Vector3 dir3D = new Vector3(dir2D.X, 0f, dir2D.Y);

                Minion rocket = SpawnMinion(
                    "HiddenMinion",
                    "TestCube",
                    "idle.lua",
                    spawnPos,
                    heimer.Team,
                    false,
                    true,
                    false,
                    true,
                    true,
                    true,
                    0f,
                    false,
                    true,
                    heimer as Champion);
                SetTargetable(rocket, false);
                SetInvulnerable(rocket, true);
                SetNoRender(rocket, true);

                AddBuff(heimer, rocket,
                    new Buffs.HeimerdingerRocketProjectile(dir3D, 1400f, 1325f, firstDmg, repeatChampDmg, repeatMinionDmg, maxChampDmg, upgraded, hitCounts),
                    1, 1, 1.1f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }

        public static void DetonateGrenade(ObjAIBase heimer, Vector3 pos, int rank, bool upgraded, int rRank, HashSet<uint>? alreadyDamaged = null)
        {
            float ap = GetFlatMagicDamageMod(heimer);
            var eData = heimer.Spells.E.Data;
            var rData = heimer.Spells.R.Data;

            float damage = upgraded
                ? (rRank == 1 ? 150f : rRank == 2 ? 200f : 250f) + ap * 0.60f
                : eData.Effect1Amount[rank] + ap * eData.Coefficient;
            float slowDuration = eData.Effect2Amount[rank] > 0 ? eData.Effect2Amount[rank] : 2f;
            float slowPercent = upgraded
                ? (rData.Effect2Amount[rRank] > 0 ? rData.Effect2Amount[rRank] : 80f) / 100f
                : (eData.Effect3Amount[rank] > 0 ? eData.Effect3Amount[rank] : 35f) / 100f;
            float stunDuration = eData.Effect4Amount[rank] > 0 ? eData.Effect4Amount[rank] : 1.25f;
            float outerRadius = upgraded ? 300f : 210f;
            float innerRadius = upgraded ? 150f : 100f;

            SpellEffectCreate(out _, out _, "Heimerdinger_Base_E_Tar.troy", default, heimer.Team, outerRadius, 0,
                TeamId.TEAM_UNKNOWN, default, heimer, false, default, default, pos, default, default, default, true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(heimer, pos, outerRadius, Enemies, default, true))
            {
                if (unit == heimer || IsDead(unit))
                {
                    continue;
                }
                if (alreadyDamaged == null || alreadyDamaged.Add(unit.NetId))
                {
                    BreakSpellShields(unit);
                    ApplyDamage(heimer, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, heimer);
                }
                if (IsDead(unit))
                {
                    continue;
                }
                float d = DistanceBetweenPoints(pos, unit.Position3D);
                if (d <= innerRadius)
                {
                    ApplyStun(heimer, unit, stunDuration);
                }
                AddBuff(heimer, unit, new Buffs.HeimerdingerESlow(-slowPercent), 1, 1, slowDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            }
        }

        public static void KillUnit(AttackableUnit unit, ObjAIBase killer)
        {
            if (unit == null || IsDead(unit))
            {
                return;
            }
            SetInvulnerable(unit, false);
            SetTargetable(unit, true);
            unit.Die(new DeathData
            {
                Unit = unit,
                Killer = killer,
                DieType = DieType.MINION_DIE,
                DamageType = DamageType.DAMAGE_TYPE_TRUE,
                DamageSource = DamageSource.DAMAGE_SOURCE_INTERNALRAW,
                DeathDuration = 0.1f,
            });
        }
    }

    // Q — H-28G Evolution Turret (or UPGRADE!!! H-28Q Apex Turret).
    public class HeimerdingerQ : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            bool upgraded = HeimerdingerKit.ConsumeUpgrade(owner, out int rRank);

            if (!upgraded)
            {
                if (!Buffs.HeimerdingerQAmmo.TryConsumeKit(owner.NetId))
                {
                    IncPAR(owner, spell.Data.ManaCost[rank], PrimaryAbilityResourceType.MANA);
                    return;
                }
            }

            Vector3 targetPos = GetCastSpellTargetPos(spell);
            float range = upgraded ? 450f : 350f;
            float dist = DistanceBetweenPoints(owner.Position3D, targetPos);
            if (dist > range)
            {
                Vector3 dir = Vector3.Normalize(targetPos - owner.Position3D);
                targetPos = owner.Position3D + dir * range;
            }

            string model = upgraded ? "HeimerTYellow" : "HeimerTBlue";
            string name = upgraded ? "H-28Q Apex Turret" : "H-28G Evolution Turret";
            Minion turret = SpawnMinion(
                name,
                model,
                "idle.lua",
                targetPos,
                owner.Team,
                false,
                false,
                false,
                false,
                false,
                false,
                0f,
                false,
                false,
                owner as Champion);

            turret.IsImmovable = true;

            float ap = GetFlatMagicDamageMod(owner);
            int champLvl = System.Math.Max(1, GetLevel(owner));
            float bonusHp = upgraded
                ? 450f + champLvl * 50f + ap * 0.50f
                : 150f + champLvl * 25f + ap * 0.50f;
            float currentMax = GetMaxHealth(turret, PrimaryAbilityResourceType.MANA);
            if (bonusHp > currentMax)
            {
                IncPermanentFlatHPPoolMod(turret, bonusHp - currentMax);
                IncHealth(turret, bonusHp, turret);
            }

            if (!upgraded)
            {
                HeimerdingerKit.RegisterTurret(owner, turret);
            }

            float duration = upgraded ? 8f : 25000f;
            AddBuff(owner, turret, new Buffs.HeimerdingerTurretAI(rank, upgraded, rRank), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // W — Hextech Micro-Rockets (or UPGRADE!!! Hextech Rocket Swarm: 4 waves of 5 rockets).
    public class HeimerdingerW : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            FaceDirection(owner, targetPos);
            bool upgraded = HeimerdingerKit.ConsumeUpgrade(owner, out int rRank);

            var hitCounts = new Dictionary<uint, int>();
            if (!upgraded)
            {
                HeimerdingerKit.FireMicroRocketWave(owner, targetPos, rank, false, rRank, hitCounts);
            }
            else
            {
                // Fire 4 waves of 5 rockets over 0.6s (at 0s, 0.2s, 0.4s, 0.6s).
                AddBuff(owner, owner, new Buffs.HeimerdingerWUltBarrage(targetPos, rank, rRank, hitCounts),
                    1, 1, 0.75f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }
    }

    // E — CH-2 Electron Storm Grenade (or UPGRADE!!! CH-3X Lightning Grenade: 3 bounces).
    public class HeimerdingerE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: 1200);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            float range = spell.Data.CastRange[rank] > 0 ? spell.Data.CastRange[rank] : 925f;
            Vector3 delta = targetPos - owner.Position3D;
            delta.Y = 0;
            float dist = delta.Length();
            Vector3 dir = dist > 1f ? Vector3.Normalize(delta) : owner.Direction;
            if (dist > range)
            {
                targetPos = owner.Position3D + dir * range;
                dist = range;
            }

            bool upgraded = HeimerdingerKit.ConsumeUpgrade(owner, out int rRank);
            float travelTime = System.Math.Clamp(dist / 1200f, 0.2f, 0.8f);

            Minion dummy = SpawnMinion(
                "HiddenMinion",
                "TestCube",
                "idle.lua",
                targetPos,
                owner.Team,
                false,
                true,
                false,
                true,
                true,
                true,
                0f,
                false,
                true,
                owner as Champion);
            SetTargetable(dummy, false);
            SetInvulnerable(dummy, true);
            SetNoRender(dummy, true);

            AddBuff(owner, dummy, new Buffs.HeimerdingerEGrenadeFlight(rank, upgraded, rRank, dir, upgraded ? 3 : 1, new HashSet<uint>()),
                1, 1, travelTime, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // R — UPGRADE!!! Empowers next Q, W, or E (free mana); recast to cancel.
    public class HeimerdingerR : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.HeimerdingerR)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.HeimerdingerR), owner);
                SetSlotSpellCooldownTime(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 3f);
                return;
            }

            int rank = System.Math.Clamp(level, 1, 3);
            AddBuff(owner, owner, new Buffs.HeimerdingerR(rank), 1, 1, 25000f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SetSlotSpellCooldownTime(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0.5f);
        }
    }

    // ExtraSpells & Dummy Spells referenced in Heimerdinger.ini (override CBProject fallbacks).
    public class HeimerdingerPassive : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerESpell : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerESpellSlow : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerESpellFast : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerESpell_ult : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerESpell_ult2 : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerESpell_ult3 : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerWAttack : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerWAttack2 : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerWAttack_Ult : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerWAttack2Ult : SpellScript { public override SpellScriptMetadata MetaData { get; } = new() { TriggersSpellCasts = false }; }
    public class HeimerdingerUltQDummySpell : HeimerdingerQ { }
    public class HeimerdingerUltWDummySpell : HeimerdingerW { }
    public class HeimerdingerUltEDummySpell : HeimerdingerE { }
}

namespace Buffs
{
    // Passive — Techmaturgical Repair Bots (HP5 aura to nearby allied champions & turrets).
    public class HeimerdingerPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HeimerdingerPassive",
            BuffTextureName = "Heimerdinger_Passive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private float lastPulse;

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase heimer || IsDead(heimer))
            {
                return;
            }
            int qRank = GetSlotSpellLevel(heimer, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (qRank > 0 && GetBuffCountFromCaster(heimer, heimer, nameof(HeimerdingerQAmmo)) == 0)
            {
                AddBuff(heimer, heimer, new HeimerdingerQAmmo(), 1, 1, 25000f,
                    BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }

            float now = GetGameTime();
            if (now - lastPulse < 0.5f)
            {
                return;
            }
            lastPulse = now;

            int lvl = GetLevel(heimer);
            float hp5 = lvl >= 16 ? 30f : lvl >= 11 ? 25f : lvl >= 6 ? 20f : 15f;
            foreach (var ally in GetUnitsInArea(heimer, heimer.Position3D, 1000f, Spells.HeimerdingerKit.Allies, default, true))
            {
                if (IsDead(ally))
                {
                    continue;
                }
                if (ally is Champion || (ally is Minion m && (m.Model == "HeimerTBlue" || m.Model == "HeimerTYellow")))
                {
                    AddBuff(heimer, ally, new TechmaturgicalRepairBots(hp5 / 5f), 1, 1, 1.0f,
                        BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
                }
            }
        }
    }

    public class TechmaturgicalRepairBots : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TechmaturgicalRepairBots",
            BuffTextureName = "Heimerdinger_Passive.dds",
        };

        private readonly float hpRegenPerSec;

        public TechmaturgicalRepairBots(float hpRegenPerSec = 3f)
        {
            this.hpRegenPerSec = hpRegenPerSec;
        }

        public override void OnUpdateStats()
        {
            IncFlatHPRegenMod(owner, hpRegenPerSec);
        }
    }

    // 3-charge Turret Kit ammo system for H-28G Evolution Turret.
    public class HeimerdingerQAmmo : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HeimerdingerQAmmo",
            BuffTextureName = "Heimerdinger_Q1.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private static readonly Dictionary<uint, HeimerdingerQAmmo> Instances = new();
        private int kits = 1;
        private float lastRecharge;

        public static bool TryConsumeKit(uint netId)
        {
            return Instances.TryGetValue(netId, out var inst) && inst.ConsumeKit();
        }

        public override void OnActivate()
        {
            Instances[owner.NetId] = this;
            kits = GetMaxKits();
            lastRecharge = GetGameTime();
        }

        public override void OnDeactivate(bool expired)
        {
            Instances.Remove(owner.NetId);
        }

        private int GetMaxKits()
        {
            if (owner is not ObjAIBase heimer)
            {
                return 1;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(heimer, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            int max = (int)heimer.Spells.Q.Data.Effect3Amount[rank];
            return System.Math.Clamp(max > 0 ? max : 3, 1, 3);
        }

        public bool ConsumeKit()
        {
            if (kits <= 0)
            {
                return false;
            }
            if (kits >= GetMaxKits())
            {
                lastRecharge = GetGameTime();
            }
            kits--;
            return true;
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase heimer)
            {
                return;
            }
            int maxKits = GetMaxKits();
            if (kits >= maxKits)
            {
                lastRecharge = GetGameTime();
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(heimer, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            float baseRecharge = 25f - rank; // 24 / 23 / 22 / 21 / 20s
            float cdr = System.Math.Clamp(-GetPercentCooldownMod(heimer), 0f, 0.4f);
            float rechargeTime = baseRecharge * (1f - cdr);
            float now = GetGameTime();
            if (now - lastRecharge >= rechargeTime)
            {
                lastRecharge = now;
                kits = System.Math.Min(maxKits, kits + 1);
            }
        }
    }

    // AI for both H-28G Evolution Turret and H-28Q Apex Turret.
    public class HeimerdingerTurretAI : BuffScript
    {
        private readonly int qRank;
        private readonly bool upgraded;
        private readonly int rRank;
        private float lastAttack;
        private float beamCharge;
        private float lastBeamChargeTick;
        private float outOfRangeTime;

        public HeimerdingerTurretAI(int qRank = 1, bool upgraded = false, int rRank = 1)
        {
            this.qRank = qRank;
            this.upgraded = upgraded;
            this.rRank = rRank;
        }

        public override bool OnAllowAdd(ObjAIBase source, BuffType type, string name, int stacks, ref float duration)
        {
            // H-28Q Apex Turret is immune to disables.
            if (upgraded && type is BuffType.STUN or BuffType.SNARE or BuffType.SILENCE or BuffType.TAUNT or BuffType.FEAR or BuffType.CHARM or BuffType.SUPPRESSION or BuffType.KNOCKUP or BuffType.KNOCKBACK)
            {
                return false;
            }
            return true;
        }

        public override void OnActivate()
        {
            lastAttack = GetGameTime();
            lastBeamChargeTick = lastAttack;
            beamCharge = upgraded ? 50f : 0f;
            string fx = upgraded ? "Heimerdinger_Base_R_MegaTurret_Cas.troy" : "Heimerdinger_Base_Q_Turret_Spawn.troy";
            SpellEffectCreate(out _, out _, fx, default, attacker.Team, 150, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            if (IsDead(owner) || attacker == null)
            {
                return;
            }

            float now = GetGameTime();
            // Non-upgraded turrets shut down if Heimerdinger is > 1000 units away for 8s.
            if (!upgraded)
            {
                if (IsDead(attacker) || DistanceBetweenObjects(owner, attacker) > 1000f)
                {
                    if (outOfRangeTime <= 0f) outOfRangeTime = now;
                    if (now - outOfRangeTime >= 8f)
                    {
                        Spells.HeimerdingerKit.KillUnit(owner, attacker);
                        return;
                    }
                    return;
                }
                outOfRangeTime = 0f;
            }

            // Passive beam charge: +6.25%/s for normal turret (16s), +20%/s for Apex Turret.
            float dt = now - lastBeamChargeTick;
            if (dt >= 0.25f)
            {
                lastBeamChargeTick = now;
                beamCharge = System.Math.Min(100f, beamCharge + dt * (upgraded ? 20f : 6.25f));
            }

            // Fire beam when charged >= 100% and an enemy is within 1000 units.
            if (beamCharge >= 100f)
            {
                AttackableUnit? beamTarget = FindTarget(1000f);
                if (beamTarget != null)
                {
                    beamCharge = 0f;
                    FireBeam(beamTarget.Position3D);
                    return;
                }
            }

            // Cannon auto-attack every 0.57s (~1.75 AS) within 525 range.
            if (now - lastAttack < 0.57f)
            {
                return;
            }
            AttackableUnit? cannonTarget = FindTarget(525f);
            if (cannonTarget == null)
            {
                return;
            }
            lastAttack = now;
            FaceDirection(owner, cannonTarget.Position3D);

            float ap = GetFlatMagicDamageMod(attacker);
            if (!upgraded)
            {
                var qData = attacker.Spells.Q.Data;
                float dmg = qData.Effect1Amount[qRank] + ap * qData.Coefficient;
                ApplyDamage(attacker, cannonTarget, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                    1, 0, 0, false, false, attacker);
                SpellEffectCreate(out _, out _, "Heimerdinger_Base_Q_Turret_Tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, cannonTarget, default, default, cannonTarget, default, default, true, false, false, false, false);
                float chargeGain = qRank;
                beamCharge = System.Math.Min(100f, beamCharge + chargeGain);
            }
            else
            {
                var rData = attacker.Spells.R.Data;
                float dmg = rData.Effect7Amount[rRank] + ap * rData.Coefficient2;
                SpellEffectCreate(out _, out _, "Heimerdinger_Base_Q_Turret_Tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, cannonTarget, default, default, cannonTarget, default, default, true, false, false, false, false);
                foreach (var unit in GetUnitsInArea(attacker, cannonTarget.Position3D, 175f, Spells.HeimerdingerKit.Enemies, default, true))
                {
                    if (IsDead(unit)) continue;
                    ApplyDamage(attacker, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, attacker);
                    AddBuff(attacker, unit, new HeimerdingerESlow(-0.25f), 1, 1, 2f,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
                beamCharge = System.Math.Min(100f, beamCharge + 20f);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (upgraded && !IsDead(owner))
            {
                SpellEffectCreate(out _, out _, "Heimerdinger_Base_R_MegaTurret_Die.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
                Spells.HeimerdingerKit.KillUnit(owner, attacker);
            }
        }

        private AttackableUnit? FindTarget(float range)
        {
            AttackableUnit? best = null;
            float bestDist = float.MaxValue;
            foreach (var unit in GetUnitsInArea(attacker, owner.Position3D, range, Spells.HeimerdingerKit.Enemies, default, true))
            {
                if (IsDead(unit)) continue;
                float d = DistanceBetweenObjects(owner, unit);
                // Prioritize champions over minions.
                if (unit is Champion && (best is not Champion || d < bestDist))
                {
                    best = unit;
                    bestDist = d;
                }
                else if (best is not Champion && d < bestDist)
                {
                    best = unit;
                    bestDist = d;
                }
            }
            return best;
        }

        private void FireBeam(Vector3 targetPos)
        {
            FaceDirection(owner, targetPos);
            Vector2 start = owner.Position;
            Vector2 dir = new Vector2(targetPos.X - start.X, targetPos.Z - start.Y);
            if (dir.LengthSquared() < 0.01f) return;
            dir = Vector2.Normalize(dir);

            float ap = GetFlatMagicDamageMod(attacker);
            float dmg = upgraded
                ? attacker.Spells.R.Data.Effect1Amount[rRank] + ap * attacker.Spells.R.Data.Coefficient
                : attacker.Spells.Q.Data.Effect2Amount[qRank] + ap * attacker.Spells.Q.Data.Coefficient2;

            string hitFx = upgraded ? "Heimerdinger_Base_R_MegaTurret_Charged_Tar.troy" : "Heimerdinger_Base_Q_Turret_Charged_Tar.troy";
            foreach (var unit in GetUnitsInArea(attacker, owner.Position3D, 1000f, Spells.HeimerdingerKit.Enemies, default, true))
            {
                if (IsDead(unit)) continue;
                Vector2 rel = unit.Position - start;
                float proj = Vector2.Dot(rel, dir);
                if (proj < 0f || proj > 1000f) continue;
                float perp = System.MathF.Abs(rel.X * dir.Y - rel.Y * dir.X);
                if (perp <= 75f + unit.CollisionRadius)
                {
                    ApplyDamage(attacker, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, attacker);
                    SpellEffectCreate(out _, out _, hitFx, default, TeamId.TEAM_UNKNOWN, 0, 0,
                        TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
                }
            }
        }
    }

    public class HeimerdingerRocketProjectile : BuffScript
    {
        private readonly Vector3 dir;
        private readonly float speed;
        private readonly float maxRange;
        private readonly float firstDmg;
        private readonly float repeatChampDmg;
        private readonly float repeatMinionDmg;
        private readonly float maxChampDmg;
        private readonly bool upgraded;
        private readonly Dictionary<uint, int> hitCounts;
        private float traveled;
        private float lastTime;
        private bool detonated;

        public HeimerdingerRocketProjectile(
            Vector3 dir, float speed, float maxRange,
            float firstDmg, float repeatChampDmg, float repeatMinionDmg, float maxChampDmg,
            bool upgraded, Dictionary<uint, int> hitCounts)
        {
            this.dir = dir;
            this.speed = speed;
            this.maxRange = maxRange;
            this.firstDmg = firstDmg;
            this.repeatChampDmg = repeatChampDmg;
            this.repeatMinionDmg = repeatMinionDmg;
            this.maxChampDmg = maxChampDmg;
            this.upgraded = upgraded;
            this.hitCounts = hitCounts;
        }

        public override void OnActivate()
        {
            lastTime = GetGameTime();
        }

        public override void OnUpdateActions()
        {
            if (detonated || IsDead(owner))
            {
                return;
            }
            float now = GetGameTime();
            float dt = System.Math.Max(0f, now - lastTime);
            lastTime = now;

            float step = speed * dt;
            traveled += step;
            Vector3 nextPos = owner.Position3D + dir * step;
            TeleportToPosition(owner, nextPos);

            foreach (var unit in GetUnitsInArea(attacker, nextPos, 65f, Spells.HeimerdingerKit.Enemies, default, true))
            {
                if (unit == attacker || IsDead(unit)) continue;
                detonated = true;
                hitCounts.TryGetValue(unit.NetId, out int hits);
                hitCounts[unit.NetId] = hits + 1;

                float dmg;
                if (hits == 0)
                {
                    dmg = firstDmg;
                }
                else if (unit is Champion)
                {
                    float prevTotal = firstDmg + (hits - 1) * repeatChampDmg;
                    dmg = System.Math.Max(0f, System.Math.Min(repeatChampDmg, maxChampDmg - prevTotal));
                }
                else
                {
                    dmg = repeatMinionDmg;
                }

                if (dmg > 0f)
                {
                    if (hits == 0) BreakSpellShields(unit);
                    ApplyDamage(attacker, unit, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, attacker);
                }
                SpellEffectCreate(out _, out _, "HeimerHitconfirm.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, attacker, false, unit, default, default, unit, default, default, true, false, false, false, false);
                SpellBuffRemoveCurrent(owner);
                return;
            }

            if (traveled >= maxRange)
            {
                detonated = true;
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            Spells.HeimerdingerKit.KillUnit(owner, attacker);
        }
    }

    public class HeimerdingerWUltBarrage : BuffScript
    {
        private readonly Vector3 targetPos;
        private readonly int rank;
        private readonly int rRank;
        private readonly Dictionary<uint, int> hitCounts;
        private int wavesFired;
        private float lastWave;

        public HeimerdingerWUltBarrage(Vector3 targetPos, int rank, int rRank, Dictionary<uint, int> hitCounts)
        {
            this.targetPos = targetPos;
            this.rank = rank;
            this.rRank = rRank;
            this.hitCounts = hitCounts;
        }

        public override void OnActivate()
        {
            wavesFired = 0;
            lastWave = GetGameTime() - 0.2f;
            FireNext();
        }

        public override void OnUpdateActions()
        {
            float now = GetGameTime();
            if (wavesFired < 4 && now - lastWave >= 0.18f)
            {
                FireNext();
            }
        }

        private void FireNext()
        {
            if (owner is not ObjAIBase heimer || IsDead(heimer)) return;
            lastWave = GetGameTime();
            wavesFired++;
            Spells.HeimerdingerKit.FireMicroRocketWave(heimer, targetPos, rank, true, rRank, hitCounts);
        }
    }

    public class HeimerdingerEGrenadeFlight : BuffScript
    {
        private readonly int rank;
        private readonly bool upgraded;
        private readonly int rRank;
        private readonly Vector3 dir;
        private readonly int bouncesRemaining;
        private readonly HashSet<uint> alreadyDamaged;

        public HeimerdingerEGrenadeFlight(int rank, bool upgraded, int rRank, Vector3 dir, int bouncesRemaining, HashSet<uint> alreadyDamaged)
        {
            this.rank = rank;
            this.upgraded = upgraded;
            this.rRank = rRank;
            this.dir = dir;
            this.bouncesRemaining = bouncesRemaining;
            this.alreadyDamaged = alreadyDamaged;
        }

        public override void OnDeactivate(bool expired)
        {
            Vector3 impactPos = owner.Position3D;
            Spells.HeimerdingerKit.DetonateGrenade(attacker, impactPos, rank, upgraded, rRank, alreadyDamaged);

            if (upgraded && bouncesRemaining > 1)
            {
                Vector3 nextPos = impactPos + dir * 300f;
                Minion next = SpawnMinion(
                    "HiddenMinion",
                    "TestCube",
                    "idle.lua",
                    nextPos,
                    attacker.Team,
                    false,
                    true,
                    false,
                    true,
                    true,
                    true,
                    0f,
                    false,
                    true,
                    attacker as Champion);
                SetTargetable(next, false);
                SetInvulnerable(next, true);
                SetNoRender(next, true);
                AddBuff(attacker, next, new HeimerdingerEGrenadeFlight(rank, true, rRank, dir, bouncesRemaining - 1, alreadyDamaged),
                    1, 1, 0.30f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }

            Spells.HeimerdingerKit.KillUnit(owner, attacker);
        }
    }

    public class HeimerdingerESlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HeimerdingerESlow",
            BuffTextureName = "Heimerdinger_E1.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        private readonly float slowMod;

        public HeimerdingerESlow(float slowMod = -0.35f)
        {
            this.slowMod = slowMod;
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slowMod);
        }
    }

    public class HeimerdingerR : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Heimerdinger_Base_R_Antenna_Glow.troy" },
            BuffName = "HeimerdingerR",
            BuffTextureName = "Heimerdinger_R.dds",
        };

        private static readonly Dictionary<uint, HeimerdingerR> Instances = new();
        private readonly int rank;
        public bool ConsumedBySpell;

        public HeimerdingerR(int rank = 1)
        {
            this.rank = rank;
        }

        public static void MarkConsumed(uint netId)
        {
            if (Instances.TryGetValue(netId, out var inst))
            {
                inst.ConsumedBySpell = true;
            }
        }

        public override void OnActivate()
        {
            Instances[owner.NetId] = this;
            if (owner is not ObjAIBase heimer) return;
            SpellEffectCreate(out _, out _, "Heimerdinger_Base_R_Cast.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, heimer, false, heimer, default, default, heimer, default, default, true, false, false, false, false);
            // Make Q, W, and E free while UPGRADE!!! is active.
            SetPARCostInc(heimer, 0, SpellSlotType.SpellSlots, -100f, PrimaryAbilityResourceType.MANA);
            SetPARCostInc(heimer, 1, SpellSlotType.SpellSlots, -120f, PrimaryAbilityResourceType.MANA);
            SetPARCostInc(heimer, 2, SpellSlotType.SpellSlots, -100f, PrimaryAbilityResourceType.MANA);
        }

        public override void OnDeactivate(bool expired)
        {
            Instances.Remove(owner.NetId);
            if (owner is not ObjAIBase heimer) return;
            SetPARCostInc(heimer, 0, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
            SetPARCostInc(heimer, 1, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
            SetPARCostInc(heimer, 2, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);

            if (ConsumedBySpell)
            {
                int r = System.Math.Clamp(rank, 1, 3);
                float baseCd = heimer.Spells.R.Data.Cooldown[r] > 0 ? heimer.Spells.R.Data.Cooldown[r] : (100f - (r - 1) * 15f);
                float cdr = System.Math.Clamp(-GetPercentCooldownMod(heimer), 0f, 0.4f);
                SetSlotSpellCooldownTime(heimer, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, baseCd * (1f - cdr));
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptHeimerdinger : CharScript
    {
        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.HeimerdingerPassive(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
