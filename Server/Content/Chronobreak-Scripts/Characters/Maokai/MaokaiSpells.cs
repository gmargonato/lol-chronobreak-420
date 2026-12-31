using Chronobreak.GameServer.GameObjects.SpellNS;
// Patch 4.20 Gold Standard implementation for Maokai (4.11 Vengeful Maelstrom rework).
// Verified against 4.20 INI data (MaokaiTrunkLine.ini, MaokaiUnstableGrowth.ini,
// MaokaiSapling2.ini, MaokaiDrain3.ini + ExtraSpells) and fontconfig_en_US.txt.
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public static class MaokaiKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral;

        public const SpellDataFlags AllChamps =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes;

        public const SpellDataFlags AlliedChamps =
            SpellDataFlags.AffectFriends | SpellDataFlags.AffectHeroes;

        public static void ApplyArcaneSmashHit(ObjAIBase maokai, AttackableUnit unit, int rank, bool knockBack)
        {
            if (unit == null || unit == maokai || IsDead(unit))
            {
                return;
            }
            // Prevent double-hitting the same unit with both close slam and shockwave.
            if (GetBuffCountFromCaster(unit, maokai, nameof(Buffs.MaokaiTrunkLineHitGate)) > 0)
            {
                return;
            }
            AddBuff(maokai, unit, new Buffs.MaokaiTrunkLineHitGate(), 1, 1, 0.5f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            var data = maokai.Spells.Q.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(maokai) * data.Coefficient;
            float slowPercent = data.Effect3Amount[rank] / 100f;
            float slowDuration = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 1.5f;

            BreakSpellShields(unit);
            ApplyDamage(maokai, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, maokai);

            if (IsDead(unit))
            {
                return;
            }

            if (knockBack)
            {
                MoveAway(unit, maokai.Position3D, 450f, 15f, 150f, 0f,
                    ForceMovementType.FURTHEST_WITHIN_RANGE, ForceMovementOrdersType.CANCEL_ORDER, 150f);
            }

            AddBuff(maokai, unit, new Buffs.MaokaiTrunkLineSlow(-slowPercent), 1, 1, slowDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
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

    // Q — Arcane Smash. Close knockback + shockwave missile; magic damage + slow.
    public class MaokaiTrunkLine : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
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

            SpellEffectCreate(out _, out _, "Maokai_Base_Q_Cas.troy", default, owner.Team, 250, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            // Immediate close knockback & damage within 250 units.
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, 250f, MaokaiKit.Enemies, default, true))
            {
                MaokaiKit.ApplyArcaneSmashHit(owner, unit, rank, knockBack: true);
            }

            // Launch ExtraSpell1 = MaokaiTrunkLineMissile (slot 0) along cast direction.
            Vector3 dir = targetPos - owner.Position3D;
            dir.Y = 0;
            if (dir.LengthSquared() < 0.01f) dir = owner.Direction;
            Vector3 endPos = owner.Position3D + Vector3.Normalize(dir) * 600f;
            SpellCast(owner, default, endPos, endPos, 0, SpellSlotType.ExtraSlots, rank, true, false, false, false, false, false);
        }
    }

    public class MaokaiTrunkLineMissile : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || target.Team == owner.Team || IsDead(target))
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, 0, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 5);
            MaokaiKit.ApplyArcaneSmashHit(owner, target, rank, knockBack: false);
        }
    }

    // W — Twisted Advance. Untargetable dash to enemy -> % max HP magic damage + root.
    public class MaokaiUnstableGrowth : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => GetMaxHealth(target, PrimaryAbilityResourceType.MANA) * (spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient) / 100f;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Untargetable;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // Breaks spell shields when he arrives, not at the cast.
            DoesntBreakShields = true,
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
            AddBuff(owner, owner, new Buffs.MaokaiUnstableGrowthDash(target, rank), 1, 1, 2.0f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // E — Sapling Toss. Lobbed sapling: landing dmg + 35s chasing sapling -> AoE explosion + 50% slow.
    public class MaokaiSapling2 : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect1Amount[System.Math.Clamp(level, 1, 5)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        // The sapling flies a fixed 0.85 s whatever the distance.
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Speed: Chronobreak.GameServer.Scripting.CSharp.BotShot.Instant, Delay: 1.1f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            float range = data.CastRange[rank] > 0 ? data.CastRange[rank] : 1100f;
            float dist = DistanceBetweenPoints(owner.Position3D, targetPos);
            if (dist > range)
            {
                Vector3 dir = Vector3.Normalize(targetPos - owner.Position3D);
                targetPos = owner.Position3D + dir * range;
                dist = range;
            }

            Minion landingMarker = SpawnMinion(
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
            SetTargetable(landingMarker, false);
            SetInvulnerable(landingMarker, true);
            SetNoRender(landingMarker, true);

            // ExtraSpell3 throws the real sapling missile at the spot; it lands when that arrives.
            SpellCast(owner, landingMarker, targetPos, targetPos, 2, SpellSlotType.ExtraSlots, rank, true, true, false, false, false, false);
        }
    }

    public class MaokaiSapling2Boom : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void OnMissileEnd(SpellMissile missile)
        {
            if (missile.CastInfo.Target?.Unit is { } marker)
            {
                Land(marker, System.Math.Clamp(missile.CastInfo.SpellLevel, 1, 5));
            }
        }

        private void Land(AttackableUnit marker, int rank)
        {
            Vector3 pos = marker.Position3D;
            var data = owner.Spells.E.Data;
            float landingDmg = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float lifeDuration = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 35f;

            SpellEffectCreate(out _, out _, "Maokai_Base_E_Explo.troy", default, owner.Team, 225, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, pos, default, default, default, true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(owner, pos, 225f, MaokaiKit.Enemies, default, true))
            {
                if (unit == owner || IsDead(unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(owner, unit, landingDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, owner);
            }

            Minion sapling = SpawnMinion(
                "Sapling",
                "MaokaiSproutling",
                "idle.lua",
                pos,
                owner.Team,
                false,
                true,
                false,
                true,
                true,
                true,
                0f,
                false,
                false,
                owner as Champion);
            SetTargetable(sapling, false);
            SetInvulnerable(sapling, true);
            AddBuff(owner, sapling, new Buffs.MaokaiSaplingAI(rank), 1, 1, lifeDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);

            MaokaiKit.KillUnit(marker, owner);
        }
    }

    // R — Vengeful Maelstrom (4.11 rework: mobile 20% DR aura centered on Maokai, up to 10s, releases stored dmg on end).
    public class MaokaiDrain3 : SpellScript
    {
        public override float? BotDamage(AttackableUnit target) => spell.Data.Effect3Amount[System.Math.Clamp(level, 1, 3)] + GetFlatMagicDamageMod(owner) * spell.Data.Coefficient;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override BotToggle BotToggle => new(HasBuff(owner, nameof(Buffs.MaokaiDrain3)), 475f);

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
            float maxDuration = data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 10f;
            AddBuff(owner, owner, new Buffs.MaokaiDrain3(rank), 1, 1, maxDuration,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // ExtraSpell4 — MaokaiDrain3Toggle: the R slot holds this while the aura is up, so turning it off costs nothing.
    public class MaokaiDrain3Toggle : SpellScript
    {
        public override BotToggle BotToggle => new(HasBuff(owner, nameof(Buffs.MaokaiDrain3)), 475f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.MaokaiDrain3)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.MaokaiDrain3), owner);
            }
        }
    }

    // ExtraSpell2 — MaokaiSapMagicMelee (empowered passive heal basic attack override).
    public class MaokaiSapMagicMelee : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == null || IsDead(target))
            {
                return;
            }
            ApplyDamage(owner, target, GetTotalAttackDamage(owner), DamageType.DAMAGE_TYPE_PHYSICAL,
                DamageSource.DAMAGE_SOURCE_ATTACK, 1, 0, 1, false, false, owner);
        }
    }

    public class MaokaiSapMagicPass : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    // Passive — Sap Magic (5 nearby spell casts -> next AA heals 7% max HP).
    public class MaokaiSapMagicPass : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MaokaiSapMagicPass",
            BuffTextureName = "Maokai_Passive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private int charges;
        private float lastSensorPulse;
        private EffectEmitter? readyFx;

        public void AddCharge()
        {
            if (charges >= 5) return;
            charges++;
            if (charges >= 5 && readyFx == null && owner is ObjAIBase maokai)
            {
                SpellEffectCreate(out readyFx, out _, "Maokai_Base_P_active.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, maokai, false, maokai, default, default, maokai, default, default, false, false, false, false, false);
            }
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase maokai || IsDead(maokai))
            {
                return;
            }
            float now = GetGameTime();
            if (now - lastSensorPulse < 0.5f)
            {
                return;
            }
            lastSensorPulse = now;

            foreach (var champ in GetUnitsInArea(maokai, maokai.Position3D, 1400f, Spells.MaokaiKit.AllChamps, default, true))
            {
                if (IsDead(champ)) continue;
                AddBuff(maokai, champ, new MaokaiSapMagicSensor(this), 1, 1, 1.0f,
                    BuffAddType.RENEW_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }

        public override void OnHitUnit(AttackableUnit target, ref float damageAmount, DamageType damageType,
            DamageSource damageSource, ref HitResult hitResult)
        {
            if (charges < 5 || target == null || IsDead(target) || hitResult is HitResult.HIT_Dodge or HitResult.HIT_Miss)
            {
                return;
            }
            if (target is BaseTurret || target is Chronobreak.GameServer.GameObjects.AttackableUnits.Buildings.ObjBuilding)
            {
                return;
            }
            charges = 0;
            if (readyFx != null)
            {
                SpellEffectRemove(readyFx);
                readyFx = null;
            }
            float heal = GetMaxHealth(owner, PrimaryAbilityResourceType.MANA) * 0.07f;
            IncHealth(owner, heal, owner);
            SpellEffectCreate(out _, out _, "Maokai_Heal.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
        }
    }

    public class MaokaiSapMagicSensor : BuffScript
    {
        private readonly MaokaiSapMagicPass? passive;

        public MaokaiSapMagicSensor(MaokaiSapMagicPass? passive = null)
        {
            this.passive = passive;
        }

        public override void OnSpellCast(Spell spell, string spellName, SpellScriptMetadata spellVars)
        {
            if (spellVars != null && !spellVars.TriggersSpellCasts)
            {
                return;
            }
            passive?.AddCharge();
        }
    }

    public class MaokaiTrunkLineHitGate : BuffScript
    {
    }

    public class MaokaiTrunkLineSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Maokai_Base_Q_Tar.troy" },
            BuffName = "MaokaiTrunkLine",
            BuffTextureName = "Maokai_Q.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        private readonly float slowMod;

        public MaokaiTrunkLineSlow(float slowMod = -0.2f)
        {
            this.slowMod = slowMod;
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slowMod);
        }
    }

    // W — Twisted Advance untargetable dash + arrival % max HP damage & root.
    public class MaokaiUnstableGrowthDash : BuffScript
    {
        private readonly AttackableUnit dashTarget;
        private readonly int rank;
        private bool arrived;
        private EffectEmitter? travelFx;

        public MaokaiUnstableGrowthDash(AttackableUnit dashTarget, int rank = 1)
        {
            this.dashTarget = dashTarget;
            this.rank = rank;
        }

        public override void OnActivate()
        {
            SetTargetable(owner, false);
            SetGhosted(owner, true);
            Lock();
            // Stretched to a second: at its own speed the roll ends underground long before he arrives.
            PlayAnimation("Spell2c_BASE", 1f, owner, true, true, true);
            SpellEffectCreate(out travelFx, out _, "Maokai_Base_W_mis.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);

            // Follow dash crosses walls and turrets smoothly without snapping back on intermediate ticks.
            if (dashTarget != null && !IsDead(dashTarget))
            {
                FaceTarget();
                MoveToUnit(owner, dashTarget, 1300f, 0f, ForceMovementOrdersType.CANCEL_ORDER, 0f, 2000f, 0f, 0f);
            }
        }

        public override void OnUpdateStats()
        {
            Lock();
        }

        // Nothing else can be done mid-travel. These flags end with the buff.
        private void Lock()
        {
            SetCanMove(owner, false);
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
        }

        private void FaceTarget()
        {
            if (dashTarget == null)
            {
                return;
            }
            Vector3 delta = dashTarget.Position3D - owner.Position3D;
            delta.Y = 0;
            if (delta.LengthSquared() > 0.01f)
            {
                owner.FaceDirection(Vector3.Normalize(delta));
            }
        }

        public override void OnUpdateActions()
        {
            if (arrived || dashTarget == null || IsDead(dashTarget) || IsDead(owner))
            {
                StopMoveBlock(owner);
                SpellBuffRemoveCurrent(owner);
                return;
            }

            FaceTarget();

            float reach = owner.PathfindingRadius + dashTarget.PathfindingRadius + 30f;
            Vector3 delta = dashTarget.Position3D - owner.Position3D;
            delta.Y = 0;
            if (delta.Length() <= reach)
            {
                CompleteArrival();
            }
            else if (owner.MovementParameters == null)
            {
                // Dash ended without reaching the target (e.g. max follow distance exceeded).
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnMoveSuccess()
        {
            if (arrived || dashTarget == null || IsDead(dashTarget) || IsDead(owner))
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            float reach = owner.PathfindingRadius + dashTarget.PathfindingRadius + 60f;
            Vector3 delta = dashTarget.Position3D - owner.Position3D;
            delta.Y = 0;
            if (delta.Length() <= reach)
            {
                CompleteArrival();
            }
            else
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        public override void OnMoveEnd()
        {
            if (!arrived)
            {
                SpellBuffRemoveCurrent(owner);
            }
        }

        private void CompleteArrival()
        {
            if (arrived)
            {
                return;
            }
            arrived = true;
            TeleportToPosition(owner, dashTarget.Position3D);
            OnArrive();
            SpellBuffRemoveCurrent(owner);
        }

        public override void OnDeactivate(bool expired)
        {
            if (travelFx != null) SpellEffectRemove(travelFx);
            StopMoveBlock(owner);
            // If aborted or expired while crossing terrain/turret, exit to the nearest walkable spot.
            if (!arrived && !IsDead(owner))
            {
                TeleportToPosition(owner, owner.Position3D);
            }
            SetTargetable(owner, true);
            SetGhosted(owner, false);
            owner.StopAnimation("Spell2c_BASE", false, false, true);
            if (arrived && !IsDead(owner))
            {
                PlayAnimation("Spell2b", 0.25f, owner, false, true, false);
            }
        }

        private void OnArrive()
        {
            if (owner is not ObjAIBase maokai || !ApiFunctionManager.IsValidEnemyTarget(maokai, dashTarget))
            {
                return;
            }
            var data = maokai.Spells.W.Data;
            int r = System.Math.Clamp(rank, 1, 5);
            // Effect1Amount = 9/10/11/12/13%, Coefficient = 0.03 (% per 1 AP -> 3% per 100 AP).
            float pctMaxHp = (data.Effect1Amount[r] + GetFlatMagicDamageMod(maokai) * data.Coefficient) / 100f;
            float damage = GetMaxHealth(dashTarget, PrimaryAbilityResourceType.MANA) * pctMaxHp;
            if (dashTarget is not Champion)
            {
                float cap = data.Effect3Amount[r] > 0 ? data.Effect3Amount[r] : 300f;
                damage = System.Math.Min(damage, cap);
            }
            float rootDuration = data.Effect2Amount[r] > 0 ? data.Effect2Amount[r] : 1f;

            BreakSpellShields(dashTarget);
            ApplyDamage(maokai, dashTarget, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, maokai);
            if (!IsDead(dashTarget))
            {
                AddBuff(maokai, dashTarget, new MaokaiUnstableGrowthRoot(), 1, 1, rootDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.SNARE, 0, true, false, false);
            }
        }
    }

    public class MaokaiUnstableGrowthRoot : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Maokai_Base_W_Tar.troy" },
            BuffName = "MaokaiUnstableGrowthRoot",
            BuffTextureName = "Maokai_W.dds",
            PopupMessage = new[] { "game_floatingtext_Snared" },
        };

        public override void OnActivate() => SetRooted(owner, true);
        public override void OnDeactivate(bool expired) => SetRooted(owner, false);
        public override void OnUpdateStats() => SetRooted(owner, true);
    }

    // E — the landed sapling: stands, then chases the nearest enemy and bursts.
    public class MaokaiSaplingAI : BuffScript
    {
        private readonly int rank;
        private AttackableUnit? chaseTarget;
        private float chaseStarted;
        private bool exploded;
        private Region? visionBubble;

        public MaokaiSaplingAI(int rank = 1)
        {
            this.rank = rank;
        }

        public override void OnActivate()
        {
            visionBubble = AddUnitPerceptionBubble(attacker.Team, 500f, owner, 35f, default, attacker, false);
        }

        public override void OnUpdateActions()
        {
            if (exploded || IsDead(owner)) return;
            float now = GetGameTime();

            if (chaseTarget == null || IsDead(chaseTarget))
            {
                if (chaseTarget != null)
                {
                    chaseTarget = null;
                    StopMoveBlock(owner);
                    UnlockAnimation(owner, false);
                }
                float bestDist = float.MaxValue;
                foreach (var unit in GetUnitsInArea(attacker, owner.Position3D, 500f, Spells.MaokaiKit.Enemies, default, true))
                {
                    if (unit == attacker || IsDead(unit) || ApiFunctionManager.IsWard(unit)) continue;
                    float d = DistanceBetweenObjects(owner, unit);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        chaseTarget = unit;
                    }
                }
                if (chaseTarget != null)
                {
                    chaseStarted = now;
                    // A followed dash, so the client sees it run instead of jumping from spot to spot.
                    MoveToUnit(owner, chaseTarget, 450f, 0f, ForceMovementOrdersType.CANCEL_ORDER, 0f, 0f, 0f, 0f);
                    PlayAnimation("Run", 0, owner, true, true, false);
                }
                return;
            }

            // Chase target for up to 2.5s; explode within 150 range.
            Vector3 delta = chaseTarget.Position3D - owner.Position3D;
            delta.Y = 0;
            if (delta.Length() <= 150f || now - chaseStarted >= 2.5f)
            {
                Explode();
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (visionBubble != null) RemovePerceptionBubble(visionBubble);
            Spells.MaokaiKit.KillUnit(owner, attacker);
        }

        private void Explode()
        {
            if (exploded) return;
            exploded = true;
            int r = System.Math.Clamp(rank, 1, 5);
            var data = attacker.Spells.E.Data;
            float boomDmg = data.Effect2Amount[r] + GetFlatMagicDamageMod(attacker) * data.Coefficient2;
            float slowPercent = (data.Effect5Amount[r] > 0 ? data.Effect5Amount[r] : 50f) / 100f;
            float slowDuration = data.Effect3Amount[r] > 0 ? data.Effect3Amount[r] : 1f;

            SpellEffectCreate(out _, out _, "Maokai_Base_E_Tar.troy", default, attacker.Team, 225, 0,
                TeamId.TEAM_UNKNOWN, default, attacker, false, default, default, owner.Position3D, default, default, default, true, false, false, false, false);
            StopMoveBlock(owner);
            SetNoRender(owner, true);

            foreach (var unit in GetUnitsInArea(attacker, owner.Position3D, 225f, Spells.MaokaiKit.Enemies, default, true))
            {
                if (unit == attacker || IsDead(unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, boomDmg, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, attacker);
                if (!IsDead(unit))
                {
                    AddBuff(attacker, unit, new MaokaiSaplingSlow(-slowPercent), 1, 1, slowDuration,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class MaokaiSaplingSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MaokaiSaplingSlow",
            BuffTextureName = "Maokai_E.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        private readonly float slowMod;

        public MaokaiSaplingSlow(float slowMod = -0.5f)
        {
            this.slowMod = slowMod;
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slowMod);
        }
    }

    // R — Vengeful Maelstrom mobile aura centered on Maokai (20% non-turret DR, stores 2x absorbed damage, bursts on end).
    public class MaokaiDrain3 : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MaokaiDrain3",
            BuffTextureName = "Maokai_R.dds",
        };

        private readonly int rank;
        private float storedBonusDamage;
        private float maxStoredDamage;
        private float manaDrainPerSec;
        private float drFraction;
        private float lastTick;
        private EffectEmitter? auraFx;
        private EffectEmitter? ringFx;
        private EffectEmitter? enemyRingFx;

        public MaokaiDrain3(int rank = 1)
        {
            this.rank = rank;
        }

        public void RecordMitigatedDamage(float mitigated)
        {
            if (mitigated <= 0f) return;
            storedBonusDamage = System.Math.Min(maxStoredDamage, storedBonusDamage + mitigated * 2f);
        }

        public override void OnActivate()
        {
            if (owner is not ObjAIBase maokai) return;
            int r = System.Math.Clamp(rank, 1, 3);
            var data = maokai.Spells.R.Data;
            drFraction = (data.Effect1Amount[r] > 0 ? data.Effect1Amount[r] : 20f) / 100f;
            manaDrainPerSec = data.Effect4Amount[r] > 0 ? data.Effect4Amount[r] : 30f;
            maxStoredDamage = data.Effect5Amount[r] > 0 ? data.Effect5Amount[r] : (100f + (r - 1) * 50f);
            lastTick = GetGameTime();

            SpellEffectCreate(out auraFx, out _, "Maokai_Base_R_Aura.troy", default, maokai.Team, 475, 0,
                TeamId.TEAM_UNKNOWN, default, maokai, false, maokai, default, default, maokai, default, default, false, false, false, false, false);

            // The edge of the area: blue to his team, red to the enemy.
            SpellEffectCreate(out ringFx, out enemyRingFx, "Maokai_Base_R_TeamID_Blue.troy", "Maokai_Base_R_TeamID_Red.troy", maokai.Team, 475, 0,
                TeamId.TEAM_UNKNOWN, default, maokai, false, maokai, default, default, maokai, default, default, false, false, false, false, false);

            SetSpell(maokai, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.MaokaiDrain3Toggle));
            SetSlotSpellCooldownTime(maokai, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0.5f);
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase maokai || IsDead(maokai))
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            float now = GetGameTime();
            if (now - lastTick < 0.25f)
            {
                return;
            }
            lastTick = now;

            // Drain 30 mana/s (7.5 per 0.25s).
            float drain = manaDrainPerSec * 0.25f;
            if (GetPAR(maokai, PrimaryAbilityResourceType.MANA) < drain)
            {
                SpellBuffRemoveCurrent(maokai);
                return;
            }
            IncPAR(maokai, -drain, PrimaryAbilityResourceType.MANA);

            // Apply 20% DR aura buff to Maokai and allied champions within 475 radius.
            foreach (var ally in GetUnitsInArea(maokai, maokai.Position3D, 475f, Spells.MaokaiKit.AlliedChamps, default, true))
            {
                if (IsDead(ally)) continue;
                AddBuff(maokai, ally, new MaokaiDrain3Defense(this, drFraction), 1, 1, 0.5f,
                    BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (auraFx != null) SpellEffectRemove(auraFx);
            if (ringFx != null) SpellEffectRemove(ringFx);
            if (enemyRingFx != null) SpellEffectRemove(enemyRingFx);
            if (owner is not ObjAIBase maokai) return;

            int r = System.Math.Clamp(rank, 1, 3);
            var data = maokai.Spells.R.Data;
            float burstDamage = data.Effect3Amount[r] + GetFlatMagicDamageMod(maokai) * data.Coefficient + storedBonusDamage;

            SpellEffectCreate(out _, out _, "Maokai_Base_R_Explo.troy", default, maokai.Team, 475, 0,
                TeamId.TEAM_UNKNOWN, default, maokai, false, default, default, maokai.Position3D, default, default, default, true, false, false, false, false);

            foreach (var unit in GetUnitsInArea(maokai, maokai.Position3D, 475f, Spells.MaokaiKit.Enemies, default, true))
            {
                if (unit == maokai || IsDead(unit)) continue;
                BreakSpellShields(unit);
                ApplyDamage(maokai, unit, burstDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, maokai);
            }

            SetSpell(maokai, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, nameof(Spells.MaokaiDrain3));
            float baseCd = data.Cooldown[r] > 0 ? data.Cooldown[r] : (40f - (r - 1) * 10f);
            float cdr = System.Math.Clamp(-GetPercentCooldownMod(maokai), 0f, 0.4f);
            SetSlotSpellCooldownTime(maokai, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, baseCd * (1f - cdr));
        }
    }

    public class MaokaiDrain3Defense : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "MaokaiDrain3Defense",
            BuffTextureName = "Maokai_R.dds",
            OnPreDamagePriority = 4,
        };

        private readonly MaokaiDrain3? source;
        private readonly float drFraction;

        public MaokaiDrain3Defense(MaokaiDrain3? source = null, float drFraction = 0.2f)
        {
            this.source = source;
            this.drFraction = drFraction;
        }

        // A listener, not OnPreDamage: the reduction depends on who is dealing the damage.
        public override void OnActivate()
        {
            ApiEventManager.OnPreTakeDamage.AddListener(this, owner, Reduce);
        }

        public override void OnDeactivate(bool expired)
        {
            ApiEventManager.OnPreTakeDamage.RemoveListener(this);
        }

        private void Reduce(DamageData data)
        {
            if (data.Damage <= 0f || data.DamageType == DamageType.DAMAGE_TYPE_TRUE || data.Attacker is BaseTurret)
            {
                return;
            }
            float mitigated = data.Damage * drFraction;
            data.Damage -= mitigated;
            source?.RecordMitigatedDamage(mitigated);
        }
    }
}

namespace CharScripts
{
    public class CharScriptMaokai : CharScript
    {
        public override string? BotCombatStyle => "Tank";
        public override int[]? BotOffenseOrder => [1, 0, 2, 3]; // W -> Q -> E -> R
        public override int[]? BotSkillOrder => [0, 1, 2];      // Max Q -> W -> E
        public override float BotManaReserve => 0.20f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.26f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.MaokaiSapMagicPass(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
