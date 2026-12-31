// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Ryze).
// Numbers come from the 4.20 spell data: Overload.ini, runeprison.ini, spellflux.ini,
// desperatepower.ini. EffectNAmount is 1-based (index 0 is Level0).
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    // Q — Overload. Effect1 + AP * Coefficient + max mana * Effect3%.
    public class Overload : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            float damage = RyzeKit.SpellDamage(spell.Data, rank, owner);
            if (RyzeKit.ConsumeFluxMark(owner, target))
            {
                damage *= 1.3f;
            }
            RyzeKit.ConsumeRunesOnOverload(owner);
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, attacker);
            RyzeKit.DesperateSplash(owner, attacker, target, damage, spreadFlux: true);
        }
    }

    // W — Rune Prison. Effect1 is the root. Effect2 is the base damage. Effect3 is mana%.
    public class RunePrison : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float rootDuration = data.Effect1Amount[rank] + (RyzeKit.ConsumeFluxMark(owner, target) ? 0.5f : 0f);
            AddBuff(attacker, target, new Buffs.RunePrison(), 1, 1, rootDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.SNARE, 0, true, false, false);
            float damage = data.Effect2Amount[rank]
                + GetFlatMagicDamageMod(owner) * data.Coefficient
                + GetMaxPAR(owner, PrimaryAbilityResourceType.MANA) * data.Effect3Amount[rank] / 100f;
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, attacker);
            RyzeKit.DesperateSplash(owner, attacker, target, damage);
            RyzeKit.GrantRuneAndResetQ(owner);
        }
    }

    // E — Spell Flux. Bounces between enemies and Ryze: each hit fires SpellFluxMissile at the next unit.
    public class SpellFlux : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            RyzeKit.GrantRuneAndResetQ(owner);
            RyzeKit.FluxHit(owner, target, new HashSet<AttackableUnit>(), 1);
        }
    }

    public class SpellFluxMissile : SpellScript
    {
        internal sealed class FluxState
        {
            public readonly HashSet<AttackableUnit> Visited;
            public readonly int Hits;
            /// <summary>Stands in for Ryze: a missile at its own caster is never shown.</summary>
            public Minion? RyzeMark;

            public FluxState(HashSet<AttackableUnit> visited, int hits, Minion? ryzeMark)
            {
                Visited = visited;
                Hits = hits;
                RyzeMark = ryzeMark;
            }
        }

        private readonly Queue<FluxState> _pending = new();
        private readonly Dictionary<uint, FluxState> _inFlight = new();

        internal void Enqueue(FluxState state) => _pending.Enqueue(state);

        private FluxState? ClaimState(SpellMissile? missile)
        {
            if (missile != null && _inFlight.TryGetValue(missile.NetId, out var existing))
            {
                return existing;
            }
            if (_pending.Count == 0)
            {
                return null;
            }
            var state = _pending.Dequeue();
            if (missile != null)
            {
                _inFlight[missile.NetId] = state;
            }
            return state;
        }

        private static void KillMark(FluxState state)
        {
            if (state.RyzeMark is { } mark)
            {
                state.RyzeMark = null;
                if (!IsDead(mark))
                {
                    mark.Die(CreateDeathData(false, 0, mark, mark, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 0));
                }
            }
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // The flags of the data only allow Ryze himself.
            OverrideFlags = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectFriends | SpellDataFlags.AffectNeutral
                | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectUntargetable,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void OnMissileUpdate(SpellMissile missile)
        {
            var state = ClaimState(missile);
            if (state?.RyzeMark is { } mark && !IsDead(mark) && !IsDead(owner))
            {
                mark.SetPosition(owner.Position, false);
            }
        }

        public override void OnMissileEnd(SpellMissile missile)
        {
            if (_inFlight.Remove(missile.NetId, out var state))
            {
                KillMark(state);
            }
        }

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            var state = ClaimState(missileNetworkID);
            if (missileNetworkID != null)
            {
                _inFlight.Remove(missileNetworkID.NetId);
            }
            if (state == null)
            {
                RyzeKit.FluxHit(owner, target, new HashSet<AttackableUnit>(), 2);
                return;
            }
            bool isRyze = state.RyzeMark is { } mark && target == mark;
            KillMark(state);
            if (isRyze)
            {
                target = owner;
            }
            RyzeKit.FluxHit(owner, target, state.Visited, state.Hits + 1);
        }
    }

    // R — Desperate Power. A short self buff: spell vamp (Effect2) and flat move speed (Effect4).
    public class DesperatePower : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            return System.Numerics.Vector2.Distance(owner.Position, c.Position) <= 700f;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float vamp = data.Effect2Amount[rank] / 100f;
            float moveSpeed = data.Effect4Amount[rank];
            AddBuff(owner, owner, new Buffs.DesperatePower(vamp, moveSpeed), 1, 1, data.Effect3Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell1 — Desperate Power attack slot (overrides CBProject fallback).
    public class RyzeDesperatePowerAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            float baseDamage = GetBaseAttackDamage(owner);
            float apRatio = rank == 1 ? 0.3f : (rank == 2 ? 0.4f : 0.5f);
            ApplyDamage(attacker, target, baseDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, apRatio, 0, false, false, attacker);
        }
    }

    internal static class RyzeKit
    {
        public static float SpellDamage(SpellData data, int rank, ObjAIBase ryze)
        {
            return data.Effect1Amount[rank]
                + GetFlatMagicDamageMod(ryze) * data.Coefficient
                + GetMaxPAR(ryze, PrimaryAbilityResourceType.MANA) * data.Effect3Amount[rank] / 100f;
        }

        private const int BaseFluxHits = 5;
        private const int EmpoweredFluxHits = 7;

        public static void GrantRuneAndResetQ(ObjAIBase ryze)
        {
            AddBuff(ryze, ryze, new Buffs.RyzeRuneCharge(), 2, 1, 4f,
                BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            if (GetSlotSpellCooldownTime(ryze, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) > 0f)
            {
                SetSlotSpellCooldownTimeVer2(0f, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ryze, false);
            }
        }

        public static void ConsumeRunesOnOverload(ObjAIBase ryze)
        {
            int stacks = GetBuffCountFromCaster(ryze, ryze, nameof(Buffs.RyzeRuneCharge));
            if (stacks <= 0)
            {
                return;
            }
            SpellBuffRemoveStacks(ryze, ryze, nameof(Buffs.RyzeRuneCharge), 0);
            if (stacks >= 2)
            {
                AddBuff(ryze, ryze, new Buffs.RyzeRuneHaste(), 1, 1, 2f,
                    BuffAddType.RENEW_EXISTING, BuffType.HASTE, 0, true, false, false);
            }
        }

        public static bool ConsumeFluxMark(ObjAIBase ryze, AttackableUnit target)
        {
            if (GetBuffCountFromCaster(target, ryze, nameof(Buffs.RyzeFluxMark)) <= 0)
            {
                return false;
            }
            SpellBuffRemove(target, nameof(Buffs.RyzeFluxMark), ryze);
            return true;
        }

        private static void ApplyFluxDebuffs(ObjAIBase ryze, AttackableUnit target, int eRank)
        {
            var data = ryze.Spells.E.Data;
            AddBuff(ryze, target, new Buffs.SpellFlux(-data.Effect2Amount[eRank]), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.SHRED, 0, true, false, false);
            AddBuff(ryze, target, new Buffs.RyzeFluxMark(), 1, 1, 5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }

        /// <summary>One hit of Spell Flux, then the bounce to the next unit: a new enemy, else Ryze, else an enemy again.</summary>
        public static void FluxHit(ObjAIBase ryze, AttackableUnit target, HashSet<AttackableUnit> visited, int hits)
        {
            if (target != ryze)
            {
                int rank = System.Math.Clamp(GetSlotSpellLevel(ryze, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
                var data = ryze.Spells.E.Data;
                BreakSpellShields(target);
                ApplyFluxDebuffs(ryze, target, rank);
                float damage = SpellDamage(data, rank, ryze);
                ApplyDamage(ryze, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, ryze);
                SpellEffectCreate(out _, out _, "SpellFlux_tar2.troy", default, ryze.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, ryze,
                    false, target, default, default, target, default, default, true, false, false, false, false);
                DesperateSplash(ryze, ryze, target, damage);
            }
            visited.Add(target);
            int maxHits = GetBuffCountFromCaster(ryze, ryze, nameof(Buffs.DesperatePower)) > 0
                ? EmpoweredFluxHits
                : BaseFluxHits;
            if (hits >= maxHits)
            {
                return;
            }
            const SpellDataFlags enemies = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
            float radius = ryze.Spells.E.Data.BounceRadius;
            var near = GetClosestUnitsInArea(ryze, target.Position3D, radius, enemies, int.MaxValue, default, true).Where(u => u != target && !IsDead(u)).ToList();
            AttackableUnit? next = near.FirstOrDefault(u => !visited.Contains(u));
            if (next == null && target != ryze && !IsDead(ryze) && Vector2.Distance(ryze.Position, target.Position) <= radius)
            {
                next = ryze;
            }
            next ??= near.FirstOrDefault();
            if (next == null || IsDead(next))
            {
                return;
            }
            var bounce = ryze.Spells[(int)SpellSlotType.ExtraSlots + 1];
            if (bounce.Script is SpellFluxMissile script)
            {
                Minion? ryzeMark = null;
                if (next == ryze)
                {
                    ryzeMark = ApiFunctionManager.AddMinion(ryze, "TestCubeRender10Vision", "k", ryze.Position, ryze.Team,
                        ignoreCollision: true, targetable: false);
                    SetNoRender(ryzeMark, true);
                    next = ryzeMark;
                }
                script.Enqueue(new SpellFluxMissile.FluxState(visited, hits, ryzeMark));
                SpellCast(ryze, next, next.Position3D, next.Position3D, 1, SpellSlotType.ExtraSlots, 1, true, true, false, false, false, true, target.Position3D);
            }
        }

        public static void DesperateSplash(ObjAIBase ryze, ObjAIBase caster, AttackableUnit primary, float damage, bool spreadFlux = false)
        {
            if (GetBuffCountFromCaster(ryze, ryze, nameof(Buffs.DesperatePower)) <= 0)
            {
                return;
            }
            SpellEffectCreate(out _, out _, "DesperatePower_aoe.troy", default, ryze.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, ryze,
                false, primary, default, default, primary, default, default, true, false, false, false, false);
            int eRank = GetSlotSpellLevel(ryze, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            var flags = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;
            foreach (var unit in GetUnitsInArea(ryze, primary.Position3D, 300f, flags, default, true))
            {
                if (unit == primary || unit == ryze)
                {
                    continue;
                }
                if (spreadFlux && eRank > 0)
                {
                    ApplyFluxDebuffs(ryze, unit, System.Math.Clamp(eRank, 1, 5));
                }
                ApplyDamage(caster, unit, damage * 0.5f, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, caster);
            }
        }

        public static void EnsureOverload(ObjAIBase ryze)
        {
            if (GetSlotSpellLevel(ryze, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots) <= 0)
            {
                return;
            }
            if (GetBuffCountFromCaster(ryze, ryze, nameof(Buffs.Overload)) > 0)
            {
                return;
            }
            AddBuff(ryze, ryze, new Buffs.Overload(), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class Overload : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            if (owner is not ObjAIBase ryze)
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(ryze, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            float cdr = -ryze.Spells.Q.Data.Effect2Amount[rank] / 100f;
            IncPercentCooldownMod(owner, cdr);
        }
    }

    public class RunePrison : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "RunePrison_tar.troy" },
            BuffName = "Rune Prison",
            BuffTextureName = "Ryze_PowerOverwhelming.dds",
            PopupMessage = new[] { "game_floatingtext_Snared" },
        };

        public override void OnActivate()
        {
            SetCanMove(owner, false);
            SetRooted(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetCanMove(owner, false);
            SetRooted(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanMove(owner, true);
            SetRooted(owner, false);
        }
    }

    public class SpellFlux : BuffScript
    {
        private readonly float resistanceMod;

        public SpellFlux(float resistanceMod = 0)
        {
            this.resistanceMod = resistanceMod;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SpellFlux",
            BuffTextureName = "Ryze_LightningFlux.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatSpellBlockMod(owner, resistanceMod);
        }
    }

    public class RyzeFluxMark : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "SpellFlux_tar2.troy" },
            BuffName = "RyzeFluxMark",
            BuffTextureName = "Ryze_LightningFlux.dds",
        };
    }

    public class RyzeRuneCharge : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RyzeRuneCharge",
            BuffTextureName = "Ryze_SpellStrike.dds",
        };
    }

    public class RyzeRuneHaste : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "RyzeRuneHaste",
            BuffTextureName = "Ryze_Overload.dds",
        };

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, 0.25f);
        }
    }

    public class DesperatePower : BuffScript
    {
        private readonly float vamp;
        private readonly float moveSpeed;

        public DesperatePower(float vamp = 0, float moveSpeed = 0)
        {
            this.vamp = vamp;
            this.moveSpeed = moveSpeed;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            // Lightning on both hands; without a bone it hides at his feet.
            AutoBuffActivateEffect = new[] { "ManaLeach_tar2.troy", "ManaLeach_tar2.troy" },
            AutoBuffActivateAttachBoneName = new[] { "R_BUFFBONE_GLB_HAND_LOC", "L_BUFFBONE_GLB_HAND_LOC" },
            BuffName = "DesperatePower",
            BuffTextureName = "Ryze_DesperatePower.dds",
            NonDispellable = true,
        };

        public override void OnUpdateStats()
        {
            IncPercentSpellVampMod(owner, vamp);
            IncFlatMovementSpeedMod(owner, moveSpeed);
        }
    }

    public class ArcaneMastery : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Arcane Mastery",
            BuffTextureName = "Ryze_SpellStrike.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private float lastTimeExecuted;

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(1, ref lastTimeExecuted, true) || owner is not ObjAIBase ryze)
            {
                return;
            }
            float maxMana = GetMaxPAR(ryze, PrimaryAbilityResourceType.MANA);
            int qRank = System.Math.Clamp(GetSlotSpellLevel(ryze, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            int wRank = System.Math.Clamp(GetSlotSpellLevel(ryze, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            int eRank = System.Math.Clamp(GetSlotSpellLevel(ryze, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            SetSpellToolTipVar(maxMana * ryze.Spells.Q.Data.Effect3Amount[qRank] / 100f, 1, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ryze);
            SetSpellToolTipVar(maxMana * ryze.Spells.W.Data.Effect3Amount[wRank] / 100f, 1, 1, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ryze);
            SetSpellToolTipVar(maxMana * ryze.Spells.E.Data.Effect3Amount[eRank] / 100f, 1, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ryze);
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (!spellVars.TriggersSpellCasts || spell.Slot < 0 || spell.Slot > 3)
            {
                return;
            }
            if (owner is not ObjAIBase ryze)
            {
                return;
            }
            for (int slot = 0; slot < 4; slot++)
            {
                if (slot == spell.Slot)
                {
                    continue;
                }
                float cooldown = GetSlotSpellCooldownTime(ryze, slot, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (cooldown > 0f)
                {
                    SetSlotSpellCooldownTimeVer2(System.Math.Max(0f, cooldown - 1f), slot, SpellSlotType.SpellSlots,
                        SpellbookType.SPELLBOOK_CHAMPION, ryze, false);
                }
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptRyze : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [3, 0, 1, 2];
        public override int[]? BotSkillOrder => [0, 1, 2];
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.36f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.ArcaneMastery(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            Spells.RyzeKit.EnsureOverload(owner);
        }

        public override void OnLevelUpSpell(int slot)
        {
            if (slot == 0)
            {
                Spells.RyzeKit.EnsureOverload(owner);
            }
        }
    }
}
