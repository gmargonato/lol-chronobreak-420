// Patch 4.20 Gold Standard implementation for Cassiopeia (4.16 Aspect of the Serpent rework).
// Verified against 4.20 INI data (CassiopeiaNoxiousBlast.ini, CassiopeiaMiasma.ini,
// CassiopeiaTwinFang.ini, CassiopeiaPetrifyingGaze.ini) and fontconfig_en_US.txt.
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    public static class CassiopeiaKit
    {
        public const SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes | SpellDataFlags.AffectMinions | SpellDataFlags.AffectNeutral;

        public const SpellDataFlags EnemyChamps =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectHeroes;

        public static bool IsPoisoned(AttackableUnit unit)
        {
            if (unit == null || IsDead(unit))
            {
                return false;
            }
            return HasBuffOfType(unit, BuffType.POISON)
                || GetBuffCountFromAll(unit, nameof(Buffs.CassiopeiaNoxiousBlast)) > 0
                || GetBuffCountFromAll(unit, nameof(Buffs.CassiopeiaMiasma)) > 0;
        }

        public static void AddSerpentStacks(ObjAIBase cass, int count = 1)
        {
            if (cass == null || IsDead(cass) || count <= 0)
            {
                return;
            }
            Buffs.CassiopeiaDeadlyCadence.AddStacksFor(cass.NetId, count);
        }

        public static int GetSerpentStacks(ObjAIBase cass)
        {
            if (cass == null)
            {
                return 0;
            }
            return Buffs.CassiopeiaDeadlyCadence.GetStacksFor(cass.NetId);
        }

        public static void KillDummy(AttackableUnit unit, ObjAIBase killer)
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

    // Q — Noxious Blast. Delayed AoE poison + MS burst when hitting an enemy champion.
    public class CassiopeiaNoxiousBlast : SpellScript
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
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            float range = data.CastRange[rank] > 0 ? data.CastRange[rank] : 850f;
            float dist = DistanceBetweenPoints(owner.Position3D, targetPos);
            if (dist > range)
            {
                Vector3 dir = Vector3.Normalize(targetPos - owner.Position3D);
                targetPos = owner.Position3D + dir * range;
            }

            float totalDamage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float msPercent = data.Effect2Amount[rank] / 100f;
            float duration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 3f;
            float radius = data.CastRadius[rank] > 0 ? data.CastRadius[rank] : 130f;

            Minion marker = SpawnMinion(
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
            SetTargetable(marker, false);
            SetInvulnerable(marker, true);
            SetNoRender(marker, true);

            AddBuff(owner, marker, new Buffs.CassiopeiaNoxiousBlastZone(totalDamage, msPercent, duration, radius),
                1, 1, 0.4f, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // W — Miasma. Expanding toxic cloud that continually poisons and slows enemies inside.
    public class CassiopeiaMiasma : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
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
            float range = data.CastRange[rank] > 0 ? data.CastRange[rank] : 850f;
            float dist = DistanceBetweenPoints(owner.Position3D, targetPos);
            if (dist > range)
            {
                Vector3 dir = Vector3.Normalize(targetPos - owner.Position3D);
                targetPos = owner.Position3D + dir * range;
            }

            float dps = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slowPercent = data.Effect2Amount[rank] / 100f;
            float poisonDuration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 2f;
            float cloudDuration = data.Effect4Amount[rank] > 0 ? data.Effect4Amount[rank] : 7f;

            SpellEffectCreate(out _, out _, "Cassiopeia_Base_W_Miasma_cas.troy", default, owner.Team, 200, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            Minion cloud = SpawnMinion(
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
            SetTargetable(cloud, false);
            SetInvulnerable(cloud, true);
            SetNoRender(cloud, true);

            AddBuff(owner, cloud, new Buffs.CassiopeiaMiasmaZone(dps, slowPercent, poisonDuration, cloudDuration),
                1, 1, cloudDuration, BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
        }
    }

    // E — Twin Fang. Single-target nuke; resets CD to 0.5s vs poisoned, refunds mana on kill, heals at 75+ stacks.
    public class CassiopeiaTwinFang : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        private float Damage(int rank)
        {
            // 4.20 Twin Fang AP ratio is stored in Effect2Amount (0.40/0.45/0.50/0.55/0.60).
            float apRatio = spell.Data.Effect2Amount[rank] > 0 ? spell.Data.Effect2Amount[rank] : 0.4f;
            return spell.Data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * apRatio;
        }

        // Bots: wait for poison (0.5 s cooldown) unless this kills. Last hits on minions stay as they are.
        public override bool? BotWantsCast(AttackableUnit target)
        {
            if (target is not (Champion or NeutralMinion) || CassiopeiaKit.IsPoisoned(target)) return null;
            float resist = System.Math.Max(0f, target.Stats.MagicResist.Total);
            return Damage(System.Math.Clamp(spell.Level, 1, 5)) * 100f / (100f + resist) >= target.Stats.CurrentHealth ? null : false;
        }

        public override SpellScriptMetadata MetaData { get; } = new()
        {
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
            var data = spell.Data;
            float ap = GetFlatMagicDamageMod(owner);
            float damage = Damage(rank);
            bool wasPoisoned = CassiopeiaKit.IsPoisoned(target);

            if (wasPoisoned)
            {
                SetSlotSpellCooldownTime(owner, 2, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots, 0.5f);
            }

            SpellEffectCreate(out _, out _, "Cassiopeia_Base_E_TwinFang_tar.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, target, default, default, target, default, default, true, false, false, false, false);

            ApplyDamage(attacker, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, attacker);

            // Aspect of the Serpent: +1 stack on hitting an enemy champion with Twin Fang.
            if (target is Champion)
            {
                CassiopeiaKit.AddSerpentStacks(owner, 1);
            }

            // 75+ stacks: Twin Fang heals Cassiopeia for 6 + level + 0.10 AP.
            if (CassiopeiaKit.GetSerpentStacks(owner) >= 75)
            {
                float healRatio = data.Effect8Amount[rank] > 0 ? data.Effect8Amount[rank] : 0.1f;
                float heal = 6f + GetLevel(owner) + ap * healRatio;
                IncHealth(owner, heal, owner);
            }

            // Killing an enemy with Twin Fang restores mana cost + 3% of max mana.
            if (IsDead(target))
            {
                float manaCost = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : data.ManaCost[rank];
                const float maxManaPct = 0.03f;
                float refund = manaCost + GetMaxPAR(owner, PrimaryAbilityResourceType.MANA) * maxManaPct;
                IncPAR(owner, refund, PrimaryAbilityResourceType.MANA);
                SpellEffectCreate(out _, out _, "Cassiopeia_Base_Passive_Mana.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            }
        }
    }

    // R — Petrifying Gaze. Cone magic damage; stuns enemies facing Cassiopeia, slows enemies facing away.
    public class CassiopeiaPetrifyingGaze : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Engage;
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
            Vector3 targetPos = GetCastSpellTargetPos(spell);
            FaceDirection(owner, targetPos);

            float range = data.CastRange[rank] > 0 ? data.CastRange[rank] : 825f;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slowPercent = (data.Effect2Amount[rank] > 0 ? data.Effect2Amount[rank] : 60f) / 100f;
            float duration = data.Effect3Amount[rank] > 0 ? data.Effect3Amount[rank] : 2f;

            Vector2 forward = Vector2.Normalize(new Vector2(targetPos.X - owner.Position.X, targetPos.Z - owner.Position.Y));
            if (float.IsNaN(forward.X))
            {
                forward = new Vector2(owner.Direction.X, owner.Direction.Z);
                if (forward.LengthSquared() > 0.0001f)
                {
                    forward = Vector2.Normalize(forward);
                }
            }

            SpellEffectCreate(out _, out _, "Cassiopeia_Base_R_cas.troy", default, owner.Team, 200, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);

            // 80-degree cone (half-angle 40 degrees -> cos(40 deg) ~= 0.766).
            const float cosHalfAngle = 0.766f;
            foreach (var unit in GetUnitsInArea(owner, owner.Position3D, range, CassiopeiaKit.Enemies, default, true))
            {
                if (unit == owner || IsDead(unit))
                {
                    continue;
                }
                Vector2 toUnit = unit.Position - owner.Position;
                if (toUnit.LengthSquared() > 1f)
                {
                    float dot = Vector2.Dot(forward, Vector2.Normalize(toUnit));
                    if (dot < cosHalfAngle)
                    {
                        continue;
                    }
                }

                BreakSpellShields(unit);
                ApplyDamage(attacker, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                    1, 0, 0, false, false, attacker);

                if (IsDead(unit))
                {
                    continue;
                }

                if (IsInFront(unit, owner))
                {
                    AddBuff(attacker, unit, new Buffs.CassiopeiaPetrifyingGazeStun(), 1, 1, duration,
                        BuffAddType.REPLACE_EXISTING, BuffType.STUN, 0, true, false, false);
                }
                else
                {
                    AddBuff(attacker, unit, new Buffs.CassiopeiaPetrifyingGazeSlow(-slowPercent), 1, 1, duration,
                        BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
                }
            }
        }
    }

    public class CassiopeiaDeadlyCadence : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
        };
    }
}

namespace Buffs
{
    // Passive — Aspect of the Serpent (4.20 thresholds: 75 / 200 / 400 stacks).
    public class CassiopeiaDeadlyCadence : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CassiopeiaDeadlyCadence",
            BuffTextureName = "Cassiopeia_DeadlyCadence.dds",
            NonDispellable = true,
            PersistsThroughDeath = true,
        };

        private static readonly Dictionary<uint, CassiopeiaDeadlyCadence> Instances = new();

        static CassiopeiaDeadlyCadence()
        {
            Chronobreak.GameServer.API.ApiEventManager.OnAnyChampionSwap += c => Instances.Remove(c.NetId);
        }

        public int Stacks { get; private set; }
        private int lastTier;

        public override void OnActivate()
        {
            Instances[owner.NetId] = this;
        }

        public override void OnDeactivate(bool expired)
        {
            Instances.Remove(owner.NetId);
        }

        public static void AddStacksFor(uint netId, int amount)
        {
            if (Instances.TryGetValue(netId, out var inst))
            {
                inst.AddStacks(amount);
            }
        }

        public static int GetStacksFor(uint netId)
        {
            return Instances.TryGetValue(netId, out var inst) ? inst.Stacks : 0;
        }

        public void AddStacks(int amount)
        {
            if (amount <= 0 || Stacks >= 400)
            {
                return;
            }
            Stacks = System.Math.Min(400, Stacks + amount);
            int tier = Stacks >= 400 ? 3 : Stacks >= 200 ? 2 : Stacks >= 75 ? 1 : 0;
            if (tier > lastTier)
            {
                lastTier = tier;
                SpellEffectCreate(out _, out _, "Cassiopeia_Base_P_DeadlyCadenceCeremony.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                    TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, true, false, false, false, false);
            }
        }

        public override void OnUpdateStats()
        {
            if (Stacks >= 400)
            {
                IncPercentMagicDamageMod(owner, 0.30f);
                IncPercentCooldownMod(owner, -0.25f);
            }
            else if (Stacks >= 200)
            {
                IncPercentMagicDamageMod(owner, 0.10f);
                IncPercentCooldownMod(owner, -0.25f);
            }
            else if (Stacks >= 75)
            {
                IncPercentMagicDamageMod(owner, 0.05f);
            }
        }

        public override void OnKill(AttackableUnit target)
        {
            if (target != null && Spells.CassiopeiaKit.IsPoisoned(target))
            {
                AddStacks(1);
            }
        }
    }

    public class CassiopeiaNoxiousBlastZone : BuffScript
    {
        private readonly float totalDamage;
        private readonly float msPercent;
        private readonly float poisonDuration;
        private readonly float radius;
        private EffectEmitter? greenFx;
        private EffectEmitter? redFx;

        public CassiopeiaNoxiousBlastZone(float totalDamage = 75f, float msPercent = 0.10f, float poisonDuration = 3f, float radius = 130f)
        {
            this.totalDamage = totalDamage;
            this.msPercent = msPercent;
            this.poisonDuration = poisonDuration;
            this.radius = radius;
        }

        public override void OnActivate()
        {
            TeamId team = attacker.Team;
            SpellEffectCreate(out greenFx, out redFx, "Cassiopeia_Base_Q_Hit_Green.troy", "Cassiopeia_Base_Q_Hit_Red.troy",
                team, 200, 0, TeamId.TEAM_UNKNOWN, default, default, false, default, default, owner.Position3D,
                target, default, default, true, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            if (greenFx != null) SpellEffectRemove(greenFx);
            if (redFx != null) SpellEffectRemove(redFx);

            bool hitChamp = false;
            float tickDamage = totalDamage / System.Math.Max(1f, poisonDuration);
            foreach (var unit in GetUnitsInArea(attacker, owner.Position3D, radius, Spells.CassiopeiaKit.Enemies, default, true))
            {
                if (unit == attacker || IsDead(unit))
                {
                    continue;
                }
                BreakSpellShields(unit);
                AddBuff(attacker, unit, new CassiopeiaNoxiousBlast(tickDamage), 1, 1, poisonDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.POISON, 0, true, false, false);
                if (unit is Champion)
                {
                    hitChamp = true;
                }
            }

            if (hitChamp && !IsDead(attacker))
            {
                AddBuff(attacker, attacker, new CassiopeiaNoxiousBlastHaste(msPercent), 1, 1, poisonDuration,
                    BuffAddType.REPLACE_EXISTING, BuffType.HASTE, 0, true, false, false);
            }

            Spells.CassiopeiaKit.KillDummy(owner, attacker);
        }
    }

    public class CassiopeiaNoxiousBlast : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CassiopeiaNoxiousBlast",
            BuffTextureName = "Cassiopeia_NoxiousBlast.dds",
            IsDeathRecapSource = true,
        };

        private readonly float tickDamage;
        private float lastTick;

        public CassiopeiaNoxiousBlast(float tickDamage = 25f)
        {
            this.tickDamage = tickDamage;
        }

        public override void OnActivate()
        {
            lastTick = GetGameTime();
            TickOnce();
        }

        public override void OnUpdateActions()
        {
            float now = GetGameTime();
            if (now - lastTick >= 1f)
            {
                lastTick = now;
                TickOnce();
            }
        }

        private void TickOnce()
        {
            if (IsDead(owner))
            {
                return;
            }
            ApplyDamage(attacker, owner, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, attacker);
            if (owner is Champion)
            {
                Spells.CassiopeiaKit.AddSerpentStacks(attacker, 1);
            }
        }
    }

    public class CassiopeiaNoxiousBlastHaste : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CassiopeiaNoxiousBlastHaste",
            BuffTextureName = "Cassiopeia_NoxiousBlast.dds",
        };

        private readonly float msPercent;

        public CassiopeiaNoxiousBlastHaste(float msPercent = 0.15f)
        {
            this.msPercent = msPercent;
        }

        public override void OnUpdateStats()
        {
            IncPercentMovementSpeedMod(owner, msPercent);
        }
    }

    public class CassiopeiaMiasmaZone : BuffScript
    {
        private readonly float dps;
        private readonly float slowPercent;
        private readonly float poisonDuration;
        private readonly float cloudDuration;
        private float startTime;
        private float lastPulse;
        private EffectEmitter? greenFx;
        private EffectEmitter? redFx;

        public CassiopeiaMiasmaZone(float dps = 10f, float slowPercent = 0.25f, float poisonDuration = 2f, float cloudDuration = 7f)
        {
            this.dps = dps;
            this.slowPercent = slowPercent;
            this.poisonDuration = poisonDuration;
            this.cloudDuration = cloudDuration;
        }

        public override void OnActivate()
        {
            startTime = GetGameTime();
            lastPulse = startTime - 0.5f;
            SpellEffectCreate(out greenFx, out redFx, "Cassiopeia_Base_W_Miasma_tar_green.troy", "Cassiopeia_Base_W_Miasma_tar_red.troy",
                attacker.Team, 220, 0, TeamId.TEAM_UNKNOWN, default, default, false, default, default, owner.Position3D,
                target, default, default, false, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            float now = GetGameTime();
            if (now - lastPulse < 0.5f)
            {
                return;
            }
            lastPulse = now;
            float t = System.Math.Clamp((now - startTime) / System.Math.Max(1f, cloudDuration), 0f, 1f);
            float radius = 106f + (213f - 106f) * t;
            foreach (var unit in GetUnitsInArea(attacker, owner.Position3D, radius, Spells.CassiopeiaKit.Enemies, default, true))
            {
                if (unit == attacker || IsDead(unit))
                {
                    continue;
                }
                AddBuff(attacker, unit, new CassiopeiaMiasma(dps, -slowPercent), 1, 1, poisonDuration,
                    BuffAddType.RENEW_EXISTING, BuffType.POISON, 0, true, false, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (greenFx != null) SpellEffectRemove(greenFx);
            if (redFx != null) SpellEffectRemove(redFx);
            Spells.CassiopeiaKit.KillDummy(owner, attacker);
        }
    }

    public class CassiopeiaMiasma : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "CassiopeiaMiasma",
            BuffTextureName = "Cassiopeia_Miasma.dds",
            IsDeathRecapSource = true,
        };

        private readonly float dps;
        private readonly float slowMod;
        private float lastTick;

        public CassiopeiaMiasma(float dps = 10f, float slowMod = -0.25f)
        {
            this.dps = dps;
            this.slowMod = slowMod;
        }

        public override void OnActivate()
        {
            lastTick = GetGameTime();
            TickOnce();
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slowMod);
        }

        public override void OnUpdateActions()
        {
            float now = GetGameTime();
            if (now - lastTick >= 1f)
            {
                lastTick = now;
                TickOnce();
            }
        }

        private void TickOnce()
        {
            if (IsDead(owner))
            {
                return;
            }
            ApplyDamage(attacker, owner, dps, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                1, 0, 0, false, false, attacker);
            if (owner is Champion)
            {
                Spells.CassiopeiaKit.AddSerpentStacks(attacker, 1);
            }
        }
    }

    public class CassiopeiaPetrifyingGazeStun : BuffScript
    {
        private EffectEmitter turnToStone;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Cassiopeia_Base_R_PetrifyHead_cas.troy" },
            BuffName = "CassiopeiaPetrifyingGazeStun",
            BuffTextureName = "Cassiopeia_PetrifyingGaze.dds",
            PopupMessage = new[] { "game_floatingtext_Stunned" },
        };

        public override void OnActivate()
        {
            SetStunned(owner, true);
            PauseAnimation(owner, true);
            SpellEffectCreate(out turnToStone, out _, "TurnToStone.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetStunned(owner, false);
            PauseAnimation(owner, false);
            SpellEffectCreate(out _, out _, "TurnBack.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, owner, default, default, owner, default, default, false, false, false, false, false);
            SpellEffectRemove(turnToStone);
        }

        public override void OnUpdateStats() => SetStunned(owner, true);
    }

    public class CassiopeiaPetrifyingGazeSlow : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "Cassiopeia_Base_R_PetrifyMiss_tar.troy" },
            BuffName = "CassiopeiaPetrifyingGazeSlow",
            BuffTextureName = "Cassiopeia_PetrifyingGaze.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        private readonly float slowMod;

        public CassiopeiaPetrifyingGazeSlow(float slowMod = -0.6f)
        {
            this.slowMod = slowMod;
        }

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, slowMod);
        }
    }
}

namespace CharScripts
{
    public class CharScriptCassiopeia : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [3, 0, 2, 1];
        public override int[]? BotSkillOrder => [2, 0, 1];
        public override float BotManaReserve => 0.22f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.38f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
            AddBuff(owner, owner, new Buffs.CassiopeiaDeadlyCadence(), 1, 1, 25000,
                BuffAddType.RENEW_EXISTING, BuffType.AURA, 0, true, false, false);
        }

        public override void OnDisconnect()
        {
            SpellCast(owner, owner, owner.Position3D, owner.Position3D, 6, SpellSlotType.InventorySlots, 1, true, false, false, false, false, false);
        }
    }
}
