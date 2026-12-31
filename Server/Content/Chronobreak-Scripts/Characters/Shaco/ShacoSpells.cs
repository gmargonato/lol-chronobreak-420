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
    // Patch 4.20 Shaco — Backstab, Deceive, Jack In The Box, Two-Shiv Poison, Hallucinate.

    // Q — Deceive
    public class Deceive : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Dash);

        // Bots: open on a champion from behind.
        public override bool? BotWantsCast(AttackableUnit target) => target is Champion && target.Team != owner.Team
            && Vector2.Distance(owner.Position, target.Position) is > 200f and < 600f;

        public override Vector2? BotAim(AttackableUnit target)
        {
            Vector2 to = target.Position - owner.Position;
            return to.LengthSquared() < 1f ? null : target.Position + Vector2.Normalize(to) * 100f;
        }

        private const float MaxBlinkRange = 400f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = false,
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float critPct = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (120f + 20f * rank); // 140/160/180/200/220%
            float stealthDur = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 3.5f;
            float critBuffDur = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 6f;

            Vector3 start = GetUnitPosition(owner);
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            float dist = delta.Length();
            Vector3 dest = dist > MaxBlinkRange && dist > 0.001f
                ? start + Vector3.Normalize(delta) * MaxBlinkRange
                : targetPos;
            dest.Y = start.Y;

            // Smoke puff at origin
            SpellEffectCreate(out _, out _, "JackintheboxPoof2.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, start, default, default, start,
                true, false, false, false, false);

            TeleportToPosition(owner, dest);

            AddBuff(owner, owner, new Buffs.DeceiveStealth(), 1, 1, stealthDur,
                BuffAddType.REPLACE_EXISTING, BuffType.INVISIBILITY, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.DeceiveCritBonus(critPct / 100f), 1, 1, critBuffDur,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // W — Jack In The Box
    public class JackInTheBox : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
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
            float ap = GetFlatMagicDamageMod(owner);
            float shotDamage = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (20f + 15f * rank))
                + ap * (data.Coefficient > 0 ? data.Coefficient : 0.2f);
            float fearDur = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : (0.25f + 0.25f * rank); // 0.5..1.5s
            float lifetime = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 60f;

            Vector3 targetPos = GetCastSpellTargetPos(spell);
            Vector3 start = GetUnitPosition(owner);
            Vector3 delta = targetPos - start;
            delta.Y = 0;
            if (delta.Length() > 425f)
            {
                targetPos = start + Vector3.Normalize(delta) * 425f;
            }
            targetPos.Y = start.Y;

            SpellEffectCreate(out _, out _, "JackintheboxPoof.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, targetPos, default, default, targetPos,
                true, false, false, false, false);

            var box = SpawnMinion("Jack In The Box", "ShacoBox", "Idle.lua", targetPos, GetTeamID_CS(owner),
                false, true, false, false, false, false, 0, false, false, owner as Champion);

            if (box != null)
            {
                box.IsImmovable = true;
                AddBuff(owner, box, new Buffs.JackInTheBoxBrain(shotDamage, fearDur), 1, 1, lifetime,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }
    }

    // E — Two-Shiv Poison
    public class TwoShivPoison : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            CastingBreaksStealth = true,
            DoesntBreakShields = false,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || IsDead(target)) return;

            int rank = Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float bonusAd = GetFlatPhysicalDamageMod(owner);
            float ap = GetFlatMagicDamageMod(owner);
            float baseDmg = data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (10f + 40f * rank); // 50/90/130/170/210
            float damage = baseDmg + bonusAd + ap * (data.Coefficient > 0 ? data.Coefficient : 1.0f);
            if (IsBehind(target, owner)) damage *= 1.20f;
            float slowPct = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : (5f + 5f * rank)) / 100f; // 10..30%
            float slowDur = data.Effect5Amount[rank] > 0 ? data.Effect5Amount[rank] : 3f;

            SpellEffectCreate(out _, out _, "JesterDagger.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default,
                true, false, false, false, false);

            BreakSpellShields(target);
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);

            AddBuff(owner, target, new Buffs.TwoShivPoisonSlow(slowPct), 1, 1, slowDur,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
        }
    }

    // R — Hallucinate
    public class HallucinateFull : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Untargetable | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Steroid | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        // Bots: keep it for fights, not for jungle camps.
        public override bool? BotWantsCast(AttackableUnit target) => target is Champion ? null : false;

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
            int rank = Math.Clamp(level, 1, 3);
            var data = spell.Data;
            float explosionDmg = (data.Effect1Amount[rank] > 0 ? data.Effect1Amount[rank] : (150f + 150f * rank))
                + GetFlatMagicDamageMod(owner) * (data.Coefficient > 0 ? data.Coefficient : 1.0f);

            SpellEffectCreate(out _, out _, "HallucinatePoof.troy", default, GetTeamID_CS(owner), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                true, false, false, false, false);

            AddBuff(owner, owner, new Buffs.HallucinateVanish(explosionDmg), 1, 1, 0.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // ExtraSpell1 — Hallucinate (the clone's marker spell)
    public class Hallucinate : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }

    // R recast while the clone lives: order it to move or attack.
    public class HallucinateGuide : SpellScript
    {
        // Bots: an order deals no damage of its own.
        public override float? BotDamage(AttackableUnit target) => 0f;

        // Bots: the clone already fights on its own.
        public override bool? BotWantsCast(AttackableUnit target) => false;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            DoesntBreakShields = true,
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            Pet clone = owner.GetPet();
            if (clone == null || clone.Stats.IsDead) return;

            if (target != null && target != owner && target != clone && target.Team != owner.Team && !target.Stats.IsDead)
            {
                IssueOrder(clone, OrderType.PetHardAttack, target.Position3D, target);
            }
            else
            {
                IssueOrder(clone, OrderType.PetHardMove, GetSpellTargetPos(spell), null);
            }
        }
    }
}

namespace Buffs
{
    // Passive — Backstab (+20% damage from behind) + E Passive (slow + minion miss while off CD)
    public class Backstab : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Backstab",
            BuffTextureName = "Jester_CarefulStrikes.dds",
            PersistsThroughDeath = true,
            NonDispellable = true,
        };

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target == null || IsDead(target)) return;
            if (ApiFunctionManager.IsStructure(target)) return;

            // IsBehind(target, owner) is true when owner is behind target
            if (IsBehind(target, owner))
            {
                damageAmount *= 1.20f;
                SpellEffectCreate(out _, out _, "backstab_tar.troy", default, GetTeamID_CS(owner), 10, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default,
                    true, false, false, false, false);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK || target == null || IsDead(target)) return;
            if (owner is not ObjAIBase shaco) return;
            if (target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding) return;

            // Two-Shiv Poison passive: active while E is learned and off cooldown
            int eRank = GetSlotSpellLevel(shaco, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (eRank <= 0) return;

            float eCd = GetSlotSpellCooldownTime(shaco, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
            if (eCd > 0f) return;

            int rank = Math.Clamp(eRank, 1, 5);
            var eData = shaco.Spells.E.Data;
            float slowPct = (eData.Effect2Amount[rank] > 0 ? eData.Effect2Amount[rank] : (5f + 5f * rank)) / 100f;
            float missPct = (eData.Effect3Amount[rank] > 0 ? eData.Effect3Amount[rank] : (17.5f + 2.5f * rank)) / 100f;
            float dur = eData.Effect4Amount[rank] > 0 ? eData.Effect4Amount[rank] : 2f;

            AddBuff(shaco, target, new TwoShivPoisonSlow(slowPct), 1, 1, dur,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);

            if (target is not Champion)
            {
                AddBuff(shaco, target, new TwoShivPoisonMiss(missPct), 1, 1, dur,
                    BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_DEHANCER, 0, true, false, false);
            }
        }
    }

    public class DeceiveStealth : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Deceive",
            BuffTextureName = "Jester_ManiacalCloak2.dds",
        };

        private Fade fade;

        public override void OnActivate()
        {
            SetStealthed(owner, true);
            fade = PushCharacterFade(owner, 0.2f, 0);
        }

        public override void OnDeactivate(bool expired)
        {
            SetStealthed(owner, false);
            if (fade != null)
            {
                PopCharacterFade(owner, fade);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource == DamageSource.DAMAGE_SOURCE_ATTACK)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellVars.CastingBreaksStealth)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }
    }

    public class DeceiveCritBonus : BuffScript
    {
        private readonly float critMultiplier;

        public DeceiveCritBonus(float critMultiplier = 1.4f) => this.critMultiplier = critMultiplier;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "DeceiveCritBonus",
            BuffTextureName = "Jester_ManiacalCloak2.dds",
        };

        public override void OnUpdateStats()
        {
            IncFlatCritChanceMod(owner, 1.0f);
            // Normal crit is 2.0x; adjust delta so Deceive crits for 1.4/1.6/1.8/2.0/2.2x
            IncFlatCritDamageMod(owner, critMultiplier - 2.0f);
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource, ref HitResult hitResult)
        {
            if (damageSource != DamageSource.DAMAGE_SOURCE_ATTACK) return;
            hitResult = HitResult.HIT_Critical;
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class JackInTheBoxBrain : BuffScript
    {
        private const float ArmDelay = 2.0f;
        private const float TriggerRadius = 300f;
        private const float AttackRadius = 425f;
        private const float FireInterval = 0.55f;
        private const float ActiveDuration = 5.0f;

        private readonly float shotDamage;
        private readonly float fearDuration;
        private float spawnTime;
        private bool armed;
        private bool triggered;
        private float triggerTime;
        private float lastShotTime;

        public JackInTheBoxBrain(float shotDamage = 35f, float fearDuration = 0.5f)
        {
            this.shotDamage = shotDamage;
            this.fearDuration = fearDuration;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "JackInTheBox",
            BuffTextureName = "Jester_DeathWard.dds",
        };

        public override void OnActivate()
        {
            spawnTime = GetGameTime();
            SetCanMove(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetStealthed(owner, false);
            if (!IsDead(owner))
            {
                ApplyDamage(attacker, owner, GetMaxHealth(owner) + 999f, DamageType.DAMAGE_TYPE_TRUE,
                    DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true, attacker);
            }
        }

        public override void OnUpdateActions()
        {
            if (IsDead(owner)) return;
            float now = GetGameTime();

            if (!armed)
            {
                if (now - spawnTime >= ArmDelay)
                {
                    armed = true;
                    SetStealthed(owner, true);
                }
                return;
            }

            if (!triggered)
            {
                var enemies = GetUnitsInArea(attacker, GetUnitPosition(owner), TriggerRadius,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                    default, true);
                if (enemies.Any(u => !IsDead(u) && !ApiFunctionManager.IsWard(u)))
                {
                    triggered = true;
                    triggerTime = now;
                    lastShotTime = now - FireInterval;
                    SetStealthed(owner, false);

                    SpellEffectCreate(out _, out _, "JackintheboxPoof.troy", default, GetTeamID_CS(attacker), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default,
                        true, false, false, false, false);

                    foreach (var enemy in enemies)
                    {
                        if (IsDead(enemy) || ApiFunctionManager.IsWard(enemy)) continue;
                        BreakSpellShields(enemy);
                        ApplyFear(attacker, enemy, fearDuration);
                    }
                }
                return;
            }

            if (now - triggerTime >= ActiveDuration)
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }

            if (now - lastShotTime >= FireInterval)
            {
                var target = GetUnitsInArea(attacker, GetUnitPosition(owner), AttackRadius,
                    SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                    default, true)
                    .Where(u => !IsDead(u) && !ApiFunctionManager.IsWard(u))
                    .OrderByDescending(u => u is Champion ? 1 : 0)
                    .ThenBy(u => DistanceBetweenObjects(owner, u))
                    .FirstOrDefault();

                if (target != null)
                {
                    lastShotTime = now;
                    ApplyDamage(attacker, target, shotDamage, DamageType.DAMAGE_TYPE_MAGICAL,
                        DamageSource.DAMAGE_SOURCE_PET, 1, 0, 0, false, false, attacker);
                    SpellEffectCreate(out _, out _, "ShacoBox_hit.troy", default, GetTeamID_CS(attacker), 10, 0,
                        TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default,
                        true, false, false, false, false);
                }
            }
        }
    }

    public class TwoShivPoisonSlow : BuffScript
    {
        private readonly float slowPct;

        public TwoShivPoisonSlow(float slowPct = 0.10f) => this.slowPct = slowPct;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TwoShivPoison",
            BuffTextureName = "Jester_IncrediblyPrecise.dds",
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, -slowPct);
    }

    public class TwoShivPoisonMiss : BuffScript
    {
        private readonly float missPct;

        public TwoShivPoisonMiss(float missPct = 0.20f) => this.missPct = missPct;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "TwoShivPoisonMiss",
            BuffTextureName = "Jester_IncrediblyPrecise.dds",
        };

        public override void OnUpdateStats() => IncFlatMissChanceMod(owner, missPct);
    }

    public class HallucinateVanish : BuffScript
    {
        private readonly float explosionDmg;

        public HallucinateVanish(float explosionDmg = 300f) => this.explosionDmg = explosionDmg;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "HallucinateVanish",
            BuffTextureName = "Jester_HallucinogenBomb.dds",
        };

        public override void OnActivate()
        {
            SetTargetable(owner, false);
            SetInvulnerable(owner, true);
            SetNoRender(owner, true);
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetTargetable(owner, true);
            SetInvulnerable(owner, false);
            SetNoRender(owner, false);
            SetCanMove(owner, true);
            SetCanAttack(owner, true);
            SetCanCast(owner, true);

            if (IsDead(owner) || owner is not ObjAIBase shaco) return;

            Vector3 pos = GetUnitPosition(shaco);
            Vector3 offset = new(75f, 0f, 0f);
            Vector3 clonePos = pos + offset;
            Vector3 realPos = pos - offset;

            TeleportToPosition(shaco, realPos);

            var clone = CloneUnitPet(shaco, nameof(Hallucinate), 18f, clonePos, 0f, 0f, false);
            if (clone != null)
            {
                // Full health would give the copy away.
                IncHealth(clone, GetHealth(shaco) / GetMaxHealth(shaco) * GetMaxHealth(clone) - GetHealth(clone), clone);
                // R commands the clone while it lives; HallucinateClone hands the ultimate back.
                float cooldown = GetSlotSpellCooldownTime(shaco, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots);
                SetSpell(shaco, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.HallucinateGuide));
                SetSlotSpellCooldownTimeVer2(0f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, shaco, false);

                AddBuff(shaco, clone, new HallucinateClone(explosionDmg, GetGameTime() + cooldown), 1, 1, 18f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }
    }

    // Marks the clone for the client. The engine creates it by name, so it takes no arguments.
    public class Hallucinate : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Hallucinate",
            BuffTextureName = "Jester_HallucinogenBomb.dds",
            IsPetDurationBuff = true,
        };
    }

    public class HallucinateClone : BuffScript
    {
        private readonly float explosionDmg;
        private EffectEmitter? fx;
        private readonly float ultimateReadyAt;
        private bool detonated;

        public HallucinateClone(float explosionDmg = 300f, float ultimateReadyAt = 0f)
        {
            this.explosionDmg = explosionDmg;
            this.ultimateReadyAt = ultimateReadyAt;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "Hallucinate",
            BuffTextureName = "Jester_HallucinogenBomb.dds",
        };

        public override void OnActivate()
        {
            // Only his own team may see which one is the copy.
            SpellEffectCreate(out fx, out _, "Jester_Copy.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                GetTeamID_CS(attacker), default, owner, false, owner, default, default, owner, default, default,
                false, false, false, false, false);
        }

        public override void OnPreDealDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            damageAmount *= ApiFunctionManager.IsStructure(target) ? 0.375f : 0.75f;
        }

        public override void OnPreDamage(AttackableUnit target, ref float damageAmount, DamageType damageType, DamageSource damageSource)
        {
            damageAmount *= 1.50f;
        }

        public override void OnDeactivate(bool expired)
        {
            fx?.SetToRemove();
            Detonate();
            SetSpell(attacker, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.HallucinateFull));
            SetSlotSpellCooldownTimeVer2(Math.Max(0f, ultimateReadyAt - GetGameTime()), 3, SpellSlotType.SpellSlots,
                SpellbookType.SPELLBOOK_CHAMPION, attacker, false);
            if (!IsDead(owner))
            {
                // Nothing else removes the clone when its time runs out.
                ApplyDamage(attacker, owner, GetMaxHealth(owner) + 999f, DamageType.DAMAGE_TYPE_TRUE,
                    DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true, attacker);
            }
        }

        public override void OnDeath(ObjAIBase killer, ref bool becomeZombie)
        {
            Detonate();
        }

        private void Detonate()
        {
            if (detonated) return;
            detonated = true;

            Vector3 pos = GetUnitPosition(owner);
            SpellEffectCreate(out _, out _, "Hallucinate_nova.troy", default, GetTeamID_CS(attacker), 10, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos, default, default, pos,
                true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(attacker, pos, 300f,
                SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes,
                default, true))
            {
                if (IsDead(unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, explosionDmg, DamageType.DAMAGE_TYPE_MAGICAL,
                    DamageSource.DAMAGE_SOURCE_SPELLAOE, 1, 0, 0, false, false, attacker);
            }
        }
    }
}

namespace CharScripts
{
    public class CharScriptShaco : CharScript
    {
        public override string? BotCombatStyle => "Assassin";
        public override int[]? BotOffenseOrder => [2, 1, 3];    // E -> W -> R; exclude Q
        public override int[]? BotSkillOrder => [2, 0, 1];      // Max E -> Q -> W
        public override float BotManaReserve => 0.18f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.35f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.Backstab(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1,
                true, false, false, false, false, false);
        }
    }
}
