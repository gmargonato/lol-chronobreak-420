// Patch 4.20 Nidalee (4.10 rework): Prowl + Hunt passive, Human Q/W/E, Level 1 Aspect of the Cougar, Cougar Q/W/E.
// Numbers verified from 4.20 Nidalee .ini spell data and fontconfig_en_US.txt.
using System;
using Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    static class NidaleeKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
        public const SpellDataFlags EnemyChamps =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

        public static readonly Dictionary<uint, Vector3> JavelinOrigin = new();
        public static readonly Dictionary<uint, float[]> HumanCdEnd = new();
        public static readonly Dictionary<uint, float[]> CougarCdEnd = new();

        static NidaleeKit()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c =>
            {
                JavelinOrigin.Remove(c.NetId);
                HumanCdEnd.Remove(c.NetId);
                CougarCdEnd.Remove(c.NetId);
            };
        }

        public static void Fx(ObjAIBase caster, string fx, AttackableUnit target) =>
            SpellEffectCreate(out _, out _, fx, default, bindObject: target, caster: caster);

        public static void FxPos(ObjAIBase caster, string fx, Vector3 pos) =>
            SpellEffectCreate(out _, out _, fx, default, pos: pos, caster: caster);

        public static bool IsCougar(ObjAIBase unit) =>
            GetBuffCountFromCaster(unit, unit, nameof(Buffs.AspectOfTheCougar)) > 0;

        public static bool IsHuntedBy(AttackableUnit target, ObjAIBase nidalee) =>
            GetBuffCountFromCaster(target, nidalee, nameof(Buffs.NidaleePassiveHunted)) > 0;

        public static void TriggerHunt(ObjAIBase nidalee, AttackableUnit target)
        {
            if (target is not Champion || target.Stats.IsDead)
            {
                return;
            }
            AddBuff(nidalee, target, new Buffs.NidaleePassiveHunted(), 1, 1, 4f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            AddBuff(nidalee, nidalee, new Buffs.NidaleePassiveHunting(), 1, 1, 4f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            // In human form, triggering a Hunt resets Aspect of the Cougar's cooldown.
            if (!IsCougar(nidalee))
            {
                SetSlotSpellCooldownTimeVer2(0f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nidalee, false);
            }
        }

        public static void ReducePounceCooldown(ObjAIBase nidalee, float newCd = 1.5f)
        {
            if (!IsCougar(nidalee))
            {
                return;
            }
            float current = GetSlotSpellCooldownTime(nidalee, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (current > newCd)
            {
                SetSlotSpellCooldownTimeVer2(newCd, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nidalee, false);
            }
        }

        public static void SaveCooldowns(ObjAIBase owner, Dictionary<uint, float[]> store)
        {
            float now = GetTime();
            if (!store.TryGetValue(owner.NetId, out float[] ends))
            {
                ends = store[owner.NetId] = new float[3];
            }
            for (int slot = 0; slot < 3; slot++)
            {
                float rem = GetSlotSpellCooldownTime(owner, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                ends[slot] = rem > 0f ? now + rem : 0f;
            }
        }

        public static void RestoreCooldowns(ObjAIBase owner, Dictionary<uint, float[]> store)
        {
            float now = GetTime();
            store.TryGetValue(owner.NetId, out float[] ends);
            for (int slot = 0; slot < 3; slot++)
            {
                float rem = ends != null ? Math.Max(0f, ends[slot] - now) : 0f;
                SetSlotSpellCooldownTimeVer2(rem, slot, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
            }
        }
    }

    public class NidaleePassiveHunt : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Human Q — Javelin Toss. Linear skillshot scaling 1x (<= 525) to 3x (>= 1300) magic damage + triggers Hunt.
    public class JavelinToss : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void SelfExecute()
        {
            NidaleeKit.JavelinOrigin[owner.NetId] = GetUnitPosition(owner);
            NidaleeKit.Fx(owner, "Nidalee_Base_Q_Cas.troy", owner);
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead || target is BaseTurret || target is ObjBuilding)
            {
                return;
            }
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 origin = NidaleeKit.JavelinOrigin.TryGetValue(owner.NetId, out Vector3 pos) ? pos : GetUnitPosition(owner);
            float dist = Vector3.Distance(origin, target.Position3D);
            float mult = dist <= 525f ? 1f : 1f + 2f * Math.Clamp((dist - 525f) / (1300f - 525f), 0f, 1f);

            // Min: 50/75/100/125/150 (+0.4 AP), Max (3x): 150/225/300/375/450 (+1.2 AP)
            float baseMin = data.Effect1Amount[rank] > 0f ? data.Effect1Amount[rank] : (25f + 25f * rank);
            float apRatioMin = data.Coefficient2 > 0f ? data.Coefficient2 : 0.4f;
            float damage = (baseMin + GetFlatMagicDamageMod(owner) * apRatioMin) * mult;

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            NidaleeKit.Fx(owner, "Nidalee_Base_Q_Tar.troy", target);
            NidaleeKit.TriggerHunt(owner, target);

            if (missileNetworkID != null)
            {
                DestroyMissile(missileNetworkID);
            }
        }
    }

    // Human W — Bushwhack. Places a trap lasting 2 minutes that reveals, triggers Hunt, and deals flat + % current HP magic DoT over 4s.
    public class Bushwhack : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            Vector3 pos = GetCastSpellTargetPos(spell);
            NidaleeKit.FxPos(owner, "Nidalee_Base_W_Cas.troy", pos);

            Minion trap = SpawnMinion("Nidalee_Spear", "Nidalee_Spear", null, pos, owner.Team,
                false, true, false, true, true, true, 0, false, false, null);
            if (trap != null)
            {
                trap.IsImmovable = true;
                AddBuff(owner, trap, new Buffs.Bushwhack(rank), 1, 1, 120f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }
    }

    // Human E — Primal Surge. Heals target ally champion and grants Attack Speed for 7s.
    public class PrimalSurge : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            AttackableUnit healTarget = target ?? owner;
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float baseHeal = data.Effect1Amount[rank] > 0f ? data.Effect1Amount[rank] : (5f + 40f * rank);
            float apRatio = data.Coefficient2 > 0f ? data.Coefficient2 : 0.5f;
            float heal = baseHeal + GetFlatMagicDamageMod(owner) * apRatio;
            float asBonus = data.Effect5Amount[rank] > 0f ? data.Effect5Amount[rank] : (0.1f + 0.1f * rank);

            IncHealth(healTarget, heal, owner);
            NidaleeKit.Fx(owner, "Nidalee_Base_E_Tar.troy", healTarget);
            AddBuff(owner, healTarget, new Buffs.PrimalSurge(asBonus), 1, 1, 7f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // R — Aspect of the Cougar (available at Level 1). Swaps between Human and Cougar forms & ability sets.
    public class AspectOfTheCougar : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            NidaleeKit.Fx(owner, "Nidalee_Base_R_Cas.troy", owner);
            if (NidaleeKit.IsCougar(owner))
            {
                SpellBuffRemove(owner, nameof(Buffs.AspectOfTheCougar), owner, 0);
            }
            else
            {
                AddBuff(owner, owner, new Buffs.AspectOfTheCougar(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
        }
    }

    // Cougar Q — Takedown. Resets AA and empowers next basic attack into Nidalee_CougarTakedownAttack.
    public class Takedown : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void SelfExecute()
        {
            CancelAutoAttack(owner, true);
            AddBuff(owner, owner, new Buffs.Takedown(), 1, 1, 10f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell1 — Nidalee_CougarTakedownAttack. Converts AA to missing-HP scaling magic damage (+33% vs Hunted).
    public class Nidalee_CougarTakedownAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Stats.IsDead)
            {
                return;
            }
            int rRank = Math.Clamp(owner.Spells.R.Level, 1, 4);
            var rData = owner.Spells.R.Data;
            float minBase = rData.Effect3Amount[rRank] > 0f ? rData.Effect3Amount[rRank] : rRank switch
            {
                1 => 4f,
                2 => 20f,
                3 => 50f,
                _ => 90f,
            };
            float baseDamage = minBase + GetTotalAttackDamage(owner) * 0.75f + GetFlatMagicDamageMod(owner) * 0.36f;
            float maxHp = target.Stats.HealthPoints.Total;
            float missingPct = maxHp > 0f ? Math.Clamp(1f - target.Stats.CurrentHealth / maxHp, 0f, 1f) : 0f;
            // +2.5% per 1% missing HP -> up to 250% total damage (1 + 1.5 * missingPct)
            float totalDamage = baseDamage * (1f + 1.5f * missingPct);

            bool hunted = NidaleeKit.IsHuntedBy(target, owner);
            if (hunted)
            {
                totalDamage *= 1.33f;
                NidaleeKit.Fx(owner, "Nidalee_Base_Cougar_Q_Tar_Marked.troy", target);
                SpellBuffRemove(target, nameof(Buffs.NidaleePassiveHunted), owner, 0);
            }
            else
            {
                NidaleeKit.Fx(owner, "Nidalee_Base_Cougar_Q_Tar.troy", target);
            }

            if (target is BaseTurret || target is ObjBuilding)
            {
                ApplyDamage(owner, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, owner);
            }
            else
            {
                ApplyDamage(owner, target, totalDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            }

            SpellBuffRemove(owner, nameof(Buffs.Takedown), owner, 0);
            float cdr = 1f + GetPercentCooldownMod(owner);
            SetSlotSpellCooldownTimeVer2(5f * cdr, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
        }
    }

    // Cougar W — Pounce. Leaps 375 units (or up to 750 onto a Hunted champion) dealing AoE magic damage on landing.
    public class Pounce : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 start = GetUnitPosition(owner);
            Vector3 cursor = GetCastSpellTargetPos(spell);
            Vector3 delta = cursor - start;
            delta.Y = 0;

            // Check for a Hunted enemy champion within 750 range near the cursor.
            AttackableUnit huntedTarget = null;
            float bestDistToCursor = 275f;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, start, 750f, NidaleeKit.EnemyChamps, default, true))
            {
                if (!unit.Stats.IsDead && NidaleeKit.IsHuntedBy(unit, owner))
                {
                    float d = Vector3.Distance(unit.Position3D, cursor);
                    if (d < bestDistToCursor)
                    {
                        bestDistToCursor = d;
                        huntedTarget = unit;
                    }
                }
            }

            Vector3 dest;
            bool enhancedPounce = huntedTarget != null;
            if (enhancedPounce)
            {
                dest = huntedTarget.Position3D;
                NidaleeKit.Fx(owner, "Nidalee_Base_Cougar_W_Marked_Cas.troy", owner);
            }
            else
            {
                Vector3 dir = delta.LengthSquared() > 1f ? Vector3.Normalize(delta) : owner.Direction;
                dest = start + dir * 375f;
                dest.Y = start.Y;
                NidaleeKit.Fx(owner, "Nidalee_Base_Cougar_W_Cas.troy", owner);
            }

            FaceDirection(owner, dest);
            AddBuff(owner, owner, new Buffs.Pounce(enhancedPounce, huntedTarget), 1, 1, 1.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            Move(owner, dest, enhancedPounce ? 1200f : 900f, 16f, 0);
        }
    }

    // Cougar E — Swipe. Conal AoE magic damage; reduces Pounce CD to 1.5s if hitting a Hunted target.
    public class Swipe : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 origin = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 dir = targetPos - origin;
            dir.Y = 0;
            dir = dir.LengthSquared() > 1f ? Vector3.Normalize(dir) : owner.Direction;
            FaceDirection(owner, origin + dir * 300f);

            NidaleeKit.Fx(owner, "Nidalee_Base_Cougar_E_swipe.troy", owner);

            int rRank = Math.Clamp(owner.Spells.R.Level, 1, 4);
            var rData = owner.Spells.R.Data;
            float baseDmg = rData.Effect1Amount[rRank] > 0f ? rData.Effect1Amount[rRank] : (10f + 60f * rRank);
            float damage = baseDmg + GetFlatMagicDamageMod(owner) * 0.45f;

            bool hitHunted = false;
            foreach (AttackableUnit unit in GetUnitsInArea(owner, origin, 350f, NidaleeKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || unit is BaseTurret || unit is ObjBuilding)
                {
                    continue;
                }
                Vector3 toUnit = unit.Position3D - origin;
                toUnit.Y = 0;
                if (toUnit.LengthSquared() > 1f && Vector3.Dot(Vector3.Normalize(toUnit), dir) < 0f)
                {
                    continue;
                }
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                NidaleeKit.Fx(owner, "Nidalee_Base_Cougar_E_Tar.troy", unit);
                if (NidaleeKit.IsHuntedBy(unit, owner))
                {
                    hitHunted = true;
                }
            }

            if (hitHunted)
            {
                NidaleeKit.ReducePounceCooldown(owner, 1.5f);
            }
        }
    }
}

namespace Buffs
{
    public class NidaleePassiveHunt : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NidaleePassiveHunt",
            BuffTextureName = "Nidalee_Passive.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };
    }

    public class Prowl : BuffScript
    {
        float bonusMs = 0.10f;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Nidalee_Base_P_Buf.troy" },
            BuffName = "Prowl",
            BuffTextureName = "Nidalee_Passive.dds",
        };

        public override void OnUpdateActions()
        {
            bonusMs = 0.10f;
            Vector3 myPos = GetUnitPosition(owner);
            Vector3 facing = owner.Direction;
            facing.Y = 0;
            if (facing.LengthSquared() > 0.01f)
            {
                facing = Vector3.Normalize(facing);
                foreach (AttackableUnit unit in GetUnitsInArea(owner, myPos, 5500f, Spells.NidaleeKit.EnemyChamps, default, true))
                {
                    if (unit.Stats.IsDead)
                    {
                        continue;
                    }
                    Vector3 toEnemy = unit.Position3D - myPos;
                    toEnemy.Y = 0;
                    if (toEnemy.LengthSquared() > 1f && Vector3.Dot(facing, Vector3.Normalize(toEnemy)) > 0.35f)
                    {
                        bonusMs = 0.30f;
                        break;
                    }
                }
            }
        }

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, bonusMs);
    }

    public class NidaleePassiveHunted : BuffScript
    {
        Region bubble;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Nidalee_Base_P.troy" },
            BuffName = "NidaleePassiveHunted",
            BuffTextureName = "Nidalee_Passive.dds",
        };

        public override void OnActivate()
        {
            bubble = AddUnitPerceptionBubble(attacker.Team, 400f, owner, 4f, default, attacker, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (bubble != null)
            {
                RemovePerceptionBubble(bubble);
            }
        }
    }

    public class NidaleePassiveHunting : BuffScript
    {
        float bonusMs = 0.10f;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NidaleePassiveHunting",
            BuffTextureName = "Nidalee_Passive.dds",
        };

        public override void OnUpdateActions()
        {
            bonusMs = 0.10f;
            Vector3 myPos = GetUnitPosition(owner);
            Vector3 facing = owner.Direction;
            facing.Y = 0;
            if (facing.LengthSquared() > 0.01f)
            {
                facing = Vector3.Normalize(facing);
                foreach (AttackableUnit unit in GetUnitsInArea(owner, myPos, 5500f, Spells.NidaleeKit.EnemyChamps, default, true))
                {
                    if (!unit.Stats.IsDead && Spells.NidaleeKit.IsHuntedBy(unit, (ObjAIBase)owner))
                    {
                        Vector3 toEnemy = unit.Position3D - myPos;
                        toEnemy.Y = 0;
                        if (toEnemy.LengthSquared() > 1f && Vector3.Dot(facing, Vector3.Normalize(toEnemy)) > 0.35f)
                        {
                            bonusMs = 0.30f;
                            break;
                        }
                    }
                }
            }
        }

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, bonusMs);
    }

    public class Bushwhack : BuffScript
    {
        readonly int rank;
        float spawnTime;
        float lastCheck;
        bool sprung;

        public Bushwhack(int rank = 1)
        {
            this.rank = Math.Clamp(rank, 1, 5);
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Bushwhack",
            BuffTextureName = "Nidalee_W1.dds",
        };

        public override void OnActivate()
        {
            spawnTime = GetTime();
            SetTargetable(owner, false);
            SetGhosted(owner, true);
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
            Spells.NidaleeKit.FxPos(attacker, "Nidalee_Base_W_TC_Green.troy", owner.Position3D);
        }

        public override void OnUpdateActions()
        {
            if (sprung || owner.Stats.IsDead)
            {
                return;
            }
            float now = GetTime();
            if (now - spawnTime < 0.5f || now - lastCheck < 0.2f)
            {
                return;
            }
            lastCheck = now;

            foreach (AttackableUnit enemy in GetUnitsInArea(attacker, owner.Position3D, 150f, Spells.NidaleeKit.Enemies, default, true))
            {
                if (enemy.Stats.IsDead || enemy is BaseTurret || enemy is ObjBuilding)
                {
                    continue;
                }
                sprung = true;
                Spells.NidaleeKit.Fx(attacker, "Nidalee_Base_W_Tar.troy", enemy);
                AddBuff(attacker, enemy, new BushwhackDamage(rank), 1, 1, 4f,
                    BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
                Spells.NidaleeKit.TriggerHunt(attacker, enemy);
                ApplyDamage((ObjAIBase)owner, owner, 9999f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, (ObjAIBase)owner);
                return;
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (!owner.Stats.IsDead)
            {
                ApplyDamage((ObjAIBase)owner, owner, 9999f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, (ObjAIBase)owner);
            }
        }
    }

    public class BushwhackDamage : BuffScript
    {
        readonly int rank;
        float lastTick;
        Region bubble;

        public BushwhackDamage(int rank = 1)
        {
            this.rank = Math.Clamp(rank, 1, 5);
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "BushwhackDamage",
            BuffTextureName = "Nidalee_W1.dds",
        };

        public override void OnActivate()
        {
            lastTick = GetTime();
            bubble = AddUnitPerceptionBubble(attacker.Team, 400f, owner, 4f, default, attacker, false);
            DealTick();
        }

        public override void OnUpdateActions()
        {
            float now = GetTime();
            if (now - lastTick >= 1f)
            {
                lastTick = now;
                DealTick();
            }
        }

        void DealTick()
        {
            if (owner.Stats.IsDead)
            {
                return;
            }
            // Total over 4s: 20/40/60/80/100 flat + (10/12/14/16/18% + 2% per 100 AP) of current HP -> 4 ticks
            float flatTick = 5f * rank;
            float pctTick = (0.02f + 0.005f * rank) + 0.00005f * GetFlatMagicDamageMod(attacker);
            float dmg = flatTick + owner.Stats.CurrentHealth * pctTick;
            ApplyDamage(attacker, owner, dmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST, 1, 0, 0, false, false, attacker);
        }

        public override void OnDeactivate(bool expired)
        {
            if (bubble != null)
            {
                RemovePerceptionBubble(bubble);
            }
        }
    }

    public class PrimalSurge : BuffScript
    {
        readonly float asBonus;

        public PrimalSurge(float asBonus = 0.2f)
        {
            this.asBonus = asBonus;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Nidalee_Base_E_Buf.troy" },
            BuffName = "PrimalSurge",
            BuffTextureName = "Nidalee_E1.dds",
        };

        public override void OnUpdateStats() => IncPercentAttackSpeedMod(owner, asBonus);
    }

    public class AspectOfTheCougar : BuffScript
    {
        int skinId;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AspectOfTheCougar",
            BuffTextureName = "Nidalee_R2.dds",
            NonDispellable = true,
            PersistsThroughDeath = false,
        };

        public override void OnActivate()
        {
            ObjAIBase ai = (ObjAIBase)owner;
            Spells.NidaleeKit.SaveCooldowns(ai, Spells.NidaleeKit.HumanCdEnd);
            skinId = PushCharacterData("Nidalee_Cougar", ai, false);
            SetSpell(ai, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.Takedown));
            SetSpell(ai, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.Pounce));
            SetSpell(ai, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.Swipe));
            Spells.NidaleeKit.RestoreCooldowns(ai, Spells.NidaleeKit.CougarCdEnd);
        }

        public override void OnDeactivate(bool expired)
        {
            ObjAIBase ai = (ObjAIBase)owner;
            SpellBuffRemove(ai, nameof(Takedown), ai, 0);
            Spells.NidaleeKit.SaveCooldowns(ai, Spells.NidaleeKit.CougarCdEnd);
            PopCharacterData(ai, skinId);
            SetSpell(ai, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.JavelinToss));
            SetSpell(ai, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.Bushwhack));
            SetSpell(ai, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.PrimalSurge));
            Spells.NidaleeKit.RestoreCooldowns(ai, Spells.NidaleeKit.HumanCdEnd);
        }
    }

    public class Takedown : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Nidalee_Base_Cougar_Q_Buf.troy" },
            BuffName = "Takedown",
            BuffTextureName = "Nidalee_Q2.dds",
        };

        public override void OnActivate()
        {
            OverrideAutoAttack(0, SpellSlotType.ExtraSlots, owner, 1, true);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, true);
        }
    }

    public class Pounce : BuffScript
    {
        readonly bool enhanced;
        readonly AttackableUnit huntedTarget;
        bool landed;

        public Pounce(bool enhanced = false, AttackableUnit huntedTarget = null)
        {
            this.enhanced = enhanced;
            this.huntedTarget = huntedTarget;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Pounce",
            BuffTextureName = "Nidalee_W2.dds",
        };

        public override void OnMoveEnd()
        {
            Land();
            SpellBuffRemoveCurrent(owner);
        }

        public override void OnDeactivate(bool expired)
        {
            Land();
        }

        void Land()
        {
            if (landed)
            {
                return;
            }
            landed = true;
            ObjAIBase ai = (ObjAIBase)owner;
            int rRank = Math.Clamp(ai.Spells.R.Level, 1, 4);
            var rData = ai.Spells.R.Data;
            float baseDmg = rData.Effect2Amount[rRank] > 0f ? rData.Effect2Amount[rRank] : (50f * rRank);
            float damage = baseDmg + GetFlatMagicDamageMod(ai) * 0.3f;

            Vector3 pos = GetUnitPosition(ai);
            Spells.NidaleeKit.FxPos(ai, "Nidalee_Base_Cougar_W_Tar.troy", pos);
            foreach (AttackableUnit unit in GetUnitsInArea(ai, pos, 210f, Spells.NidaleeKit.Enemies, default, true))
            {
                if (!unit.Stats.IsDead && unit is not BaseTurret && unit is not ObjBuilding)
                {
                    ApplyDamage(ai, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, ai);
                }
            }

            if (enhanced)
            {
                if (huntedTarget != null)
                {
                    SpellBuffRemove(huntedTarget, nameof(NidaleePassiveHunted), ai, 0);
                }
                Spells.NidaleeKit.ReducePounceCooldown(ai, 1.5f);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptNidalee : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [0, 1, 2];    // Q -> W -> E
        public override int[]? BotSkillOrder => [0, 2, 1];      // Max Q -> E -> W
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.NidaleePassiveHunt(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);

            // Patch 4.10+: Nidalee starts with Aspect of the Cougar at level 1.
            if (owner.Spells.R.Level == 0)
            {
                IncSpellLevel(owner, 3, SpellSlotType.SpellSlots);
            }
        }

        public override void OnUpdateActions()
        {
            if (!owner.Stats.IsDead && IsInBrush(owner))
            {
                AddBuff(owner, owner, new Buffs.Prowl(), 1, 1, 2f,
                    BuffAddType.RENEW_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            if (Spells.NidaleeKit.IsCougar(owner))
            {
                Spells.NidaleeKit.ReducePounceCooldown(owner, 1.5f);
            }
        }
    }
}
