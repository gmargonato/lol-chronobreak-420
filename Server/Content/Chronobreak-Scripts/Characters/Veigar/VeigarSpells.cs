#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Chronobreak.GameServer.GameObjects.SpellNS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Patch 4.20 Veigar — Equilibrium, Baleful Strike, Dark Matter, Event Horizon (instant 3s cage), Primordial Burst.

    // Q — Baleful Strike
    public class VeigarBalefulStrike : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            return (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (35f + 45f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.6f);
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float damage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (35f + 45f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.6f);

            bool wasAlive = !IsDead(target);

            SpellEffectCreate(out _, out _, "Veigar_Base_Q_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default,
                true, false, false, false, false);

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);

            if (wasAlive && IsDead(target))
            {
                // +1 AP on unit kill; doubled (+2 AP) against Champions, large minions, and large monsters
                int gain = 1;
                if (target is Champion)
                {
                    gain = 2;
                }
                else if (target is Minion m && (m.Model.Contains("Siege", StringComparison.OrdinalIgnoreCase)
                    || m.Model.Contains("Super", StringComparison.OrdinalIgnoreCase)
                    || m.Team == TeamId.TEAM_NEUTRAL && GetMaxHealth(m) >= 900f))
                {
                    gain = 2;
                }
                Buffs.VeigarBalefulStrikePassive.GrantBonusAp(owner, gain);
                SpellEffectCreate(out _, out _, "Veigar_Base_Q_powerup.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                    true, false, false, false, false);
            }
        }
    }

    // W — Dark Matter
    public class VeigarDarkMatter : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            return (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (70f + 50f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 1.0f);
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 1.2f);

        private const float FallDelay = 1.2f;
        private const float Radius = 225f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 targetPos = GetSpellTargetPos(spell);
            TeamId team = GetTeamID_CS(owner);

            float ap = GetFlatMagicDamageMod(owner);
            float damage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (70f + 50f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 1.0f);

            Minion marker = SpawnMinion("DarkMatter", "TestCubeRender", "idle.lua", targetPos, team, true, true, false, true, true, true, 0, false, true);
            SetNoRender(marker, true);
            SetForceRenderParticles(marker, true);
            SetGhosted(marker, true);
            SetTargetable(marker, false);
            SetInvulnerable(marker, true);

            AddBuff(owner, marker, new Buffs.VeigarDarkMatterDelay(Radius, damage),
                1, 1, FallDelay, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // E — Event Horizon (Patch 4.20: instant 3s circular cage stunning enemies crossing perimeter)
    public class VeigarEventHorizon : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        private const float CageRadius = 350f;
        private const float CageDuration = 3.0f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 targetPos = GetSpellTargetPos(spell);
            TeamId team = GetTeamID_CS(owner);

            float stunDuration = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (1.25f + 0.25f * rank);

            // No Veigar_Base_E_cas: its smoke texture is missing in this client, which draws a blue disc under him.
            Minion cage = SpawnMinion("EventHorizon", "TestCubeRender", "idle.lua", targetPos, team, true, true, false, true, true, true, 0, false, true);
            SetNoRender(cage, true);
            SetForceRenderParticles(cage, true);
            SetGhosted(cage, true);
            SetTargetable(cage, false);
            SetInvulnerable(cage, true);

            AddBuff(owner, cage, new Buffs.VeigarEventHorizonZone(CageRadius, stunDuration),
                1, 1, CageDuration, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // R — Primordial Burst
    public class VeigarPrimordialBurst : SpellScript
    {
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float veigarAp = GetFlatMagicDamageMod(owner);
            float targetAp = target != null ? GetFlatMagicDamageMod(target) : 0f;
            return (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (125f + 125f * rank))
                + veigarAp * (data.Coefficient > 0 ? data.Coefficient : 1.2f)
                + targetAp * 0.8f;
        }
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Finisher;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float veigarAp = GetFlatMagicDamageMod(owner);
            float targetAp = GetFlatMagicDamageMod(target);
            float damage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (125f + 125f * rank))
                + veigarAp * (data.Coefficient > 0 ? data.Coefficient : 1.2f)
                + targetAp * 0.8f;

            SpellEffectCreate(out _, out _, "Veigar_Base_R_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default,
                true, false, false, false, false);

            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);
        }
    }
}

namespace Buffs
{
    // Passive — Equilibrium (+1% Mana Regen per 1% missing Mana)
    public class VeigarEquilibrium : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VeigarEquilibrium",
            BuffTextureName = "Veigar_Entropy.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            float missingPct = 1f - Math.Clamp(GetPARPercent(owner, PrimaryAbilityResourceType.MANA), 0f, 1f);
            IncPercentPARRegenMod(owner, missingPct, PrimaryAbilityResourceType.MANA);
        }
    }

    // Q Passive — tracks permanent bonus AP from Baleful Strike kills + champion kills/assists
    public class VeigarBalefulStrikePassive : BuffScript
    {
        private static readonly Dictionary<uint, VeigarBalefulStrikePassive> Instances = new();

        static VeigarBalefulStrikePassive()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Instances.Remove(c.NetId);
        }
        private float bonusAp;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "VeigarBalefulStrikePassive",
            BuffTextureName = "Veigar_BalefulStrike.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnActivate()
        {
            Instances[owner.NetId] = this;
        }

        public override void OnDeactivate(bool expired)
        {
            Instances.Remove(owner.NetId);
        }

        public static void GrantBonusAp(ObjAIBase veigar, float amount)
        {
            if (Instances.TryGetValue(veigar.NetId, out var passive))
            {
                passive.AddBonusAp(amount);
            }
        }

        public void AddBonusAp(float amount)
        {
            if (amount <= 0f)
            {
                return;
            }
            bonusAp += amount;
            // "Ability Power bonus" in the tooltip of Q.
            SetSpellToolTipVar(bonusAp, 1, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, (ObjAIBase)owner);
        }

        public override void OnUpdateStats()
        {
            if (bonusAp > 0f)
            {
                IncFlatMagicDamageMod(owner, bonusAp);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            if (target is Champion)
            {
                GrantChampionBonus();
            }
        }

        public override void OnAssist(ObjAIBase killer, AttackableUnit target)
        {
            if (target is Champion)
            {
                GrantChampionBonus();
            }
        }

        private void GrantChampionBonus()
        {
            var veigar = (ObjAIBase)owner;
            int qRank = GetSlotSpellLevel(veigar, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (qRank <= 0)
            {
                return;
            }
            int clamped = Math.Clamp(qRank, 1, 5);
            float gain = veigar.Spells.Q.Data.Effect2Amount[clamped] > 0
                ? veigar.Spells.Q.Data.Effect2Amount[clamped]
                : clamped;
            AddBonusAp(gain);
        }
    }

    // W — Dark Matter 1.2s delay marker
    public class VeigarDarkMatterDelay : BuffScript
    {
        private readonly float radius;
        private readonly float damage;
        private EffectEmitter? warnFx;
        private EffectEmitter? ringFx;

        public VeigarDarkMatterDelay(float radius = 225f, float damage = 120f)
        {
            this.radius = radius;
            this.damage = damage;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            TeamId team = GetTeamID_CS(attacker);
            Vector3 pos = GetUnitPosition(owner);
            SpellEffectCreate(out ringFx, out _, "Veigar_Base_W_cas_green.troy", "Veigar_Base_W_cas_red.troy",
                team, 225, 0, team, default, default, false, default, default, pos, default, default, pos,
                false, false, false, false, false);
            SpellEffectCreate(out warnFx, out _, "Veigar_Base_W_warning.troy", default, team, 225, 0,
                TeamId.TEAM_UNKNOWN, default, default, false, default, default, pos, default, default, pos,
                true, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            ringFx?.SetToRemove();
            warnFx?.SetToRemove();
            if (expired && attacker != null)
            {
                Vector3 pos = GetUnitPosition(owner);
                TeamId team = GetTeamID_CS(attacker);
                SpellEffectCreate(out _, out _, "Veigar_Base_W_aoe_explosion.troy", "Veigar_Base_W_aoe_explosionRed.troy",
                    team, 225, 0, team, default, default, false, default, default, pos, default, default, pos,
                    true, false, false, false, false);

                foreach (var unit in GetUnitsInArea(attacker, pos, radius,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                    default, true))
                {
                    if (IsDead(unit))
                    {
                        continue;
                    }
                    BreakSpellShields(unit);
                    ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, attacker);
                }
            }

            if (owner is ObjAIBase marker && !IsDead(marker))
            {
                ApplyDamage(marker, marker, 99999f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, marker);
            }
        }
    }

    // E — Event Horizon 3s perimeter stun cage
    public class VeigarEventHorizonZone : BuffScript
    {
        private const float PerimeterThickness = 55f;
        private readonly float radius;
        private readonly float stunDuration;
        private readonly HashSet<uint> stunnedIds = new();
        private EffectEmitter? cageFx;
        private Vector3 centerPos;

        public VeigarEventHorizonZone(float radius = 350f, float stunDuration = 1.5f)
        {
            this.radius = radius;
            this.stunDuration = stunDuration;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            centerPos = GetUnitPosition(owner);
            TeamId team = GetTeamID_CS(attacker);
            SpellEffectCreate(out cageFx, out _, "Veigar_Base_E_cage_green.troy", "Veigar_Base_E_cage_red.troy",
                team, 350, 0, team, default, default, false, default, default, centerPos, default, default, centerPos,
                false, false, false, false, false);
            CheckPerimeter();
        }

        public override void OnUpdateActions()
        {
            CheckPerimeter();
        }

        private void CheckPerimeter()
        {
            foreach (var unit in GetUnitsInArea(attacker, centerPos, radius + PerimeterThickness,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit) || stunnedIds.Contains(unit.NetId))
                {
                    continue;
                }

                Vector3 delta = GetUnitPosition(unit) - centerPos;
                delta.Y = 0;
                float dist = delta.Length();
                if (MathF.Abs(dist - radius) <= PerimeterThickness)
                {
                    stunnedIds.Add(unit.NetId);
                    if (unit.MovementParameters != null)
                    {
                        unit.SetDashingState(false);
                    }
                    BreakSpellShields(unit);
                    ApplyStun(attacker, unit, stunDuration);
                }
            }
        }

        public override void OnDeactivate(bool expired)
        {
            cageFx?.SetToRemove();
            cageFx = null;
            if (owner is ObjAIBase marker && !IsDead(marker))
            {
                ApplyDamage(marker, marker, 99999f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, false, false, marker);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptVeigar : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [2, 1, 0, 3];
        public override int[]? BotSkillOrder => [0, 2, 1];
        public override float BotManaReserve => 0.22f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.40f;

        public override void OnActivate()
        {
            AddBuff(owner, owner, new Buffs.VeigarEquilibrium(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.VeigarBalefulStrikePassive(), 1, 1, 25000f,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }
    }
}
