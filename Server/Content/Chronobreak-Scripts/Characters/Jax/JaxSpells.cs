// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Jax).
// Numbers come from the 4.20 spell data: JaxLeapStrike.ini, JaxEmpowerTwo.ini,
// JaxCounterStrike.ini, JaxRelentlessAssault.ini.
// EffectNAmount is 1-based (index 0 is EffectNLevel0Amount).
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;

namespace Spells
{
    // Q — Leap Strike. Coefficient is the AP ratio. Coefficient2 is bonus AD.
    public class JaxLeapStrike : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target.Team == owner.Team) return false;
            if (target is not Champion c) return target is LaneMinion ? false : null;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            if (myHp < 0.25f && targetHp > 0.25f) return false;
            foreach (var obj in GetUnitsInArea(owner, c.Position3D, 950f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectTurrets, default, true))
            {
                if (obj is BaseTurret t && !t.Stats.IsDead
                    && System.Numerics.Vector2.Distance(t.Position, c.Position) <= t.GetTotalAttackRange() + 80f)
                {
                    if (myHp < 0.65f || targetHp > 0.30f) return false;
                }
            }
            return null;
        }
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // Jax still leaps at a spell-shielded target: the shield is broken when he lands.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float damage = data.Effect1Amount[rank] + bonusAd * data.Coefficient2 + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float distance = DistanceBetweenObjects(owner, target);
            LeapArc(distance, out float gravity, out float speed);
            FaceDirection(owner, target.Position3D);
            float duration = distance / speed + 0.5f;
            AddBuff(attacker, owner, new Buffs.JaxLeapStrike(target, damage, gravity, speed), 1, 1, duration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }

        private static void LeapArc(float distance, out float gravity, out float speed)
        {
            if (distance >= 600) { gravity = 50; speed = 1650; }
            else if (distance >= 500) { gravity = 60; speed = 1500; }
            else if (distance >= 400) { gravity = 70; speed = 1350; }
            else if (distance >= 300) { gravity = 80; speed = 1300; }
            else if (distance >= 200) { gravity = 90; speed = 1200; }
            else if (distance >= 100) { gravity = 150; speed = 1100; }
            else { gravity = 500; speed = 1100; }
        }
    }

    // W — Empower. The next basic attack or Leap Strike deals bonus magic damage.
    public class JaxEmpowerTwo : SpellScript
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
            AddBuff(owner, owner, new Buffs.JaxEmpowerTwo(), 1, 1, 6f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SetSlotSpellCooldownTime(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0);
        }
    }

    // E — Counter Strike. First cast starts the dodge. Casting again ends it.
    public class JaxCounterStrike : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            bool active = SpellBuffCount(owner, nameof(Buffs.JaxCounterStrike), owner) > 0;
            float myHp = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            if (active)
            {
                if (target == owner || target is not Champion c) return false;
                float dist = System.Numerics.Vector2.Distance(owner.Position, c.Position);
                float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
                return dist <= 360f && (dist >= 240f || targetHp <= 0.35f);
            }
            if (target == owner)
            {
                if (myHp < 0.55f) return true;
                foreach (var obj in GetUnitsInArea(owner, owner.Position3D, 450f, SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes, default, true))
                {
                    if (obj is Champion && !obj.Stats.IsDead) return true;
                }
                return false;
            }
            if (target is Champion enemy)
                return System.Numerics.Vector2.Distance(owner.Position, enemy.Position) <= 450f;
            return target is LaneMinion ? false : null;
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
            if (SpellBuffCount(owner, nameof(Buffs.JaxCounterStrike), owner) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.JaxCounterStrike), owner);
                return;
            }

            int rank = System.Math.Clamp(level, 1, 5);
            AddBuff(owner, owner, new Buffs.JaxCounterStrike(rank), 1, 1, 2f,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SetSlotSpellCooldownTime(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0);
        }
    }

    // ExtraSpell4. Fired when Counter Strike ends.
    public class JaxCounterStrikeAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int dodges = Buffs.JaxCounterStrike.ConsumeDodges(owner.NetId);
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var data = owner.Spells.E.Data;
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float bonusPercent = System.Math.Min(data.Effect4Amount[rank], dodges * data.Effect5Amount[rank]) / 100f;
            float damage = (data.Effect1Amount[rank] + bonusAd * 0.5f) * (1f + bonusPercent);
            float radius = data.CastRadius[rank] > 0 ? data.CastRadius[rank] : 375f;
            owner.PlayAnimation("Spell3B", 0, speedScale: 1);
            SpellEffectCreate(out _, out _, "Counterstrike_cas.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, radius,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (!ApiFunctionManager.IsValidEnemyTarget(owner, unit))
                {
                    continue;
                }
                Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS.BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
                ApplyStun(attacker, unit, data.Effect2Amount[rank]);
            }
        }
    }

    // R — Grandmaster's Might. The every-third-hit passive lives on JaxPassive.
    public class JaxRelentlessAssault : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 3);
            AddBuff(attacker, owner, new Buffs.JaxRelentlessAssaultSpeed(), 1, 1, spell.Data.Effect5Amount[rank],
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // Passive slot. The aura is started from the character script.
    public class JaxPassive : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // ExtraSpell1 — Leap Strike attack hit (overrides CBProject fallback).
    public class JaxLeapStrikeAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Team == owner.Team)
            {
                return;
            }
            Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS.BreakSpellShields(target);
            int qRank = System.Math.Clamp(GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            var qData = owner.Spells.Q.Data;
            float bonusAd = GetTotalAttackDamage(owner) - GetBaseAttackDamage(owner);
            float damage = qData.Effect1Amount[qRank] + bonusAd * qData.Coefficient2 + GetFlatMagicDamageMod(owner) * qData.Coefficient;
            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, attacker);

            if (SpellBuffCount(owner, nameof(Buffs.JaxEmpowerTwo), owner) > 0)
            {
                int wRank = GetSlotSpellLevel(owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                SpellBuffRemove(owner, nameof(Buffs.JaxEmpowerTwo), owner);
                if (wRank > 0)
                {
                    wRank = System.Math.Clamp(wRank, 1, 5);
                    var wData = owner.Spells.W.Data;
                    float magic = wData.Effect1Amount[wRank] + GetFlatMagicDamageMod(owner) * wData.Coefficient;
                    ApplyDamage(attacker, target, magic, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, attacker);
                    SpellEffectCreate(out _, out _, "EmpowerTwoHit_tar.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, default, false, target, default, default, target, default, default, true, false, false, false, false);
                }
            }

            if (target is Champion && !IsDead(target))
            {
                IssueOrder(owner, OrderType.AttackTo, default, target);
            }
        }
    }

    // ExtraSpell2 — Empower attack slot (handled cleanly by Buffs.JaxEmpowerTwo.OnHitUnit).
    public class JaxEmpowerAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss || target == null)
            {
                return;
            }
            float baseDamage = GetBaseAttackDamage(owner);
            ApplyDamage(attacker, target, baseDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, attacker);
        }
    }

    // ExtraSpell3 — Grandmaster's Might 3rd-strike attack (overrides CBProject fallback).
    public class JaxRelentlessAttack : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss || target == null)
            {
                return;
            }
            float baseDamage = GetBaseAttackDamage(owner);
            ApplyDamage(attacker, target, baseDamage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, attacker);
            if (target is ObjAIBase && target is not BaseTurret)
            {
                int rRank = GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                if (rRank > 0)
                {
                    rRank = System.Math.Clamp(rRank, 1, 3);
                    var rData = owner.Spells.R.Data;
                    float magic = rData.Effect1Amount[rRank] + GetFlatMagicDamageMod(owner) * rData.Coefficient;
                    ApplyDamage(owner, target, magic, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, attacker);
                    SpellBuffRemove(owner, nameof(Buffs.JaxRelentlessAttack), owner);
                    SpellEffectCreate(out _, out _, "RelentlessAssault_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
                }
            }
        }
    }
}

namespace Buffs
{
    public class JaxLeapStrike : BuffScript
    {
        private readonly AttackableUnit leapTarget;
        private readonly float damage;
        private readonly float gravity;
        private readonly float speed;
        private OwnDash leap;

        public JaxLeapStrike(AttackableUnit leapTarget = null, float damage = 0, float gravity = 0, float speed = 1100)
        {
            this.leapTarget = leapTarget;
            this.damage = damage;
            this.gravity = gravity;
            this.speed = speed;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Leap Strike",
            BuffTextureName = "Armsmaster_LeapStrike.dds",
        };

        public override void OnActivate()
        {
            if (leapTarget != null)
            {
                leap = new OwnDash((ObjAIBase)owner, leapTarget.Position3D, speed, gravity);
            }
        }

        // A leap broken by a knock-up or death hits nothing and keeps Empower.
        public override void OnUpdateActions()
        {
            if (leap == null || !leap.Flying())
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnMoveSuccess()
        {
            if (leap != null && leap.Arrived)
            {
                Land();
                SpellBuffRemoveCurrent(owner);
            }
        }

        private void Land()
        {
            if (leapTarget == null || !ApiFunctionManager.IsValidEnemyTarget(owner, leapTarget))
            {
                return;
            }
            Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS.BreakSpellShields(leapTarget);
            var jax = (ObjAIBase)owner;
            if (SpellBuffCount(owner, nameof(JaxEmpowerTwo), jax) > 0)
            {
                int wRank = GetSlotSpellLevel(jax, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                SpellBuffRemove(owner, nameof(JaxEmpowerTwo), jax);
                if (wRank > 0)
                {
                    wRank = System.Math.Clamp(wRank, 1, 5);
                    var empower = jax.Spells.W.Data;
                    float magic = empower.Effect1Amount[wRank] + GetFlatMagicDamageMod(jax) * empower.Coefficient;
                    ApplyDamage(jax, leapTarget, magic, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, jax);
                    SpellEffectCreate(out _, out _, "EmpowerTwoHit_tar.troy", default, TeamId.TEAM_UNKNOWN, 10, 0, TeamId.TEAM_UNKNOWN, default, default, false, leapTarget, default, default, leapTarget, default, default, true, false, false, false, false);
                }
            }
            ApplyDamage(jax, leapTarget, damage, DamageType.DAMAGE_TYPE_PHYSICAL, DamageSource.DAMAGE_SOURCE_SPELL, 1, 0, 0, false, false, jax);
            SpellEffectCreate(out _, out _, "jax_leapstrike_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, leapTarget, default, default, leapTarget, default, default, true, false, false, false, false);
            leap.Attack(leapTarget);
        }
    }

    public class JaxEmpowerTwo : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateAttachBoneName = new[] { "R_hand", "weapon" },
            AutoBuffActivateEffect = new[] { "armsmaster_empower_buf.troy", "armsmaster_empower_self_01.troy" },
            BuffName = "EmpowerTwo",
            BuffTextureName = "Armsmaster_Empower.dds",
        };

        public override void OnActivate()
        {
            SealSpellSlot(1, SpellSlotType.SpellSlots, (ObjAIBase)owner, true, SpellbookType.SPELLBOOK_CHAMPION);
            CancelAutoAttack(owner, true);
        }

        public override void OnDeactivate(bool expired)
        {
            var jax = (ObjAIBase)owner;
            int rank = System.Math.Clamp(GetSlotSpellLevel(jax, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            SetSlotSpellCooldownTime(jax, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, jax.Spells.W.GetCooldown(rank));
            SealSpellSlot(1, SpellSlotType.SpellSlots, jax, false, SpellbookType.SPELLBOOK_CHAMPION);
        }

        public override void OnUpdateActions()
        {
            SetSlotSpellCooldownTime((ObjAIBase)owner, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            // Empower is kept, not spent, on structures and wards.
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss
                || ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            var jax = (ObjAIBase)owner;
            int rank = GetSlotSpellLevel(jax, 1, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank <= 0)
            {
                return;
            }
            rank = System.Math.Clamp(rank, 1, 5);
            var data = jax.Spells.W.Data;
            float magic = data.Effect1Amount[rank] + GetFlatMagicDamageMod(jax) * data.Coefficient;
            SpellEffectCreate(out _, out _, "EmpowerTwoHit_tar.troy", default, GetTeamID_CS(owner), 10, 0, TeamId.TEAM_UNKNOWN, default, default, false, target, default, default, target, default, default, true, false, false, false, false);
            ApplyDamage(jax, target, magic, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, jax);
            SpellBuffRemove(owner, nameof(JaxEmpowerTwo), jax);
        }
    }

    public class JaxCounterStrike : BuffScript
    {
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<uint, int> PendingDodgesByNetId = new();
        private readonly int rank;
        private int dodges;
        private bool opened;
        private float unsealAt;

        public static int ConsumeDodges(uint netId)
        {
            return PendingDodgesByNetId.TryRemove(netId, out int count) ? count : 0;
        }

        public JaxCounterStrike(int rank = 1)
        {
            this.rank = rank;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "JaxDodger.troy" },
            BuffName = "JaxEvasion",
            BuffTextureName = "Armsmaster_Disarm.dds",
        };

        public override void OnActivate()
        {
            var jax = (ObjAIBase)owner;
            SealSpellSlot(2, SpellSlotType.SpellSlots, jax, true, SpellbookType.SPELLBOOK_CHAMPION);
            SetSlotSpellCooldownTime(jax, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0);
            // Ending it early is free.
            SetPARCostInc(jax, 2, SpellSlotType.SpellSlots, -1000f, PrimaryAbilityResourceType.MANA);
            unsealAt = GetGameTime() + 1f;
            // The data's cast animation is an idle; Riot's script plays the spin here.
            jax.PlayAnimation("Spell3", 0, speedScale: 1);
        }

        public override void OnUpdateStats()
        {
            IncFlatDodgeMod(owner, 1f);
        }

        public override void OnUpdateActions()
        {
            var jax = (ObjAIBase)owner;
            SetSlotSpellCooldownTime(jax, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0);
            if (!opened && GetGameTime() >= unsealAt)
            {
                opened = true;
                SealSpellSlot(2, SpellSlotType.SpellSlots, jax, false, SpellbookType.SPELLBOOK_CHAMPION);
            }
        }

        public override void OnDodge(AttackableUnit attacker)
        {
            dodges++;
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            var jax = (ObjAIBase)owner;
            int clamped = System.Math.Clamp(rank, 1, 5);
            if (damageSource == DamageSource.DAMAGE_SOURCE_SPELLAOE)
            {
                damageAmount *= 1f - jax.Spells.E.Data.Effect3Amount[clamped] / 100f;
            }
        }

        public override void OnDeactivate(bool expired)
        {
            var jax = (ObjAIBase)owner;
            PendingDodgesByNetId[owner.NetId] = dodges;
            SetPARCostInc(jax, 2, SpellSlotType.SpellSlots, 0f, PrimaryAbilityResourceType.MANA);
            SealSpellSlot(2, SpellSlotType.SpellSlots, jax, false, SpellbookType.SPELLBOOK_CHAMPION);
            int clamped = System.Math.Clamp(rank, 1, 5);
            SetSlotSpellCooldownTime(jax, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, jax.Spells.E.GetCooldown(clamped));
            if (!IsDead(owner))
            {
                // The data gives the burst a mana cost of its own; the first cast already paid for it.
                SetPARCostInc(jax, 3, SpellSlotType.ExtraSlots, -1000f, PrimaryAbilityResourceType.MANA);
                // Not forced: a forced cast leaves the client in the casting pose until his next attack.
                SpellCast(jax, owner, owner.Position3D, owner.Position3D, 3, SpellSlotType.ExtraSlots, 1, true, true, false, false, false, false);
            }
        }

    }

    public class JaxRelentlessAssaultAS : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JaxRelentlessAssaultAS",
            BuffTextureName = "Armsmaster_MasterOfArms.dds",
        };

        public override void OnUpdateActions()
        {
            var jax = (ObjAIBase)owner;
            int stacks = SpellBuffCount(owner, nameof(JaxRelentlessAssaultAS), jax);
            SetBuffToolTipVar(1, JaxPassive.AttackSpeedPerStack(GetLevel(owner)) * stacks * 100f);
        }
    }

    public class JaxRelentlessAssaultSpeed : BuffScript
    {
        private float armor;
        private float magicResist;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "JaxRelentlessAssault_buf.troy" },
            BuffName = "RelentlessBarrier",
            BuffTextureName = "Armsmaster_CoupDeGrace.dds",
        };

        public override void OnActivate()
        {
            var jax = (ObjAIBase)owner;
            int rank = System.Math.Clamp(GetSlotSpellLevel(jax, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            float bonusAd = GetTotalAttackDamage(jax) - GetBaseAttackDamage(jax);
            float abilityPower = GetFlatMagicDamageMod(jax);
            float baseValue = jax.Spells.R.Data.Effect3Amount[rank];
            armor = baseValue + bonusAd * 0.3f;
            magicResist = baseValue + abilityPower * 0.2f;
        }

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, armor);
            IncFlatSpellBlockMod(owner, magicResist);
            var jax = (ObjAIBase)owner;
            SetSpellToolTipVar(magicResist, 1, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, jax);
            SetSpellToolTipVar(armor, 2, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, jax);
        }
    }

    public class JaxRelentlessAttack : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JaxRelentlessAttack",
            BuffTextureName = "Armsmaster_CoupDeGrace.dds",
            IsDeathRecapSource = true,
        };

        public override void OnActivate()
        {
            OverrideAutoAttack(2, SpellSlotType.ExtraSlots, owner, 1, true);
        }

        public override void OnDeactivate(bool expired)
        {
            RemoveOverrideAutoAttack(owner, true);
        }
    }

    public class JaxPassive : BuffScript
    {
        private int attacks;
        private float lastAttackTime;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Relentless Assault",
            BuffTextureName = "Armsmaster_MasterOfArms.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public static float AttackSpeedPerStack(int championLevel)
        {
            if (championLevel < 4) return 0.04f;
            if (championLevel < 7) return 0.06f;
            if (championLevel < 10) return 0.08f;
            if (championLevel < 13) return 0.10f;
            if (championLevel < 16) return 0.12f;
            return 0.14f;
        }

        public override void OnUpdateStats()
        {
            var jax = (ObjAIBase)owner;
            int stacks = SpellBuffCount(owner, nameof(JaxRelentlessAssaultAS), jax);
            if (stacks > 0)
            {
                IncPercentAttackSpeedMod(owner, AttackSpeedPerStack(GetLevel(owner)) * stacks);
            }
        }

        public override void OnUpdateActions()
        {
            var jax = (ObjAIBase)owner;
            float bonusAd = GetTotalAttackDamage(jax) - GetBaseAttackDamage(jax);
            SetSpellToolTipVar(bonusAd, 1, 0, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, jax);
            SetSpellToolTipVar(bonusAd * 0.5f, 2, 2, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, jax);

            int rank = GetSlotSpellLevel(jax, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank <= 0)
            {
                return;
            }
            rank = System.Math.Clamp(rank, 1, 3);
            float abilityPower = GetFlatMagicDamageMod(jax);
            float baseValue = jax.Spells.R.Data.Effect3Amount[rank];
            SetSpellToolTipVar(baseValue + abilityPower * 0.2f, 1, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, jax);
            SetSpellToolTipVar(baseValue + bonusAd * 0.3f, 2, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, jax);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                return;
            }
            var jax = (ObjAIBase)owner;
            if (hitResult == HitResult.HIT_Dodge || hitResult == HitResult.HIT_Miss)
            {
                attacks = 0;
                return;
            }

            float now = GetGameTime();
            if (now - lastAttackTime > 2.5f)
            {
                attacks = 0;
            }
            lastAttackTime = now;

            AddBuff(jax, owner, new JaxRelentlessAssaultAS(), 6, 1, 2.5f, BuffAddType.STACKS_AND_RENEWS, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            if (target is not ObjAIBase || ApiFunctionManager.IsStructure(target) || ApiFunctionManager.IsWard(target))
            {
                return;
            }
            int rank = GetSlotSpellLevel(jax, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (rank <= 0)
            {
                return;
            }
            rank = System.Math.Clamp(rank, 1, 3);
            var data = jax.Spells.R.Data;
            int needed = (int)data.Effect2Amount[rank];
            if (needed < 1)
            {
                needed = 3;
            }
            attacks++;
            if (attacks < needed)
            {
                return;
            }
            attacks = 0;
            float magic = data.Effect1Amount[rank] + GetFlatMagicDamageMod(jax) * data.Coefficient;
            ApplyDamage(jax, target, magic, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PROC, 1, 0, 0, false, false, jax);
            SpellEffectCreate(out _, out _, "RelentlessAssault_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);
        }
    }
}

namespace CharScripts
{
    public class CharScriptJax : CharScript
    {
        public override string? BotCombatStyle => "Fighter";
        public override int[]? BotOffenseOrder => [2, 0, 1, 3]; // E -> Q -> W -> R
        public override int[]? BotSkillOrder => [1, 0, 2];      // Max W -> Q -> E
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.30f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.JaxPassive(), 1, 1, 25000, BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
