#nullable enable
using GameServerCore;
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    // Passive slot placeholder (Shurima's Legacy logic lives on Buffs.AzirPassive & CharScriptAzir).
    public class AzirPassive : SpellScript
    {
    }

    // UseSpell triggered when Azir clicks a destroyed turret ruin marker (AzirTowerClicker).
    public class AzirTowerClick : SpellScript
    {
        public override void TargetExecute(AttackableUnit target, SpellMissile? missileNetworkID, ref HitResult hitResult)
        {
            if (owner.Model != "Azir") return;
            Azir.Kit.RaiseSunDisc(owner, target);
        }
    }

    // ---------------- Q: Conquering Sands ----------------
    // All active Servants march to the target point; marching (damage + stacking slow) runs in CharScriptAzir.
    public class AzirQ : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke
            | Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC
            | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear
            | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape;
        public override float BotRange => Azir.Kit.QRange;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot =>
            new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Line, Range: Azir.Kit.QRange, Radius: 100f, Speed: Azir.Kit.QSoldierSpeed, Delay: 0.25f);
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 5) - 1;
            return BaseDamage[rank] + APRatio * Azir.Kit.AP(owner);
        }

        public override Vector2? BotAim(AttackableUnit target)
        {
            if (target == owner)
            {
                // Q+E escape: send soldiers backward away from threats so E can dash to them.
                return owner.Position + Azir.Kit.EscapeDirection(owner) * (Azir.Kit.QRange - 80f);
            }
            return null;
        }

        public override bool? BotWantsCast(AttackableUnit target)
        {
            var s = Azir.Kit.For(owner);
            if (!s.Soldiers.Any(x => !x.Unit.Stats.IsDead)) return false;

            if (target == owner)
            {
                // Defensive Q+E escape prep: only use Q defensively if E is ready with combo mana
                // and no soldier is already in a safe escape position behind Azir.
                var eSpell = owner.Spells[2];
                if (eSpell is null || eSpell.Level <= 0 || eSpell.CurrentCooldown > 0.2f) return false;
                if (owner.Stats.CurrentMana < spell.ManaCost + eSpell.ManaCost) return false;
                if (Azir.Kit.BestEscapeSoldier(owner) is not null) return false;
                foreach (var u in ApiFunctionManager.GetUnitsInRange(owner, 850f, true))
                {
                    if (u is Champion e && e.Team != owner.Team && !e.Stats.IsDead) return true;
                }
                return false;
            }

            if (target.Team == owner.Team) return false;
            float dist = Vector2.Distance(owner.Position, target.Position);
            if (dist > Azir.Kit.QRange) return false;

            // Don't march soldiers into enemy turret crumble range for non-champions.
            if (target is not Champion && Azir.Kit.InEnemyTurretRange(owner, target.Position)) return false;

            // Aggressively reposition soldiers onto champions when no soldier is already in stab range (or to finish/chase).
            bool alreadyInStab = s.Soldiers.Any(x => !x.Unit.Stats.IsDead
                && Vector2.Distance(x.Pos, target.Position) <= Azir.Kit.StabRange - 40f);
            if (target is Champion c)
            {
                float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
                return !alreadyInStab || targetHp <= 0.40f;
            }
            return !alreadyInStab;
        }

        private static readonly float[] BaseDamage = { 75, 105, 135, 165, 195 };
        private const float APRatio = 0.5f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override bool CanCast() => Azir.Kit.For(owner).Soldiers.Any(x => !x.Unit.Stats.IsDead);

        public override void SelfExecute()
        {
            var s = Azir.Kit.For(owner);
            int rank = System.Math.Clamp(level, 1, 5) - 1;
            Vector2 from = owner.Position;
            Vector2 target = GetCastSpellTargetPos(spell).ToVector2();
            Vector2 dir = Azir.Kit.Direction(from, target, Azir.Kit.Facing(owner));
            target = from + dir * System.Math.Min(Vector2.Distance(from, target), Azir.Kit.QRange);
            Vector2 side = new(-dir.Y, dir.X);

            s.QDamaged.Clear();
            s.QSlowStacks.Clear();
            s.QDamage = BaseDamage[rank] + APRatio * Azir.Kit.AP(owner);

            // Soldiers line up side by side at the target, keeping their left-to-right order.
            var soldiers = s.Soldiers.Where(x => !x.Unit.Stats.IsDead)
                .OrderBy(x => Vector2.Dot(x.Pos - from, side)).ToList();
            for (int i = 0; i < soldiers.Count; i++)
            {
                var soldier = soldiers[i];
                Vector2 rawDest = target + side * ((i - (soldiers.Count - 1) / 2f) * Azir.Kit.QSpacing);
                Vector2 dest = Azir.Kit.SnapWalkable(rawDest, 15f);
                soldier.QHits.Clear();
                soldier.WindupRemaining = 0f;
                soldier.PendingTarget = null;
                soldier.Marching = true;
                FaceDirection(soldier.Unit, Azir.Kit.V3(dest));
                soldier.Unit.PlayAnimation("Run", 1f, flags: AnimationFlags.Override);
                Move(soldier.Unit, Azir.Kit.V3(dest), Azir.Kit.QSoldierSpeed, 0, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                    ForceMovementOrdersType.CANCEL_ORDER, Vector2.Distance(soldier.Pos, dest), ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
                Azir.Kit.Fx(owner, "Azir_Base_Q_SoldierMoveIndicator.troy", at: dest, lifetime: 1f);
            }
        }
    }

    // ---------------- E: Shifting Sands ----------------
    // Dash to the Servant nearest the cursor; hits and shield are handled in CharScriptAzir while dashing.
    public class AzirE : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Escape
            | Chronobreak.GameServer.Scripting.CSharp.BotIntent.GapClose
            | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Shield;
        public override float BotRange => Azir.Kit.ERange;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 5) - 1;
            return BaseDamage[rank] + APRatio * Azir.Kit.AP(owner);
        }

        public override Vector2? BotAim(AttackableUnit target) =>
            target == owner ? Azir.Kit.BestEscapeSoldier(owner)?.Pos : null;

        public override bool? BotWantsCast(AttackableUnit target)
        {
            // E is reserved for escaping (standalone or after Q+E repositioning).
            if (target != owner) return false;
            return Azir.Kit.BestEscapeSoldier(owner) is not null;
        }

        private static readonly float[] BaseDamage = { 60, 90, 120, 150, 180 };
        private static readonly float[] BaseShield = { 80, 120, 160, 200, 240 };
        private const float APRatio = 0.4f;
        private const float BonusHealthRatio = 0.15f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        private Azir.Soldier? Pick(Vector2 cursor) => Azir.Kit.For(owner).Soldiers
            .Where(x => !x.Unit.Stats.IsDead && Vector2.Distance(owner.Position, x.Pos) <= Azir.Kit.ERange)
            .OrderBy(x => Vector2.Distance(x.Pos, cursor)).FirstOrDefault();

        public override bool CanCast() => GetCanMove(owner) && Pick(owner.Position) is not null;

        public override void SelfExecute()
        {
            var s = Azir.Kit.For(owner);
            int rank = System.Math.Clamp(level, 1, 5) - 1;
            var soldier = Pick(GetCastSpellTargetPos(spell).ToVector2());
            if (soldier is null)
            {
                return;
            }
            float baseHealth = owner.CharData.BaseHp + owner.Stats.HealthPerLevel * (GetLevel(owner) - 1);
            float bonusHealth = owner.Stats.HealthPoints.Total - baseHealth;
            s.EDamage = BaseDamage[rank] + APRatio * Azir.Kit.AP(owner);
            s.EShield = BaseShield[rank] + BonusHealthRatio * System.Math.Max(0, bonusHealth);
            s.EHits.Clear();

            Vector2 dest = Azir.Kit.SnapWalkable(soldier.Pos, owner.PathfindingRadius + 2f);
            float distance = Vector2.Distance(owner.Position, dest);
            s.Dashing = true;
            s.DashTimeout = Azir.Kit.Now + distance / Azir.Kit.EDashSpeed + 0.5f;
            FaceDirection(owner, Azir.Kit.V3(dest));
            owner.PlayAnimation("Spell3_Dash", 1f, flags: AnimationFlags.Override);
            Azir.Kit.Fx(owner, "Azir_Base_E_SelfDustTrail.troy", owner, lifetime: distance / Azir.Kit.EDashSpeed + 0.3f);
            Move(owner, Azir.Kit.V3(dest), Azir.Kit.EDashSpeed, 0, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, distance, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
        }
    }

    // ---------------- R: Emperor's Divide ----------------
    // 5/6/7 soldiers appear behind Azir and charge forward in a terrain-safe phalanx.
    public class AzirR : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC
            | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Peel
            | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
        public override float BotRange => 350f;
        public override DamageType? BotDamageType => DamageType.DAMAGE_TYPE_MAGICAL;
        public override float? BotDamage(AttackableUnit target)
        {
            int rank = System.Math.Clamp(level, 1, 3) - 1;
            return BaseDamage[rank] + APRatio * Azir.Kit.AP(owner);
        }

        public override Vector2? BotAim(AttackableUnit target)
        {
            if (target != owner) return null;
            Champion? nearest = null;
            float bestD2 = 450f * 450f;
            foreach (var u in ApiFunctionManager.GetUnitsInRange(owner, 450f, true))
            {
                if (u is Champion e && e.Team != owner.Team && !e.Stats.IsDead)
                {
                    float d2 = Vector2.DistanceSquared(owner.Position, e.Position);
                    if (d2 < bestD2) { bestD2 = d2; nearest = e; }
                }
            }
            return nearest?.Position;
        }

        public override bool? BotWantsCast(AttackableUnit target)
        {
            float hpPct = owner.Stats.HealthPoints.Total > 0 ? owner.Stats.CurrentHealth / owner.Stats.HealthPoints.Total : 1f;
            int closeEnemies = 0;
            foreach (var u in ApiFunctionManager.GetUnitsInRange(owner, 380f, true))
            {
                if (u is Champion e && e.Team != owner.Team && !e.Stats.IsDead) closeEnemies++;
            }
            if (closeEnemies == 0) return false;
            if (target == owner) return hpPct < 0.65f || closeEnemies >= 2;
            if (target is not Champion c || c.Team == owner.Team) return false;
            float targetHp = c.Stats.HealthPoints.Total > 0 ? c.Stats.CurrentHealth / c.Stats.HealthPoints.Total : 1f;
            return closeEnemies >= 2 || hpPct < 0.55f || targetHp <= 0.45f;
        }

        private static readonly float[] BaseDamage = { 150, 225, 300 };
        private static readonly int[] SoldierCount = { 5, 6, 7 };
        private static readonly float[] StandTime = { 5, 6, 7 };
        private const float APRatio = 0.6f;

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            var s = Azir.Kit.For(owner);
            int rank = System.Math.Clamp(level, 1, 3) - 1;
            Vector2 from = owner.Position;
            Vector2 dir = Azir.Kit.Direction(from, GetCastSpellTargetPos(spell).ToVector2(), Azir.Kit.Facing(owner));
            Vector2 side = new(-dir.Y, dir.X);

            if (s.Wall is { } old)
            {
                foreach (var fx in old.Capes) fx?.SetToRemove();
                foreach (var u in old.Units)
                    if (!u.Stats.IsDead) ApplyDamage(u, u, 99999, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_INTERNALRAW, 1, 0, 0, true, true);
            }

            int count = SoldierCount[rank];
            var wall = new Azir.Wall
            {
                Start = from - dir * Azir.Kit.WallBehind,
                Dir = dir,
                Side = side,
                HalfWidth = count * Azir.Kit.WallSpacing / 2f,
                Travel = Azir.Kit.WallTravel,
                StandTime = StandTime[rank],
                Damage = BaseDamage[rank] + APRatio * Azir.Kit.AP(owner),
            };

            for (int i = 0; i < count; i++)
            {
                float offset = (i - (count - 1) / 2f) * Azir.Kit.WallSpacing;
                Vector2 rawStart = wall.Start + side * offset;
                Vector2 rawEnd = rawStart + dir * wall.Travel;

                // Keep every soldier strictly on its own straight phalanx ray (never scattering sideways):
                // If rawStart is behind a cliff behind Azir, advance start forward along dir to the first walkable spot;
                // if rawEnd is inside a thick cliff, stop cleanly along dir at the furthest walkable spot.
                Vector2 start = rawStart;
                if (!ApiFunctionManager.IsWalkable(start.X, start.Y, 2f))
                {
                    for (float d = 25f; d <= wall.Travel; d += 25f)
                    {
                        Vector2 probe = rawStart + dir * d;
                        if (ApiFunctionManager.IsWalkable(probe.X, probe.Y, 2f))
                        {
                            start = probe;
                            break;
                        }
                    }
                }
                Vector2 end = Azir.Kit.ResolveRayWalkableDest(start, rawEnd, 2f);
                float marchDist = Vector2.Distance(start, end);

                var unit = AddMinion(owner, "AzirUltSoldier", "AzirUltSoldier", start, owner.Team, owner.SkinID,
                    true, false, false, true, "", true, 1, 0, null, (SpellDataFlags)33554432);
                unit.UpdateMoveOrder(OrderType.Stop);
                FaceDirection(unit, Azir.Kit.V3(start + dir * 200f));
                SpellEffectCreate(out var cape, out var enemyCape, "Azir_Base_R_SoldierCape.troy", "Azir_Base_R_SoldierCape_Enemy.troy",
                    owner.Team, 0, FXFlags.BindDirection, TeamId.TEAM_UNKNOWN, default, default, false, unit, default, default,
                    unit, default, default, false, false, false, false, false);
                wall.Capes.Add(cape);
                if (enemyCape is not null) wall.Capes.Add(enemyCape);

                if (marchDist >= 10f)
                {
                    unit.PlayAnimation("Run", 1f, flags: AnimationFlags.Override);
                    Move(unit, Azir.Kit.V3(end), Azir.Kit.WallSpeed, 0, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                        ForceMovementOrdersType.CANCEL_ORDER, marchDist, ForceMovementOrdersFacing.KEEP_CURRENT_FACING);
                }
                else
                {
                    unit.PlayAnimation("Idle1", 1f);
                }
                wall.Units.Add(unit);
            }
            s.Wall = wall;

            SpellEffectCreate(out _, out _, $"Azir_Base_R_Ult_Cas_0{rank + 1}.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, default, false, default, default, Azir.Kit.V3(from), default, default, default,
                false, false, false, false, false, orientTowards: Azir.Kit.V3(from + dir * 100f));
        }
    }
}

namespace Buffs
{
    public class AzirPassive : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AzirPassive",
            BuffTextureName = "Azir_Passive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        public override void OnUpdateStats()
        {
            float cdr = Azir.Kit.CDR(owner);
            if (cdr > 0f)
            {
                IncPercentAttackSpeedMod(owner, cdr * Azir.Kit.WillOfEmperorASPerCDR);
            }
        }

        public override void OnUpdateActions()
        {
            SetBuffToolTipVar(1, Azir.Kit.CDR(owner) * 100f * Azir.Kit.WillOfEmperorASPerCDR);
        }
    }

    public class AzirPassiveAvailable : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AzirPassiveAvailable",
            BuffTextureName = "Azir_Passive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class AzirPassiveCooldown : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AzirPassiveCooldown",
            BuffTextureName = "Azir_Passive.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };
    }

    public class AzirSunDiscGuard : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AzirSunDiscGuard",
            BuffTextureName = "Azir_Passive.dds",
            NonDispellable = true,
        };

        public override void OnUpdateStats()
        {
            IncFlatArmorMod(owner, Azir.Kit.SunDiscGuardResist);
            IncFlatSpellBlockMod(owner, Azir.Kit.SunDiscGuardResist);
        }
    }

    public class AzirQSlow : BuffScript
    {
        private readonly float slow;
        public AzirQSlow(float slow = 0) { this.slow = slow; }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AzirQSlow",
            BuffTextureName = "Azir_Q.dds",
            AutoBuffActivateEffect = new[] { "GLOBAL_SLOW.TROY", },
            PopupMessage = new[] { "game_floatingtext_Slowed", },
        };

        public override void OnUpdateStats() => IncPercentMultiplicativeMovementSpeedMod(owner, -slow);
    }

    public class AzirEKnockup : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AzirEKnockup",
            BuffTextureName = "Azir_E.dds",
            PopupMessage = new[] { "game_floatingtext_Knockup", },
        };

        public override void OnActivate()
        {
            Vector3 bouncePos = GetRandomPointInAreaUnit(owner, 10, 10);
            Move(owner, bouncePos, 10, 20, 0, ForceMovementType.FURTHEST_WITHIN_RANGE,
                ForceMovementOrdersType.CANCEL_ORDER, 10, ForceMovementOrdersFacing.FACE_MOVEMENT_DIRECTION);
            ApplyAssistMarker(attacker, owner, 10);
            OnUpdateStats();
        }

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            SetCanCast(owner, false);
            SetCanMove(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            SetCanCast(owner, true);
            SetCanMove(owner, true);
        }
    }

    public class AzirEShield : BuffScript
    {
        private readonly float amount;
        private Shield? shield;
        private EffectEmitter? fx;
        public AzirEShield(float amount = 0) { this.amount = amount; }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AzirEShield",
            BuffTextureName = "Azir_E.dds",
        };

        public override void OnActivate()
        {
            shield = AddShield((ObjAIBase)owner, owner, amount, true, true);
            fx = Azir.Kit.Fx((ObjAIBase)owner, "Azir_Base_E_Shield.troy", owner, lifetime: Azir.Kit.EShieldDuration);
        }

        public override void OnDeactivate(bool expired)
        {
            if (shield is not null) RemoveShield(owner, shield);
            fx?.SetToRemove();
        }
    }

    public class AzirRBump : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AzirRBump",
            BuffTextureName = "Azir_R.dds",
        };

        public override void OnActivate() => OnUpdateStats();

        public override void OnUpdateStats()
        {
            SetCanAttack(owner, false);
            SetCanMove(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetCanAttack(owner, true);
            SetCanMove(owner, true);
        }
    }

    public class AzirRHaste : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "AzirRHaste",
            BuffTextureName = "Azir_R.dds",
            AutoBuffActivateEffect = new[] { "Azir_base_R_buff.troy", },
        };

        public override void OnUpdateStats() => IncPercentMovementSpeedMod(owner, Azir.Kit.WallHaste);
    }
}
