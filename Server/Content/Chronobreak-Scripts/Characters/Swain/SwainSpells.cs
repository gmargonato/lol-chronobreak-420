// Adapted for Chronobreak from PatateslerinAdami/TestGrounds 35cf3aba
// (Content/LeagueSandbox-Scripts/Characters/Swain).
// Numbers come from the 4.20 spell data: SwainDecrepify.ini, SwainShadowGrasp.ini,
// SwainTorment.ini, SwainMetamorphism.ini. EffectNAmount is 1-based (index 0 is Level0).
using static Chronobreak.GameServer.Scripting.CSharp.Converted.Functions_CS;
using static Chronobreak.GameServer.Scripting.Lua.Functions_BBB_and_CS;

namespace Spells
{
    // Q — Decrepify. Beatrice is a rooted minion that ticks the nearest enemy for 3 seconds.
    public class SwainDecrepify : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.SoftCC | Chronobreak.GameServer.Scripting.CSharp.BotIntent.Poke;
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = false,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            // A spell shield refuses the mark, and with it the whole beam instead of only its first tick.
            AddBuff(owner, target, new Buffs.SwainBeamTarget(), 1, 1, 0.25f,
                BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            if (GetBuffCountFromCaster(target, owner, nameof(Buffs.SwainBeamTarget)) == 0)
            {
                return;
            }
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            float tick = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float slow = -data.Effect2Amount[rank] / 100f;
            Vector3 pos = GetPointByUnitFacingOffset(owner, 100f, 0f);
            var bird = SpawnMinion("HiddenMinion", "SwainBeam", "idle.lua", pos, owner.Team,
                false, true, false, false, false, true, 0f, false, false, owner as Champion);
            SetTargetable(bird, false);
            SetGhosted(bird, true);
            SetCanAttack(bird, false);
            AddBuff(owner, bird, new Buffs.SwainDecrepify(target, tick, slow), 1, 1, 3f,
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
            AddBuff(owner, owner, new Buffs.SwainHasBeatrix(), 1, 1, 3f,
                BuffAddType.RENEW_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
        }
    }

    // W — Nevermove. The snare lands after the warning delay.
    public class SwainShadowGrasp : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.HardCC;
        public override Chronobreak.GameServer.Scripting.CSharp.BotShot BotShot => new(Shape: Chronobreak.GameServer.Scripting.CSharp.BotShape.Ground, Delay: 0.875f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            // The snare breaks spell shields when it lands, not when it is cast.
            DoesntBreakShields = true,
            TriggersSpellCasts = true,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void SelfExecute()
        {
            int rank = System.Math.Clamp(level, 1, 5);
            var data = spell.Data;
            Vector3 pos = GetSpellTargetPos(spell);
            float radius = data.CastRadius[0] > 1f ? data.CastRadius[0] : 240f;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            float root = data.Effect2Amount[rank];
            ObjAIBase swain = owner;
            SpellEffectCreate(out var greenWarn, out var redWarn, "Swain_shadowGrasp_warning_green.troy",
                "Swain_shadowGrasp_warning_red.troy", swain.Team, 10, 0, TeamId.TEAM_UNKNOWN, default, swain, false,
                default, default, pos, default, default, pos, false, false, false, false, false);
            CreateTimer(0.875f, () =>
            {
                greenWarn?.SetToRemove();
                redWarn?.SetToRemove();
                if (swain.Stats.IsDead)
                {
                    return;
                }
                SpellEffectCreate(out _, out _, "swain_shadowGrasp_transform.troy", default, swain.Team, 10, 0,
                    TeamId.TEAM_UNKNOWN, default, swain, false, default, default, pos, default, default, pos,
                    true, false, false, false, false);
                foreach (var unit in GetUnitsInArea(swain, pos, radius, SwainKit.Enemies, default, true))
                {
                    if (!IsValidEnemyTarget(swain, unit))
                    {
                        continue;
                    }
                    BreakSpellShields(unit);
                    ApplyDamage(swain, unit, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLAOE,
                        1, 0, 0, false, false, swain);
                    AddBuff(swain, unit, new Buffs.SwainShadowGraspRoot(), 1, 1, root,
                        BuffAddType.REPLACE_EXISTING, BuffType.SNARE, 0, true, false, false);
                }
            }, false, false);
        }
    }

    // E — Torment. Effect1 is the total damage over 4 seconds. Effect2 is the damage amp.
    public class SwainTorment : SpellScript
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
            var data = spell.Data;
            float perTick = (data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient) / 4f;
            float amp = 1f + data.Effect2Amount[rank] / 100f;
            AddBuff(attacker, target, new Buffs.SwainTorment(perTick, amp), 1, 1, 4f,
                BuffAddType.REPLACE_EXISTING, BuffType.DAMAGE, 0, true, false, false);
        }
    }

    // R — Ravenous Flock. Toggle the bird form on and off.
    public class SwainMetamorphism : SpellScript
    {
        public override Chronobreak.GameServer.Scripting.CSharp.BotIntent BotIntent =>
            Chronobreak.GameServer.Scripting.CSharp.BotIntent.Heal | Chronobreak.GameServer.Scripting.CSharp.BotIntent.WaveClear;
        public override BotToggle BotToggle => new(HasBuff(owner, nameof(Buffs.SwainMetaHealTracker)), 700f);

        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = true,
            NotSingleTargetSpell = true,
            DoesntBreakShields = true,
        };

        public override void SelfExecute()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(Buffs.SwainMetaHealTracker)) > 0)
            {
                SpellBuffRemove(owner, nameof(Buffs.SwainMetaHealTracker), owner, 0);
                return;
            }
            int rank = System.Math.Clamp(level, 1, 3);
            var data = spell.Data;
            AddBuff(owner, owner, new Buffs.SwainMetaHealTracker(rank, data.Effect2Amount[rank], data.Effect4Amount[rank]), 1, 1, 25000,
                BuffAddType.REPLACE_EXISTING, BuffType.COMBAT_ENCHANCER, 0, true, false, false);
            SetSlotSpellCooldownTimeVer2(0.5f, 3, SpellSlotType.SpellSlots, SpellbookType.SPELLBOOK_CHAMPION, owner, false);
        }
    }

    // ExtraSpell1. Damage, then a heal missile back to Swain.
    public class SwainMetaNuke : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            IsDamagingSpell = true,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            if (target == owner || target.Stats.IsDead)
            {
                return;
            }
            int rank = System.Math.Clamp(GetSlotSpellLevel(owner, 3, SpellbookType.SPELLBOOK_CHAMPION, SpellSlotType.SpellSlots), 1, 3);
            var data = owner.Spells.R.Data;
            float damage = data.Effect1Amount[rank] + GetFlatMagicDamageMod(owner) * data.Coefficient;
            ApplyDamage(owner, target, damage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELL,
                1, 0, 0, false, false, owner);
            float percent = target is Champion ? data.Effect3Amount[rank] / 100f : data.Effect5Amount[rank] / 100f;
            SwainKit.EnqueueHeal(owner, damage * percent);
            int slot = GetBuffCountFromCaster(target, owner, nameof(Buffs.SwainTorment)) > 0 ? 2 : 1;
            var home = SwainKit.HealMark(owner) ?? owner;
            SpellCast(owner, home, owner.Position3D, owner.Position3D, slot, SpellSlotType.ExtraSlots, rank,
                true, true, false, false, false, true, target.Position3D);
        }
    }

    public class SwainMetaHeal : SpellScript
    {
        public override SpellScriptMetadata MetaData { get; } = new()
        {
            TriggersSpellCasts = false,
            NotSingleTargetSpell = true,
        };

        public override void TargetExecute(AttackableUnit target, SpellMissile missileNetworkID, ref HitResult hitResult)
        {
            float heal = SwainKit.DequeueHeal(owner);
            if (heal > 0f)
            {
                IncHealth(owner, heal, owner);
            }
        }
    }

    public class SwainMetaHealTorment : SwainMetaHeal
    {
    }

    internal static class SwainKit
    {
        public static readonly SpellDataFlags Enemies =
            SpellDataFlags.AffectEnemies | SpellDataFlags.AffectNeutral | SpellDataFlags.AffectMinions | SpellDataFlags.AffectHeroes;

        private static readonly Dictionary<uint, Queue<float>> Heals = new();
        // A missile at its own caster is never shown, so the healing birds fly to a hidden unit that stays on him.
        private static readonly Dictionary<uint, Minion> HealMarks = new();

        public static ObjAIBase HealMark(ObjAIBase swain) =>
            HealMarks.TryGetValue(swain.NetId, out var mark) && !mark.Stats.IsDead ? mark : null;

        public static void AddHealMark(ObjAIBase swain)
        {
            var mark = ApiFunctionManager.AddMinion(swain, "TestCubeRender10Vision", "k", swain.Position, swain.Team,
                ignoreCollision: true, targetable: false);
            SetNoRender(mark, true);
            HealMarks[swain.NetId] = mark;
        }

        public static void RemoveHealMark(ObjAIBase swain)
        {
            if (!HealMarks.Remove(swain.NetId, out var mark))
            {
                return;
            }
            // After the last birds are home.
            CreateTimer(1.5f, () => mark.Die(CreateDeathData(false, 0, mark, mark, DamageType.DAMAGE_TYPE_TRUE,
                DamageSource.DAMAGE_SOURCE_INTERNALRAW, 0)), false, false);
        }

        public static void EnqueueHeal(ObjAIBase swain, float amount)
        {
            if (!Heals.TryGetValue(swain.NetId, out var queue))
            {
                Heals[swain.NetId] = queue = new Queue<float>();
            }
            queue.Enqueue(amount);
        }

        public static float DequeueHeal(ObjAIBase swain)
        {
            if (!Heals.TryGetValue(swain.NetId, out var queue) || queue.Count == 0)
            {
                return 0f;
            }
            return queue.Dequeue();
        }
    }
}

namespace Buffs
{
    public class SwainDecrepify : BuffScript
    {
        private readonly AttackableUnit victim;
        private readonly float tickDamage;
        private readonly float slow;
        private float nextTick;
        private float nextCheck;
        private int ticks;
        private readonly List<EffectEmitter> beam = new();

        public SwainDecrepify(AttackableUnit victim = null, float tickDamage = 0, float slow = -0.2f)
        {
            this.victim = victim;
            this.tickDamage = tickDamage;
            this.slow = slow;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SwainBeamDamage",
            BuffTextureName = "SwainDecrepify.dds",
            IsDeathRecapSource = true,
        };

        public override void OnActivate()
        {
            nextTick = GetGameTime() + 1f;
            nextCheck = GetGameTime() + 0.25f;
            if (victim != null)
            {
                Show("swain_disintegrationBeam_beam.troy", victim, "head", owner, "Bird_head");
                Show("swain_disintegrationBeam_tar.troy", victim, "head", owner, "Bird_head");
                Show("swain_disintegrationBeam_beam_idle.troy", owner, "Bird_head", owner, "");
            }
            Pulse();
        }

        private void Show(string effect, AttackableUnit from, string fromBone, AttackableUnit to, string toBone)
        {
            SpellEffectCreate(out var shown, out _, effect, default, TeamId.TEAM_UNKNOWN, 0, 0, TeamId.TEAM_UNKNOWN, default,
                owner, false, from, fromBone, default, to, toBone, default, false, false, false, false, false);
            beam.Add(shown);
        }

        public override void OnUpdateActions()
        {
            float now = GetGameTime();
            if (now >= nextCheck)
            {
                nextCheck = now + 0.25f;
                if (IsBroken())
                {
                    SpellBuffRemoveCurrent(owner);
                    return;
                }
            }
            if (ticks >= 3 || now < nextTick)
            {
                return;
            }
            nextTick += 1f;
            Pulse();
        }

        public override void OnUpdateStats()
        {
            SetInvulnerable(owner, true);
            SetMagicImmune(owner, true);
            SetTargetable(owner, false);
            SetCanAttack(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            beam.ForEach(SpellEffectRemove);
            SpellEffectCreate(out _, out _, "swain_disintegrationBeam_cas_end.troy", default, TeamId.TEAM_UNKNOWN, 0, 0,
                TeamId.TEAM_UNKNOWN, default, owner, false, default, default, owner.Position3D, default, default, owner.Position3D,
                true, false, false, false, false);
            if (attacker is ObjAIBase swain)
            {
                if (victim != null)
                {
                    SpellBuffRemove(victim, nameof(SwainBeamDamage), swain, 0);
                }
                AddBuff(swain, owner, new SwainBeamExpirationTimer(), 1, 1, 0.25f,
                    BuffAddType.REPLACE_EXISTING, BuffType.INTERNAL, 0, true, false, false);
            }
        }

        private bool IsBroken()
        {
            return attacker is not ObjAIBase swain
                || swain.Stats.IsDead
                || victim == null
                || victim.Stats.IsDead
                || DistanceBetweenObjects(owner, victim) > 625f;
        }

        private void Pulse()
        {
            if (ticks >= 3 || IsBroken())
            {
                SpellBuffRemoveCurrent(owner);
                return;
            }
            var swain = (ObjAIBase)attacker;
            ticks++;
            FaceDirection(owner, victim.Position3D);
            ApplyDamage(swain, victim, tickDamage, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_SPELLPERSIST,
                1, 0, 0, false, false, swain);
            AddBuff(swain, victim, new SwainBeamDamage(slow), 1, 1, 1.15f,
                BuffAddType.REPLACE_EXISTING, BuffType.SLOW, 0, true, false, false);
        }
    }

    public class SwainBeamTarget : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SwainBeamTarget",
        };
    }

    public class SwainBeamDamage : BuffScript
    {
        private readonly float moveSpeedMod;

        public SwainBeamDamage(float moveSpeedMod = -0.2f)
        {
            this.moveSpeedMod = moveSpeedMod;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "GLOBAL_SLOW.TROY" },
            BuffName = "SwainBeamDamage",
            BuffTextureName = "SwainDecrepify.dds",
            PopupMessage = new[] { "game_floatingtext_Slowed" },
        };

        public override void OnUpdateStats()
        {
            IncPercentMultiplicativeMovementSpeedMod(owner, moveSpeedMod);
        }
    }

    public class SwainBeamExpirationTimer : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SwainBeamExpirationTimer",
        };

        public override void OnActivate()
        {
            SetNoRender(owner, true);
            SetTargetable(owner, false);
        }

        public override void OnDeactivate(bool expired)
        {
            SetInvulnerable(owner, false);
            if (attacker is ObjAIBase swain)
            {
                ApplyDamage(swain, owner, 4000f, DamageType.DAMAGE_TYPE_TRUE, DamageSource.DAMAGE_SOURCE_RAW,
                    1, 0, 0, true, true, swain);
            }
        }
    }

    public class SwainHasBeatrix : BuffScript
    {
        private int modelId;

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SwainHasBeatrix",
            BuffTextureName = "SwainDecrepify.dds",
        };

        public override void OnActivate()
        {
            if (GetBuffCountFromCaster(owner, owner, nameof(SwainMetaHealTracker)) > 0)
            {
                return;
            }
            if (owner is ObjAIBase swain)
            {
                modelId = PushCharacterData("SwainNoBird", swain, false);
            }
        }

        public override void OnDeactivate(bool expired)
        {
            if (modelId != 0 && owner is ObjAIBase swain)
            {
                PopCharacterData(swain, modelId);
            }
        }
    }

    public class SwainShadowGraspRoot : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SwainShadowGraspRoot",
            BuffTextureName = "SwainNevermove.dds",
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

        public override void OnDeath(ObjAIBase attacker, ref bool becomeZombie)
        {
            SpellBuffRemoveCurrent(owner);
        }
    }

    public class SwainTorment : BuffScript
    {
        private readonly float perTick;
        private readonly float amp;
        private int ticks;
        private float nextTick;
        private bool ticking;

        public SwainTorment(float perTick = 0, float amp = 1f)
        {
            this.perTick = perTick;
            this.amp = amp;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            AutoBuffActivateEffect = new[] { "swain_torment_marker.troy" },
            BuffName = "SwainTormentDoT",
            BuffTextureName = "SwainTorment.dds",
            IsDeathRecapSource = true,
        };

        public override void OnActivate()
        {
            ApiEventManager.OnPreMitigationDamage.AddListener(this, owner, Amplify);
            nextTick = GetGameTime() + 1f;
            Tick();
        }

        public override void OnUpdateActions()
        {
            if (ticks >= 4 || GetGameTime() < nextTick)
            {
                return;
            }
            nextTick += 1f;
            Tick();
        }

        private void Amplify(DamageData damage)
        {
            // The four ticks already pay Effect1. Swain's other damage, Ignite included, is amplified.
            if (damage.Attacker == attacker && !ticking)
            {
                damage.Damage *= amp;
            }
        }

        private void Tick()
        {
            if (ticks >= 4 || attacker is not ObjAIBase swain)
            {
                return;
            }
            ticks++;
            ticking = true;
            ApplyDamage(swain, owner, perTick, DamageType.DAMAGE_TYPE_MAGICAL, DamageSource.DAMAGE_SOURCE_PERIODIC,
                1, 0, 0, false, false, swain);
            ticking = false;
        }
    }

    public class SwainMetaHealTracker : BuffScript
    {
        private readonly int rank;
        private float cost;
        private readonly float increase;
        private float nextWave;
        private int modelId;
        private EffectEmitter flock;

        public SwainMetaHealTracker(int rank = 1, float cost = 25f, float increase = 5f)
        {
            this.rank = rank;
            this.cost = cost;
            this.increase = increase;
        }

        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SwainMetamorphism",
            BuffTextureName = "SwainRavenousFlock.dds",
            SpellToggleSlot = 4,
            NonDispellable = true,
        };

        public override void OnActivate()
        {
            nextWave = GetGameTime() + 1f;
            if (owner is not ObjAIBase swain)
            {
                return;
            }
            modelId = PushCharacterData("SwainRaven", swain, false);
            Transform(swain);
            SpellEffectCreate(out flock, out _, "swain_demonForm_idle.troy", default, swain.Team, 10, 0, TeamId.TEAM_UNKNOWN,
                default, swain, false, swain, default, default, swain, default, default, false, false, false, false, false);
            Spells.SwainKit.AddHealMark(swain);
            Fire(swain);
        }

        private void Transform(ObjAIBase swain)
        {
            SpellEffectCreate(out _, out _, "swain_metamorph.troy", default, swain.Team, 10, 0, TeamId.TEAM_UNKNOWN,
                default, swain, false, swain, default, default, swain, default, default, true, false, false, false, false);
        }

        public override void OnUpdateActions()
        {
            if (owner is not ObjAIBase swain)
            {
                return;
            }
            if (Spells.SwainKit.HealMark(swain) is { } mark && DistanceBetweenObjects(mark, swain) > 20f)
            {
                mark.TeleportTo(swain.Position);
            }
            if (GetGameTime() < nextWave)
            {
                return;
            }
            nextWave += 1f;
            cost += increase;
            if (GetPAR(swain, PrimaryAbilityResourceType.MANA) < cost)
            {
                SpellBuffRemove(owner, nameof(SwainMetaHealTracker), swain, 0);
                return;
            }
            IncPAR(swain, -cost, PrimaryAbilityResourceType.MANA);
            Fire(swain);
        }

        public override void OnDeactivate(bool expired)
        {
            if (owner is not ObjAIBase swain)
            {
                return;
            }
            if (modelId != 0)
            {
                PopCharacterData(swain, modelId);
            }
            if (flock != null) SpellEffectRemove(flock);
            Transform(swain);
            Spells.SwainKit.RemoveHealMark(swain);
            int liveRank = System.Math.Clamp(rank, 1, 3);
            float cooldown = swain.Spells.R.Data.Cooldown[liveRank] * (1f + GetPercentCooldownMod(swain));
            SetSlotSpellCooldownTimeVer2(System.Math.Max(0.5f, cooldown), 3, SpellSlotType.SpellSlots,
                SpellbookType.SPELLBOOK_CHAMPION, swain, true);
        }

        private void Fire(ObjAIBase swain)
        {
            var targets = GetUnitsInArea(swain, swain.Position3D, 700f, Spells.SwainKit.Enemies, default, true)
                .Where(unit => IsValidEnemyTarget(swain, unit) && CanSeeTarget(swain, unit))
                .OrderBy(unit => unit is Champion ? 0 : GetBuffCountFromCaster(unit, swain, nameof(SwainTorment)) > 0 ? 1 : 2)
                .ThenBy(unit => DistanceBetweenObjects(swain, unit))
                .Take(3)
                .ToList();
            foreach (var unit in targets)
            {
                SpellCast(swain, unit, unit.Position3D, unit.Position3D, 0, SpellSlotType.ExtraSlots, rank,
                    true, true, false, false, false, false);
            }
        }
    }

    public class SwainMetaToggle : BuffScript
    {
        public override BuffScriptMetadataUnmutable MetaData { get; } = new()
        {
            BuffName = "SwainMetaToggle",
        };
    }
}

namespace CharScripts
{
    public class CharScriptSwain : CharScript
    {
        public override string? BotCombatStyle => "Mage";
        public override int[]? BotOffenseOrder => [2, 0, 1, 3];
        public override int[]? BotSkillOrder => [2, 0, 1];
        public override float BotManaReserve => 0.24f;
        public override int BotSpikeLevel => 6;
        public override float BotEscapeHealth => 0.35f;

        public override void OnActivate()
        {
            ApiFunctionManager.AddBuff("ChampionChampionDelta", 25000, 1, null, owner, owner);
            ApiFunctionManager.AddBuff("APBonusDamageToTowers", 25000, 1, null, owner, owner);
        }

        public override void OnKill(AttackableUnit target)
        {
            GrantMana(target);
        }

        public override void OnAssist(ObjAIBase killer, AttackableUnit target)
        {
            if (target is Champion)
            {
                IncPAR(owner, GetMaxPAR(owner, PrimaryAbilityResourceType.MANA) * 0.09f, PrimaryAbilityResourceType.MANA);
            }
        }

        private void GrantMana(AttackableUnit target)
        {
            if (target is Champion)
            {
                IncPAR(owner, GetMaxPAR(owner, PrimaryAbilityResourceType.MANA) * 0.09f, PrimaryAbilityResourceType.MANA);
                return;
            }
            IncPAR(owner, 9f + GetLevel(owner), PrimaryAbilityResourceType.MANA);
        }
    }

    public class CharScriptSwainBeam : CharScript
    {
        public override void OnActivate()
        {
            SetTargetable(owner, false);
            SetGhosted(owner, true);
            SetCanAttack(owner, false);
        }
    }
}
