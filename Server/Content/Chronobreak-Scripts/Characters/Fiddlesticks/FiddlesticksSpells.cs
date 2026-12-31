// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Fiddlesticks).
// Numbers come from the 4.20 spell data: Terrify.ini, Drain.ini, FiddlesticksDarkWind.ini, Crowstorm.ini.
// EffectNAmount is 1-based (index 0 is EffectNLevel0Amount).
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    // Q — Terrify. Effect2 is the fear duration. Effect1 is unused by the 4.20 tooltip.
    public class Terrify : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            ApplyAssistMarker(attacker, target, 10);
            ApplyFear(attacker, target, spell.Data.Effect2Amount[rank]);
        }
    }

    // W — Drain. The channel itself is ExtraSpell1 (DrainChannel).
    public class Drain : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override float BotRange => 525f;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target == owner) return false;
            if (DistanceBetweenObjects(owner, target) > 525f) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            foreach (var obj in GetUnitsInArea(owner, owner.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && System.Numerics.Vector2.Distance(t.Position, owner.Position) <= t.GetTotalAttackRange() + 50f
                    && myHp < 0.65f)
                {
                    return false;
                }
            }
            if (myHp < 0.30f)
            {
                int enemiesClose = 0;
                foreach (var u in GetUnitsInArea(owner, owner.Position3D, 550f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
                {
                    if (!u.Stats.IsDead) enemiesClose++;
                }
                if (enemiesClose >= 2) return false;
            }
            return null;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            SpellCast(attacker, target, target.Position3D, target.Position3D, 0, SpellSlotType.ExtraSlots, level, true, false, false, true);
        }
    }

    public class DrainChannel : SpellScript
    {
        private EffectEmitter? beam;
        private float nextTick;
        private AttackableUnit? drained;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            ChannelDuration = 5f,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void ChannelingStart()
        {
            drained = target;
            int rank = DrainRank();
            AddBuff(owner, target, new Buffs.DrainChannel(), 1, 1, 5, BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.Fearmonger_marker(), 1, 1, 5, BuffAddType.REPLACE_EXISTING, BuffType.HEAL, 0, true, false, false);
            SpellEffectCreate(out beam, out _, "Drain.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, "spine", default, target, "spine", default, false, false, false, false, false);
            nextTick = GetGameTime();
            Tick(rank);
        }

        public override void ChannelingUpdateActions()
        {
            if (drained == null || IsDead(drained) || IsDead(owner) || DistanceBetweenObjects(owner, drained) >= 650f)
            {
                StopChanneling(owner, ChannelingStopCondition.Cancel, ChannelingStopSource.LostTarget);
                return;
            }
            if (GetGameTime() < nextTick)
            {
                return;
            }
            Tick(DrainRank());
        }

        public override void ChannelingSuccessStop() => Finish();

        public override void ChannelingCancelStop() => Finish();

        private void Tick(int rank)
        {
            nextTick = GetGameTime() + 0.5f;
            if (drained == null)
            {
                return;
            }
            var data = owner.Spells.W.Data;
            // Effect1 and Coefficient are per second. Two ticks of half that match the tooltip.
            float damage = (data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient) * 0.5f;
            ApplyDamage(owner, drained, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST, 1, 0, 0, false, false, owner);
            IncHealth(owner, damage * (data.Effect3Amount[rank] / 100f), owner);
        }

        private int DrainRank()
        {
            return System.Math.Clamp(GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
        }

        private void Finish()
        {
            beam?.SetToRemove();
            beam = null;
            if (drained != null)
            {
                SpellBuffRemove(drained, nameof(Buffs.DrainChannel), owner, 0);
            }
            SpellBuffRemove(owner, nameof(Buffs.Fearmonger_marker), owner, 0);
        }
    }

    // E — Dark Wind. ExtraSpell2 is the bounce missile (slot 1).
    public class FiddlesticksDarkWind : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            SpellBuffRemove(owner, nameof(Buffs.FiddleSticksDarkWindMissile), owner, 0);
            DarkWindHit.Apply(owner, attacker, target, 0);
        }
    }

    public class FiddleSticksDarkWindMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int bounced = SpellBuffCount(owner, nameof(Buffs.FiddleSticksDarkWindMissile), owner);
            DarkWindHit.Apply(owner, attacker, target, bounced);
        }
    }

    internal static class DarkWindHit
    {
        public static void Apply(ObjAIBase owner, ObjAIBase attacker, AttackableUnit target, int bouncesSoFar)
        {
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = owner.Spells.E.Data;
            float damage = data.Effect3Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            if (target is not Champion && target is not BaseTurret)
            {
                damage *= 1.5f;
            }
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
            ApplySilence(attacker, target, 1.2f);
            SpellEffectCreate(out _, out _, "DarkWind_tar.troy", default, GetTeamID_CS(attacker), 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            int maxBounces = (int)data.Effect1Amount[rank];
            AddBuff(owner, owner, new Buffs.FiddleSticksDarkWindMissile(), maxBounces + 1, 1, 4,
                BuffAddType.STACKS_AND_RENEWS, BuffType.INTERNAL, 0, true, false, false);
            if (bouncesSoFar >= maxBounces)
            {
                return;
            }
            AttackableUnit? next = null;
            foreach (var unit in GetUnitsInArea(attacker, target.Position3D, 600,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (unit == target)
                {
                    continue;
                }
                if (GetStealthed(unit) && unit is not Champion && !CanSeeTarget(attacker, unit))
                {
                    continue;
                }
                next = unit;
                break;
            }
            if (next != null)
            {
                SpellCast(attacker, next, next.Position3D, next.Position3D, 1, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, true, target.Position3D);
            }
        }
    }

    // R — Crowstorm. 1.5 second channel, then blink. Effect1 is damage per second.
    public class Crowstorm : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Range: 800f, Radius: 400f, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 1.5f);

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not Champion c) return false;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.35f) return false;
            float dist = System.Numerics.Vector2.Distance(owner.Position, c.Position);
            if (dist > 1050f) return false;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && System.Numerics.Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.70f || targetHp > 0.35f) return false;
                }
            }
            int cluster = 0;
            foreach (var u in GetUnitsInArea(owner, c.Position3D, 450f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
            {
                if (!u.Stats.IsDead) cluster++;
            }
            return cluster >= 2 || targetHp <= 0.65f ? null : false;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            ChannelDuration = 1.5f,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void ChannelingStart()
        {
            FaceDirection(owner, GetSpellTargetPos(spell));
        }

        public override void ChannelingSuccessStop()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            Vector3 castPos = GetSpellTargetPos(spell);
            TeamId team = GetTeamID_CS(owner);
            SpellEffectCreate(out _, out _, "summoner_flash.troy", default, team, 10, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            TeleportToPosition(owner, castPos);
            float perSecond = spell.Data.Effect1Amount[rank];
            float ratio = spell.Data.Coefficient;
            AddBuff(owner, owner, new Buffs.Crowstorm(perSecond, ratio), 1, 1, 5,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class DrainChannel : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Drain",
            BuffTextureName = "Fiddlesticks_ConjureScarecrow.dds",
            IsDeathRecapSource = true,
        };
    }

    public class Fearmonger_marker : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Fearmonger_cas.troy" },
            BuffName = "Drain",
            BuffTextureName = "Fiddlesticks_ConjureScarecrow.dds",
        };
    }

    public class FiddleSticksDarkWindMissile : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            PersistsThroughDeath = true,
        };
    }

    public class Crowstorm : BuffScript
    {
        private readonly float perSecond;
        private readonly float ratio;
        private float nextTick;
        private EffectEmitter? green;
        private EffectEmitter? red;

        public Crowstorm(float perSecond = 0, float ratio = 0)
        {
            this.perSecond = perSecond;
            this.ratio = ratio;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Crowstorm",
            BuffTextureName = "Fiddlesticks_Crowstorm.dds",
        };

        public override void OnActivate()
        {
            TeamId team = GetTeamID_CS(owner);
            SpellEffectCreate(out green, out red, "Crowstorm_green_cas.troy", "Crowstorm_red_cas.troy", team, 500, 0, TeamId.TEAM_UNKNOWN, default, default, false, owner, default, default, owner, default, default, false, false, false, false, false);
            nextTick = GetGameTime();
        }

        public override void OnDeactivate(bool expired)
        {
            green?.SetToRemove();
            red?.SetToRemove();
        }

        public override void OnUpdateActions()
        {
            if (GetGameTime() < nextTick)
            {
                return;
            }
            nextTick = GetGameTime() + 0.5f;
            float damage = (perSecond + GetFlatMagicDamageMod((ObjAIBase)owner) * ratio) * 0.5f;
            foreach (var unit in GetUnitsInArea((ObjAIBase)owner, owner.Position3D, 400,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                ApplyDamage((ObjAIBase)owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, (ObjAIBase)owner);
            }
        }
    }

    public class Paranoia : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Paranoia Aura",
            BuffTextureName = "Fiddlesticks_Paranoia.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class ParanoiaMissChance : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Paranoia",
            BuffTextureName = "Fiddlesticks_Paranoia.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatSpellBlockMod(owner, -10f);
        }

        public override void OnUpdateActions()
        {
            if (IsDead(attacker) || DistanceBetweenObjects(attacker, owner) >= 800f)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptFiddleSticks : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [3, 0, 2, 1];
        public override int[]? BotSkillOrder => [1, 0, 2];
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.36f;

        private float nextPulse;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.Paranoia(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnUpdateActions()
        {
            if (IsDead(owner) || GetGameTime() < nextPulse)
            {
                return;
            }
            nextPulse = GetGameTime() + 0.5f;
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, 800,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                AddBuff(owner, unit, new Buffs.ParanoiaMissChance(), 1, 1, 1.2f, BuffAddType.RENEW_EXISTING, BuffType.SHRED, 0, true, false, false);
            }
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
