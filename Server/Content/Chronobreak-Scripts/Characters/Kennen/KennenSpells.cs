#nullable enable
// Patch 4.20 Gold Standard implementation for Kennen.
// Numbers come from 4.20 spell data (KennenShurikenHurlMissile1, KennenBringTheLight,
// KennenLightningRush, KennenShurikenStorm) and fontconfig_en_US.txt.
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
    internal static class KennenKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        public const SpellDataFlags EnemyChampions =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

        public const float MarkDuration = 6.25f;
        public const float StunDuration = 1.0f;
        public const float DiminishedStunDuration = 0.5f;
        public const float DiminishWindow = 7.0f;
        public const float PassiveEnergyRestore = 25f;

        public static bool IsBuilding(AttackableUnit target) =>
            target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding;
    }

    // Passive slot — Mark of the Storm logic lives in Buffs.KennenMarkOfStorm and CharScriptKennen.
    public class KennenMarkOfStorm : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // Q — Thundering Shuriken.
    // 75/115/155/195/235 (+0.75 AP) magic damage + Mark of the Storm to first enemy hit.
    public class KennenShurikenHurlMissile1 : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Stops: Chronobreak.GameServer.Scripting.CSharp.BotStops.Units);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || KennenKit.IsBuilding(target))
            {
                return;
            }

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);
            ApplyMark(target);

            SpellEffectCreate(out _, out _, "Kennen_ts_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            DestroyMissile(missileNetworkID);
        }

        private void ApplyMark(AttackableUnit target)
        {
            int stacks = GetBuffCountFromCaster(target, owner, nameof(Buffs.KennenMarkOfStorm));
            if (stacks >= 2)
            {
                SpellBuffRemoveStacks(target, owner, nameof(Buffs.KennenMarkOfStorm), 0);
                bool diminished = GetBuffCountFromCaster(target, owner, nameof(Buffs.KennenMarkOfStormDiminish)) > 0;
                float stunDur = diminished ? KennenKit.DiminishedStunDuration : KennenKit.StunDuration;
                ApplyStun(owner, target, stunDur);
                AddBuff(owner, target, new Buffs.KennenMarkOfStormDiminish(), 1, 1, KennenKit.DiminishWindow,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                IncPAR(owner, KennenKit.PassiveEnergyRestore, PrimaryAbilityResourceType.Energy);
                SpellEffectCreate(out _, out _, "kennen_mos_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
            }
            else
            {
                AddBuff(owner, target, new Buffs.KennenMarkOfStorm(), 3, 1, KennenKit.MarkDuration,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }
    }

    // ExtraSpell1 — KennenShurikenHurl1 (fallback/extra missile slot for Q).
    public class KennenShurikenHurl1 : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target.Stats.IsDead || KennenKit.IsBuilding(target))
            {
                return;
            }

            int rank = Math.Clamp(owner.Spells.Q.Level, 1, 5);
            var data = owner.Spells.Q.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, owner);

            int stacks = GetBuffCountFromCaster(target, owner, nameof(Buffs.KennenMarkOfStorm));
            if (stacks >= 2)
            {
                SpellBuffRemoveStacks(target, owner, nameof(Buffs.KennenMarkOfStorm), 0);
                bool diminished = GetBuffCountFromCaster(target, owner, nameof(Buffs.KennenMarkOfStormDiminish)) > 0;
                ApplyStun(owner, target, diminished ? KennenKit.DiminishedStunDuration : KennenKit.StunDuration);
                AddBuff(owner, target, new Buffs.KennenMarkOfStormDiminish(), 1, 1, KennenKit.DiminishWindow,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                IncPAR(owner, KennenKit.PassiveEnergyRestore, PrimaryAbilityResourceType.Energy);
                SpellEffectCreate(out _, out _, "kennen_mos_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
            }
            else
            {
                AddBuff(owner, target, new Buffs.KennenMarkOfStorm(), 3, 1, KennenKit.MarkDuration,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }

            SpellEffectCreate(out _, out _, "Kennen_ts_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            DestroyMissile(missileNetworkID);
        }
    }

    // W — Electrical Surge.
    // Passive (in CharScriptKennen): every 5th AA deals 40/50/60/70/80% AD bonus magic damage + Mark of the Storm.
    // Active: zaps all marked enemies in 900 range for 65/95/125/155/185 (+0.55 AP) magic damage + Mark of the Storm.
    public class KennenBringTheLight : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast()
        {
            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 900f, KennenKit.Enemies, default, true))
            {
                if (!unit.Stats.IsDead && GetBuffCountFromCaster(unit, owner, nameof(Buffs.KennenMarkOfStorm)) > 0)
                {
                    return true;
                }
            }
            return false;
        }

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;

            foreach (AttackableUnit unit in GetUnitsInArea(owner, owner.Position3D, 900f, KennenKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || KennenKit.IsBuilding(unit))
                {
                    continue;
                }
                if (GetBuffCountFromCaster(unit, owner, nameof(Buffs.KennenMarkOfStorm)) <= 0)
                {
                    continue;
                }

                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);

                SpellEffectCreate(out _, out _, "kennen_btl_beam.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, "head", default, unit, "root", default, true, false, false, false, false);
                SpellEffectCreate(out _, out _, "kennen_btl_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);

                int stacks = GetBuffCountFromCaster(unit, owner, nameof(Buffs.KennenMarkOfStorm));
                if (stacks >= 2)
                {
                    SpellBuffRemoveStacks(unit, owner, nameof(Buffs.KennenMarkOfStorm), 0);
                    bool diminished = GetBuffCountFromCaster(unit, owner, nameof(Buffs.KennenMarkOfStormDiminish)) > 0;
                    ApplyStun(owner, unit, diminished ? KennenKit.DiminishedStunDuration : KennenKit.StunDuration);
                    AddBuff(owner, unit, new Buffs.KennenMarkOfStormDiminish(), 1, 1, KennenKit.DiminishWindow,
                        BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                    IncPAR(owner, KennenKit.PassiveEnergyRestore, PrimaryAbilityResourceType.Energy);
                    SpellEffectCreate(out _, out _, "kennen_mos_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, owner, false, unit, default, default, unit, default, default, true, false, false, false, false);
                }
                else
                {
                    AddBuff(owner, unit, new Buffs.KennenMarkOfStorm(), 3, 1, KennenKit.MarkDuration,
                        BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                }
            }
        }
    }

    // ExtraSpell2 — KennenMegaProc (empowered 5th basic attack).
    public class KennenMegaProc : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            float baseAd = GetTotalAttackDamage(owner);
            ApplyDamage(owner, target, baseAd, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 0, false, false, owner);
        }
    }

    // E — Lightning Rush.
    // 2s ghosted +335 MS (+100% base MS), passes through enemies for 85/125/165/205/245 (+0.6 AP) magic dmg (half to minions) + Mark of the Storm.
    // Restores 40 Energy on first enemy hit. Grants 10/20/30/40/50 Armor & MR for 4s. Recastable to cancel early.
    public class KennenLightningRush : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.KennenLightningRush)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.KennenLightningRush), owner, 0);
                return;
            }

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float resist = data.Effect2Amount[rank];

            SpellEffectCreate(out _, out _, "kennen_lr_cas.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            AddBuff(owner, owner, new Buffs.KennenLightningRushBuff(resist), 1, 1, 4.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);

            AddBuff(owner, owner, new Buffs.KennenLightningRush(rank, damage), 1, 1, 2.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
        }
    }

    // R — Slicing Maelstrom.
    // 3/4/5s storm striking random nearby enemy champions every 0.5/0.4/0.33s (up to 6/10/15 bolts, max 3 hits per target)
    // for 80/145/210 (+0.4 AP) magic damage + Mark of the Storm.
    public class KennenShurikenStorm : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float interval = data.Effect2Amount[rank] > 0f ? data.Effect2Amount[rank] : (rank == 1 ? 0.5f : rank == 2 ? 0.4f : 0.33f);
            int maxBolts = (int)(data.Effect3Amount[rank] > 0f ? data.Effect3Amount[rank] : (rank == 1 ? 6 : rank == 2 ? 10 : 15));
            float duration = rank + 2f; // 3s / 4s / 5s

            AddBuff(owner, owner, new Buffs.KennenShurikenStorm(damage, interval, maxBolts), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class KennenMarkOfStorm : BuffScript
    {
        private EffectEmitter? fx1;
        private EffectEmitter? fx2;
        private int lastStacks;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KennenMarkOfStorm",
            BuffTextureName = "Kennen_MarkOfStorm.dds",
        };

        public override void OnActivate()
        {
            UpdateParticles();
        }

        public override void OnUpdateActions()
        {
            UpdateParticles();
        }

        public override void OnDeactivate(bool expired)
        {
            if (fx1 != null) SpellEffectRemove(fx1);
            if (fx2 != null) SpellEffectRemove(fx2);
        }

        private void UpdateParticles()
        {
            int stacks = GetBuffCountFromCaster(owner, attacker, nameof(KennenMarkOfStorm));
            if (stacks == lastStacks)
            {
                return;
            }
            lastStacks = stacks;
            if (fx1 != null) { SpellEffectRemove(fx1); fx1 = null; }
            if (fx2 != null) { SpellEffectRemove(fx2); fx2 = null; }

            if (stacks == 1)
            {
                SpellEffectCreate(out fx1, out _, "kennen_mos1.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            }
            else if (stacks >= 2)
            {
                SpellEffectCreate(out fx2, out _, "kennen_mos2.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            }
        }
    }

    public class KennenMarkOfStormDiminish : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KennenMarkOfStormDiminish",
            BuffTextureName = "Kennen_MarkOfStorm.dds",
        };
    }

    public class KennenDoubleStrikeCounter : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KennenDoubleStrikeCounter",
            BuffTextureName = "Kennen_ElectricalSurge.dds",
            NonDispellable = true,
        };
    }

    public class KennenDoubleStrikeProc : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "kennen_ds_proc.troy" },
            BuffName = "KennenDoubleStrikeProc",
            BuffTextureName = "Kennen_ElectricalSurge.dds",
            NonDispellable = true,
        };
    }

    public class KennenLightningRushBuff : BuffScript
    {
        private readonly float bonusResist;

        public KennenLightningRushBuff(float bonusResist = 10f)
        {
            this.bonusResist = bonusResist;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KennenLightningRushBuff",
            BuffTextureName = "Kennen_LightningRush.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, bonusResist);
            IncFlatSpellBlockMod(owner, bonusResist);
        }
    }

    public class KennenLightningRush : BuffScript
    {
        private readonly int rank;
        private readonly float damage;
        private readonly HashSet<uint> hitTargets = new();
        private bool refundedEnergy;
        private float lastTickTime;
        private EffectEmitter? rushFx;

        public KennenLightningRush(int rank = 1, float damage = 85f)
        {
            this.rank = rank;
            this.damage = damage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KennenLightningRush",
            BuffTextureName = "Kennen_LightningRush.dds",
        };

        public override void OnActivate()
        {
            SetGhosted(owner, true);
            SetCanAttack(owner, false);

            SpellEffectCreate(out rushFx, out _, "kennen_lr_buf.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);

            if (owner is ObjAIBase ai)
            {
                float energyCost = ai.Spells.E.Data.ManaCost[Math.Clamp(rank, 1, 5)];
                SetPARCostInc(ai, 2, SpellSlotType.SpellSlots, -energyCost, PrimaryAbilityResourceType.Energy);
                SetSlotSpellCooldownTimeVer2(0.5f, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ai, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            SetGhosted(owner, false);
            SetCanAttack(owner, true);

            if (rushFx != null)
            {
                SpellEffectRemove(rushFx);
            }

            SpellEffectCreate(out _, out _, "kennen_lr_off.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            if (owner is ObjAIBase ai)
            {
                SetPARCostInc(ai, 2, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.Energy);
                int eRank = Math.Clamp(ai.Spells.E.Level, 1, 5);
                float baseCd = ai.Spells.E.Data.Cooldown[eRank];
                float cd = baseCd * (1f + GetPercentCooldownMod(ai));
                SetSlotSpellCooldownTimeVer2(Math.Max(0.5f, cd), 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, ai, false);
            }
        }

        public override void OnUpdateStats()
        {
            SetGhosted(owner, true);
            SetCanAttack(owner, false);
            IncFlatMovementSpeedMod(owner, 335f);
        }

        public override void OnUpdateActions()
        {
            if (!ExecutePeriodically(0.1f, ref lastTickTime, true))
            {
                return;
            }
            if (owner is not ObjAIBase kennen || kennen.Stats.IsDead)
            {
                return;
            }

            foreach (AttackableUnit unit in GetUnitsInArea(kennen, kennen.Position3D, 160f, Spells.KennenKit.Enemies, default, true))
            {
                if (unit.Stats.IsDead || Spells.KennenKit.IsBuilding(unit) || !hitTargets.Add(unit.NetId))
                {
                    continue;
                }

                if (!refundedEnergy)
                {
                    refundedEnergy = true;
                    IncPAR(kennen, 40f, PrimaryAbilityResourceType.Energy);
                }

                float dealt = unit is Champion ? damage : damage * 0.5f;
                BreakSpellShields(unit);
                ApplyDamage(kennen, unit, dealt, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, kennen);

                SpellEffectCreate(out _, out _, "Kennen_lr_tar.troy", default, GetTeamID_CS(kennen), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, kennen, false, unit, default, default, unit, default, default, true, false, false, false, false);

                int stacks = GetBuffCountFromCaster(unit, kennen, nameof(KennenMarkOfStorm));
                if (stacks >= 2)
                {
                    SpellBuffRemoveStacks(unit, kennen, nameof(KennenMarkOfStorm), 0);
                    bool diminished = GetBuffCountFromCaster(unit, kennen, nameof(KennenMarkOfStormDiminish)) > 0;
                    ApplyStun(kennen, unit, diminished ? Spells.KennenKit.DiminishedStunDuration : Spells.KennenKit.StunDuration);
                    AddBuff(kennen, unit, new KennenMarkOfStormDiminish(), 1, 1, Spells.KennenKit.DiminishWindow,
                        BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                    IncPAR(kennen, Spells.KennenKit.PassiveEnergyRestore, PrimaryAbilityResourceType.Energy);
                    SpellEffectCreate(out _, out _, "kennen_mos_tar.troy", default, GetTeamID_CS(kennen), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, kennen, false, unit, default, default, unit, default, default, true, false, false, false, false);
                }
                else
                {
                    AddBuff(kennen, unit, new KennenMarkOfStorm(), 3, 1, Spells.KennenKit.MarkDuration,
                        BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                }
            }
        }
    }

    public class KennenShurikenStorm : BuffScript
    {
        private readonly float boltDamage;
        private readonly float interval;
        private readonly int maxBolts;
        private readonly Dictionary<uint, int> hitCounts = new();
        private readonly Random rng = new();
        private int boltsFired;
        private float lastTickTime;
        private EffectEmitter? aoeFx;

        public KennenShurikenStorm(float boltDamage = 80f, float interval = 0.5f, int maxBolts = 6)
        {
            this.boltDamage = boltDamage;
            this.interval = interval;
            this.maxBolts = maxBolts;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "KennenShurikenStorm",
            BuffTextureName = "Kennen_SlicingMaelstrom.dds",
        };

        public override void OnActivate()
        {
            SpellEffectCreate(out aoeFx, out _, "kennen_ss_aoe.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (aoeFx != null)
            {
                SpellEffectRemove(aoeFx);
            }
        }

        public override void OnUpdateActions()
        {
            if (boltsFired >= maxBolts || !ExecutePeriodically(interval, ref lastTickTime, true))
            {
                return;
            }
            if (owner is not ObjAIBase kennen || kennen.Stats.IsDead)
            {
                return;
            }

            var candidates = new List<AttackableUnit>();
            foreach (AttackableUnit unit in GetUnitsInArea(kennen, kennen.Position3D, 550f, Spells.KennenKit.EnemyChampions, default, true))
            {
                if (unit.Stats.IsDead)
                {
                    continue;
                }
                hitCounts.TryGetValue(unit.NetId, out int count);
                if (count < 3)
                {
                    candidates.Add(unit);
                }
            }

            if (candidates.Count == 0)
            {
                return;
            }

            AttackableUnit chosen = candidates[rng.Next(candidates.Count)];
            boltsFired++;
            hitCounts.TryGetValue(chosen.NetId, out int prev);
            hitCounts[chosen.NetId] = prev + 1;

            BreakSpellShields(chosen);
            ApplyDamage(kennen, chosen, boltDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, kennen);

            SpellEffectCreate(out _, out _, "kennen_ss_tar.troy", default, GetTeamID_CS(kennen), 10, 0,
                TeamId.TEAM_UNKNOWN, default, kennen, false, chosen, default, default, chosen, default, default, true, false, false, false, false);

            int stacks = GetBuffCountFromCaster(chosen, kennen, nameof(KennenMarkOfStorm));
            if (stacks >= 2)
            {
                SpellBuffRemoveStacks(chosen, kennen, nameof(KennenMarkOfStorm), 0);
                bool diminished = GetBuffCountFromCaster(chosen, kennen, nameof(KennenMarkOfStormDiminish)) > 0;
                ApplyStun(kennen, chosen, diminished ? Spells.KennenKit.DiminishedStunDuration : Spells.KennenKit.StunDuration);
                AddBuff(kennen, chosen, new KennenMarkOfStormDiminish(), 1, 1, Spells.KennenKit.DiminishWindow,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                IncPAR(kennen, Spells.KennenKit.PassiveEnergyRestore, PrimaryAbilityResourceType.Energy);
                SpellEffectCreate(out _, out _, "kennen_mos_tar.troy", default, GetTeamID_CS(kennen), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, kennen, false, chosen, default, default, chosen, default, default, true, false, false, false, false);
            }
            else
            {
                AddBuff(kennen, chosen, new KennenMarkOfStorm(), 3, 1, Spells.KennenKit.MarkDuration,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptKennen : CharScript
    {
        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            int wRank = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (wRank <= 0 || hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss)
            {
                return;
            }

            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.KennenDoubleStrikeProc)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.KennenDoubleStrikeProc), owner, 0);
                if (!Spells.KennenKit.IsBuilding(target))
                {
                    int rank = Math.Clamp(wRank, 1, 5);
                    float adPct = owner.Spells.W.Data.Effect2Amount[rank] / 100f;
                    float bonusDmg = GetTotalAttackDamage(owner) * adPct;
                    ApplyDamage(owner, target, bonusDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, owner);

                    SpellEffectCreate(out _, out _, "kennen_ds_proc.troy", default, GetTeamID_CS(owner), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

                    int stacks = GetBuffCountFromCaster(target, owner, nameof(Buffs.KennenMarkOfStorm));
                    if (stacks >= 2)
                    {
                        SpellBuffRemoveStacks(target, owner, nameof(Buffs.KennenMarkOfStorm), 0);
                        bool diminished = GetBuffCountFromCaster(target, owner, nameof(Buffs.KennenMarkOfStormDiminish)) > 0;
                        ApplyStun(owner, target, diminished ? Spells.KennenKit.DiminishedStunDuration : Spells.KennenKit.StunDuration);
                        AddBuff(owner, target, new Buffs.KennenMarkOfStormDiminish(), 1, 1, Spells.KennenKit.DiminishWindow,
                            BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
                        IncPAR(owner, Spells.KennenKit.PassiveEnergyRestore, PrimaryAbilityResourceType.Energy);
                        SpellEffectCreate(out _, out _, "kennen_mos_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                            TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
                    }
                    else
                    {
                        AddBuff(owner, target, new Buffs.KennenMarkOfStorm(), 3, 1, Spells.KennenKit.MarkDuration,
                            BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_DEHANCER, 0, true, false, false);
                    }
                }
                return;
            }

            int counter = GetBuffCountFromCaster(owner, owner, nameof(Buffs.KennenDoubleStrikeCounter));
            if (counter >= 3)
            {
                SpellBuffRemoveStacks(owner, owner, nameof(Buffs.KennenDoubleStrikeCounter), 0);
                AddBuff(owner, owner, new Buffs.KennenDoubleStrikeProc(), 1, 1, 25000f,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            }
            else
            {
                AddBuff(owner, owner, new Buffs.KennenDoubleStrikeCounter(), 4, 1, 25000f,
                    BuffAddType.STACKS_AND_RENEWS, BuffType.AURA, 0, true, false, false);
            }
        }
    }
}
