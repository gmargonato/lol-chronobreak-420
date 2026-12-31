// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Nami).
// Numbers come from the 4.20 spell data: NamiQ.ini, NamiW.ini, NamiE.ini, NamiR.ini.
// EffectNAmount is 1-based (index 0 is EffectNLevel0Amount).
// The buff added as "Nami passive" resolves to Buffs.Nami_passive.
using GameServerCore;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public static class NamiKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral;

        public const SpellDataFlags EnemyChamps = SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;
        public const SpellDataFlags AllyChamps = SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes;

        // NamiW.ini's BounceRadius (375) is far short of how far the 4.20 stream jumps.
        const float BounceRange = 725f;

        // One hit list per W cast, carried from bounce missile to bounce missile.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SpellMissile, List<uint>> Chains = new();

        public static List<uint> ChainOf(SpellMissile missile)
        {
            return missile != null && Chains.TryGetValue(missile, out List<uint> list) ? list : new List<uint>();
        }

        public static void Effect(string name, AttackableUnit unit)
        {
            SpellEffectCreate(out _, out _, name, default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, unit, false, unit, default, default, unit, default, default, true, false, false, false, false);
        }

        public static void EffectAt(ObjAIBase nami, string name, string enemyName, Vector3 pos)
        {
            SpellEffectCreate(out _, out _, name, enemyName, nami.Team, 0, 0,
                TeamId.TEAM_UNKNOWN, default, null, false, null, default, pos, null, default, pos, true, false, false, false, false);
        }

        public static void ApplyTide(ObjAIBase nami, AttackableUnit unit)
        {
            AddBuff(nami, unit, new Buffs.Nami_passive(), 1, 1, 1.5f,
                BuffAddType.RENEW_EXISTING, BuffType.HASTE, 0, true, false, false);
        }

        public static void Bounce(ObjAIBase nami, AttackableUnit unit, List<uint> list)
        {
            if (unit == null || IsDead(unit) || list.Contains(unit.NetId) || list.Count >= 3)
            {
                return;
            }
            int index = list.Count;
            list.Add(unit.NetId);

            int rank = System.Math.Clamp(nami.Spells.W.Level, 1, 5);
            var data = nami.Spells.W.Data;
            float ap = GetFlatMagicDamageMod(nami);
            float bounceFactor = System.MathF.Max(0.1f, 0.85f + 0.075f * ap / 100f);
            float mod = System.MathF.Pow(bounceFactor, index);
            if (unit.Team == nami.Team)
            {
                float heal = (data.Effect3Amount[rank] + ap * data.Coefficient2) * mod;
                IncHealth(unit, heal, nami);
                Effect("Nami_Base_W_tar_ally.troy", unit);
                ApplyTide(nami, unit);
                if (unit != nami)
                {
                    ApplyAssistMarker(nami, unit, 10);
                }
            }
            else
            {
                float damage = (data.Effect1Amount[rank] + ap * data.Coefficient) * mod;
                ApplyDamage(nami, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, nami);
                Effect("Nami_Base_W_tar_enemy.troy", unit);
            }
            if (list.Count >= 3)
            {
                return;
            }
            bool nextIsAlly = unit.Team != nami.Team;
            AttackableUnit next = GetUnitsInArea(nami, unit.Position3D, BounceRange, nextIsAlly ? AllyChamps : EnemyChamps)
                .Where(candidate => candidate is Champion && !IsDead(candidate) && !list.Contains(candidate.NetId))
                .OrderBy(candidate => Vector2.DistanceSquared(candidate.Position, unit.Position))
                .FirstOrDefault();
            if (next == null)
            {
                return;
            }
            if (next == nami)
            {
                // A spell cast on its own caster has no missile to carry the hit list.
                Bounce(nami, nami, list);
                return;
            }
            int slot = next.Team == nami.Team ? 4 : 3;
            SpellCast(nami, next, next.Position3D, next.Position3D, slot, SpellSlotType.ExtraSlots, rank, true, false, false, false, false, false);
            if (nami.Spells.Extra[slot].CurrentCastInfo?.Missile is SpellMissile missile)
            {
                Chains.AddOrUpdate(missile, list);
            }
        }

        public static void Kill(AttackableUnit unit, ObjAIBase killer)
        {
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

    public class NamiQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 0.7f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 pos = GetCastSpellTargetPos(spell);
            int rank = System.Math.Clamp(level, 1, 5);
            Minion bubble = SpawnMinion("NamiQ", "TestCube", "", pos, owner.Team, true, true, true, true, true, true, 0f);
            NamiKit.EffectAt(owner, "Nami_Base_Q_indicator_green.troy", "Nami_Base_Q_indicator_red.troy", pos);
            SpellCast(owner, bubble, pos, pos, 5, SpellSlotType.ExtraSlots, rank, true, false, false, false, false, false);
        }
    }

    // ExtraSpell2 — Aqua Prison dummy missile slot.
    public class NamiQDummyMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    public class NamiQMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            Vector3 pos = target.Position3D;
            int rank = System.Math.Clamp(owner.Spells.Q.Level, 1, 5);
            var data = owner.Spells.Q.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float stun = data.Effect2Amount[rank];
            foreach (AttackableUnit unit in GetUnitsInArea(owner, pos, 200f, NamiKit.Enemies).ToList())
            {
                if (unit.Team == owner.Team || IsDead(unit) || unit == target)
                {
                    continue;
                }
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
                AddBuff(owner, unit, new Buffs.NamiQDebuff(), 1, 1, stun,
                    BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
            }
            foreach (AttackableUnit ally in GetUnitsInArea(owner, pos, 225f, NamiKit.AllyChamps).ToList())
            {
                if (ally is Champion && !IsDead(ally))
                {
                    NamiKit.ApplyTide(owner, ally);
                }
            }
            NamiKit.EffectAt(owner, "Nami_Base_Q_pop.troy", "", pos);
        }

        // The bubble flies at a stand-in target, which goes with the missile however it ends.
        public override void OnMissileEnd(SpellMissile missile)
        {
            if (missile.TargetUnit is Minion stand && !IsDead(stand))
            {
                NamiKit.Kill(stand, owner);
            }
        }
    }

    public class NamiW : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override bool? BotHelpsAllies => true;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            NamiKit.Bounce(owner, target, new List<uint>());
        }
    }

    public class NamiWAlly : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            NamiKit.Bounce(owner, target, NamiKit.ChainOf(missileNetworkID));
        }
    }

    public class NamiWEnemy : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            NamiKit.Bounce(owner, target, NamiKit.ChainOf(missileNetworkID));
        }
    }

    public class NamiWMissileAlly : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            NamiKit.Bounce(owner, target, NamiKit.ChainOf(missileNetworkID));
        }
    }

    public class NamiWMissileEnemy : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            NamiKit.Bounce(owner, target, NamiKit.ChainOf(missileNetworkID));
        }
    }

    public class NamiE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            DoesntBreakShields = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float magic = data.Effect1Amount[rank] + ap * data.Coefficient;
            float slow = -(data.Effect2Amount[rank] / 100f + ap / 100f * data.Coefficient2);
            float slowDuration = data.Effect3Amount[rank];
            int charges = System.Math.Max(1, (int)data.Effect4Amount[rank]);
            float duration = data.Effect5Amount[rank];
            AddBuff(owner, target, new Buffs.NamiEbuff(magic, slow, slowDuration, charges), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            NamiKit.ApplyTide(owner, target);
            if (target != owner)
            {
                ApplyAssistMarker(owner, target, 10);
            }
        }
    }

    public class NamiR : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        // The script gives the missile its own cast time, after the wrapper's.
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Delay: 0.5f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Vector3 pos = GetCastSpellTargetPos(spell);
            int rank = System.Math.Clamp(level, 1, 3);
            SpellCast(owner, default, pos, pos, 0, SpellSlotType.ExtraSlots, rank, true, false, false, false, false, false);
            // The wave starts on Nami, so she gets Surging Tides too.
            NamiKit.ApplyTide(owner, owner);
        }
    }

    public class NamiRMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (IsDead(target) || target == owner || IsStructure(target))
            {
                return;
            }
            var data = owner.Spells.R.Data;
            int rank = System.Math.Clamp(level, 1, 3);
            if (target.Team == owner.Team)
            {
                if (target is Champion)
                {
                    NamiKit.ApplyTide(owner, target);
                    ApplyAssistMarker(owner, target, 10);
                }
                return;
            }
            float ap = GetFlatMagicDamageMod(owner);
            float damage = data.Effect1Amount[rank] + ap * data.Coefficient;
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, owner);
            Vector3 start = missileNetworkID != null ? missileNetworkID.StartPoint : owner.Position3D;
            float distance = Vector3.Distance(start, target.Position3D);
            float ramp = System.Math.Clamp(distance / 2750f, 0f, 1f);
            float slowDuration = 2f + 2f * ramp;
            float slow = -data.Effect4Amount[rank] / 100f;
            AddBuff(owner, target, new Buffs.NamiRKnockup(), 1, 1, 0.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.KNOCKUP, 0, true, false, false);
            NamiKit.Effect("Nami_Base_R_tar.troy", target);
            AddBuff(owner, target, new Buffs.NamiRSlow(slow), 1, 1, slowDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            AddBuff(owner, target, new Buffs.NamiRVision(), 1, 1, 0.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
        }
    }
}

namespace Buffs
{
    public class Nami_passive : BuffScript
    {
        float _speed;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Nami passive",
            BuffTextureName = "NamiE.dds",
            AutoBuffActivateEffect = new[] { "Nami_Base_P_buf.troy" },
        };

        public override void OnActivate()
        {
            _speed = 40f + 0.1f * GetFlatMagicDamageMod(attacker);
        }

        public override void OnUpdateStats()
        {
            int steps = (int)System.MathF.Floor(lifeTime / 0.375f);
            float remain = System.MathF.Max(0f, 1f - 0.25f * steps);
            IncFlatMovementSpeedMod(owner, _speed * remain);
        }
    }

    public class SurgingTides : Nami_passive
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SurgingTides",
            BuffTextureName = "NamiE.dds",
        };
    }

    public class NamiQDebuff : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NamiQDebuff",
            BuffTextureName = "NamiQ.dds",
            PopupMessage = new[] { "game_floatingtext_Stunned" },
            AutoBuffActivateEffect = new[] { "Nami_Base_Q_debuff.troy" },
        };

        public override void OnActivate()
        {
            SetStunned(owner, true);
            SetCanAttack(owner, false);
            SetCanMove(owner, false);
            SetCanCast(owner, false);
        }
    }

    public class NamiEbuff : BuffScript
    {
        readonly float _magic;
        readonly float _slow;
        readonly float _slowDuration;
        int _left;

        public NamiEbuff(float magic = 0, float slow = 0, float slowDuration = 1f, int charges = 3)
        {
            _magic = magic;
            _slow = slow;
            _slowDuration = slowDuration;
            _left = charges;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NamiEbuff",
            BuffTextureName = "NamiE.dds",
            AutoBuffActivateEffect = new[] { "Nami_E_buf.troy" },
            AutoBuffActivateAttachBoneName = new[] { "BUFFBONE_GLB_WEAPON_1" },
        };

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK
                || hitResult == HitResult.HIT_Dodge
                || hitResult == HitResult.HIT_Miss
                || _left <= 0
                || attacker is not ObjAIBase nami
                || !IsValidEnemyTarget(nami, target))
            {
                return;
            }
            _left--;
            ApplyDamage(nami, target, _magic, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, nami);
            AddBuff(nami, target, new NamiEHitParticle(), 1, 1, 0.25f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            AddBuff(nami, target, new NamiESlow(_slow), 1, 1, _slowDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
            if (_left <= 0)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class NamiEHitParticle : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NamiEHitParticle",
            BuffTextureName = "NamiE.dds",
            AutoBuffActivateEffect = new[] { "Nami_E_tar.troy" },
            AutoBuffActivateAttachBoneName = new[] { "root" },
        };
    }

    public class NamiESlow : BuffScript
    {
        readonly float _slow;

        public NamiESlow(float slow = -0.15f)
        {
            _slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NamiESlow",
            BuffTextureName = "NamiE.dds",
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            AutoBuffActivateAttachBoneName = new[] { "head" },
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, _slow);
        }
    }

    public class NamiRKnockup : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NamiRKnockup",
            BuffTextureName = "NamiR.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup" },
        };

        public override void OnActivate()
        {
            Hold(false);
        }

        public override void OnUpdateStats()
        {
            Hold(false);
        }

        public override void OnDeactivate(bool expired)
        {
            Hold(true);
        }

        void Hold(bool canAct)
        {
            SetCanAttack(owner, canAct);
            SetCanCast(owner, canAct);
            SetCanMove(owner, canAct);
        }
    }

    public class NamiRSlow : BuffScript
    {
        readonly float _slow;

        public NamiRSlow(float slow = -0.5f)
        {
            _slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NamiRSlow",
            BuffTextureName = "NamiR.dds",
            AutoBuffActivateEffect = new[] { "Global_Slow.troy" },
            AutoBuffActivateAttachBoneName = new[] { "head" },
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, _slow);
        }
    }

    public class NamiRVision : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "NamiRVision",
            BuffTextureName = "NamiR.dds",
        };

        public override void OnActivate()
        {
            SetRevealSpecificUnit(owner, true);
        }

        public override void OnUpdateStats()
        {
            SetRevealSpecificUnit(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            SetRevealSpecificUnit(owner, false);
        }
    }
}

namespace CharScripts
{
    public class CharScriptNami : CharScript
    {
        public override string? BotCombatStyle => "Enchanter";
        public override int[]? BotOffenseOrder => [0, 1, 3];    // Q -> W -> R; exclude E
        public override int[]? BotSkillOrder => [1, 2, 0];      // Max W -> E -> Q
        public override float BotManaReserve => 0.30f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.42f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
        }
    }
}
